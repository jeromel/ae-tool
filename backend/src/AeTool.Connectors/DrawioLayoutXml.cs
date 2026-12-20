using AeTool.Core;
using System.Text;
using System.Xml.Linq;

namespace AeTool.Connectors;

/// <summary>Une page de mise en page. Les identifiants désignent les occurrences, y compris si un objet apparaît deux fois.</summary>
public static class DrawioLayoutXml
{
    public static (Guid Version, byte[] Xml) Export(Repository repo, Diagram view, string baseline = "")
    {
        var root = new XElement("root", new XElement("mxCell", new XAttribute("id", "0")),
            new XElement("mxCell", new XAttribute("id", "1"), new XAttribute("parent", "0")));
        var ids = new HashSet<string> { "0", "1" };
        void Add(string id, string label, string? reference, XElement cell)
        {
            if (string.IsNullOrWhiteSpace(id) || !ids.Add(id))
                throw new ArgumentException("Deux formes ou liens ont le même identifiant dans cette vue.");
            root.Add(new XElement("object", new XAttribute("id", id), new XAttribute("label", label),
                reference == null ? null : new XAttribute("aeRef", reference), cell));
        }
        void Place(DiagramNode n, string parent, int x, int y)
        {
            var box = view.Placed(n);
            var obj = n.ElementId == null ? null : repo.Objects.GetValueOrDefault(n.ElementId);
            var form = n.Shape switch
            {
                "ellipse" => "ellipse;", "losange" => "rhombus;", "arrondi" => "rounded=1;",
                _ => n.Children.Count > 0 ? "container=1;verticalAlign=top;" : ""
            };
            var fill = n.Style?.Fill?.Hex ?? (n.Children.Count > 0 ? "#f1f5f9" : obj == null ? "#ffffff" : "#dbeafe");
            var line = n.Style?.Line?.Hex ?? "#64748b";
            Add(n.Id, obj?.Name ?? n.Label ?? "", n.ElementId, new XElement("mxCell",
                new XAttribute("vertex", "1"), new XAttribute("parent", parent),
                new XAttribute("style", $"{form}whiteSpace=wrap;html=0;fillColor={fill};strokeColor={line};"),
                new XElement("mxGeometry", new XAttribute("as", "geometry"), new XAttribute("x", (long)box.X - x),
                    new XAttribute("y", (long)box.Y - y), new XAttribute("width", box.W), new XAttribute("height", box.H))));
            foreach (var child in n.Children) Place(child, n.Id, box.X, box.Y);
        }
        foreach (var n in view.Nodes) Place(n, "1", 0, 0);
        foreach (var edge in view.Connections)
        {
            var link = edge.RelationshipId == null ? null : repo.Relationships.GetValueOrDefault(edge.RelationshipId);
            var geometry = new XElement("mxGeometry", new XAttribute("as", "geometry"), new XAttribute("relative", "1"));
            if (edge.Bendpoints.Count > 0)
                geometry.Add(new XElement("Array", new XAttribute("as", "points"), edge.Bendpoints.Select(p =>
                    new XElement("mxPoint", new XAttribute("x", p.X), new XAttribute("y", p.Y)))));
            var style = (edge.Orthogonal ? "edgeStyle=orthogonalEdgeStyle;" : "") + (edge.Dashed ? "dashed=1;" : "")
                + (edge.Head == "aucune" ? "endArrow=none;" : "endArrow=classic;");
            var condition = link?.Properties.FirstOrDefault(p => p.Key == ShippedProperties.Condition)?.Value;
            Add(edge.Id, condition ?? link?.Name ?? edge.Label ?? "", edge.RelationshipId, new XElement("mxCell",
                new XAttribute("edge", "1"), new XAttribute("parent", "1"), new XAttribute("style", style),
                new XAttribute("source", edge.SourceNodeId), new XAttribute("target", edge.TargetNodeId), geometry));
        }
        var version = Guid.ParseExact(StableIds.Of("v", view.Id, view.Name, baseline, root.ToString(SaveOptions.DisableFormatting))[2..], "N");
        var doc = new XElement("mxfile", new XElement("diagram", new XAttribute("id", version.ToString("N")),
            new XAttribute("name", view.Name), new XElement("mxGraphModel", root)));
        return (version, Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting)));
    }

    public static DrawioPage Read(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) throw new ArgumentException("Choisissez le dessin de retour.");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var pages = DrawioReader.Read(stream);
        if (pages.Count != 1 || !Guid.TryParseExact(pages[0].Id, "N", out _))
            throw new ArgumentException("Une seule page exportée par AE Tool est attendue. Gardez son identifiant initial.");
        return pages[0];
    }
}
