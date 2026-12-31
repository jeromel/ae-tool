using AeTool.Api.Offline;
using AeTool.Application.Trajectories;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record OfflineChoice(string? File, string? Token, string[]? Keys);

/// <summary>Emporter un scénario en brouillon et rapporter ce qui a été modifié hors ligne (041).</summary>
public static class OfflineEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        // Appliqué avant la lecture du corps : le plafond général de 100 Mo vise les imports.
        var limit = new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(5 * 1024 * 1024);
        api.MapPost("/scenarios/{id}/extrait", (Workspace ws, OfflineFile files, HttpRequest req, string id) => Guard(req, () =>
        {
            var (closed, name, content, start) = ws.ReadCurrent<(ScenarioRefusal?, string, OfflineContent, Dictionary<string, OfflineField>)>((repo, _) =>
                OfflineScenario.Closed(repo, id) is { } refusal ? (refusal, "", null!, null!)
                    : (null, repo.Scenarios[id].Name, OfflineScenario.Capture(repo, id), OfflineScenario.Fields(repo, id)));
            if (closed is not null) return Refuse(closed);
            // Le chiffrement est lent par construction : il se fait hors du verrou du référentiel.
            var issued = files.Issue(id, content, start.Values);
            ws.Append(new JournalEntry { At = DateTime.UtcNow, User = User(req), Action = "Scénario emporté hors ligne", TargetKind = "scenario", TargetId = id,
                Detail = $"« {name} » · à rapporter avant le {issued.Due:dd/MM/yyyy} · extrait {issued.Mark}" });
            return Results.Ok(issued);
        }));

        api.MapPost("/scenarios/{id}/retour/comparaison", (Workspace ws, OfflineFile files, HttpRequest req, string id, OfflineChoice input) => Guard(req, () =>
            ws.ReadCurrent<IResult>((repo, _) =>
            {
                if (OfflineScenario.Closed(repo, id) is { } closed) return Refuse(closed);
                var back = files.Open(id, Bytes(input));
                var review = OfflineScenario.Compare(repo, id, back.Start, back.Values);
                return Results.Ok(new { review.Token, review.Rows, back.Author });
            }))).WithMetadata(limit);

        api.MapPost("/scenarios/{id}/retour", (Workspace ws, OfflineFile files, HttpRequest req, string id, OfflineChoice input) => Guard(req, () =>
            ws.WriteUndoable<IResult>(repo =>
            {
                if (OfflineScenario.Closed(repo, id) is { } closed) return Refuse(closed);
                var back = files.Open(id, Bytes(input));
                var (written, refusal) = OfflineScenario.Apply(repo, id, back.Start, back.Values, input.Token, input.Keys, User(req), back.Author, back.Mark, DateTime.UtcNow);
                return refusal is null ? Results.Ok(new { written }) : Refuse(refusal);
            }, r => r is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK }, User(req), _ => "Retour hors ligne", _ => null, trace: id))).WithMetadata(limit);
    }

    private static byte[] Bytes(OfflineChoice input) => input.File is { Length: > 0 and <= OfflineFile.MaxBytes } text
        ? System.Text.Encoding.UTF8.GetBytes(text) : throw new OfflineRefused("Fichier de retour absent ou trop volumineux.");

    private static IResult Guard(HttpRequest req, Func<IResult> action)
    {
        req.HttpContext.Response.Headers.CacheControl = "no-store";
        try { return action(); }
        catch (OfflineRefused e) { return Results.BadRequest(new { error = e.Message }); }
    }

    private static IResult Refuse(ScenarioRefusal failure) => failure.Kind switch
    {
        ScenarioFailure.Missing => Results.NotFound(new { error = failure.Message }),
        ScenarioFailure.Conflict => Results.Conflict(new { error = failure.Message }),
        _ => Results.BadRequest(new { error = failure.Message }),
    };
}
