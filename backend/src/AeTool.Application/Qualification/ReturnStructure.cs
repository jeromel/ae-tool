using AeTool.Core;
using System.Text.Json;

namespace AeTool.Application.Qualification;

internal static class ReturnStructure
{
    // Écarter les dates et l'auteur générés par la lecture du XML.
    private static string Content(object? item) => item switch
    {
        ArchObject o => JsonSerializer.Serialize(new { o.Name, o.TypeKey, o.ArchimateType, o.Documentation, o.Properties }),
        Relationship r => JsonSerializer.Serialize(new { r.TypeKey, r.ArchimateType, r.Name, r.SourceId, r.TargetId,
            r.AccessType, r.Modifier, r.IsDirected, r.Documentation, r.Properties }),
        Diagram d => JsonSerializer.Serialize(new { d.Name, d.Documentation, d.Viewpoint, d.Properties, d.Nodes, d.Connections }),
        _ => ""
    };

    private static string? Describe(Repository model, object? item)
    {
        string Name(string id) => model.Objects.GetValueOrDefault(id)?.Name ?? model.Relationships.GetValueOrDefault(id)?.Name ?? id;
        string Props(List<PropertyValue> fields) => string.Concat(fields.Select(p => $" · {p.Key} = {p.Value}"));
        return item switch
        {
            ArchObject o => $"{o.Name} · {model.Metamodel.Type(o.TypeKey)?.Label ?? o.TypeKey}{Props(o.Properties)}",
            Relationship r => $"{Name(r.SourceId)} → {Name(r.TargetId)} · {model.Metamodel.RelType(r.TypeKey)?.Label ?? r.TypeKey} {r.Name} {r.AccessType} {r.Modifier} {r.Documentation}{Props(r.Properties)}".Trim(),
            Diagram d => $"{d.Name} · {d.AllNodes().Count()} formes · {d.Connections.Count} liens",
            _ => null
        };
    }

    public static string AddRows(Repository repo, Repository first, Repository last, List<ReturnRow> rows)
    {
        static (string, string) Identity(ArchObject o) => (o.TypeKey, o.Name.Trim().ToUpperInvariant());
        var known = repo.ActiveObjects.Select(Identity).ToHashSet();
        var duplicates = last.Objects.Values.Where(o => !first.Objects.ContainsKey(o.Id))
            .GroupBy(Identity).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var signatures = new List<string>();
        Compare("object", first.Objects, last.Objects, repo.Objects);
        Compare("relation", first.Relationships, last.Relationships, repo.Relationships);
        Compare("view", first.Diagrams, last.Diagrams, repo.Diagrams);
        return JsonSerializer.Serialize(signatures);

        void Compare<T>(string kind, Dictionary<string,T> start, Dictionary<string,T> end, Dictionary<string,T> current) where T : class
        {
            foreach (var id in start.Keys.Union(end.Keys).Order(StringComparer.Ordinal))
            {
                var a = start.GetValueOrDefault(id);
                var b = end.GetValueOrDefault(id);
                var c = current.GetValueOrDefault(id);
                if (kind == "object" && a != null && b != null) continue;
                var before = Content(a);
                var after = Content(b);
                if (before == after) continue;
                var archived = c is ArchObject { Archived:true } or Relationship { Archived:true } or Diagram { Archived:true };
                var now = Content(c);
                if (!archived && now == after || archived && b == null) continue;
                var action = a == null ? "create" : b == null ? "archive" : "update";
                var conflict = archived || now != before;
                string? reason = null;
                if (archived || (c == null && a != null)) reason = "Absent ou archivé dans le référentiel.";
                else if (a == null && (repo.Objects.ContainsKey(id) || repo.Relationships.ContainsKey(id) || repo.Diagrams.ContainsKey(id)))
                    reason = "Identifiant déjà utilisé.";
                else if (conflict) reason = "Modification locale à rapprocher avant de remplacer ou retirer cet élément.";
                else if (c is ArchObject o && (o.Source != "archi" || o.ExternalRefs.Count > 0 || repo.FieldOrigins.ContainsKey(id)))
                    reason = "Objet local ou lié à une source externe.";
                else if (c is Relationship r && (r.Source != "archi" || r.Properties.Any(p => CatalogueModel.IsOwned(p.Key))))
                    reason = "Relation locale ou gérée par le catalogue.";
                else if (c is Diagram d && (d.Source != "archi" || d.DrawioLinks != null || d.Layout?.Count > 0))
                    reason = "Vue ou disposition locale à préserver.";
                else if (b is ArchObject obj && (string.IsNullOrWhiteSpace(obj.Name) || repo.Metamodel.Type(obj.TypeKey) is not { Archived:false }
                    || obj.Properties.Any(p => repo.Metamodel.Property(p.Key) == null)
                    || known.Contains(Identity(obj)) || duplicates.Contains(Identity(obj))))
                    reason = "Vérifier le type, les propriétés et les doublons dans l’assistant de qualification.";
                else if (b is Relationship rel && (repo.Metamodel.RelType(rel.TypeKey) is not { Archived:false }
                    || rel.Properties.Any(p => CatalogueModel.IsOwned(p.Key) || repo.Metamodel.Property(p.Key) == null)))
                    reason = "Vérifier le type et les propriétés de la relation dans le métamodèle.";

                string name = (b ?? c ?? a) switch
                {
                    ArchObject ob => ob.Name, Diagram view => view.Name, Relationship link => link.Name ?? link.TypeKey, _ => id
                };
                var label = kind switch { "object" => "Objet", "relation" => "Relation", _ => "Vue" };
                if (a is Diagram original && b is Diagram incoming)
                {
                    var details = new List<string>();
                    if (JsonSerializer.Serialize(original.Nodes) != JsonSerializer.Serialize(incoming.Nodes)) details.Add("formes ou disposition");
                    if (JsonSerializer.Serialize(original.Connections) != JsonSerializer.Serialize(incoming.Connections)) details.Add("connexions");
                    if (original.Documentation != incoming.Documentation || original.Viewpoint != incoming.Viewpoint ||
                        JsonSerializer.Serialize(original.Properties) != JsonSerializer.Serialize(incoming.Properties)) details.Add("informations de la vue");
                    if (details.Count > 0) label += " · " + string.Join(", ", details);
                }
                rows.Add(new(id, name, label, Describe(first,a), Describe(repo,c), Describe(last,b), conflict, reason != null, kind, action, reason));
                signatures.Add(StableIds.Of("structure", before, now, after));
            }
        }
    }

    public static void Apply(Repository repo, Repository last, ReturnRow[] rows, string user)
    {
        var removed = rows.Where(r => r.Action == "archive").Select(r => r.Id).ToHashSet();
        var changed = rows.Where(r => r.Action != "archive").Select(r => r.Id).ToHashSet();
        var objects = repo.ActiveObjects.ToDictionary(o => o.Id);
        var links = repo.ActiveRelationships.ToDictionary(r => r.Id);
        var views = repo.ActiveDiagrams.ToDictionary(v => v.Id);
        foreach (var row in rows)
        {
            var id = row.Id;
            if (removed.Contains(id)) { objects.Remove(id); links.Remove(id); views.Remove(id); }
            else if (row.Kind == "object") objects[id] = last.Objects[id];
            else if (row.Kind == "relation") links[id] = last.Relationships[id];
            else views[id] = last.Diagrams[id];
        }
        // Contrôler le graphe final avant la première écriture, indépendamment de l'ordre des coches.
        foreach (var r in links.Values)
        {
            foreach (var end in new[] { r.SourceId, r.TargetId })
                if ((removed.Contains(end) || changed.Contains(r.Id)) && !objects.ContainsKey(end) && !links.ContainsKey(end))
                    throw new ArgumentException($"La relation {r.Name ?? r.Id} dépend de {end}. Sélectionnez les changements associés.");
            if (changed.Contains(r.Id) && objects.TryGetValue(r.SourceId, out var from) && objects.TryGetValue(r.TargetId, out var to)
                && repo.Metamodel.CheckRelationship(r.TypeKey, from.TypeKey, to.TypeKey) is string problem)
                throw new ArgumentException(problem);
        }
        foreach (var v in views.Values)
        {
            void Require(string? id, bool exists)
            {
                if (id != null && !exists && (changed.Contains(v.Id) || removed.Contains(id)))
                    throw new ArgumentException($"La vue « {v.Name} » dépend de {id}. Sélectionnez les changements associés.");
            }
            foreach (var node in v.AllNodes())
            {
                Require(node.ElementId, objects.ContainsKey(node.ElementId ?? ""));
                Require(node.ViewRefId, views.ContainsKey(node.ViewRefId ?? ""));
            }
            if (!changed.Contains(v.Id) && !v.Connections.Any(e => e.RelationshipId != null &&
                (removed.Contains(e.RelationshipId) || changed.Contains(e.RelationshipId)))) continue;
            var endpoints = new Dictionary<string, string?>();
            foreach (var node in v.AllNodes())
                if (!endpoints.TryAdd(node.Id, node.ElementId)) throw new ArgumentException($"Identifiant graphique en double dans « {v.Name} ».");
            foreach (var edge in v.Connections)
                if (!endpoints.TryAdd(edge.Id, edge.RelationshipId)) throw new ArgumentException($"Identifiant graphique en double dans « {v.Name} ».");
            foreach (var edge in v.Connections)
            {
                if (edge.RelationshipId is not string linkId) continue;
                Require(linkId, links.ContainsKey(linkId));
                if (!changed.Contains(v.Id) && !changed.Contains(linkId)) continue;
                var relation = links[linkId];
                var source = endpoints.GetValueOrDefault(edge.SourceNodeId);
                var target = endpoints.GetValueOrDefault(edge.TargetNodeId);
                if (source != relation.SourceId || target != relation.TargetId)
                    throw new ArgumentException($"La vue « {v.Name} » et la relation {relation.Name ?? linkId} ne relient pas les mêmes éléments. Vérifiez la sélection.");
            }
        }
        foreach (var row in rows)
        {
            var id = row.Id;
            if (row.Kind == "object")
            {
                if (removed.Contains(id)) repo.Objects[id].Archived = true;
                else
                {
                    var obj = objects[id];
                    Validation.Enter(obj, Validation.ArchiImportStatus(repo.Metamodel), user, DateTime.UtcNow);
                    obj.UpdatedBy = user;
                    repo.Objects[id] = obj;
                }
            }
            else if (row.Kind == "relation")
            {
                if (removed.Contains(id)) repo.Relationships[id].Archived = true;
                else repo.Relationships[id] = links[id];
            }
            else if (removed.Contains(id)) repo.Diagrams[id].Archived = true;
            else repo.Diagrams[id] = views[id];
        }
    }
}
