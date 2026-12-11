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
        api.MapGet("/tableaux/{key}", (Workspace ws, string key) =>
        {
            if (!Dashboards.Cards.ContainsKey(key)) return Results.NotFound();
            // Les tableaux portent sur l'existant : un état projeté (?etat=) n'y a pas de sens (Colbert, contrôle de 0.21.1).
            if (ProjectionContext.Current is not null)
                return Results.BadRequest(new { error = "Les tableaux de bord portent sur l'existant, pas sur un état projeté d'une trajectoire." });
            var today = DateOnly.FromDateTime(DateTime.Today);
            if (ScopeContext.View is { } view)
                return ws.Read((repo, an) => view.Viewpoint?.Key == key
                    ? Results.Ok(Dashboards.Build(key, view.Viewpoint.Label, repo, an, today)) : Results.NotFound());
            if (key == Dashboards.Architecture) return ws.Read((repo, an) => Results.Ok(Dashboards.Build(key, "Architecture", repo, an, today)));
            // Au « tout », la projection du point de vue, par le cache borné des vues (Colbert) : les nombres de l'export.
            var vp = Viewpoints.Find(key)!;
            return ws.ReadAs(new ViewSpec(vp, null), (repo, an) => Results.Ok(Dashboards.Build(key, vp.Label, repo, an, today)));
        });
    }
}
