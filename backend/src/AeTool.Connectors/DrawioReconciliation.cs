using AeTool.Core;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AeTool.Connectors;

public sealed record DrawioWithdrawal(string Token, string Page, string Kind, string Label, string? Blocked,
    [property: JsonIgnore] string RelationId);

/// <summary>ADR 030 §5. Une disparition dans le dessin ne vaut jamais décision de retrait.</summary>
internal static class DrawioReconciliation
{
    // Les compositions et affectations n'ont pas de flèche dans la vue. Mémoriser seulement les liens réellement importés.
    public static void Remember(Diagram view, string page, IEnumerable<DrawioItem> items, Dictionary<string, string> resolved)
    {
        var links = items.Where(i => i.BpmnKind != null && i.Kind == "relation" &&
            i.Key.StartsWith(page + "/", StringComparison.Ordinal) && resolved.ContainsKey(i.Key))
            .ToDictionary(i => i.Key, i => resolved[i.Key]);
        if (links.Count > 0) view.DrawioLinks = links;
    }

    public static void Compare(Repository repo, Diagram view, Dictionary<string, DrawioItem> current, DrawioAnalysis result)
    {
        var prior = view.DrawioLinks;
        var retained = current.Values.Where(i => i.Kind == "relation" && i.Proposal == DrawioItem.Link)
            .Select(i => i.TargetId).OfType<string>().ToHashSet();
        var missing = new HashSet<string>();
        foreach (var item in current.Values.Where(i => i.Kind == "relation" && i.BpmnKind != null))
        {
            var id = prior?.GetValueOrDefault(item.Key);
            if (item.BpmnKind is "Composition" or "Assignment")
                item.Change = id == null ? item.Proposal == DrawioItem.Link ? "inchangé" : "nouveau"
                    : item.TargetId == id ? "inchangé" : "modifié";
            if (id != null && item.TargetId != id && repo.Relationships.TryGetValue(id, out var old))
            {
                item.Change = "modifié";
                item.Previous = Describe(repo, old);
            }
        }
        if (prior != null) missing.UnionWith(prior.Values);
        else
        {
            // Les anciennes vues n'ont de preuve d'association que pour les flèches explicites.
            foreach (var c in view.Connections)
                if (c.RelationshipId is { } id && repo.Relationships.TryGetValue(id, out var r)
                    && repo.Metamodel.RelConceptOf(r.TypeKey) == "Triggering")
                    missing.Add(id);
        }
        missing.ExceptWith(retained);
        if (missing.Count == 0) return;
        var used = repo.ActiveDiagrams.Where(d => d.Id != view.Id)
            .SelectMany(d => d.Connections.Select(c => c.RelationshipId).Concat(d.DrawioLinks?.Values.AsEnumerable() ?? []))
            .ToHashSet();
        var referenced = repo.ActiveRelationships.SelectMany(r => new[] { r.SourceId, r.TargetId }).ToHashSet();
        foreach (var id in missing)
        {
            if (!repo.Relationships.TryGetValue(id, out var r) || r.Archived ||
                !repo.Objects.ContainsKey(r.SourceId) || !repo.Objects.ContainsKey(r.TargetId)) continue;
            var kind = repo.Metamodel.RelType(r.TypeKey)?.Label ?? r.TypeKey;
            var blocked = r.Source == ArchimateExchange.SourceTag ? "À retirer dans Archi"
                : r.Source != DrawioImporter.SourceTag ? "Relation gérée hors de draw.io"
                : used.Contains(id) ? "Relation utilisée dans une autre vue"
                : referenced.Contains(id) ? "Relation référencée par un autre lien"
                : null;
            var label = Describe(repo, r);
            var token = StableIds.Of("retrait", view.Id, DrawioMemory.Get(view, DrawioMemory.ImportedAtProperty),
                JsonSerializer.Serialize(r), label, kind);
            result.Withdrawals.Add(new(token, view.Name, kind, label, blocked, id));
        }
    }

    private static string Describe(Repository repo, Relationship r)
    {
        var name = r.Properties.FirstOrDefault(p => p.Key == ShippedProperties.Condition)?.Value ?? r.Name;
        var path = $"{repo.Objects.GetValueOrDefault(r.SourceId)?.Name} → {repo.Objects.GetValueOrDefault(r.TargetId)?.Name}";
        return string.IsNullOrWhiteSpace(name) || name == path ? path : $"{path} ({name})";
    }

    public static void Archive(Repository repo, DrawioWithdrawal choice, string user, ImportReport report, bool validator)
    {
        var r = repo.Relationships[choice.RelationId];
        var before = ChangeSet.Capture(repo, r);
        r.Archived = true;
        report.For("Relations").Archived++;
        report.Notes.Add($"Relation archivée sur demande dans « {choice.Page} » : {choice.Label}.");
        repo.Log(user, "Relation archivée depuis draw.io", JournalKinds.Relationship, r.Id,
            ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(repo, r)), choice.Label);
        if (Validation.SourceObject(repo, r) is not { } source) return;
        var now = DateTime.UtcNow;
        if (Validation.AfterRelationChange(source, validator, user, now)) { source.UpdatedAt = now; source.UpdatedBy = user; }
        repo.Log(user, Validation.RelationRemoved, JournalKinds.Object, source.Id,
            new[] { new FieldChange(Validation.RelationField, choice.Label, null) }, choice.Page);
    }
}
