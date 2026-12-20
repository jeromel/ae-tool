using AeTool.Application.Groups;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public static class GroupEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/groups/{id}");
        group.MapGet("", (Workspace ws, string id) => ws.Read((repo, _) =>
            Check(repo, id) ?? Results.Ok(GroupMembership.Read(repo, id))));
        group.MapPost("/preview", (Workspace ws, string id, GroupRule rule) => ws.Read((repo, _) =>
            Check(repo, id, rule) ?? Results.Ok(DynamicGroups.Evaluate(repo, id, rule))));
        group.MapPut("", (Workspace ws, string id, GroupRule rule, HttpRequest req) => Write(ws, id, rule, req));
        group.MapDelete("", (Workspace ws, string id, HttpRequest req) => Write(ws, id, null, req));
    }

    private static IResult? Check(Repository repo, string id, GroupRule? rule = null)
    {
        if (ScopeContext.View != null || ProjectionContext.Current != null || repo.Scope != null || repo.Reduced || repo.Projection != null)
            return Results.BadRequest(new { error = "Les groupes nécessitent le référentiel courant complet." });
        if (!repo.Objects.TryGetValue(id, out var obj) || obj.Archived) return Results.NotFound();
        if (rule != null && DynamicGroups.Validate(repo, id, rule) is { } error) return Results.BadRequest(new { error });
        return null;
    }

    private static IResult Write(Workspace ws, string id, GroupRule? rule, HttpRequest req) =>
        ws.Write<IResult>(repo =>
        {
            if (Check(repo, id, rule) is { } error) return error;
            GroupMembership.Save(repo, id, rule, User(req));
            return rule == null ? Results.NoContent() : Results.Ok(GroupMembership.Read(repo, id));
        });
}
