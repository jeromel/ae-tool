using AeTool.Application.Projects;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public static class FieldReturnEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        const string path = "/retours-terrain/{scenario}/{step}/{change}";
        api.MapGet(path, (Workspace ws, string scenario, string step, string change) =>
            ws.ReadCurrent<IResult>((repo, _) => FieldReturns.Read(AeTool.Api.Storage.FieldVersions.Compute, repo, scenario, step, change) is { } review
                ? Results.Ok(review) : Results.NotFound(new { error = "Aucun remplaçant envisagé à réconcilier à cette étape." })));
        api.MapPost(path, (Workspace ws, HttpRequest req, string scenario, string step, string change, DeploymentObservation input) =>
            ws.Write<IResult>(repo => FieldReturns.Apply(AeTool.Api.Storage.FieldVersions.Compute, repo, scenario, step, change, input, User(req)) is { } error
                ? Results.Conflict(new { error }) : Results.NoContent()));
    }
}
