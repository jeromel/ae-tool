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
            page.Cells.Where(c => c.Edge).Select(c => new DrawingLine(c.Id, c.Source, c.Target, c.Label)).ToArray());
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
                var (version, xml) = DrawioLayoutXml.Export(repo, view);
                store.Save(owner, repo, xml, version);
                return Results.File(xml, "application/xml", $"disposition-{version:N}.drawio");
            }
            var original = store.Read(owner, repo, Guid.ParseExact(returned.Id, "N"));
            var review = new DrawingLayout(repo, view, Page(DrawioLayoutXml.Read(original)), Page(returned));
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
