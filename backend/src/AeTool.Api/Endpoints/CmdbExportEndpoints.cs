using AeTool.Application.Sources;
using AeTool.Api.Sources;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public static class CmdbExportEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/{key}/export-options", (string key, SourceStore store, Workspace ws) =>
        {
            if (ScopeContext.View != null || ProjectionContext.Current != null) return Results.StatusCode(403);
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
        if (ScopeContext.View != null || ProjectionContext.Current != null) return Results.StatusCode(403);
        if (store.Get(key) is not { } profile) return Results.NotFound();
        try
        {
            if (!download) return ws.Read<IResult>((repo, _) =>
            {
                var batch = CmdbExport.Prepare(repo, profile, input);
                return Results.Ok(new { batch.Headers, rows = batch.Rows.Take(20), total = batch.Rows.Count, batch.Warnings, batch.Token });
            });
            return ws.Write<IResult>(repo =>
            {
                var batch = CmdbExport.Prepare(repo, profile, input);
                if (batch.Token != input.Token) return Results.Conflict(new { error = "Actualisez l’aperçu avant de télécharger." });
                if (batch.Rows.Count == 0) return Results.BadRequest(new { error = "Aucun objet à exporter." });
                var bytes = CsvCell.File(batch.Rows.Prepend(batch.Headers));
                repo.Log(User(req), "Export CSV CMDB", null,
                    $"{key} {FieldOrigin.Version(profile)} · {input.Mode} {input.ProjectId} {input.ScenarioId} {input.StepId} · {batch.Rows.Count} objets · {batch.Headers.Length} colonnes · {batch.Token}");
                return Results.File(bytes, "text/csv; charset=utf-8", $"cmdb-{key}.csv");
            });
        }
        catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
    }
}
