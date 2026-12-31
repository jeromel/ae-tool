using AeTool.Application.Trajectories;
using AeTool.Core;
using Microsoft.AspNetCore.Mvc;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

/// <summary>Consigner la décision du comité, constater le réalisé d'une étape et le publier dans l'existant (042).</summary>
public static class PublicationEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var small = new RequestSizeLimitAttribute(16 * 1024);
        var limit = new RequestSizeLimitAttribute(1024 * 1024);

        api.MapGet("/scenarios/{id}/verdict", (Workspace ws, HttpRequest req, string id) => Fresh(req, () => ws.ReadCurrent<IResult>((repo, _) =>
            ScenarioVerdict.Closed(repo, id) is { } closed ? Refuse(closed)
                : Results.Ok(new { Token = ScenarioVerdict.Token(repo, id), SamePerson = ScenarioVerdict.SamePerson(repo.Scenarios[id], User(req)) }))));

        api.MapPost("/scenarios/{id}/verdict", (Workspace ws, HttpRequest req, string id, VerdictInput input) => Fresh(req, () =>
            ws.WriteUndoable<IResult>(repo => ScenarioVerdict.Apply(repo, id, input, User(req), DateTime.UtcNow) is { } refusal ? Refuse(refusal) : Results.NoContent(),
                r => r is IStatusCodeHttpResult { StatusCode: StatusCodes.Status204NoContent }, User(req), _ => "Décision sur un scénario", _ => null, id))).WithMetadata(small);

        api.MapGet("/scenarios/{id}/etapes/{stepId}/publication", (Workspace ws, HttpRequest req, string id, string stepId) => Fresh(req, () => ws.ReadCurrent<IResult>((repo, _) =>
        {
            if (repo.Scenarios.GetValueOrDefault(id)?.Steps.FirstOrDefault(x => x.Id == stepId)?.Publication is { } done)
                return Results.Ok(new
                {
                    Published = new { done.On, done.By, done.At,
                        Lines = done.Lines.Select(l => new { l.ChangeId, l.Verdict, l.Name, Values = l.Values?.Select(v => new { v.Key, v.Value }).ToList(), l.Reason, ObjectId = CardOf(repo, id, stepId, l.ChangeId, done) }).ToList(), Unplanned = done.Unplanned.Select(u => new { Id = u.Key, Label = StepPublishing.LabelOf(repo, u.Key), Note = u.Value }).ToList(),
                        Requests = done.Requests.Select(r => new { r.ElementId, r.Label, r.Master, r.Field, r.Wanted, r.Here, r.Superseded, Object = repo.Objects.ContainsKey(r.ElementId), Done = r.Done(repo) }).ToList() },
                });
            return StepPublishing.Closed(repo, id, stepId) is { } closed ? Refuse(closed)
                : Results.Ok(new { Sheet = StepPublishing.Sheet(repo, id, stepId), SamePerson = ScenarioVerdict.SamePerson(repo.Scenarios[id], User(req)) });
        })));

        api.MapPost("/scenarios/{id}/etapes/{stepId}/publication/apercu", (Workspace ws, HttpRequest req, string id, string stepId, PublishInput input) => Fresh(req, () =>
            ws.ReadCurrent<IResult>((repo, _) => StepPublishing.Closed(repo, id, stepId) is { } closed ? Refuse(closed)
                : Results.Ok(StepPublishing.Plan(repo, id, stepId, input, User(req), DateTime.UtcNow))))).WithMetadata(limit);

        api.MapPost("/scenarios/{id}/etapes/{stepId}/publication", (Workspace ws, HttpRequest req, string id, string stepId, PublishInput input) => Fresh(req, () =>
        {
            IResult? refused = null;
            var done = ws.Publish(id, stepId, User(req), (repo, now) =>
            {
                if (StepPublishing.Closed(repo, id, stepId) is { } closed) { refused = Refuse(closed); return null; }
                var plan = StepPublishing.Plan(repo, id, stepId, input, User(req), now);
                if (plan.Token != input.Token) { refused = Results.Conflict(new { error = "Le référentiel ou le constat a changé depuis l'aperçu. Relisez l'aperçu avant de publier." }); return null; }
                if (plan.Problems.Count > 0) { refused = Results.BadRequest(new { error = plan.Problems[0].Message, plan.Problems }); return null; }
                return plan;
            });
            return done is null ? refused! : Results.Ok(new { Written = done.Effects.Count, Requests = done.Requests.Count(r => !r.Here), done.Cancelled });
        })).WithMetadata(limit);
    }

    /// <summary>La fiche que concerne une ligne du constat, ou rien pour un lien ou un objet qui n'est jamais entré.</summary>
    private static string? CardOf(Repository repo, string id, string stepId, string changeId, StepPublication done)
    {
        var change = repo.Scenarios[id].Steps.First(x => x.Id == stepId).Changes.FirstOrDefault(c => c.Id == changeId);
        var planned = change?.ReplacementId ?? change?.ElementId;
        if (planned is null) return null;
        var real = done.Aliases.GetValueOrDefault(planned, planned);
        return repo.Objects.ContainsKey(real) ? real : null;
    }

    private static IResult Fresh(HttpRequest req, Func<IResult> action)
    {
        req.HttpContext.Response.Headers.CacheControl = "no-store";
        return action();
    }

    private static IResult Refuse(ScenarioRefusal failure) => failure.Kind switch
    {
        ScenarioFailure.Missing => Results.NotFound(new { error = failure.Message }),
        ScenarioFailure.Conflict => Results.Conflict(new { error = failure.Message }),
        _ => Results.BadRequest(new { error = failure.Message }),
    };
}
