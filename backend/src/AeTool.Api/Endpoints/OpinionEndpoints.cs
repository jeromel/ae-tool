using AeTool.Api.Auth;
using AeTool.Application.Opinions;
using System.Security.Claims;

namespace AeTool.Api.Endpoints;

public static class OpinionEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/avis", (Workspace ws, HttpRequest req, string projectId, string? scenarioId) =>
            Guard(req, () => ws.ReadCurrent((repo, _) =>
                OpinionReview.Read(new OpinionBook(repo), projectId, scenarioId))));
        api.MapPost("/avis", (Workspace ws, HttpRequest req, Draft input) =>
            Guard(req, () => new { id = ws.CommitOpinion((book, now) =>
                OpinionReview.Prepare(book, input, Http.User(req), now, Account(req))) }));
        foreach (var action in new[] { "abandonner", "rendre", "maintenir" })
            api.MapPost("/avis/{id}/" + action, (Workspace ws, AuthSettings settings, HttpRequest req, string id, Review input) =>
            {
                if (action != "abandonner" && (settings.IsOpen ||
                    string.IsNullOrWhiteSpace(req.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier))))
                    return Results.Json(new { error = "Un valideur identifié est requis." }, statusCode: 403);
                return Guard(req, () => new { id = ws.CommitOpinion((book, now) =>
                    OpinionReview.Act(book, id, action, input, Http.User(req), now, Account(req))) });
            });
    }

    private static string? Account(HttpRequest req) => req.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);

    private static IResult Guard(HttpRequest req, Func<object> run)
    {
        ScopeClosedException.ThrowIfBusiness();
        req.HttpContext.Response.Headers.CacheControl = "no-store";
        if (req.Query.ContainsKey("etat")) return Results.BadRequest(new { error = "Revenez à l’état actuel." });
        try { return Results.Ok(run()); }
        catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
        catch (OpinionConflict e) { return Results.Conflict(new { error = e.Message }); }
        catch (ReadOnlyRepositoryException e) { return Results.Conflict(new { error = e.Message }); }
    }
}
