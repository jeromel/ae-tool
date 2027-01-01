using AeTool.Application.Sources;
using AeTool.Api.Sources;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public static class CmdbExportEndpoints
{
    // Le middleware de projection ignore les sources. Refuser aussi le paramètre explicite.
    private static bool Restricted(HttpRequest req) => ScopeContext.View != null
        || ProjectionContext.Current != null || req.Query["etat"].ToString().Length != 0;

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/{key}/export-options", (string key, SourceStore store, Workspace ws, HttpRequest req) =>
        {
            if (Restricted(req)) return Results.StatusCode(403);
            if (store.Get(key) is not { } profile) return Results.NotFound();
            return ws.Read<IResult>((repo, analyzer) => Results.Ok(CmdbExport.Options(repo, analyzer, profile)));
        });
        group.MapPost("/{key}/export-preview", (string key, ExportRequest input, SourceStore store, Workspace ws, HttpRequest req)
            => Run(key, input, store, ws, req, false));
        group.MapPost("/{key}/export.csv", (string key, ExportRequest input, SourceStore store, Workspace ws, HttpRequest req)
            => Run(key, input, store, ws, req, true));
    }

    private static IResult Run(string key, ExportRequest input, SourceStore store, Workspace ws, HttpRequest req, bool download)
    {
        if (Restricted(req)) return Results.StatusCode(403);
        if (store.Snapshot(key) is not { } snapshot) return Results.NotFound();
        var profile = snapshot.Profile;
        try
        {
            if (!download) return ws.Read<IResult>((repo, _) =>
            {
                var batch = CmdbExport.Prepare(repo, profile, input, snapshot.ProfileRevision);
                return Results.Ok(new { profile.Label, batch.Headers, rows = batch.Rows.Take(20), total = batch.Rows.Count, batch.Warnings, batch.Token });
            });
            // Même ordre de verrous que la mise à jour des sources. Aucune attente réseau.
            return store.IfCurrent<IResult>(key, snapshot.Revision, () => ws.Write<IResult>(repo =>
            {
                var batch = CmdbExport.Prepare(repo, profile, input, snapshot.ProfileRevision);
                if (batch.Token != input.Token) return Results.Conflict(new { error = "Actualisez l’aperçu avant de télécharger." });
                if (batch.Rows.Count == 0) return Results.BadRequest(new { error = "Aucun objet à exporter." });
                var bytes = CsvCell.File(batch.Rows.Prepend(batch.Headers));
                repo.Log(User(req), "Export CSV CMDB", null,
                    $"{key} {FieldOrigin.Version(profile)} · {input.Mode} {input.ProjectId} {input.ScenarioId} {input.StepId} · {batch.Rows.Count} objets · {batch.Headers.Length} colonnes · {batch.Token}");
                return Results.File(bytes, "text/csv; charset=utf-8", $"cmdb-{key}.csv");
            }), Results.Conflict(new { error = "Le profil a changé. Actualisez l’aperçu." }));
        }
        catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
    }
}
