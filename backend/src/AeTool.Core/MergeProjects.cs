using System.Text.Json;

namespace AeTool.Core;

public sealed record ImpactOption(string Nature, string Origin, string? Comment, string[] DiagramIds);
public sealed record ImpactConflict(string ProjectId, string Label, ImpactOption Keep, ImpactOption Retire);

/// <summary>Prépare les redirections sur des copies. Les états de référence des changements restent intacts.</summary>
internal sealed class MergeProjects
{
    public Dictionary<string, Scenario> Drafts { get; } = new();
    public List<ProjectImpact> Impacts { get; } = new();
    public List<ImpactConflict> Conflicts { get; } = new();
    public List<string> Preview { get; } = new();

    public string? Prepare(Repository repo, string keep, string retire)
    {
        string Label(string id) => repo.Objects.GetValueOrDefault(id)?.Name ?? id;
        if (repo.Impacts.Any(i => i.ProjectId == retire)) return "Le doublon est lui-même un projet porteur d’impacts.";
        static ImpactOption Option(ProjectImpact i) => new(i.Nature, i.Origin, i.Comment, i.DiagramIds.ToArray());
        var byProject = repo.Impacts.Where(i => i.ObjectId == retire || i.ObjectId == keep).GroupBy(i => i.ProjectId);
        foreach (var group in byProject)
        {
            var project = group.Key;
            var transferred = group.Where(i => i.ObjectId == retire).ToList();
            if (transferred.Count == 0) continue;
            var existing = group.Where(i => i.ObjectId == keep).ToList();
            if (project == keep || transferred.Count != 1 || existing.Count > 1)
                return $"Vérifiez les impacts du projet « {Label(project)} » avant la fusion.";
            var impact = transferred[0];
            Impacts.Add(impact);
            if (existing.Count == 1)
                Conflicts.Add(new(project, Label(project), Option(existing[0]), Option(impact)));
            else Preview.Add($"Impact · {Label(project)} · {impact.Nature}");
        }

        var marker = JsonSerializer.Serialize(retire)[1..^1];
        foreach (var (id, original) in repo.Scenarios)
        {
            var json = JsonSerializer.Serialize(original);
            if (!json.Contains(marker, StringComparison.Ordinal)) continue;
            var context = $"Scénario « {original.Name} »";
            if (original.Status != ScenarioStatus.Draft)
                return $"{context} ({original.Status}) · seule une référence en brouillon peut être redirigée.";
            if (original.StartScenarioId != null || repo.Scenarios.Values.Any(s => s.StartScenarioId == id))
                return $"{context} · vérifiez les scénarios enchaînés avant la fusion.";
            var draft = JsonSerializer.Deserialize<Scenario>(json)!;
            var changes = draft.Steps.SelectMany(step => step.Changes);
            if (draft.Envisioned.ContainsKey(keep) || draft.ProjectId == keep ||
                changes.Any(c => c.ElementId == keep || c.ReplacementId == keep ||
                    c.Relation?.SourceId == keep || c.Relation?.TargetId == keep))
                return $"{context} · les deux fiches y sont utilisées. Vérifiez leurs rôles avant la fusion.";
            foreach (var step in draft.Steps)
            foreach (var c in step.Changes)
            {
                bool touched = false;
                if (c.Target == "objet" && c.ElementId == retire && c.Op is ChangeOps.Modify or ChangeOps.Remove or ChangeOps.Replace)
                {
                    c.ElementId = keep;
                    touched = true;
                }
                if (c.Target == "objet" && c.Op == ChangeOps.Replace && c.ReplacementId == retire)
                {
                    if (c.ElementId == keep) return $"{context} · remplacement de la fiche par elle-même.";
                    c.ReplacementId = keep;
                    touched = true;
                }
                if (c.Target == "relation" && c.Op == ChangeOps.Add && c.Relation is { } r)
                {
                    if (r.SourceId == retire) { r.SourceId = keep; touched = true; }
                    if (r.TargetId == retire) { r.TargetId = keep; touched = true; }
                }
                if (!touched) continue;
                if (step.Status != "Prévue") return $"{context} · l’étape « {step.Name} » n’est plus prévue.";
                Preview.Add($"{Label(draft.ProjectId)} · {draft.Name} · {step.Name} · {c.Op} ({c.Target})");
            }
            if (JsonSerializer.Serialize(draft).Contains(marker, StringComparison.Ordinal))
                return $"{context} · une référence hors des changements prévus nécessite une vérification.";
            Drafts.Add(id, draft);
        }
        return null;
    }

    public bool ValidChoices(string keep, string retire, Dictionary<string, string>? choices) =>
        (choices?.Count ?? 0) == Conflicts.Count && Conflicts.All(c =>
            choices != null && choices.TryGetValue(c.ProjectId, out var selected) && (selected == keep || selected == retire));

    public void Apply(Repository repo, string keep, string retire, string user, Dictionary<string, string>? choices)
    {
        var detail = $"Fusion de {retire} vers {keep}";
        foreach (var impact in Impacts)
        {
            if (Conflicts.FirstOrDefault(c => c.ProjectId == impact.ProjectId) is { } conflict)
            {
                var selected = choices![impact.ProjectId];
                var current = repo.Impacts.Single(i => i.ProjectId == impact.ProjectId && i.ObjectId == keep);
                current.Nature = selected == keep ? conflict.Keep.Nature : conflict.Retire.Nature;
                // Une décision humaine survit au recalcul des impacts déduits des vues, même « À qualifier ».
                current.Origin = "saisie";
                current.DiagramIds = conflict.Keep.DiagramIds.Union(conflict.Retire.DiagramIds).ToList();
                current.Comment = string.IsNullOrEmpty(current.Comment) ? impact.Comment :
                    string.IsNullOrEmpty(impact.Comment) ? current.Comment :
                    $"{keep} · {current.Comment}\n{retire} · {impact.Comment}";
                repo.Impacts.Remove(impact);
                repo.Log(user, "Impacts arbitrés", JournalKinds.Impact, impact.ProjectId,
                    [new($"Nature · {keep} ({conflict.Keep.Origin})", conflict.Keep.Nature, current.Nature),
                     new($"Nature · {retire} ({conflict.Retire.Origin})", conflict.Retire.Nature, current.Nature)],
                    $"{detail} · qualification retenue depuis {selected}");
                continue;
            }
            impact.ObjectId = keep;
            repo.Log(user, "Impact redirigé", JournalKinds.Impact, impact.ProjectId, null, detail);
        }
        foreach (var (id, draft) in Drafts)
        {
            draft.UpdatedAt = DateTime.UtcNow;
            draft.UpdatedBy = user;
            repo.Scenarios[id] = draft;
            repo.Log(user, "Scénario redirigé", "scenario", id, null, detail);
        }
    }
}
