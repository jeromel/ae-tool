using AeTool.Api.Sources;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

/// <summary>« Tout importer » (029 §5) : la liste des sources par fichier, le lancement dans l'ordre, le compte rendu.</summary>
public static class ImportAllEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/import/tout");

        g.MapGet("/sources", (ImportAll all, SourceStore sources) => new
        {
            // Le chemin est lu par l'exécutable : sur le poste (exe portable) c'est un chemin du poste ; sinon, du serveur.
            portable = Portable.Current,
            machine = Environment.MachineName,
            natures = ImportAll.Natures.Select(n => new { key = n, label = ImportAll.NatureLabel(n) }),
            sources = sources.List().Select(p => new { p.Key, p.Label, p.Kind }),
            entries = all.List().Select(e => new { e.Nature, e.Path, e.SourceKey, e.Included, exists = e.Path.Length == 0 || (all.Refused(e.Nature, e.Path) is null && File.Exists(e.Path)) }),
        });

        g.MapPut("/sources", (List<ImportAllEntry> entries, ImportAll all, Workspace ws, HttpRequest req) =>
        {
            if (all.Put(entries) is { } error) return Results.BadRequest(new { error });
            ws.Write(repo => { repo.Log(User(req), "Sources de « Tout importer » modifiées", null, $"{entries.Count} source(s), {entries.Count(e => e.Included)} incluse(s)"); return 0; });
            return Results.NoContent();
        });

        g.MapPost("", async (ImportAll all, HttpRequest req, CancellationToken ct) =>
        {
            if (!all.List().Any(e => e.Included)) return Results.BadRequest(new { error = "Aucune source incluse : réglez la liste sur l'écran Sources." });
            return await all.RunAsync(User(req), ct) is { } run ? Results.Ok(run)
                : Results.Conflict(new { error = "« Tout importer » est déjà en cours." });
        });

        g.MapGet("", (ImportAll all) => all.Last is { } run ? Results.Ok(run) : Results.NoContent());

        // Le fichier d'une ligne, pour rouvrir ses cas « à décider » dans l'écran d'import du catalogue ou de draw.io.
        g.MapGet("/fichier/{index:int}", (int index, string? reprise, ImportAll all, HttpResponse response) =>
        {
            response.Headers.CacheControl = "no-store";
            var (bytes, name, error, stale) = all.ReadFile(index, reprise);
            if (stale) return Results.Conflict(new { error });
            return bytes is null ? Results.NotFound(new { error }) : Results.File(bytes, "application/octet-stream", name);
        });
    }
}
