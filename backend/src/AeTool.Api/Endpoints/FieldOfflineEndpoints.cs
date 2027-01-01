using System.Text;
using AeTool.Api.Offline;
using AeTool.Application.Trajectories;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public sealed record FieldExportInput(string? StepId);

public static class FieldOfflineEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var limit = new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(5 * 1024 * 1024);
        api.MapPost("/scenarios/{id}/terrain/extrait", (Workspace ws, OfflineFile files, HttpRequest req, string id, FieldExportInput input) => Guard(req, () =>
        {
            var (closed, stepId, pack) = ws.ReadScenarioPage(id, (repo, filter) =>
            {
                var (refusal, step) = FieldScenario.Open(repo, id, input.StepId);
                return (refusal, step, refusal is null ? FieldPackCapture.Capture(repo, id, step!, null, filter) : null);
            });
            if (closed is not null) return Refuse(closed);
            if (FieldScenario.Check(pack!, pack!) is { } problem) throw new OfflineRefused("Ce scénario ne peut pas être emporté : " + problem);
            var issued = files.IssueField(id, stepId!, pack!);
            ws.Append(new JournalEntry
            {
                At = DateTime.UtcNow, User = User(req), Action = "Dossier de terrain emporté", TargetKind = "scenario", TargetId = id,
                Detail = $"« {pack!.Scenario} » · étape « {pack.Step} » · à rapporter avant le {issued.Due:dd/MM/yyyy} · extrait {issued.Mark}",
            });
            return Results.Ok(issued);
        }));

        api.MapPost("/scenarios/{id}/terrain/retour/comparaison", (Workspace ws, OfflineFile files, HttpRequest req, string id, OfflineChoice input) => Guard(req, () =>
        {
            var back = files.OpenField(id, Bytes(input));
            return ws.ReadProjectPage(back.Start.ProjectId, (repo, filter) =>
            {
                if (!repo.Scenarios.TryGetValue(id, out var scenario) || scenario.ProjectId != back.Start.ProjectId) return Results.NotFound(new { error = "Scénario introuvable." });
                if (FieldScenario.Open(repo, id, back.Start.StepId) is { Refusal: { } closed }) return Refuse(closed);
                if (FieldScenario.AlreadyUsed(repo, back.Fingerprint) is { } replay) return Refuse(replay);
                return Results.Ok(FieldScenario.Compare(repo, back.Start, back.Returned, back.Author, back.InterventionOn, back.Fingerprint, filter));
            });
        })).WithMetadata(limit);

        api.MapPost("/scenarios/{id}/terrain/retour", (Workspace ws, OfflineFile files, HttpRequest req, string id, OfflineChoice input) => Guard(req, () =>
        {
            var back = files.OpenField(id, Bytes(input));
            return ws.WriteUndoable<IResult>(repo =>
            {
                var filter = ws.ProjectFilter(back.Start.ProjectId);
                if (!repo.Scenarios.TryGetValue(id, out var scenario) || scenario.ProjectId != back.Start.ProjectId) return Results.NotFound(new { error = "Scénario introuvable." });
                if (FieldScenario.Open(repo, id, back.Start.StepId) is { Refusal: { } closed }) return Refuse(closed);
                var (result, refusal) = FieldScenario.Apply(repo, back.Start, back.Returned, back.Author, back.InterventionOn, back.Fingerprint,
                    input.Token, input.Keys, User(req), back.Mark, ws.Clock.GetUtcNow().UtcDateTime, prefix => $"{prefix}-{Guid.NewGuid():N}", filter);
                return refusal is null ? Results.Ok(result) : Refuse(refusal);
            }, r => r is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK }, User(req), _ => "Retour de dossier de terrain", _ => null, trace: id);
        })).WithMetadata(limit);
    }

    private static byte[] Bytes(OfflineChoice input)
    {
        if (input.File is not { Length: > 0 } text || Encoding.UTF8.GetByteCount(text) > OfflineFile.MaxBytes)
            throw new OfflineRefused("Fichier de retour absent ou trop volumineux.");
        return Encoding.UTF8.GetBytes(text);
    }

    private static IResult Guard(HttpRequest req, Func<IResult> action)
    {
        req.HttpContext.Response.Headers.CacheControl = "no-store";
        try { return action(); }
        catch (OfflineRefused e) { return Results.BadRequest(new { error = e.Message }); }
        catch (KeyNotFoundException) { return Results.NotFound(new { error = "Scénario introuvable." }); }
    }

    private static IResult Refuse(ScenarioRefusal failure) => failure.Kind switch
    {
        ScenarioFailure.Missing => Results.NotFound(new { error = failure.Message }),
        ScenarioFailure.Conflict => Results.Conflict(new { error = failure.Message }),
        _ => Results.BadRequest(new { error = failure.Message }),
    };
}
