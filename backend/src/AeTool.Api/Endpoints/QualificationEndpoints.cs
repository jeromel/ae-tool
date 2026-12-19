using AeTool.Application.Qualification;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public static class QualificationEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/import/qualification");
        MapSessions(api.MapGroup("/import/drawio/sessions"), WorkshopKind.Drawing);
        MapSessions(group, WorkshopKind.Archi);
        group.MapPost("/{id:guid}/simuler", (Guid id, ApplySession input, HttpRequest req, QualificationSessions sessions, Workspace ws) =>
            Handle(req, () => ws.ReadCurrent((repo, _) => sessions.Preview(repo, User(req), id, input))));
        group.MapPost("/{id:guid}/integrer", (Guid id, ApplySession input, HttpRequest req, QualificationSessions sessions) =>
            Handle(req, () => sessions.Apply(User(req), id, input)));
    }

    private static void MapSessions(RouteGroupBuilder group, WorkshopKind kind)
    {
        group.MapGet("", (HttpRequest req, QualificationSessions sessions) => sessions.List(User(req), kind));
        group.MapGet("/{id:guid}", (Guid id, HttpRequest req, QualificationSessions sessions) =>
            Handle(req, () =>
            {
                var s = sessions.Get(User(req), id, kind);
                return new { s.Info.Id, s.Info.Name, s.Info.Version, s.Info.UpdatedAt, s.State };
            }));
        group.MapPost("", (SaveSession input, HttpRequest req, QualificationSessions sessions) =>
            Handle(req, () => sessions.Save(User(req), input, kind)));
    }

    private static IResult Handle<T>(HttpRequest request, Func<T> action)
    {
        if (HttpMethods.IsPost(request.Method) && !string.IsNullOrEmpty(request.Query["etat"]))
            return Results.Conflict(new { error = "Revenez à l’existant avant de modifier une session." });
        try { return Results.Ok(action()); }
        catch (KeyNotFoundException e) { return Results.NotFound(new { error = e.Message }); }
        catch (SessionConflict e) { return Results.Conflict(new { error = e.Message }); }
        catch (ReadOnlyRepositoryException e) { return Results.Conflict(new { error = e.Message }); }
        catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
    }
}
