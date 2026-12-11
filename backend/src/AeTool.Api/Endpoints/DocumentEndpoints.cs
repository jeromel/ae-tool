using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public sealed record DocumentInput(string? Address, string? Label, bool Exported);
public sealed record DocumentExportInput(string? Address, bool Exported);

/// <summary>
/// Section « Documents » de la fiche (décision 032 §1, forme de Camille) : ajouter un lien, le retirer, cocher « visible
/// dans les vues exportées ». Chaque geste est journalisé et annulable ; il porte sur la propriété « Documents ».
/// </summary>
public static class DocumentEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/objects/{id}/documents", (Workspace ws, string id, DocumentInput input, HttpRequest req) =>
        {
            var address = (input.Address ?? "").Trim();
            var label = (input.Label ?? "").Trim();
            if (address.Length == 0) return Results.BadRequest(new { error = "L'adresse est obligatoire." });
            // « | » sépare le libellé, l'adresse et la case dans la valeur : il décalerait les parties à la relecture.
            if (address.Contains('|') || label.Contains('|')) return Results.BadRequest(new { error = "Le caractère « | » n'est pas accepté dans l'adresse ni dans le libellé." });
            if (DocumentLinks.Problem(address) is { } problem) return Results.BadRequest(new { error = problem[..1].ToUpper() + problem[1..] });
            if (label.Length == 0) return Results.BadRequest(new { error = "Le libellé est obligatoire." });
            return Change(ws, id, req, "Document ajouté", $"« {label} »", links =>
            {
                if (links.Any(l => l.Address == address)) return false;
                links.Add(new DocumentLink(label, address, input.Exported && DocumentLinks.IsWeb(address)));
                return true;
            });
        });

        api.MapPost("/objects/{id}/documents/retrait", (Workspace ws, string id, DocumentExportInput input, HttpRequest req) =>
            Change(ws, id, req, "Document retiré", $"« {input.Address} »", links => links.RemoveAll(l => l.Address == (input.Address ?? "").Trim()) > 0));

        // Un chemin local ou réseau ne se coche pas : il ne sort jamais.
        api.MapPost("/objects/{id}/documents/export", (Workspace ws, string id, DocumentExportInput input, HttpRequest req) =>
            Change(ws, id, req, input.Exported ? "Document visible dans les vues exportées" : "Document retiré des vues exportées", $"« {input.Address} »", links =>
            {
                var i = links.FindIndex(l => l.Address == (input.Address ?? "").Trim());
                if (i < 0 || !links[i].IsWeb || links[i].Exported == input.Exported) return false;
                links[i] = links[i] with { Exported = input.Exported };
                return true;
            }));
    }

    private static IResult Change(Workspace ws, string id, HttpRequest req, string action, string detail, Func<List<DocumentLink>, bool> change)
    {
        var status = ws.WriteUndoable(repo =>
        {
            if (!repo.Objects.TryGetValue(id, out var o) || o.Archived) return 404;
            if (repo.Metamodel.Property(DocumentLinks.Property) is null) ShippedProperties.Apply(repo.Metamodel);
            var links = DocumentLinks.Parse(o.Get(DocumentLinks.Property));
            var before = ChangeSet.Capture(o);
            if (!change(links)) return 204;
            var value = links.Count == 0 ? null : DocumentLinks.Format(links);
            if (value is null) o.Properties.RemoveAll(p => p.Key == DocumentLinks.Property);
            else o.Set(DocumentLinks.Property, value);
            o.UpdatedAt = DateTime.UtcNow;
            o.UpdatedBy = User(req);
            o.ReviewedAt = o.UpdatedAt;
            repo.Log(User(req), action, JournalKinds.Object, id, ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(o)), $"{detail} sur {o.Name}");
            return 200;
        }, s => s == 200, User(req), _ => action, _ => null);
        // Un corps JSON : l'interface lit toute réponse 200 comme du JSON.
        return status switch { 404 => Results.NotFound(), 204 => Results.NoContent(), _ => Results.Ok(new { Message = action + "." }) };
    }
}
