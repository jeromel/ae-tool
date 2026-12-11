using AeTool.Core;

namespace AeTool.Api.Endpoints;

/// <summary>
/// U21 (032 §3) : les tableaux de bord d'un point de vue. La route lit par la vue (029) : dans une vue, celle de son point
/// de vue seulement ; au « tout », la projection du point de vue demandé, pour que l'onglet de l'application montre les
/// nombres de l'export. « Architecture » est l'onglet du PO : au « tout » seulement, jamais exporté (032 §3.4).
/// </summary>
public static class DashboardEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/tableaux/{key}", (Workspace ws, string key) => ws.Read((repo, an) =>
        {
            if (!Dashboards.Cards.ContainsKey(key)) return Results.NotFound();
            var today = DateOnly.FromDateTime(DateTime.Today);
            if (ScopeContext.View is { } view)
                return view.Viewpoint?.Key == key ? Results.Ok(Dashboards.Build(key, view.Viewpoint.Label, repo, an, today)) : Results.NotFound();
            // Un compte « métier » lit déjà une projection : il n'a pas d'onglet de point de vue.
            if (repo.Reduced) return Results.NotFound();
            if (key == Dashboards.Architecture) return Results.Ok(Dashboards.Build(key, "Architecture", repo, an, today));
            var vp = Viewpoints.Find(key)!;
            var projected = ReadScope.Project(repo, vp.Filter(null));
            return Results.Ok(Dashboards.Build(key, vp.Label, projected, new Analyzer(projected), today));
        }));
    }
}
