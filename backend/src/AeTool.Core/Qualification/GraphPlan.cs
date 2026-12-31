namespace AeTool.Core.Qualification;

/// <summary>Plan sans écriture. Une dépendance doit exister ou être intégrable dans le même lot.</summary>
public sealed class GraphPlan(Repository repo, IReadOnlyDictionary<string, ArchObject> objects,
    IReadOnlyDictionary<string, Relationship> relations, IReadOnlyDictionary<string, Diagram> diagrams,
    IReadOnlyDictionary<string, string> accepted, IReadOnlySet<string> selected)
{
    public List<string> Pending { get; } = new();
    public List<string> Conflicts { get; } = new();
    public List<string> Unchanged { get; } = new();
    public List<Relationship> Links { get; } = new();
    public List<Diagram> Views { get; } = new();

    private string? ObjectType(string id)
    {
        if (selected.Contains(id)) return accepted.GetValueOrDefault(id);
        if (!objects.TryGetValue(id, out var source) || !repo.Objects.TryGetValue(id, out var existing)
            || existing.Archived || source.Source != existing.Source || source.Name != existing.Name
            || source.ArchimateType != existing.ArchimateType) return null;
        return existing.TypeKey;
    }

    private string Describe(string id)
    {
        if (objects.TryGetValue(id, out var item))
            return $"{repo.Metamodel.Type(item.TypeKey)?.Label ?? item.TypeKey} « {item.Name} »";
        if (relations.TryGetValue(id, out var link))
        {
            var from = objects.GetValueOrDefault(link.SourceId)?.Name ?? link.SourceId;
            var to = objects.GetValueOrDefault(link.TargetId)?.Name ?? link.TargetId;
            return $"{repo.Metamodel.RelType(link.TypeKey)?.Label ?? link.TypeKey} « {from} → {to} »";
        }
        if (diagrams.TryGetValue(id, out var view)) return $"Vue « {view.Name} »";
        return string.IsNullOrEmpty(id) ? "référence absente" : id;
    }

    private bool KnownLink(Relationship r) =>
        repo.Relationships.TryGetValue(r.Id, out var old) && !old.Archived && old.Source == r.Source
        && old.TypeKey == r.TypeKey && old.SourceId == r.SourceId && old.TargetId == r.TargetId
        && old.ArchimateType == r.ArchimateType && old.Name == r.Name && old.Documentation == r.Documentation
        && old.AccessType == r.AccessType && old.IsDirected == r.IsDirected && old.Modifier == r.Modifier
        && old.Properties.Select(p => (p.Key, p.Value)).SequenceEqual(r.Properties.Select(p => (p.Key, p.Value)));

    public void Resolve(string[] linkIds, string[] viewIds, Func<Diagram, Diagram, bool> sameView)
    {
        var ready = new HashSet<string>();
        var candidates = new List<Relationship>();
        foreach (var id in linkIds)
        {
            var r = relations[id];
            var from = ObjectType(r.SourceId);
            var to = ObjectType(r.TargetId);
            if (repo.Objects.ContainsKey(id) || repo.Diagrams.ContainsKey(id) || objects.ContainsKey(id) || diagrams.ContainsKey(id)
                || repo.Relationships.ContainsKey(id) && !KnownLink(r))
                Conflicts.Add($"Relation {id} · identifiant déjà utilisé ou contenu différent.");
            else if (repo.Metamodel.RelType(r.TypeKey) is not { Archived: false })
                Conflicts.Add($"Relation {id} · type absent ou archivé.");
            else if (from != null && to != null && repo.Metamodel.CheckRelationship(r.TypeKey, from, to) is string issue)
                Conflicts.Add($"Relation {id} · {issue}");
            else candidates.Add(r);
        }

        // Les relations vers des relations deviennent disponibles au fil des passes.
        var requested = linkIds.ToHashSet();
        bool Available(string id) => relations.TryGetValue(id, out var r)
            ? ready.Contains(id) || !requested.Contains(id) && KnownLink(r)
            : ObjectType(id) != null;
        while (true)
        {
            var layer = candidates.Where(r => Available(r.SourceId) && Available(r.TargetId)).ToList();
            if (layer.Count == 0) break;
            foreach (var r in layer)
            {
                ready.Add(r.Id);
                if (repo.Relationships.ContainsKey(r.Id)) Unchanged.Add(r.Id);
                else Links.Add(r);
            }
            candidates.RemoveAll(r => ready.Contains(r.Id));
        }
        foreach (var r in candidates)
            Pending.Add($"Relation {r.Name ?? r.Id} · dépendances manquantes ou divergentes : " +
                string.Join(", ", new[] { r.SourceId, r.TargetId }.Where(id => !Available(id)).Select(Describe)));

        var views = new Dictionary<string, Diagram>();
        foreach (var id in viewIds)
        {
            var view = diagrams[id];
            var nodes = view.AllNodes().ToList();
            var ids = nodes.Select(n => n.Id).Concat(view.Connections.Select(c => c.Id)).ToHashSet();
            if (repo.Objects.ContainsKey(id) || repo.Relationships.ContainsKey(id) || objects.ContainsKey(id) || relations.ContainsKey(id)
                || repo.Diagrams.TryGetValue(id, out var old) && (old.Archived || !sameView(old, view)))
                Conflicts.Add($"Vue {view.Name} · identifiant déjà utilisé ou contenu différent.");
            else if (ids.Contains("") || ids.Count != nodes.Count + view.Connections.Count ||
                view.Connections.Any(c => !ids.Contains(c.SourceNodeId) || !ids.Contains(c.TargetNodeId)))
                Conflicts.Add($"Vue {view.Name} · identifiants graphiques invalides.");
            else
            {
                var missing = nodes.Where(n => n.Kind == "Element" || n.ElementId != null)
                    .Select(n => n.ElementId ?? "").Where(key => ObjectType(key) == null)
                    .Concat(view.Connections.Where(c => c.Kind == "Relationship" || c.RelationshipId != null)
                        .Select(c => c.RelationshipId ?? "").Where(key => !relations.ContainsKey(key) || !Available(key)))
                    .Distinct().ToList();
                if (missing.Count > 0) Pending.Add($"Vue {view.Name} · éléments ou liens à intégrer : {string.Join(", ", missing.Select(Describe))}");
                else views.Add(id, view);
            }
        }

        // Préserver les renvois réciproques entre vues complètes. Propager les absences en cascade.
        var requestedViews = viewIds.ToHashSet();
        bool ViewReady(string id) => views.ContainsKey(id) || !requestedViews.Contains(id) &&
            diagrams.TryGetValue(id, out var source) && repo.Diagrams.TryGetValue(id, out var old) &&
            !old.Archived && old.Source == source.Source && old.Name == source.Name;
        while (true)
        {
            var blocked = views.Values.Where(v => v.AllNodes().Any(n => n.ViewRefId is string key && !ViewReady(key))).ToList();
            if (blocked.Count == 0) break;
            foreach (var v in blocked)
            {
                views.Remove(v.Id);
                var refs = v.AllNodes().Select(n => n.ViewRefId).OfType<string>().Where(k => !ViewReady(k));
                Pending.Add($"Vue {v.Name} · renvoi à vérifier vers {string.Join(", ", refs.Distinct().Select(Describe))}.");
            }
        }
        foreach (var v in views.Values)
            if (repo.Diagrams.ContainsKey(v.Id)) Unchanged.Add(v.Id);
            else Views.Add(v);
    }
}
