using AeTool.Core;

namespace AeTool.Application.Drawings;

/// <summary>Refus d'une modification de dessin : une règle (<c>Conflict</c> faux) ou un dessin qui a un autre maître.</summary>
public sealed class DrawingRefusedException(string message, bool conflict = false) : Exception(message)
{
    public bool Conflict { get; } = conflict;
}

/// <summary>
/// Dessiner dans l'outil (EF-60, EF-62, EF-65) : créer une vue, y déposer des objets du référentiel, les imbriquer et montrer
/// leurs relations. Le dessin ne crée ni objet ni relation : il montre ceux du référentiel, qui se saisissent par leurs propres
/// commandes. Seules les vues dessinées ici se modifient ; Archi, draw.io et les parcours restent maîtres des leurs.
/// </summary>
public static class EditDrawing
{
    public const string SourceTag = Diagram.DrawnHere;
    public const int MaxName = 200, MaxNodes = 1000, MaxLinks = 2000, MaxDepth = 8;
    private const int W = 180, H = 60, Gap = 30, PerRow = 6, Grid = 10, Side = 20, Top = 40, Limit = 100000, MaxSize = 20000;

    public static bool IsEditable(Diagram d) => !d.Archived && d.Source == SourceTag;

    public static Diagram Create(Repository repo, string? name, string user)
    {
        var clean = Named(name);
        if (repo.ActiveDiagrams.Any(x => Text.Key(x.Name) == Text.Key(clean))) throw new DrawingRefusedException($"Une vue s'appelle déjà « {clean} ».");
        var d = new Diagram { Id = NewId(), Name = clean, Source = SourceTag };
        repo.Diagrams[d.Id] = d;
        repo.Log(user, "Vue créée", "vue", d.Id, null, $"« {d.Name} »");
        return d;
    }

    public static Diagram? Rename(Repository repo, string id, string? name, string user)
    {
        if (Open(repo, id) is not { } d) return null;
        var clean = Named(name);
        if (clean == d.Name) return d;
        if (repo.ActiveDiagrams.Any(x => x.Id != id && Text.Key(x.Name) == Text.Key(clean))) throw new DrawingRefusedException($"Une vue s'appelle déjà « {clean} ».");
        repo.Log(user, "Vue renommée", "vue", d.Id, new[] { new FieldChange("Nom", d.Name, clean) }, $"« {clean} »");
        d.Name = clean;
        return d;
    }

    /// <summary>Archive la vue : ses objets et leurs relations restent dans le référentiel.</summary>
    public static Diagram? Archive(Repository repo, string id, string user)
    {
        if (Open(repo, id) is not { } d) return null;
        d.Archived = true;
        repo.Log(user, "Vue archivée", "vue", d.Id, null, $"« {d.Name} »");
        return d;
    }

    /// <summary>Dépose un objet, à l'endroit demandé ou à la suite des autres, avec les relations déjà connues si elles sont demandées.</summary>
    public static Diagram? AddObject(Repository repo, string id, string? objectId, int? x, int? y, string? parentId, bool relations, string user)
    {
        if (Open(repo, id) is not { } d) return null;
        if (objectId is null || !repo.Objects.TryGetValue(objectId, out var o) || o.Archived)
            throw new DrawingRefusedException("Cet objet n'existe plus dans le référentiel.");
        if (x is < -Limit or > Limit || y is < -Limit or > Limit) throw new DrawingRefusedException("Position hors limites.");
        var all = d.AllNodes().ToList();
        if (all.Count >= MaxNodes) throw new DrawingRefusedException($"Une vue contient au plus {MaxNodes} éléments.");
        var parent = parentId is null ? null : Node(d, parentId);
        var node = new DiagramNode { Id = NewId(), Kind = "Element", ElementId = o.Id, W = W, H = H };
        if (parent is not null) Deep(d, parent, node);
        var links = relations ? Links(repo, d, node) : new();
        Bounded(d, () =>
        {
            if (parent is not null)
            {
                Inside(parent, node, x, y);
                parent.Children.Add(node);
                Grow(d, parent);
            }
            else
            {
                (node.X, node.Y) = x is { } wx && y is { } wy ? (Snap(wx), Snap(wy)) : Free(d);
                d.Nodes.Add(node);
            }
        }, () => (parent?.Children ?? d.Nodes).Remove(node));
        d.Connections.AddRange(links);
        repo.Log(user, "Objet ajouté à une vue", "vue", d.Id, null, $"« {d.Name} » : {o.Name}");
        return d;
    }

    /// <summary>Retire une forme et ce qu'elle contient ; rien ne change dans le référentiel.</summary>
    public static Diagram? RemoveNode(Repository repo, string id, string nodeId, string user)
    {
        if (Open(repo, id) is not { } d) return null;
        var node = Node(d, nodeId);
        var gone = Under(node).Select(n => n.Id).ToHashSet();
        Siblings(d, node).Remove(node);
        d.Connections.RemoveAll(c => gone.Contains(c.SourceNodeId) || gone.Contains(c.TargetNodeId));
        repo.Log(user, "Objet retiré d'une vue", "vue", d.Id, null, $"« {d.Name} » : {NameOf(repo, node)}{(gone.Count > 1 ? $" et {gone.Count - 1} élément(s) contenu(s)" : "")}");
        return d;
    }

    /// <summary>Range une forme dans une autre, ou la sort (<paramref name="parentId"/> absent). C'est un choix de dessin, pas une relation.</summary>
    public static Diagram? Nest(Repository repo, string id, string nodeId, string? parentId, string user)
    {
        if (Open(repo, id) is not { } d) return null;
        var node = Node(d, nodeId);
        var parent = parentId is null ? null : Node(d, parentId);
        if (parent is not null && Under(node).Contains(parent)) throw new DrawingRefusedException("Une forme ne se range pas dans ce qu'elle contient.");
        var from = Siblings(d, node);
        var to = parent?.Children ?? d.Nodes;
        if (ReferenceEquals(from, to)) return d;
        if (parent is not null) Deep(d, parent, node);
        var rank = from.IndexOf(node);
        Bounded(d, () =>
        {
            from.Remove(node);
            if (parent is not null) Inside(parent, node, null, null);
            else { var (fx, fy) = Free(d); Shift(node, fx - node.X, fy - node.Y); }
            to.Add(node);
            if (parent is not null) Grow(d, parent);
        }, () => { to.Remove(node); from.Insert(rank, node); });
        repo.Log(user, "Vue réorganisée", "vue", d.Id, null, $"« {d.Name} » : {NameOf(repo, node)} {(parent is null ? "sorti de son cadre" : "rangé dans " + NameOf(repo, parent))}");
        return d;
    }

    /// <summary>Montre une relation du référentiel entre deux formes qui en sont les extrémités.</summary>
    public static Diagram? ShowRelation(Repository repo, string id, string? relationshipId, string? sourceNodeId, string? targetNodeId, string user)
    {
        if (Open(repo, id) is not { } d) return null;
        var source = Node(d, sourceNodeId ?? "");
        var target = Node(d, targetNodeId ?? "");
        var r = repo.ActiveRelationships.FirstOrDefault(x => x.Id == relationshipId);
        if (r is null) throw new DrawingRefusedException("Cette relation n'existe plus dans le référentiel.");
        if (r.SourceId != source.ElementId || r.TargetId != target.ElementId) throw new DrawingRefusedException("Cette relation ne relie pas ces deux objets dans ce sens.");
        if (d.Connections.Any(c => c.RelationshipId == r.Id && c.SourceNodeId == source.Id && c.TargetNodeId == target.Id)) return d;
        if (d.Connections.Count >= MaxLinks) throw new DrawingRefusedException($"Une vue montre au plus {MaxLinks} liens.");
        d.Connections.Add(new DiagramConnection { Id = NewId(), RelationshipId = r.Id, SourceNodeId = source.Id, TargetNodeId = target.Id });
        repo.Log(user, "Relation montrée dans une vue", "vue", d.Id, null, $"« {d.Name} » : {NameOf(repo, source)} → {NameOf(repo, target)}");
        return d;
    }

    /// <summary>Retire un lien du dessin ; la relation reste dans le référentiel.</summary>
    public static Diagram? HideRelation(Repository repo, string id, string connectionId, string user)
    {
        if (Open(repo, id) is not { } d) return null;
        if (d.Connections.RemoveAll(c => c.Id == connectionId) == 0) throw new DrawingRefusedException("Ce lien n'est plus dans la vue.", true);
        repo.Log(user, "Relation retirée d'une vue", "vue", d.Id, null, $"« {d.Name} »");
        return d;
    }

    /// <summary>Une vue dessinée ici n'a pas de « disposition d'origine » ailleurs : ses positions sont celles du dessin.</summary>
    public static void Place(Diagram d, IReadOnlyDictionary<string, Box> boxes)
    {
        foreach (var n in d.AllNodes())
            if (boxes.TryGetValue(n.Id, out var b)) (n.X, n.Y, n.W, n.H) = (b.X, b.Y, b.W, b.H);
    }

    private static Diagram? Open(Repository repo, string id)
    {
        if (!repo.Diagrams.TryGetValue(id, out var d) || d.Archived) return null;
        if (IsEditable(d)) return d;
        throw new DrawingRefusedException(d.Source switch
        {
            "archi" => "Le contenu de cette vue vient d'Archi : il se modifie dans Archi. Ici, seule la disposition change.",
            "drawio" => "Le contenu de cette vue vient de draw.io : il se modifie dans draw.io. Ici, seule la disposition change.",
            _ => "Le contenu de cette vue est calculé par l'outil. Ici, seule la disposition change.",
        }, true);
    }

    private static string Named(string? name)
    {
        var clean = (name ?? "").Trim();
        if (clean.Length == 0) throw new DrawingRefusedException("Donnez un nom à la vue.");
        if (clean.Length > MaxName || clean.Any(char.IsControl) || !Writable(clean)) throw new DrawingRefusedException($"Le nom tient sur une ligne de {MaxName} caractères au plus.");
        return clean;
    }

    /// <summary>Un caractère que le XML n'accepte pas rendrait impossible l'export vers Archi de tout le référentiel.</summary>
    private static bool Writable(string text)
    {
        try { System.Xml.XmlConvert.VerifyXmlChars(text); return true; }
        catch (System.Xml.XmlException) { return false; }
    }

    /// <summary>Un dessin trop imbriqué ne se lit plus, et le fichier du référentiel a lui-même une profondeur limitée.</summary>
    private static void Deep(Diagram d, DiagramNode parent, DiagramNode node)
    {
        static int Height(DiagramNode n) => 1 + (n.Children.Count == 0 ? 0 : n.Children.Max(Height));
        var above = d.AllNodes().Count(n => Under(n).Contains(parent));
        if (above + Height(node) > MaxDepth) throw new DrawingRefusedException($"Une vue imbrique au plus {MaxDepth} niveaux.");
    }

    /// <summary>Applique un geste ; s'il sort des limites du dessin, remet chaque forme où elle était et le refuse.</summary>
    private static void Bounded(Diagram d, Action change, Action undo)
    {
        var before = d.AllNodes().Select(n => (Node: n, n.X, n.Y, n.W, n.H)).ToList();
        change();
        if (d.AllNodes().All(n => n.W <= MaxSize && n.H <= MaxSize && n.X is >= -Limit and <= Limit && n.Y is >= -Limit and <= Limit)) return;
        undo();
        foreach (var b in before) (b.Node.X, b.Node.Y, b.Node.W, b.Node.H) = (b.X, b.Y, b.W, b.H);
        throw new DrawingRefusedException("Il n'y a plus la place dans ce dessin. Réduisez un cadre ou créez une autre vue.");
    }

    private static List<DiagramConnection> Links(Repository repo, Diagram d, DiagramNode node)
    {
        var links = new List<DiagramConnection>();
        var others = d.AllNodes().Where(n => n != node && n.ElementId is not null).ToList();
        foreach (var r in repo.ActiveRelationships.Where(r => r.SourceId != r.TargetId && (r.SourceId == node.ElementId || r.TargetId == node.ElementId)).ToList())
            foreach (var other in others)
            {
                var (s, t) = r.SourceId == node.ElementId ? (node, other) : (other, node);
                if (r.SourceId != s.ElementId || r.TargetId != t.ElementId) continue;
                if (d.Connections.Count + links.Count >= MaxLinks) throw new DrawingRefusedException($"Une vue montre au plus {MaxLinks} liens. Ajoutez l'objet sans ses relations.");
                links.Add(new DiagramConnection { Id = NewId(), RelationshipId = r.Id, SourceNodeId = s.Id, TargetNodeId = t.Id });
            }
        return links;
    }

    private static DiagramNode Node(Diagram d, string nodeId) =>
        d.AllNodes().FirstOrDefault(n => n.Id == nodeId) ?? throw new DrawingRefusedException("Cette forme n'est plus dans la vue. Rechargez-la.", true);

    private static List<DiagramNode> Siblings(Diagram d, DiagramNode node) =>
        d.AllNodes().FirstOrDefault(p => p.Children.Contains(node))?.Children ?? d.Nodes;

    private static IEnumerable<DiagramNode> Under(DiagramNode n) => n.Children.SelectMany(Under).Prepend(n);

    private static void Shift(DiagramNode n, int dx, int dy)
    {
        foreach (var x in Under(n)) (x.X, x.Y) = (x.X + dx, x.Y + dy);
    }

    /// <summary>Place dans le cadre : au point demandé s'il y tient, sinon sous ce qu'il contient déjà.</summary>
    private static void Inside(DiagramNode parent, DiagramNode node, int? x, int? y)
    {
        var left = parent.X + Side;
        var top = parent.Children.Count == 0 ? parent.Y + Top : parent.Children.Max(c => c.Y + c.H) + Side;
        var tx = x is { } px ? Math.Clamp(Snap(px), left, Math.Max(left, parent.X + parent.W)) : left;
        var ty = y is { } py ? Math.Clamp(Snap(py), parent.Y + Top, Math.Max(parent.Y + Top, parent.Y + parent.H)) : top;
        Shift(node, tx - node.X, ty - node.Y);
    }

    /// <summary>Chaque cadre s'agrandit pour contenir ses formes, du plus proche au plus haut.</summary>
    private static void Grow(Diagram d, DiagramNode? frame)
    {
        for (; frame is not null; frame = d.AllNodes().FirstOrDefault(p => p.Children.Contains(frame)))
        {
            frame.W = Math.Max(frame.W, frame.Children.Max(c => c.X + c.W) + Side - frame.X);
            frame.H = Math.Max(frame.H, frame.Children.Max(c => c.Y + c.H) + Side - frame.Y);
        }
    }

    /// <summary>Première case libre d'une grille de six colonnes.</summary>
    private static (int X, int Y) Free(Diagram d)
    {
        for (var i = 0; ; i++)
        {
            var (x, y) = (Gap + i % PerRow * (W + Gap * 2), Gap + i / PerRow * (H + Gap * 2));
            if (!d.Nodes.Any(n => x < n.X + n.W + Gap / 2 && n.X < x + W + Gap / 2 && y < n.Y + n.H + Gap / 2 && n.Y < y + H + Gap / 2)) return (x, y);
        }
    }

    private static int Snap(int v) => (int)Math.Round(v / (double)Grid) * Grid;
    private static string NameOf(Repository repo, DiagramNode n) => repo.Objects.GetValueOrDefault(n.ElementId ?? "")?.Name ?? n.Label ?? "(sans nom)";
    private static string NewId() => "id-" + Guid.NewGuid().ToString("N");
}
