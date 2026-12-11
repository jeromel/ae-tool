using AeTool.Core;

namespace AeTool.Api.Endpoints;

/// <summary>
/// EV-22 : l'échéance d'une application, pour sa fiche. Dans une vue sans l'infrastructure, la seule valeur réduite que la
/// projection a posée (état, date) ; au « tout », la forme complète avec le chemin par les socles (B1). Une vue qui garde
/// l'infrastructure voit l'état et la date, sans le chemin.
/// </summary>
public static class ObsolescenceEndpoints
{
    public sealed record DeadlineView(bool Application, string? State, string? Date, List<SocleLine>? Path);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/objects/{id}/echeance", (Workspace ws, string id) => ws.Read((repo, _) =>
        {
            if (!repo.Objects.TryGetValue(id, out var o) || o.Archived) return Results.NotFound();
            if (!repo.Metamodel.TypeKeysWith(Roles.Application).Contains(o.TypeKey)) return Results.Ok(new DeadlineView(false, null, null, null));
            if (o.Get(Obsolescence.ReducedState) is { } state) return Results.Ok(new DeadlineView(true, state, o.Get(Obsolescence.ReducedDate), null));
            var socles = Obsolescence.Socles(repo).GetValueOrDefault(id) ?? new();
            var d = Obsolescence.For(repo, socles, DateOnly.FromDateTime(DateTime.Today));
            return Results.Ok(new DeadlineView(true, d.State, d.Date, ScopeContext.View is null ? d.Path : null));
        }));
    }
}
