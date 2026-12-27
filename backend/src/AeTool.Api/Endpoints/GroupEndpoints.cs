using AeTool.Application.Groups;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public static class GroupEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/groups/{id}");
        group.MapGet("", (Workspace ws, string id) =>
            Respond(ws.Read((repo, _) => GroupMembership.Read(repo, id, CurrentRequest))));
        group.MapPost("/preview", (Workspace ws, string id, GroupRule rule) =>
            Respond(ws.Read((repo, _) => GroupMembership.Preview(repo, id, rule, CurrentRequest))));
        group.MapPut("", (Workspace ws, string id, GroupRule rule, HttpRequest req) => Write(ws, id, rule, req));
        group.MapDelete("", (Workspace ws, string id, HttpRequest req) => Write(ws, id, null, req));
    }

    private static bool CurrentRequest => ScopeContext.View == null && ProjectionContext.Current == null;

    private static IResult Write(Workspace ws, string id, GroupRule? rule, HttpRequest req) =>
        Respond(ws.Write(repo => GroupMembership.Save(repo, id, rule, User(req), CurrentRequest)), noContent: rule == null);

    private static IResult Respond<T>(GroupOperation<T> operation, bool noContent = false) where T : class =>
        operation.Failure switch
        {
            GroupFailure.NotFound => Results.NotFound(),
            GroupFailure.IncompleteRepository or GroupFailure.InvalidRule => Results.BadRequest(new { error = operation.Message }),
            _ => noContent ? Results.NoContent() : Results.Ok(operation.Value)
        };
}
