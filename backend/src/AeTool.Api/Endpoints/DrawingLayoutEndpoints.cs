using AeTool.Api.Storage;
using AeTool.Application.Qualification;
using AeTool.Connectors;
using AeTool.Core;
using System.Text.Json;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public static class DrawingLayoutEndpoints
{
    public sealed record Input(string Content, string? Token = null, int[]? Indexes = null);

    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/import/qualification/drawing/{id}");
        group.MapPost("/export", (Workspace ws, DrawingExportStore store, string id, HttpRequest req) =>
            Run(ws, store, id, req, null, false));
        group.MapPost("/compare", (Workspace ws, DrawingExportStore store, string id, HttpRequest req, Input input) =>
            Run(ws, store, id, req, input, false));
        group.MapPost("/apply", (Workspace ws, DrawingExportStore store, string id, HttpRequest req, Input input) =>
            Run(ws, store, id, req, input, true));
    }

    private static DrawingPage Page(DrawioPage page)
    {
        static int Round(double value)
        {
            if (!double.IsFinite(value) || Math.Abs(value) > int.MaxValue) throw new ArgumentException("Coordonnée invalide.");
            return (int)Math.Round(value);
        }
        return new(page.Id, page.Cells.Where(c => c.Vertex).Select(c => new DrawingShape(c.Id,
            c.Data.GetValueOrDefault("aeRef"), c.Label, new Box(Round(c.X), Round(c.Y), Round(c.W), Round(c.H)), c.Parent)).ToArray(),
            page.Cells.Where(c => c.Edge).Select(c => new DrawingLine(c.Id, c.Source, c.Target, c.Label, c.Data.GetValueOrDefault("aeRef"))).ToArray());
    }

    private static Dictionary<string,DrawingProposal> Propose(Repository repo, Diagram view, DrawioPage page)
    {
        var cells = page.Cells.ToDictionary(c => c.Id);
        foreach (var cell in page.Cells)
        {
            var parent = cell.Parent;
            for (int depth = 0; parent != null && cells.TryGetValue(parent, out var ancestor); depth++)
            {
                if (depth >= 50) throw new ArgumentException("Imbrication excessive ou groupe circulaire.");
                parent = ancestor.Parent;
            }
        }
        // La copie simplifie les styles. Réutiliser la sémantique des extrémités BPMN déjà qualifiées.
        var bpmn = view.DrawioLinks?.Values.ToHashSet() ?? [];
        var ends = view.Connections.Where(e => e.RelationshipId != null && bpmn.Contains(e.RelationshipId))
            .SelectMany(e => new[] { e.SourceNodeId, e.TargetNodeId }).ToHashSet();
        foreach (var node in view.AllNodes().Where(n => ends.Contains(n.Id)))
        {
            if (node.ElementId == null || !repo.Objects.TryGetValue(node.ElementId, out var obj) ||
                !cells.TryGetValue(node.Id, out var cell) || cell.Data.GetValueOrDefault("aeRef") != obj.Id) continue;
            var kind = repo.Metamodel.ConceptOf(obj.TypeKey) switch
            {
                "BusinessProcess" => "task", "BusinessEvent" => "event",
                "OrJunction" or "AndJunction" => "gateway", "BusinessObject" => "data", _ => null
            };
            if (kind != null) cell.Style["shape"] = "mxgraph.bpmn." + kind;
        }
        var decisions = view.AllNodes().Where(n => n.ElementId != null).ToDictionary(n => page.Id + "/" + n.Id,
            n => new DrawioDecision { Action = DrawioItem.Link, TargetId = n.ElementId });
        var analysis = DrawioImporter.Analyse([page], "retour.drawio", repo, decisions);
        var proposals = new Dictionary<string,DrawingProposal>();
        foreach (var item in analysis.Items)
        {
            var id = item.Key[(page.Id.Length + 1)..];
            if (!cells.TryGetValue(id, out var cell)) continue;
            var fields = cell.Data.Where(p => p.Key.StartsWith("ae.prop.", StringComparison.OrdinalIgnoreCase))
                .ToDictionary(p => p.Key[8..], p => p.Value);
            var type = item.Proposal == DrawioItem.Drawing ? null : item.TypeKey;
            if (item.TargetId is string target)
                type = cell.Vertex ? repo.Objects.GetValueOrDefault(target)?.TypeKey : repo.Relationships.GetValueOrDefault(target)?.TypeKey;
            proposals[id] = new(id, item.Label, type, item.TargetId, item.Concept, cell.Source, cell.Target,
                item.Condition, item.Gateway, item.BpmnKind, item.Reason, fields);
        }
        return proposals;
    }

    private static IResult Run(Workspace ws, DrawingExportStore store, string id, HttpRequest req, Input? input, bool apply)
    {
        if (ScopeContext.View != null || ProjectionContext.Current != null || req.Query.ContainsKey("etat")) return Results.StatusCode(403);
        var user = User(req);
        var owner = JsonSerializer.Serialize(new[] { user, id });
        IResult Review(Repository repo, DrawioPage? returned)
        {
            if (repo.ReadOnly) return Results.StatusCode(403);
            if (!repo.Diagrams.TryGetValue(id, out var view) || view.Archived || view.Source != DrawioImporter.SourceTag)
                return Results.NotFound(new { error = "Vue draw.io active introuvable." });
            if (returned == null)
            {
                var fields = view.AllNodes().Select(n => n.ElementId).OfType<string>().Distinct().Where(repo.Objects.ContainsKey)
                    .ToDictionary(key => key, key => repo.Objects[key].Properties);
                var (version, xml) = DrawioLayoutXml.Export(repo, view, JsonSerializer.Serialize(fields));
                var snapshot = new DrawingBaseline(System.Text.Encoding.UTF8.GetString(xml), fields);
                store.Save(owner, repo, JsonSerializer.SerializeToUtf8Bytes(snapshot), version);
                return Results.File(xml, "application/xml", $"disposition-{version:N}.drawio");
            }
            var original = store.Read(owner, repo, Guid.ParseExact(returned.Id, "N"));
            // Les premières copies de mise en page ne contenaient que le XML.
            var baseline = original.StartsWith('<') ? new DrawingBaseline(original, new()) :
                JsonSerializer.Deserialize<DrawingBaseline>(original) ?? throw new InvalidDataException();
            var review = new DrawingReturn(repo, view, Page(DrawioLayoutXml.Read(baseline.Xml)), Page(returned),
                baseline, Propose(repo, view, returned));
            if (!apply) return Results.Ok(review);
            if (input!.Token != review.Token) return Results.Conflict(new { error = "La vue a changé. Relancez la comparaison." });
            return Results.Ok(new { updated = review.Apply(repo, view, input.Indexes, user) });
        }
        try
        {
            var returned = input == null ? null : DrawioLayoutXml.Read(input.Content);
            return apply ? ws.Write(repo => Review(repo, returned), BackupReasons.DrawioImport)
                : ws.Read((repo, _) => Review(repo, returned));
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or FormatException or System.Xml.XmlException)
        {
            return Results.BadRequest(new { error = e is ArgumentException ? e.Message : "Dessin draw.io illisible ou incomplet." });
        }
    }
}
