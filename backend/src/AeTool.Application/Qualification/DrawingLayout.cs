using System.Text.Json;
using AeTool.Core;

namespace AeTool.Application.Qualification;

public sealed record DrawingShape(string Id, string? Reference, string Label, Box Box, string? Parent);
public sealed record DrawingLine(string Id, string? From, string? To, string Label, string? Reference = null);
public sealed record DrawingPage(string Version, DrawingShape[] Shapes, DrawingLine[] Lines);
public sealed record LayoutChange(string Id, string Name, string Before, string Current, string Incoming, bool Conflict,
    string Kind = "layout", string? Action = null, bool Locked = false, string? Reason = null);

public sealed class DrawingLayout
{
    public List<LayoutChange> Rows { get; } = [];
    public List<string> Warnings { get; } = [];
    public string Token { get; }
    private readonly Dictionary<string, Box> _boxes = new();

    private readonly Dictionary<string, string> _groups = new();

    public DrawingLayout(Repository repo, Diagram view, DrawingPage start, DrawingPage end)
    {
        if (start.Version != end.Version) throw new ArgumentException("Les versions du dessin ne correspondent pas.");
        var original = start.Shapes.ToDictionary(n => n.Id);
        var incoming = end.Shapes.ToDictionary(n => n.Id);
        var current = view.AllNodes().ToDictionary(n => n.Id);
        var parents = current.Values.SelectMany(n => n.Children.Select(child => (child.Id, Parent: n.Id)))
            .ToDictionary(p => p.Id, p => p.Parent);
        var ignored = 0;
        var renamed = 0;

        var missing = original.Keys.Except(incoming.Keys).Count();
        foreach (var (id, first) in original.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!incoming.TryGetValue(id, out var next)) continue;
            if (next.Label != first.Label && first.Reference == null) renamed++;
            if (!current.TryGetValue(id, out var node) || node.ElementId != first.Reference ||
                first.Reference != next.Reference || first.Parent != next.Parent || first.Parent != parents.GetValueOrDefault(id, "1"))
            {
                ignored++;
                continue;
            }
            var now = view.Placed(node);
            var box = next.Box;
            if (box == first.Box || box == now) continue;
            if (box.W is < 8 or > 20000 || box.H is < 8 or > 20000 || box.X is < -100000 or > 100000 || box.Y is < -100000 or > 100000)
                throw new ArgumentException($"Taille ou position hors limites pour « {first.Label} ».");
            var name = node.ElementId != null ? repo.Objects.GetValueOrDefault(node.ElementId)?.Name : node.Label;
            Rows.Add(new(id, string.IsNullOrWhiteSpace(name) ? id : name, Describe(first.Box), Describe(now), Describe(box), now != first.Box));
            _boxes.Add(id, box);
        }
        // Un déplacement du parent change aussi les coordonnées absolues de ses enfants.
        foreach (var (child, parent) in parents)
        {
            if (!_boxes.TryGetValue(parent, out var box)) continue;
            var prior = view.Placed(current[parent]);
            if (prior.X == box.X && prior.Y == box.Y) continue;
            if (!_boxes.ContainsKey(child))
            {
                if (!incoming.TryGetValue(child, out var returned) || returned.Box != view.Placed(current[child]))
                    throw new ArgumentException("Un groupe déplacé contient une forme absente ou non rapprochée. Conservez ses enfants ou réimportez le dessin.");
                continue;
            }
            _groups.Add(child, parent);
        }
        if (_groups.Count > 0) Warnings.Add("Pour déplacer un groupe, cochez ensemble le conteneur et ses formes déplacées.");
        if (missing > 0) Warnings.Add($"{missing} retrait(s) de formes ignorés.");
        if (ignored > 0) Warnings.Add($"{ignored} forme(s) sans correspondance stable ou déplacée(s) vers un autre groupe ignorée(s).");
        if (renamed > 0) Warnings.Add($"{renamed} changement(s) de libellé ignoré(s).");
        var lines = end.Lines.ToDictionary(l => l.Id);
        if (start.Lines.Any(l => !lines.TryGetValue(l.Id, out var r) || r.From != l.From || r.To != l.To))
            Warnings.Add("Vérifiez les liens retirés ou déplacés. Seules les séquences BPMN explicitement proposées peuvent être redirigées.");
        Token = StableIds.Of("layout", view.Id, start.Version, JsonSerializer.Serialize(Rows), JsonSerializer.Serialize(Warnings), JsonSerializer.Serialize(_groups));
    }

    private static string Describe(Box box) => $"({box.X}, {box.Y}) · {box.W} × {box.H}";

    public int Apply(Repository repo, Diagram view, int[]? indexes, string user)
    {
        if (indexes is not { Length: > 0 } || indexes.Any(i => i < 0 || i >= Rows.Count))
            throw new ArgumentException("Sélectionnez les formes à repositionner.");
        var nodes = view.AllNodes().ToDictionary(n => n.Id);
        var selected = indexes.Select(i => Rows[i].Id).ToHashSet();
        foreach (var (child, parent) in _groups)
            if (selected.Contains(child) != selected.Contains(parent))
                throw new ArgumentException($"Sélectionnez ensemble le groupe « {Rows.First(r => r.Id == parent).Name} » et ses formes déplacées.");
        var layout = new Dictionary<string, Box>(view.Layout ?? []);
        foreach (var i in indexes.Distinct())
        {
            var id = Rows[i].Id;
            var n = nodes[id];
            if (_boxes[id] == new Box(n.X, n.Y, n.W, n.H)) layout.Remove(id);
            else layout[id] = _boxes[id];
        }
        view.Layout = layout.Count == 0 ? null : layout;
        view.LayoutBy = view.Layout == null ? null : user;
        view.LayoutAt = view.Layout == null ? null : DateTime.UtcNow;
        var count = indexes.Distinct().Count();
        repo.Log(user, "Retour draw.io", "vue", view.Id, null, $"{count} forme(s) repositionnée(s) · {Token}");
        return count;
    }
}
