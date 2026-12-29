using System.Text.Json;
using AeTool.Core;

namespace AeTool.Connectors;

/// <summary>
/// 031, précision 2 : les scénarios d'un projet, chargés depuis un fichier de trajectoires par « Tout importer », après le
/// modèle Archi. Le format est celui du référentiel (`{ "Scenarios": { id: scénario } }`), sans second schéma.
/// - Les objets sont désignés par leur identifiant Archi. Un identifiant inconnu est signalé, et son scénario n'est pas
///   chargé : l'import ne crée jamais d'objet existant (seuls les objets envisagés du scénario lui appartiennent).
/// - Un second chargement remplace les scénarios des projets du fichier, sans les doubler.
/// </summary>
public static class TrajectoryImporter
{
    public const string Category = "Scénarios";

    private sealed class FileShape
    {
        public Dictionary<string, Scenario> Scenarios { get; set; } = new();
    }

    public static ImportReport Import(Stream stream, Repository repo, string user)
    {
        var report = new ImportReport { Source = "trajectoires" };
        var tally = report.For(Category);
        FileShape? file;
        try { file = JsonSerializer.Deserialize<FileShape>(stream); }
        catch (JsonException x) { report.Error("fichier-illisible", $"Fichier de trajectoires illisible : {x.Message}"); return report; }
        if (file is null || file.Scenarios.Count == 0) { report.Error("fichier-vide", "Le fichier ne contient aucun scénario."); return report; }

        var incoming = file.Scenarios.Select(kv => { kv.Value.Id = string.IsNullOrEmpty(kv.Value.Id) ? kv.Key : kv.Value.Id; return kv.Value; }).ToList();
        var byId = incoming.ToDictionary(s => s.Id);
        var accepted = new List<Scenario>();
        // Un scénario publié, et ceux dont il part, gardent la trace de ce qui est entré dans l'existant.
        var published = repo.Scenarios.Values.Where(s => s.Steps.Any(x => x.Publication is not null))
            .SelectMany(s => Projection.ScenariosOf(repo, s)).Select(s => s.Id).ToHashSet();
        foreach (var s in incoming)
        {
            if (!repo.Objects.TryGetValue(s.ProjectId, out var project) || project.Archived || !repo.Metamodel.IsA(project.TypeKey, Roles.Project))
            {
                report.Error("projet-inconnu", $"Scénario « {s.Name} » : le projet « {s.ProjectId} » n'existe pas dans le référentiel. Scénario non chargé.", s.Id);
                continue;
            }
            if (!ScenarioStatus.All.Contains(s.Status))
            {
                report.Error("statut-inconnu", $"Scénario « {s.Name} » : statut « {s.Status} » inconnu. Scénario non chargé.", s.Id);
                continue;
            }
            // 042 : seul l'outil publie. Un fichier ne peut ni déclarer une étape livrée ni apporter un constat.
            if (s.Status == ScenarioStatus.Done || s.Steps.Any(x => x.Status == StepStatus.Delivered))
            {
                report.Error("publication-dans-fichier", $"Scénario « {s.Name} » : une étape livrée se publie dans l'outil, pas par un fichier. Scénario non chargé.", s.Id);
                continue;
            }
            foreach (var x in s.Steps) x.Publication = null;
            if (published.Contains(s.Id))
            {
                report.Warn("scenario-publie", $"Scénario « {s.Name} » : déjà publié, en tout ou partie. La version de l'outil est gardée.", s.Id);
                continue;
            }
            var unknown = Unknown(repo, s, byId).ToList();
            if (unknown.Count > 0)
            {
                report.Error("identifiant-inconnu", $"Scénario « {s.Name} » : {string.Join(", ", unknown.Select(u => $"« {u} »"))} n'existe ni dans le référentiel ni dans le scénario. Scénario non chargé, aucun objet créé.", s.Id);
                continue;
            }
            accepted.Add(s);
        }
        // Une variante dont le scénario de départ n'est pas chargé ne l'est pas non plus.
        bool changed;
        do
        {
            changed = false;
            foreach (var s in accepted.ToList())
                if (s.StartScenarioId is { } start && accepted.All(a => a.Id != start) && !(repo.Scenarios.ContainsKey(start) && (!byId.ContainsKey(start) || published.Contains(start))))
                {
                    report.Error("depart-absent", $"Scénario « {s.Name} » : le scénario dont il part n'est pas chargé. Scénario non chargé.", s.Id);
                    accepted.Remove(s); changed = true;
                }
                // Même règle qu'à l'écran : un lecteur verrait sinon le contenu du brouillon.
                else if (s.Status != ScenarioStatus.Draft && s.StartScenarioId is { } from
                    && (accepted.FirstOrDefault(a => a.Id == from) ?? repo.Scenarios.GetValueOrDefault(from))?.Status == ScenarioStatus.Draft)
                {
                    report.Error("depart-brouillon", $"Scénario « {s.Name} » : il part d'un scénario encore en brouillon. Scénario non chargé.", s.Id);
                    accepted.Remove(s); changed = true;
                }
        } while (changed);

        // Remplacement par projet : les scénarios des projets du fichier sont retirés, puis ceux du fichier sont posés.
        var projects = accepted.Select(s => s.ProjectId).ToHashSet();
        var removed = repo.Scenarios.Values.Where(s => projects.Contains(s.ProjectId) && !published.Contains(s.Id)).Select(s => s.Id).ToHashSet();
        foreach (var id in removed) repo.Scenarios.Remove(id);
        var now = DateTime.UtcNow;
        foreach (var s in accepted)
        {
            if (removed.Contains(s.Id)) tally.Updated++; else tally.Added++;
            s.CreatedBy = string.IsNullOrEmpty(s.CreatedBy) ? user : s.CreatedBy;
            if (s.CreatedAt == default) s.CreatedAt = now;
            s.UpdatedBy = user; s.UpdatedAt = now;
            foreach (var e in s.Envisioned.Values) { e.Source = "scénario"; e.ValidationStatus = "Envisagé"; }
            repo.Scenarios[s.Id] = s;
        }
        tally.Archived = removed.Count(id => accepted.All(a => a.Id != id));
        foreach (var s in accepted)
            if (s.Steps.Any(x => x.After is { } a && !repo.Scenarios.ContainsKey(a.ScenarioId)))
                report.Warn("jalon-sans-reference", $"Scénario « {s.Name} » : un jalon dépend d'une étape introuvable ; sa date reste la sienne.", s.Id);
        if (accepted.Count > 0)
            repo.Log(user, "Trajectoires importées", null, $"{accepted.Count} scénario(s) pour {projects.Count} projet(s)");
        return report;
    }

    /// <summary>Les identifiants cités par un scénario qui n'existent ni dans le référentiel, ni dans ses objets envisagés et ceux dont il part, ni dans ses relations ajoutées.</summary>
    private static IEnumerable<string> Unknown(Repository repo, Scenario s, Dictionary<string, Scenario> file)
    {
        var chain = new List<Scenario>();
        var seen = new HashSet<string>();
        for (var x = s; x is not null && seen.Add(x.Id);
             x = x.StartScenarioId is { } p ? file.GetValueOrDefault(p) ?? repo.Scenarios.GetValueOrDefault(p) : null)
            chain.Add(x);
        var envisioned = chain.SelectMany(x => x.Envisioned.Keys).ToHashSet();
        var planned = chain.SelectMany(x => x.Steps).SelectMany(x => x.Changes).Where(c => c.Relation is not null).Select(c => c.Id).ToHashSet();
        bool Known(string id) => repo.Objects.ContainsKey(id) || repo.Relationships.ContainsKey(id) || envisioned.Contains(id) || planned.Contains(id);
        foreach (var c in s.Steps.SelectMany(x => x.Changes))
            foreach (var id in new[] { c.ElementId, c.ReplacementId, c.Relation?.SourceId, c.Relation?.TargetId })
                if (id is { Length: > 0 } && !Known(id)) yield return id;
    }
}
