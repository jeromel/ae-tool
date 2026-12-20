using AeTool.Application.Origins;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public static class OriginEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        const string path = "/objects/{id}/origins";
        api.MapGet(path, (Workspace ws, string id) => ws.Read((repo, _) => Review(repo, id)));
        api.MapPut(path, (Workspace ws, string id, OriginChoice choice, HttpRequest req) =>
            ws.Write(repo => Review(repo, id, choice, User(req))));
    }

    private static IResult Review(Repository repo, string id, OriginChoice? choice = null, string user = "")
    {
        if (ScopeContext.View != null || ProjectionContext.Current != null || repo.Scope != null || repo.Reduced || repo.Projection != null)
            return Results.BadRequest(new { error = "Consultez les origines dans le référentiel courant complet." });
        if (!repo.Objects.TryGetValue(id, out var obj) || obj.Archived) return Results.NotFound();
        if (choice != null && !OriginReview.Decide(repo, obj, choice, user))
            return Results.Conflict(new { error = "Valeur ou origine modifiée. Rechargez la fiche avant de choisir." });
        return Results.Ok(new { Fields = OriginReview.Read(repo, obj) });
    }
}
