using AeTool.Core;
using System.Text.Json;

namespace AeTool.Application.Qualification;

public sealed record DrawingProposal(string Cell, string Label, string? Type, string? Target, string? Concept,
    string? From, string? To, string? Condition, string? Gateway, string? Bpmn, string Reason,
    Dictionary<string,string> Fields);

public sealed record DrawingBaseline(string Xml, Dictionary<string,List<PropertyValue>> Fields);

/// <summary>Prépare les changements sans modifier le référentiel. Les dépendances sont contrôlées avant le premier ajout.</summary>
public sealed class DrawingReturn
{
    private readonly DrawingLayout _layout;
    private readonly List<(Action<string> Write, string[] Needs, string Identity)> _operations = [];
    public List<LayoutChange> Rows { get; }
    public List<string> Warnings => _layout.Warnings;
    public string Token { get; }

    public DrawingReturn(Repository repo, Diagram view, DrawingPage start, DrawingPage end,
        DrawingBaseline baseline, Dictionary<string,DrawingProposal> proposals)
    {
        _layout = new(repo, view, start, end);
        Rows = [.._layout.Rows];
        var nodes = view.AllNodes().ToDictionary(n => n.Id);
        var original = start.Shapes.ToDictionary(n => n.Id);
        var edges = start.Lines.ToDictionary(l => l.Id);
        var resolved = new Dictionary<string,ArchObject>();
        var candidates = new Dictionary<string,DiagramNode>();
        var ignored = 0;
        var meta = repo.Metamodel;
        var signatures = new List<string>();

        void Add(LayoutChange row, string identity, Action<string> write, params string[] needs)
        {
            Rows.Add(row);
            _operations.Add((write, needs, identity));
            signatures.Add(JsonSerializer.Serialize(new { identity, needs }));
        }

        foreach (var shape in end.Shapes)
        {
            if (original.TryGetValue(shape.Id, out var first))
            {
                if (first.Reference == null || shape.Reference != first.Reference ||
                    !nodes.TryGetValue(shape.Id, out var present) || present.ElementId != first.Reference ||
                    !repo.Objects.TryGetValue(first.Reference, out var obj) || obj.Archived) continue;
                resolved[shape.Id] = obj;
                if (shape.Label != first.Label && !string.IsNullOrWhiteSpace(shape.Label))
                    Field(obj, FieldOrigin.Name, first.Label, shape.Label, "Renommer la fiche");
                if (proposals.TryGetValue(shape.Id, out var change))
                {
                    foreach (var (key, value) in change.Fields)
                    {
                        if (!Allowed(meta, obj.TypeKey, key, value)) { ignored++; continue; }
                        var before = baseline.Fields.GetValueOrDefault(obj.Id)?.FirstOrDefault(p => p.Key == key)?.Value;
                        Field(obj, FieldOrigin.Key(key), before, value, meta.Property(key)?.Label ?? key);
                    }
                }
                continue;
            }

            if (nodes.TryGetValue(shape.Id, out var seen))
            {
                if (seen.ElementId != null && repo.Objects.TryGetValue(seen.ElementId, out var linked) && !linked.Archived
                    && seen.Label == shape.Label) resolved[shape.Id] = linked;
                else ignored++;
                continue;
            }
            if (!proposals.TryGetValue(shape.Id, out var p) || p.Type == null || meta.Type(p.Type) is not { Archived:false } type ||
                string.IsNullOrWhiteSpace(p.Label) || shape.Box is not { W: >=8 and <=20000, H: >=8 and <=20000,
                    X: >=-100000 and <=100000, Y: >=-100000 and <=100000 } || edges.ContainsKey(shape.Id)
                || view.Connections.Any(e => e.Id == shape.Id))
            { ignored++; continue; }
            var target = p.Target == null ? null : repo.Objects.GetValueOrDefault(p.Target);
            if (target is { Archived:true } || (target == null && repo.ActiveObjects.Any(o => o.TypeKey == p.Type && Text.Key(o.Name) == Text.Key(p.Label))))
            { ignored++; continue; }
            var created = target ?? new ArchObject { Id = StableIds.Object(repo, "drawio", p.Type, p.Label),
                Source = "drawio", TypeKey = p.Type, Name = p.Label, ArchimateType = p.Concept };
            if (target == null)
            {
                foreach (var (key, value) in p.Fields)
                    if (Allowed(meta, p.Type, key, value)) created.Set(key, value); else ignored++;
                if (p.Gateway is "exclusive" or "inclusive" or "parallèle" && meta.ConceptOf(p.Type) is "OrJunction" or "AndJunction")
                    created.Set(ShippedProperties.GatewayNature, p.Gateway);
            }
            var box = shape.Box;
            var node = new DiagramNode { Id = shape.Id, ElementId = created.Id, Label = shape.Label,
                X = box.X, Y = box.Y, W = box.W, H = box.H };
            resolved[shape.Id] = created;
            candidates.Add(shape.Id, node);
            var parent = shape.Parent ?? "1";
            string[] needs = parent == "1" ? [] : [parent];
            var summary = $"{type.Label} · {created.Name}" + (target == null ?
                string.Concat(created.Properties.Select(v => $" · {v.Key} = {v.Value}")) : $" · {created.Id}");
            Add(new(shape.Id, p.Label, "—", "—", summary, false, "object",
                target == null ? "Créer et proposer" : "Lier à la fiche", false, p.Reason),
                target == null ? created.Id : "node/" + shape.Id, user =>
                {
                    if (target == null)
                    {
                        created.UpdatedAt = DateTime.UtcNow;
                        created.UpdatedBy = user;
                        Validation.Enter(created, Validation.Proposed, user, created.UpdatedAt);
                        repo.Objects.Add(created.Id, created);
                    }
                    var siblings = parent == "1" ? view.Nodes : (nodes.GetValueOrDefault(parent) ?? candidates[parent]).Children;
                    siblings.Add(node);
                }, needs);
        }

        foreach (var line in end.Lines)
        {
            if (edges.TryGetValue(line.Id, out var prior))
            {
                var moved = line.From != prior.From || line.To != prior.To;
                if (prior.Label == line.Label && !moved) continue;
                var edge = view.Connections.FirstOrDefault(e => e.Id == line.Id);
                if (edge?.RelationshipId is not string id || id != prior.Reference || id != line.Reference ||
                    !repo.Relationships.TryGetValue(id, out var link) || link.Archived || link.Source != "drawio"
                    || meta.RelConceptOf(link.TypeKey) != "Triggering" || view.DrawioLinks?.ContainsValue(id) != true
                    || line.From == null || line.To == null || !resolved.TryGetValue(line.From, out var source)
                    || !resolved.TryGetValue(line.To, out var dest)
                    || !nodes.TryGetValue(prior.From ?? "", out var oldSource) || !nodes.TryGetValue(prior.To ?? "", out var oldTarget))
                { ignored++; continue; }
                var existing = link.Properties.FirstOrDefault(v => v.Key == ShippedProperties.Condition);
                var current = existing?.Value ?? link.Name ?? "";
                var conditionChanged = prior.Label != line.Label && current != line.Label;
                var endsChanged = moved && (edge.SourceNodeId != line.From || edge.TargetNodeId != line.To);
                if (!conditionChanged && !endsChanged) continue;
                var shared = repo.ActiveDiagrams.Any(d => d.Id != view.Id &&
                    (d.DrawioLinks?.ContainsValue(id) == true || d.Connections.Any(c => c.RelationshipId == id)))
                    || view.Connections.Count(c => c.RelationshipId == id) != 1
                    || repo.ActiveRelationships.Any(r => r.SourceId == id || r.TargetId == id);
                var concurrent = edge.SourceNodeId != prior.From || edge.TargetNodeId != prior.To ||
                    link.SourceId != oldSource.ElementId || link.TargetId != oldTarget.ElementId;
                var blocked = shared || concurrent || conditionChanged && string.IsNullOrWhiteSpace(line.Label)
                    || endsChanged && (meta.CheckRelationship(link.TypeKey, source.TypeKey, dest.TypeKey) != null ||
                        !new[] { "BusinessProcess", "BusinessEvent", "OrJunction", "AndJunction" }.Contains(meta.ConceptOf(source.TypeKey)) ||
                        !new[] { "BusinessProcess", "BusinessEvent", "OrJunction", "AndJunction" }.Contains(meta.ConceptOf(dest.TypeKey)))
                    || repo.ActiveRelationships.Any(r => r.Id != id && r.SourceId == source.Id && r.TargetId == dest.Id
                        && r.TypeKey == link.TypeKey && (r.Properties.FirstOrDefault(v => v.Key == ShippedProperties.Condition)?.Value ?? r.Name ?? "") == line.Label);
                string Show(string? a, string? b, string label) =>
                    $"{repo.Objects.GetValueOrDefault(a ?? "")?.Name ?? a} → {repo.Objects.GetValueOrDefault(b ?? "")?.Name ?? b} · {label}";
                Add(new(line.Id, link.Name ?? id, Show(oldSource.ElementId, oldTarget.ElementId, prior.Label),
                    Show(link.SourceId, link.TargetId, current), $"{source.Name} → {dest.Name} · {(conditionChanged ? line.Label : current)}",
                    concurrent || conditionChanged && current != prior.Label, "relation", endsChanged ? "Modifier la séquence BPMN" : "Condition BPMN",
                    blocked, blocked ? "Vérifiez la séquence dans le dessin original (dépendance, doublon ou modification locale)." : null),
                    "condition/" + id, _ =>
                {
                    if (endsChanged)
                    {
                        edge.SourceNodeId = line.From;
                        edge.TargetNodeId = line.To;
                        edge.Bendpoints.Clear();
                        link.SourceId = source.Id;
                        link.TargetId = dest.Id;
                    }
                    if (!conditionChanged) return;
                    if (link.Name == current) link.Name = line.Label;
                    if (existing != null) existing.Value = line.Label;
                    else link.Properties.Add(new() { Key = ShippedProperties.Condition, Value = line.Label });
                }, line.From, line.To);
                continue;
            }
            if (view.Connections.Any(e => e.Id == line.Id)) continue;
            if (line.From == null || line.To == null || !resolved.TryGetValue(line.From, out var from)
                || !resolved.TryGetValue(line.To, out var to) || !proposals.TryGetValue(line.Id, out var p)
                || p.Type == null || meta.RelType(p.Type) is not { Archived:false } type
                || meta.CheckRelationship(p.Type, from.TypeKey, to.TypeKey) != null || nodes.ContainsKey(line.Id))
            { ignored++; continue; }
            var known = p.Target == null ? null : repo.Relationships.GetValueOrDefault(p.Target);
            if (known == null && repo.ActiveRelationships.Any(r => r.SourceId == from.Id && r.TargetId == to.Id &&
                r.TypeKey == p.Type && (r.Properties.FirstOrDefault(v => v.Key == ShippedProperties.Condition)?.Value ?? r.Name ?? "") == p.Label))
            { ignored++; continue; }
            if (known != null && (known.Archived || known.SourceId != from.Id || known.TargetId != to.Id)) { ignored++; continue; }
            var rel = known ?? new Relationship { Id = StableIds.Relation(repo, p.Type, from.Id, to.Id, p.Label),
                SourceId = from.Id, TargetId = to.Id, TypeKey = p.Type, Name = p.Label, Source = "drawio", ArchimateType = p.Concept };
            if (known == null && p.Condition != null && meta.RelConceptOf(p.Type) == "Triggering")
                rel.Properties.Add(new() { Key = ShippedProperties.Condition, Value = p.Condition });
            if (known == null && p.Bpmn is "Read" or "Write") rel.AccessType = p.Bpmn.ToLowerInvariant();
            Add(new(line.Id, $"{from.Name} → {to.Name}", "—", "—", $"{type.Label} · {p.Label}", false,
                "relation", known == null ? "Créer la relation" : "Lier à la relation", false, p.Reason),
                known == null ? rel.Id : "edge/" + line.Id, _ =>
                {
                    if (known == null) repo.Relationships.Add(rel.Id, rel);
                    if (p.Bpmn != null)
                    {
                        view.DrawioLinks ??= new();
                        view.DrawioLinks[(DrawioMemory.Get(view, DrawioMemory.PageIdProperty) ?? view.Id) + "/" + line.Id] = rel.Id;
                    }
                    view.Connections.Add(new() { Id = line.Id, SourceNodeId = line.From, TargetNodeId = line.To, RelationshipId = rel.Id });
                }, line.From, line.To);
        }
        if (ignored > 0) Warnings.Add($"{ignored} ajout(s) ou valeur(s) non repris. Vérifiez le dessin original dans l’assistant de qualification.");
        Token = StableIds.Of("drawing", _layout.Token, JsonSerializer.Serialize(Rows), JsonSerializer.Serialize(signatures),
            JsonSerializer.Serialize(end), JsonSerializer.Serialize(proposals));

        void Field(ArchObject obj, string key, string? before, string value, string action)
        {
            var current = FieldOrigin.Current(obj, key);
            if (value == before || value == current) return;
            var origin = repo.FieldOrigins.GetValueOrDefault(obj.Id)?.GetValueOrDefault(key);
            var locked = origin?.Authority != null || origin?.Conflict == true ||
                (key != FieldOrigin.Name && obj.Properties.Count(v => v.Key == FieldOrigin.Property(key)) > 1);
            var identity = JsonSerializer.Serialize(new[] { obj.Id, key });
            Add(new(obj.Id, obj.Name, before ?? "—", current ?? "—", value, current != before,
                "field", action, locked, locked ? "Champ protégé ou à arbitrer dans la fiche." : null), identity, user =>
            {
                FieldOrigin.Assign(obj, key, value);
                obj.UpdatedAt = DateTime.UtcNow;
                obj.UpdatedBy = user;
                repo.Log(user, "Retour draw.io", obj.Id, action);
            });
        }
    }

    private static bool Allowed(Metamodel meta, string type, string key, string value) =>
        !CatalogueModel.IsOwned(key) && !ShippedProperties.Reserved.Contains(key) &&
        meta.Property(key) is { } p && p.AppliesToType(type) && (p.DataType == PropertyTypes.Text ||
            p.DataType == PropertyTypes.List && p.AllowedValues.Contains(value) ||
            p.DataType == PropertyTypes.Boolean && value is "oui" or "non" ||
            p.DataType == PropertyTypes.Date && DateOnly.TryParseExact(value, "yyyy-MM-dd", out _) ||
            p.DataType == PropertyTypes.Number && decimal.TryParse(value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out _));

    public int Apply(Repository repo, Diagram view, int[]? indexes, string user)
    {
        if (indexes is not { Length: >0 } || indexes.Any(i => i < 0 || i >= Rows.Count || Rows[i].Locked))
            throw new ArgumentException("Sélectionnez des lignes modifiables.");
        var selected = indexes.Distinct().Order().ToArray();
        var content = selected.Where(i => i >= _layout.Rows.Count).ToArray();
        var available = view.AllNodes().Select(n => n.Id).Concat(content.Where(i => Rows[i].Kind == "object").Select(i => Rows[i].Id)).ToHashSet();
        var operations = content.Select(i => _operations[i - _layout.Rows.Count]).ToArray();
        if (operations.Any(op => op.Needs.Any(id => !available.Contains(id))))
            throw new ArgumentException("Sélectionnez aussi les formes nécessaires à la relation ou au groupe.");
        if (operations.Select(o => o.Identity).Distinct().Count() != operations.Length)
            throw new ArgumentException("Plusieurs lignes ciblent la même création ou le même champ. Sélectionnez-en une seule.");
        var positions = selected.Where(i => i < _layout.Rows.Count).ToArray();
        if (positions.Length > 0) _layout.Apply(repo, view, positions, user);
        foreach (var op in operations) op.Write(user);
        if (content.Length > 0) repo.Log(user, "Contenu draw.io", "vue", view.Id, null, $"{content.Length} changement(s) · {Token}");
        return selected.Length;
    }
}
