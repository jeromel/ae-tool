using System.Text.Json;

namespace AeTool.Core;

/// <summary>Prépare les redirections sur des copies. Les états de référence des changements restent intacts.</summary>
internal sealed class MergeProjects
{
    public Dictionary<string, Scenario> Drafts { get; } = new();
    public List<ProjectImpact> Impacts { get; } = new();
    public List<string> Preview { get; } = new();

    public string? Prepare(Repository repo, string keep, string retire)
    {
        string Label(string id) => repo.Objects.GetValueOrDefault(id)?.Name ?? id;
        foreach (var impact in repo.Impacts)
        {
            if (impact.ProjectId == retire) return "Le doublon est lui-même un projet porteur d’impacts.";
            if (impact.ObjectId != retire) continue;
            if (impact.ProjectId == keep || repo.Impacts.Any(i => i.ProjectId == impact.ProjectId && i.ObjectId == keep))
                return $"Vérifiez les deux fiches dans les impacts du projet « {Label(impact.ProjectId)} ».";
            Impacts.Add(impact);
            Preview.Add($"Impact · {Label(impact.ProjectId)} · {impact.Nature}");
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

    public void Apply(Repository repo, string keep, string retire, string user)
    {
        var detail = $"Fusion de {retire} vers {keep}";
        foreach (var impact in Impacts)
        {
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
