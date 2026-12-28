namespace AeTool.Core;

/// <summary>
/// Une vue à une étape de scénario montre aussi ce que le scénario ajoute (EF-66) : les relations nouvelles entre des objets
/// dessinés, et les objets nouveaux reliés à l'un d'eux, posés sous le dessin. Rien n'est enregistré dans la vue ; hors d'un
/// état projeté, elle est rendue telle quelle.
/// </summary>
public static class ProjectedDrawing
{
    private const int W = 180, H = 60, Gap = 40, PerRow = 6;

    public static Diagram Of(Repository repo, Diagram d)
    {
        if (repo.Projection is not { } marks) return d;
        var drawn = new Dictionary<string, DiagramNode>();
        foreach (var n in d.AllNodes().Where(n => n.ElementId is not null)) drawn.TryAdd(repo.ReplacedBy(n.ElementId!), n);
        var added = repo.ActiveRelationships.Where(r => marks.GetValueOrDefault(r.Id) == ProjectionMarks.Added).ToList();
        var arrivals = added.SelectMany(r => new[] { (Near: r.SourceId, Id: r.TargetId), (Near: r.TargetId, Id: r.SourceId) })
            .Where(x => drawn.ContainsKey(x.Near) && !drawn.ContainsKey(x.Id) && marks.GetValueOrDefault(x.Id) == ProjectionMarks.Added)
            .Select(x => x.Id).Distinct().Where(id => repo.Objects.TryGetValue(id, out var o) && !o.Archived)
            .OrderBy(id => repo.Objects[id].Name, StringComparer.CurrentCulture).ToList();

        var boxes = d.AllNodes().Select(d.Placed).ToList();
        var (left, top) = boxes.Count == 0 ? (0, 0) : (boxes.Min(b => b.X), boxes.Max(b => b.Y + b.H) + Gap);
        var nodes = new List<DiagramNode>(d.Nodes);
        for (var i = 0; i < arrivals.Count; i++)
        {
            var node = new DiagramNode { Id = "ajout-" + arrivals[i], Kind = "Element", ElementId = arrivals[i], X = left + i % PerRow * (W + Gap), Y = top + i / PerRow * (H + Gap), W = W, H = H };
            nodes.Add(node);
            drawn[arrivals[i]] = node;
        }
        var known = d.Connections.Select(c => c.RelationshipId).ToHashSet();
        var links = added.Where(r => !known.Contains(r.Id) && drawn.ContainsKey(r.SourceId) && drawn.ContainsKey(r.TargetId))
            .Select(r => new DiagramConnection { Id = "ajout-" + r.Id, RelationshipId = r.Id, SourceNodeId = drawn[r.SourceId].Id, TargetNodeId = drawn[r.TargetId].Id }).ToList();
        if (arrivals.Count == 0 && links.Count == 0) return d;
        return new Diagram
        {
            Id = d.Id, Name = d.Name, Documentation = d.Documentation, Viewpoint = d.Viewpoint, Properties = d.Properties, Source = d.Source, Archived = d.Archived,
            Nodes = nodes, Connections = d.Connections.Concat(links).ToList(), Layout = d.Layout, LayoutBy = d.LayoutBy, LayoutAt = d.LayoutAt,
        };
    }
}
