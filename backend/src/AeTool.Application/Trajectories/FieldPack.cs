using AeTool.Core;

namespace AeTool.Application.Trajectories;

public sealed class FieldPack
{
    public int Version { get; set; } = 2;
    public string ProjectId { get; set; } = "";
    public string Project { get; set; } = "";
    public string ScenarioId { get; set; } = "";
    public string Scenario { get; set; } = "";
    public string StepId { get; set; } = "";
    public string Step { get; set; } = "";
    public List<FieldObject> Objects { get; set; } = new();
    public List<FieldRelation> Relations { get; set; } = new();
    public List<FieldView> Views { get; set; } = new();
    public List<FieldStep> Steps { get; set; } = new();
    public List<FieldType> ObjectTypes { get; set; } = new();
    public List<FieldType> RelationTypes { get; set; } = new();
    public List<FieldProperty> Properties { get; set; } = new();
}

public sealed class FieldObject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string TypeKey { get; set; } = "";
    public string? Documentation { get; set; }
    public List<PropertyValue> Properties { get; set; } = new();
    public bool Envisioned { get; set; }
    public bool Added { get; set; }
    public bool Removed { get; set; }
}

public sealed class FieldRelation
{
    public string Id { get; set; } = "";
    public string TypeKey { get; set; } = "";
    public string SourceId { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string? Name { get; set; }
    public string? Documentation { get; set; }
    public List<PropertyValue> Properties { get; set; } = new();
    public bool Added { get; set; }
    public bool Removed { get; set; }
}

public sealed class FieldView
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Documentation { get; set; }
    public List<FieldNode> Nodes { get; set; } = new();
    public List<FieldConnection> Connections { get; set; } = new();
}

public sealed class FieldNode
{
    public string Id { get; set; } = "";
    public string? ElementId { get; set; }
    public string Kind { get; set; } = "Element";
    public string? Label { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    public bool Added { get; set; }
    public bool Removed { get; set; }
}

public sealed class FieldConnection
{
    public string Id { get; set; } = "";
    public string? RelationshipId { get; set; }
    public string SourceNodeId { get; set; } = "";
    public string TargetNodeId { get; set; } = "";
    public string? Label { get; set; }
    public List<Point> Bendpoints { get; set; } = new();
    public bool Added { get; set; }
    public bool Removed { get; set; }
}

public sealed class FieldStep
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Order { get; set; }
    public string? Date { get; set; }
    public string? Description { get; set; }
    public bool Editable { get; set; }
    public List<FieldNote> Notes { get; set; } = new();
}

public sealed class FieldNote
{
    public string ChangeId { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Note { get; set; }
}

public sealed class FieldType
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public List<string> PropertyKeys { get; set; } = new();
}

public sealed class FieldProperty
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string DataType { get; set; } = PropertyTypes.Text;
    public List<string> AllowedValues { get; set; } = new();
}

/// <summary>Capture bornée du SI projeté : éléments touchés, voisins directs et vues qui les montrent.</summary>
public static class FieldPackCapture
{
    public static FieldPack Capture(Repository repo, string id, string stepId, FieldPack? previous, ViewFilter? filter)
    {
        var scenario = repo.Scenarios[id];
        var step = scenario.Steps.First(x => x.Id == stepId);
        var projected = Projection.Build(repo, id, stepId);
        var source = filter is null ? projected.Repo : ReadScope.Project(projected.Repo, filter);
        var previousObjects = previous?.Objects.Select(x => x.Id).ToHashSet() ?? new();
        var previousRelations = previous?.Relations.Select(x => x.Id).ToHashSet() ?? new();
        var touched = projected.Marks.Keys.Where(k => source.Objects.ContainsKey(k) || source.Relationships.ContainsKey(k)).ToHashSet();
        touched.UnionWith(previousObjects.Where(source.Objects.ContainsKey));
        touched.UnionWith(previousRelations.Where(source.Relationships.ContainsKey));
        var ids = new HashSet<string>(touched);
        var direct = new HashSet<string>();
        foreach (var r in source.Relationships.Values.Where(r => !r.Archived || projected.Marks.ContainsKey(r.Id)))
            if (touched.Contains(r.Id) || touched.Contains(r.SourceId) || touched.Contains(r.TargetId))
            {
                ids.Add(r.Id); ids.Add(r.SourceId); ids.Add(r.TargetId); direct.Add(r.Id);
            }
        // Une relation peut viser une relation : ses propres voisins entrent, sans parcourir tout le graphe.
        foreach (var r in source.Relationships.Values.Where(r => !r.Archived || projected.Marks.ContainsKey(r.Id)))
            if (direct.Contains(r.SourceId) || direct.Contains(r.TargetId))
            {
                ids.Add(r.Id); ids.Add(r.SourceId); ids.Add(r.TargetId);
            }

        var chain = Projection.ScenariosOf(repo, scenario).ToList();
        var envisioned = chain.SelectMany(s => s.Envisioned.Keys).ToHashSet();
        var objects = source.Objects.Values.Where(o => ids.Contains(o.Id) && (!o.Archived || projected.Marks.ContainsKey(o.Id) || previousObjects.Contains(o.Id)))
            .OrderBy(o => o.Name, StringComparer.Ordinal).Select(o => new FieldObject
            {
                Id = o.Id, Name = o.Name, TypeKey = o.TypeKey, Documentation = o.Documentation,
                Properties = o.Properties.Select(p => p.Copy()).ToList(), Envisioned = envisioned.Contains(o.Id), Removed = o.Archived,
            }).ToList();
        var relations = source.Relationships.Values.Where(r => ids.Contains(r.Id) && (!r.Archived || projected.Marks.ContainsKey(r.Id) || previousRelations.Contains(r.Id)))
            .OrderBy(r => r.Name ?? r.Id, StringComparer.Ordinal).Select(r => new FieldRelation
            {
                Id = r.Id, TypeKey = r.TypeKey, SourceId = r.SourceId, TargetId = r.TargetId, Name = r.Name, Documentation = r.Documentation,
                Properties = r.Properties.Select(p => p.Copy()).ToList(), Removed = r.Archived,
            }).ToList();

        var viewMarks = projected.Marks.Keys.Where(k => source.Diagrams.ContainsKey(k)).ToHashSet();
        var viewChanges = Projection.Chain(repo, scenario, step).SelectMany(x => x.Changes).Where(c => c.Target == "vue" && c.View is not null).ToList();
        var changedNodes = viewChanges.GroupBy(c => c.ElementId ?? "").ToDictionary(g => g.Key,
            g => g.SelectMany(c => c.View!.Nodes.Select(n => n.Id).Concat(c.View.RemovedNodeIds)).ToHashSet());
        var changedLinks = viewChanges.GroupBy(c => c.ElementId ?? "").ToDictionary(g => g.Key,
            g => g.SelectMany(c => c.View!.Connections.Select(n => n.Id).Concat(c.View.RemovedConnectionIds)).ToHashSet());
        var previousViews = previous?.Views.ToDictionary(v => v.Id) ?? new();
        var views = new List<FieldView>();
        foreach (var d in source.Diagrams.Values.Where(d => !d.Archived || previousViews.ContainsKey(d.Id)).OrderBy(d => d.Name, StringComparer.Ordinal))
        {
            var nodes = d.AllNodes().ToList();
            var old = previousViews.GetValueOrDefault(d.Id);
            var forced = viewMarks.Contains(d.Id);
            var changedNodeIds = changedNodes.GetValueOrDefault(d.Id) ?? new();
            var changedLinkIds = changedLinks.GetValueOrDefault(d.Id) ?? new();
            var oldNodes = old?.Nodes.Select(n => n.Id).ToHashSet() ?? new();
            var oldLinks = old?.Connections.Select(c => c.Id).ToHashSet() ?? new();
            var links = d.Connections.Where(c => changedLinkIds.Contains(c.Id) || ids.Contains(c.RelationshipId ?? "") || oldLinks.Contains(c.Id)
                || c.SourceNodeId is { } sourceNode && nodes.Any(n => n.Id == sourceNode && ids.Contains(n.ElementId ?? ""))
                || c.TargetNodeId is { } targetNode && nodes.Any(n => n.Id == targetNode && ids.Contains(n.ElementId ?? ""))).ToList();
            var nodeIds = nodes.Where(n => changedNodeIds.Contains(n.Id) || ids.Contains(n.ElementId ?? "") || oldNodes.Contains(n.Id)).Select(n => n.Id).ToHashSet();
            nodeIds.UnionWith(links.SelectMany(c => new[] { c.SourceNodeId, c.TargetNodeId }));
            var keptNodes = nodes.Where(n => nodeIds.Contains(n.Id)).ToList();
            if (keptNodes.Count == 0 && links.Count == 0 && old is null && !forced) continue;
            views.Add(new FieldView
            {
                Id = d.Id, Name = d.Name, Documentation = d.Documentation,
                Nodes = keptNodes.Select(n =>
                {
                    var box = d.Placed(n);
                    return new FieldNode { Id = n.Id, ElementId = n.ElementId, Kind = n.Kind, Label = n.Label, X = box.X, Y = box.Y, W = box.W, H = box.H };
                }).ToList(),
                Connections = links.Select(c => new FieldConnection
                {
                    Id = c.Id, RelationshipId = c.RelationshipId, SourceNodeId = c.SourceNodeId, TargetNodeId = c.TargetNodeId,
                    Label = c.Label, Bendpoints = c.Bendpoints.Select(p => new Point { X = p.X, Y = p.Y }).ToList(),
                }).ToList(),
            });
        }

        var definitions = source.Metamodel.PropertyDefinitions.Where(d => !Removed(source, filter, d.Key)).ToList();
        FieldType Type(string key, string label) => new()
        {
            Key = key, Label = label,
            PropertyKeys = definitions.Where(d => d.AppliesTo.Count == 0 || d.AppliesTo.Contains(key)).Select(d => d.Key).ToList(),
        };
        return new FieldPack
        {
            ProjectId = scenario.ProjectId, Project = repo.Objects.GetValueOrDefault(scenario.ProjectId)?.Name ?? scenario.ProjectId,
            ScenarioId = id, Scenario = scenario.Name, StepId = stepId, Step = step.Name,
            Objects = objects, Relations = relations, Views = views,
            Steps = scenario.Steps.OrderBy(x => x.Order).Select(x => new FieldStep
            {
                Id = x.Id, Name = x.Name, Order = x.Order, Date = x.Date?.ToString("yyyy-MM-dd"), Description = x.Description,
                Editable = x.Status == StepStatus.Planned && x.After is null,
                Notes = x.Changes.Select(c => new FieldNote { ChangeId = c.Id, Label = c.NewName ?? c.Note ?? c.Op, Note = c.Note }).ToList(),
            }).ToList(),
            ObjectTypes = source.Metamodel.ObjectTypes.Where(t => !t.Archived).OrderBy(t => t.Label, StringComparer.Ordinal).Select(t => Type(t.Key, t.Label)).ToList(),
            RelationTypes = source.Metamodel.RelationshipTypes.Where(t => !t.Archived).OrderBy(t => t.Label, StringComparer.Ordinal).Select(t => Type(t.Key, t.Label)).ToList(),
            Properties = definitions.OrderBy(d => d.Label ?? d.Key, StringComparer.Ordinal).Select(d => new FieldProperty
            {
                Key = d.Key, Label = d.Label ?? d.Key, DataType = d.DataType, AllowedValues = d.AllowedValues.ToList(),
            }).ToList(),
        };
    }

    private static bool Removed(Repository source, ViewFilter? filter, string key) =>
        filter is not null && ReadScope.RemovedKeys(source, filter, new[] { key }).Contains(key);
}
