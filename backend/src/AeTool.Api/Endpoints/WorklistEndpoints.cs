using AeTool.Api.Sources;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public sealed record ReviewInput(List<string>? Ids);

/// <summary>
/// Page « À traiter » (032 §2) : une liste de travail pour qui peut modifier. Elle ne recopie rien : chaque groupe
/// renvoie à son écran. Fermée à toute vue (aperçu, export, lecteur « métier ») et réservée au rôle contributeur.
/// « Marquer revu » pose « Revu le » à l'unité ou en groupe.
/// </summary>
public static class WorklistEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/a-traiter", (Workspace ws, ImportAll all) => ws.Read((repo, _) => Results.Ok(Page(repo, all, DecisionRegister.Today(ws.Clock)))));

        api.MapGet("/a-traiter.csv", (Workspace ws, ImportAll all) => ws.Read((repo, _) =>
        {
            var page = Page(repo, all, DecisionRegister.Today(ws.Clock));
            var lines = new List<IEnumerable<string?>> { new[] { "groupe", "objet", "détail", "date", "anomalie" } };
            foreach (var g in page.Groups)
            {
                lines.AddRange(g.Items.Select(i => new[] { g.Label, i.Name, i.Detail, i.Date, i.Anomaly ? "oui" : "" }));
                foreach (var d in g.Domains ?? new()) lines.Add(new[] { g.Label, d.Domain, $"{d.Unreviewed} sur {d.Total}", d.Oldest, "" });
                if (g.Items.Count == 0 && g.Domains is null && g.Count > 0) lines.Add(new[] { g.Label, "", g.Note ?? g.Count.ToString(), null, "" });
            }
            return Results.File(CsvCell.File(lines), "text/csv", $"a-traiter-{DateTime.Today:yyyy-MM-dd}.csv");
        }));

        // « Marquer revu », à l'unité (fiche) ou en groupe (page) : l'objet a été relu et il est juste.
        api.MapPost("/objects/revu", (Workspace ws, ReviewInput input, HttpRequest req) =>
        {
            var ids = (input.Ids ?? new()).Distinct().ToList();
            if (ids.Count == 0) return Results.BadRequest(new { error = "Aucun objet à marquer revu." });
            var count = ws.WriteUndoable(repo =>
            {
                var now = DateTime.UtcNow;
                var done = 0;
                foreach (var id in ids)
                {
                    if (!repo.Objects.TryGetValue(id, out var o) || o.Archived) continue;
                    o.ReviewedAt = now;
                    done++;
                }
                if (done > 0) repo.Log(User(req), "Marqué revu", done == 1 ? ids[0] : null, done == 1 ? repo.Objects[ids[0]].Name : $"{done} objets");
                return done;
            }, n => n > 0, User(req), n => n == 1 ? "Marqué revu" : $"{n} objets marqués revus", _ => null);
            return count == 0 ? Results.NotFound() : Results.Ok(new { Message = count == 1 ? "Marqué revu." : $"{count} objets marqués revus.", count });
        });
    }

    public sealed record WorklistPage(DateTime At, int Total, List<WorkGroup> Groups);

    /// <summary>Les groupes du référentiel, plus ceux qui demandent le serveur : à décider après import, à reporter dans Archi.</summary>
    public static WorklistPage Page(Repository repo, ImportAll all, DateOnly? decisionsToday = null)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var groups = Worklist.Of(repo, today);
        var toDecide = all.Last?.Sections.Sum(s => s.ToDecideTotal) ?? 0;
        var pending = ArchiPending.Of(repo);
        var report = pending.Objects.Select(o => new WorkItem(o.Id, o.Name, "saisi ici, à reporter dans Archi", null, false)).ToList();
        // Ordre de la page (Camille §3) : fins de support, arrêtées hébergées, puis le travail d'import, puis la fraîcheur.
        var at = groups.FindIndex(g => g.Key == "arretees-hebergees") + 1;
        groups.Insert(at, new WorkGroup("a-decider", "À décider après import", toDecide, new(), "/imports",
            all.Last is null ? "Aucun « Tout importer » encore." : null));
        groups.Insert(at + 1, new WorkGroup("a-reporter", "À reporter dans Archi", report.Count + pending.RelationCount, report, "/validations",
            pending.RelationCount > 0 ? $"{(report.Count > 0 ? "dont " : "")}{pending.RelationCount} relation{(pending.RelationCount > 1 ? "s" : "")} créée{(pending.RelationCount > 1 ? "s" : "")} ici" : null));
        // 033 §6 : les décisions à confirmer et à réexaminer viennent en tête ; les incomplètes, hors du total.
        groups.InsertRange(0, DecisionRegister.WorkGroups(repo, decisionsToday ?? today));
        return new WorklistPage(DateTime.Now, groups.Where(g => g.InTotal).Sum(g => g.Count), groups);
    }
}
