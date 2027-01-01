using AeTool.Application.Trajectories;
using System.Security.Claims;
using AeTool.Core;
using static AeTool.Api.Http;
using UserRoles = AeTool.Api.Auth.Roles;

namespace AeTool.Api.Endpoints;

public sealed record DuplicateServerInput(string? ElementId, string? Name);

/// <summary>
/// Scénarios et étapes de transition des projets (EV-03, incrément 1). Les écritures portent toujours sur l'existant ;
/// la lecture du SI à une étape passe par le paramètre « etat » de n'importe quelle route de lecture.
/// </summary>
public static class TrajectoryEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        // États proposés au sélecteur : chaque étape des scénarios visibles, par projet.
        api.MapGet("/trajectoires/etats", (Workspace ws, HttpRequest req) => ws.ReadCurrent((repo, _) =>
            Visible(repo, req).Select(s => new
            {
                ScenarioId = s.Id, ScenarioName = s.Name, s.Status, s.ProjectId, ProjectName = repo.Objects.GetValueOrDefault(s.ProjectId)?.Name ?? s.ProjectId,
                Steps = s.Steps.OrderBy(x => x.Order).Select(x => new { x.Id, x.Name, x.Order, x.Date, x.Status }),
            }).OrderBy(s => s.ProjectName).ThenBy(s => s.ScenarioName)));

        // Ce qui distingue l'état projeté de l'existant : de quoi colorer les écrans et dire ce qui est retiré.
        api.MapGet("/trajectoires/etat", (Workspace ws, HttpRequest req, string scenario, string step) =>
        {
            if (!ws.ReadCurrent((repo, _) => Visible(repo, req).Any(s => s.Id == scenario && s.Steps.Any(x => x.Id == step))))
                return Results.NotFound(new { error = "Cet état n'existe plus ou ne vous est pas visible." });
            var p = ws.Project(scenario, step);
            object Item(string id, string mark)
            {
                var repo = p.Repo;
                if (repo.Objects.TryGetValue(id, out var o))
                {
                    var b = Dto.Brief(repo, o);
                    return new { Id = id, Kind = "objet", Name = o.Name, b.TypeLabel, b.LayerLabel, Mark = mark };
                }
                if (repo.Diagrams.TryGetValue(id, out var diagram))
                    return new { Id = id, Kind = "vue", Name = diagram.Name, TypeLabel = "Vue", LayerLabel = "Vues", Mark = mark };
                var r = repo.Relationships[id];
                var label = $"{NameOf(repo, r.SourceId)} → {NameOf(repo, r.TargetId)}";
                return new { Id = id, Kind = "relation", Name = r.Name is { Length: > 0 } n ? $"{n} ({label})" : label,
                             TypeLabel = repo.Metamodel.RelType(r.TypeKey)?.Label ?? r.TypeKey, LayerLabel = "Relations", Mark = mark };
            }
            var items = p.Marks.Select(kv => Item(kv.Key, kv.Value)).ToList();
            return Results.Ok(new
            {
                p.Label,
                Scenario = new { p.Scenario.Id, p.Scenario.Name, p.Scenario.Status, p.Scenario.ProjectId },
                Step = new { p.Step.Id, p.Step.Name, p.Step.Order, p.Step.Date },
                p.Marks, Items = items, p.Issues,
            });
        });

        api.MapGet("/projects/{id}/scenarios", (Workspace ws, HttpRequest req, string id) => ws.ReadCurrent((repo, _) =>
            Visible(repo, req).Where(s => s.ProjectId == id).OrderBy(s => s.CreatedAt).Select(s => Describe(repo, s)).ToList()));

        api.MapPost("/projects/{id}/scenarios", (Workspace ws, HttpRequest req, string id, ScenarioInput input) => ws.Write(repo =>
        {
            var (scenario, refusal) = ScenarioEdits.Create(repo, id, input, User(req), NewId);
            return refusal is null ? Results.Ok(Describe(repo, scenario!)) : Refuse(refusal);
        }));

        api.MapPut("/scenarios/{id}", (Workspace ws, HttpRequest req, string id, ScenarioInput input) => Edit(ws, req, id, (repo, s) =>
            ScenarioEdits.Update(repo, s, input), "Scénario modifié"));

        api.MapDelete("/scenarios/{id}", (Workspace ws, HttpRequest req, string id) => ws.Write(repo =>
        {
            var refusal = ScenarioEdits.Delete(repo, id, User(req));
            return refusal is null ? Results.NoContent() : Refuse(refusal);
        }));

        api.MapPost("/scenarios/{id}/copie", (Workspace ws, HttpRequest req, string id) => ws.Write(repo =>
        {
            if (!repo.Scenarios.TryGetValue(id, out var s) || !CanSee(s, req)) return Results.NotFound();
            var copy = ScenarioEdits.Duplicate(repo, s, User(req), NewId);
            return Results.Ok(Describe(repo, copy));
        }));

        api.MapPost("/scenarios/{id}/etapes", (Workspace ws, HttpRequest req, string id, StepInput input) => Edit(ws, req, id, (repo, s) =>
            ScenarioEdits.AddStep(s, input, NewId), "Étape ajoutée"));

        api.MapPut("/scenarios/{id}/etapes/{stepId}", (Workspace ws, HttpRequest req, string id, string stepId, StepInput input) => Edit(ws, req, id, (repo, s) =>
            ScenarioEdits.UpdateStep(repo, s, stepId, input), "Étape modifiée"));

        api.MapDelete("/scenarios/{id}/etapes/{stepId}", (Workspace ws, HttpRequest req, string id, string stepId) => Edit(ws, req, id, (repo, s) =>
            ScenarioEdits.RemoveStep(repo, s, stepId), "Étape supprimée"));

        api.MapPost("/scenarios/{id}/envisages", (Workspace ws, HttpRequest req, string id, EnvisionedInput input) => Edit(ws, req, id, (repo, s) =>
        {
            return ScenarioEdits.AddEnvisioned(repo, s, input, User(req), NewId);
        }, "Objet envisagé ajouté"));

        api.MapPut("/scenarios/{id}/envisages/{objectId}", (Workspace ws, HttpRequest req, string id, string objectId, EnvisionedInput input) => Edit(ws, req, id, (repo, s) =>
            ScenarioEdits.UpdateEnvisioned(repo, s, objectId, input), "Objet envisagé modifié"));

        api.MapDelete("/scenarios/{id}/envisages/{objectId}", (Workspace ws, HttpRequest req, string id, string objectId) => Edit(ws, req, id, (repo, s) =>
            ScenarioEdits.RemoveEnvisioned(repo, s, objectId), "Objet envisagé supprimé"));

        api.MapGet("/scenarios/{id}/etapes/{stepId}/serveurs", (Workspace ws, HttpRequest req, string id, string stepId) =>
            ws.ReadCurrent<IResult>((repo, _) =>
            {
                if (!repo.Scenarios.TryGetValue(id, out var s) || !CanSee(s, req)
                    || s.Steps.FirstOrDefault(x => x.Id == stepId) is not { } step || !ServerReplacement.CanPlan(s, step))
                    return Results.NotFound(new { error = "Étape en brouillon introuvable ou inaccessible." });
                return Results.Ok(ServerReplacement.Choices(repo, s, step));
            }));

        api.MapPost("/scenarios/{id}/etapes/{stepId}/dupliquer-serveur", (Workspace ws, HttpRequest req, string id, string stepId,
            DuplicateServerInput input) => Edit(ws, req, id, (repo, s) =>
        {
            var step = s.Steps.FirstOrDefault(x => x.Id == stepId);
            if (step is null) return ScenarioRefusal.Missing();
            return ServerReplacement.Plan(repo, s, step, input.ElementId, input.Name, User(req), NewId);
        }, "Remplacement de serveur prévu"));

        api.MapGet("/scenarios/{id}/etapes/{stepId}/changements/{changeId}/serveur",
            (Workspace ws, HttpRequest req, string id, string stepId, string changeId) => ws.ReadCurrent<IResult>((repo, _) =>
            {
                if (!repo.Scenarios.TryGetValue(id, out var s) || !CanSee(s, req)
                    || s.Steps.FirstOrDefault(x => x.Id == stepId) is not { } step
                    || ServerReplacement.Compare(repo, s, step, changeId) is not { } comparison)
                    return Results.NotFound(new { error = "Remplacement introuvable, inaccessible ou sans effet à cette étape." });
                return Results.Ok(comparison);
            }));

        api.MapPost("/scenarios/{id}/etapes/{stepId}/changements", (Workspace ws, HttpRequest req, string id, string stepId, ChangeInput input) => Edit(ws, req, id, (repo, s) =>
        {
            var step = s.Steps.FirstOrDefault(x => x.Id == stepId);
            if (step is null) return ScenarioRefusal.Missing();
            return ScenarioEdits.AddChange(repo, s, step, input, User(req), NewId);
        }, "Changement ajouté"));

        api.MapDelete("/scenarios/{id}/etapes/{stepId}/changements/{changeId}", (Workspace ws, HttpRequest req, string id, string stepId, string changeId) => Edit(ws, req, id, (repo, s) =>
            ScenarioEdits.RemoveChange(s, stepId, changeId), "Changement retiré"));
    }

    // ---------------------------------------------------------------- aides

    private static string NewId(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    private static bool CanSee(Scenario s, HttpRequest req) =>
        s.Status != ScenarioStatus.Draft || UserRoles.AtLeast(req.HttpContext.User.FindFirstValue(ClaimTypes.Role), UserRoles.Contributor);

    /// <summary>Un lecteur ne voit pas les brouillons (décision du 15 novembre 2026).</summary>
    private static IEnumerable<Scenario> Visible(Repository repo, HttpRequest req) => repo.Scenarios.Values.Where(s => CanSee(s, req));

    /// <summary>Modification d'un scénario modifiable : tout passe par là pour le contrôle, l'horodatage et le journal.</summary>
    private static IResult Edit(Workspace ws, HttpRequest req, string id, Func<Repository, Scenario, ScenarioRefusal?> change, string action) => ws.Write(repo =>
    {
        var failure = ScenarioEdits.Apply(repo, id, User(req), action, change);
        return failure is null ? Results.Ok(Describe(repo, repo.Scenarios[id])) : Refuse(failure);
    });

    private static IResult Refuse(ScenarioRefusal failure) =>
        failure switch
        {
            { Kind: ScenarioFailure.Missing, Message: null } => Results.NotFound(),
            { Kind: ScenarioFailure.Missing } => Results.NotFound(new { error = failure.Message }),
            { Kind: ScenarioFailure.Conflict } => Results.Conflict(new { error = failure.Message }),
            _ => Results.BadRequest(new { error = failure.Message }),
        };

    /// <summary>Objets envisagés connus du scénario et de ceux dont il part.</summary>
    private static Dictionary<string, ArchObject> EnvisionedOf(Repository repo, Scenario s)
    {
        var all = new Dictionary<string, ArchObject>();
        foreach (var x in Projection.ScenariosOf(repo, s)) foreach (var (k, v) in x.Envisioned) all.TryAdd(k, v);
        return all;
    }

    private static string NameOf(Repository repo, string id) =>
        repo.Objects.TryGetValue(id, out var o) ? o.Name : repo.Relationships.TryGetValue(id, out var r) ? r.Name ?? id
            : repo.Diagrams.TryGetValue(id, out var d) ? d.Name : id;

    /// <summary>Scénario prêt à afficher : étapes, changements en clair, objets envisagés, et ce qui ne s'applique pas.</summary>
    public static object Describe(Repository repo, Scenario s)
    {
        var meta = repo.Metamodel;
        var envisioned = EnvisionedOf(repo, s);
        var planned = Projection.ScenariosOf(repo, s).SelectMany(x => x.Steps).SelectMany(x => x.Changes)
            .Where(x => x.Relation is not null).ToDictionary(x => x.Id);
        string Name(string? id) => id is null ? "?" : envisioned.TryGetValue(id, out var e) ? e.Name
            : planned.TryGetValue(id, out var pc) ? $"({Name(pc.Relation!.SourceId)} → {Name(pc.Relation.TargetId)})" : NameOf(repo, id);
        string? TypeOf(string? id) => id is null ? null
            : envisioned.TryGetValue(id, out var e) ? meta.Type(e.TypeKey)?.Label
            : repo.Objects.TryGetValue(id, out var o) ? meta.Type(o.TypeKey)?.Label
            : repo.Relationships.TryGetValue(id, out var r) ? meta.RelType(r.TypeKey)?.Label : null;
        string Label(TrajectoryChange c) => c.Target == "vue" ? $"Modification de la vue « {Name(c.ElementId)} »" : c.Op switch
        {
            ChangeOps.Add when c.Target == "relation" => $"Ajout du lien « {Name(c.Relation!.SourceId)} → {Name(c.Relation.TargetId)} » ({meta.RelType(c.Relation.TypeKey)?.Label ?? c.Relation.TypeKey})"
                                                         + (c.Relation.Name is { Length: > 0 } n ? $" : {n}" : ""),
            ChangeOps.Add => $"Ajout de « {Name(c.ElementId)} » ({TypeOf(c.ElementId)})",
            ChangeOps.Remove => $"Retrait de « {Name(c.ElementId)} » ({TypeOf(c.ElementId)})",
            ChangeOps.Modify => $"Modification de « {Name(c.ElementId)} » : "
                                + string.Join(" ; ", new[] { c.NewName is null ? null : $"nom → {c.NewName}" }
                                    .Concat((c.Set ?? new()).Select(v => $"{ChangeSet.PropertyLabel(meta, v.Key)} = {(string.IsNullOrEmpty(v.Value) ? "(effacé)" : v.Value)}")).Where(x => x is not null)),
            ChangeOps.Replace => $"Remplacement de « {Name(c.ElementId)} » par « {Name(c.ReplacementId)} »",
            _ => c.Op,
        };
        var start = s.StartScenarioId is not null && repo.Scenarios.TryGetValue(s.StartScenarioId, out var parent)
            ? new { ScenarioId = parent.Id, StepId = s.StartStepId, Label = $"{parent.Name} › {parent.Steps.FirstOrDefault(x => x.Id == s.StartStepId)?.Name}" }
            : null;
        var fieldReturn = s.FieldReturn is null ? null : new
        {
            s.FieldReturn.OriginScenarioId, s.FieldReturn.OriginStepId, s.FieldReturn.ExportMark,
            OriginScenario = repo.Scenarios.GetValueOrDefault(s.FieldReturn.OriginScenarioId)?.Name,
            s.FieldReturn.Author, s.FieldReturn.InterventionOn, s.FieldReturn.ReturnedAt,
        };
        return new
        {
            s.Id, s.ProjectId, s.Name, s.Description, s.Status, s.Motif, Role = ScenarioRoles.Of(repo, s), Start = start, FieldReturn = fieldReturn,
            s.CreatedBy, s.CreatedAt, s.UpdatedBy, s.UpdatedAt,
            DateIssues = Milestones.DateIssues(repo, s),
            Envisioned = s.Envisioned.Values.OrderBy(o => o.Name).Select(o => new { o.Id, o.Name, o.TypeKey, TypeLabel = meta.Type(o.TypeKey)?.Label ?? o.TypeKey, Properties = o.Properties.Select(p => new { p.Key, p.Value }).ToList() }).ToList(),
            Steps = s.Steps.OrderBy(x => x.Order).Select(x =>
            {
                List<ProjectionIssue> issues;
                try { issues = Projection.Build(repo, s.Id, x.Id).Issues.Where(i => i.StepId == x.Id).ToList(); }
                catch (KeyNotFoundException) { issues = new(); }
                return new
                {
                    x.Id, x.Name, x.Order, x.Date, x.Status, x.Description, x.After,
                    // 042 : le lecteur sait que l'existant attend une mise à jour, sans en lire le contenu.
                    Awaiting = x.Publication?.Requests.Any(r => !r.Done(repo)) ?? false, Published = x.Publication is not null,
                    EffectiveDate = Milestones.DateOf(repo, x).Date, AfterLabel = Milestones.DateOf(repo, x).AfterLabel,
                    Changes = x.Changes.Select(c => new { c.Id, c.Op, c.Target, Label = Label(c), c.ElementId, c.ReplacementId, c.Note,
                                                           ServerReplacement = x.Status == "Prévue" && ServerReplacement.CanCompare(repo, s, c),
                                                           Issue = issues.FirstOrDefault(i => i.ChangeId == c.Id)?.Message }).ToList(),
                    Issues = issues,
                };
            }).ToList(),
        };
    }
}
