using AeTool.Application.Sources;
using AeTool.Api.Sources;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

/// <summary>Sources externes (CMDB, outil de projets, fichiers) : profils, aperçu, rapprochement, application des décisions.</summary>
public static class SourceEndpoints
{
    public sealed record Simulation(SourceMapping Mapping, List<Dictionary<string, string?>> Rows);

    private const int PreviewRows = 5;
    private const int DefaultTake = 500;
    private const int MaxTake = 2000;

    public static void Map(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/sources");
        CmdbExportEndpoints.Map(g);
        g.MapGet("/schedules/active", (ComparisonWorker worker) => worker.List(activeOnly: true));
        g.MapGet("/{key}/schedule", (string key, ComparisonWorker worker) =>
            worker.List(activeOnly: false).FirstOrDefault(s => s.Key == key) is { } view
                ? Results.Ok(view) : Results.NotFound());
        g.MapPost("/{key}/schedule", (string key, ScheduleInput input, ComparisonWorker worker) =>
            worker.Configure(key, input));

        g.MapGet("", (SourceStore store, SourceRuns runs) =>
        {
            lock (store.Gate)
                return store.List().Select(p => SourceView.Of(p, store.HasSecret(p.Key), store.CurrentReport(p.Key, runs) is not null, withIgnored: false)).ToList();
        });

        g.MapGet("/templates", () => new[]
        {
            new SourceTemplate("Fichier", "Export CSV ou Excel d'une CMDB, d'un outil de gestion de projet ou de tout autre outil.", SourceProfile.FileTemplate()),
            new SourceTemplate("API REST", "CMDB ou autre outil lu par son API REST (JSON paginé), en lecture seule.", SourceProfile.ApiTemplate()),
        });

        g.MapGet("/{key}", (string key, SourceStore store, SourceRuns runs) =>
        {
            lock (store.Gate)
                return store.Get(key) is { } p ? Results.Ok(SourceView.Of(p, store.HasSecret(key), store.CurrentReport(key, runs) is not null, withIgnored: true)) : Results.NotFound();
        });

        g.MapPut("/{key}", (string key, SourceInput input, SourceStore store, SourceRuns runs, Workspace ws, HttpRequest req, SourceDestinations destinations) =>
        {
            lock (store.Gate)
            {
                var existing = store.Get(key);
                var (profile, error) = ws.Read((repo, _) => SourceValidator.Build(key, input, existing, repo.Metamodel));
                if (profile is null) return Results.BadRequest(new { error });
                // Décision 019 : hôte hors de la liste des destinations permises, refusé dès l'enregistrement.
                if (profile.Kind == SourceProfile.KindApi && !destinations.Allows(new Uri(profile.Connection["url"])))
                    return Results.BadRequest(new { error = SourceDestinations.Refused });
                var changedMapping = existing != null && FieldOrigin.Version(existing) != FieldOrigin.Version(profile);
                var cleared = store.Put(profile, input.Secret, out var changed);
                if (changed) runs.Delete(key);
                ws.Write(repo =>
                {
                    if (changedMapping)
                        foreach (var fields in repo.FieldOrigins.Values) FieldOrigin.Deactivate(fields, key);
                    repo.Log(User(req), existing is null ? "Source externe créée" : "Source externe modifiée", null,
                        $"{profile.Label} ({profile.Key})" + (cleared ? " ; secret effacé : l'origine de l'adresse a changé" : ""));
                    return 0;
                });
                return Results.Ok(SourceView.Of(profile, store.HasSecret(key), store.CurrentReport(key, runs) is not null, withIgnored: true)
                    with { Notice = cleared ? SourceStore.SecretClearedNotice : null });
            }
        });

        g.MapDelete("/{key}", (string key, SourceStore store, SourceRuns runs, Workspace ws, HttpRequest req) =>
        {
            lock (store.Gate)
            {
                if (!SourceValidator.IsValidKey(key) || store.Get(key) is not { } profile) return Results.NotFound();
                store.Delete(key);
                runs.Delete(key);
                // Les liens déjà posés sur les objets restent : ils servent si la source est recréée.
                ws.Write(repo =>
                {
                    foreach (var fields in repo.FieldOrigins.Values) FieldOrigin.Deactivate(fields, key);
                    repo.Log(User(req), "Source externe retirée", null, $"{profile.Label} ({profile.Key})");
                    return 0;
                });
                return Results.NoContent();
            }
        });

        g.MapPost("/{key}/test", (string key, SourceStore store, SourceService service, CancellationToken ct) =>
            WithSource(key, store, async snapshot =>
            {
                if (snapshot.Profile.Kind != SourceProfile.KindApi) return Results.BadRequest(new { error = "Le test de connexion ne concerne que les sources lues par API." });
                var (ok, total, message) = await service.TestAsync(snapshot, ct);
                return Results.Ok(new { ok, total, message });
            }));

        g.MapPost("/{key}/simulate", (string key, Simulation input, SourceStore store, Workspace ws) =>
        {
            if (store.Get(key) is null) return Results.NotFound();
            if (input.Mapping == null || input.Rows is not { Count: > 0 and <= PreviewRows } || input.Rows.Any(r => r == null))
                return Results.BadRequest(new { error = "Fournissez un mappage et une à cinq lignes d’aperçu." });
            return ws.Read<IResult>((repo, _) => SourceValidator.MappingError(input.Mapping, repo.Metamodel) is { } error
                ? Results.BadRequest(new { error })
                : Results.Ok(MappingPreview.Simulate(repo.Metamodel, SourceValidator.Clean(input.Mapping), input.Rows)));
        });

        g.MapPost("/{key}/preview", (string key, string? name, SourceStore store, SourceService service, HttpRequest req, CancellationToken ct) =>
            WithSource(key, store, async snapshot =>
            {
                var profile = snapshot.Profile;
                var table = await service.ReadAsync(snapshot, await BodyOrNull(req), name, ReadSize(profile), ct);
                var set = SourceRecords.From(table.Rows, profile.Mapping);
                return Results.Ok(new
                {
                    columns = table.Columns,
                    rows = table.Rows.Take(PreviewRows),
                    rowCount = table.Rows.Count,
                    total = table.Total,
                    truncated = table.Truncated,
                    missingColumns = table.Rows.Count == 0 ? new List<string>() : SourceRecords.MissingColumns(table.Rows, profile.Mapping),
                    issues = table.Issues.Concat(set.Issues).ToList(),
                });
            }));

        g.MapPost("/{key}/run", (string key, string? name, string? status, int? skip, int? take, SourceStore store, SourceService service, HttpRequest req, CancellationToken ct) =>
            WithSource(key, store, async snapshot =>
            {
                var run = await service.RunAsync(snapshot, await BodyOrNull(req), name, User(req), ct);
                return Results.Ok(ReportView(run, status, skip, take));
            }));

        g.MapGet("/{key}/report", (string key, string? status, int? skip, int? take, SourceStore store, SourceRuns runs) =>
            store.CurrentReport(key, runs) is { } run ? Results.Ok(ReportView(run, status, skip, take)) : Results.NotFound(new { error = "Aucun rapprochement n'a encore été lancé pour cette source." }));

        g.MapPost("/{key}/apply", (string key, ApplyRequest request, SourceService service, HttpRequest req) =>
        {
            if (request.Decisions.Any(d => !DecisionAction.All.Contains(d.Action)))
                return Results.BadRequest(new { error = "Action de décision inconnue : lier, creer, ignorer ou delier." });
            if (request.Decisions.Count > 100_000) return Results.BadRequest(new { error = "Trop de décisions dans une même requête." });
            // Sans identifiant, rien ne dit quel rapport a été vu : une page ouverte avant cette règle doit être rechargée.
            if (string.IsNullOrEmpty(request.ReportToken))
                return Results.BadRequest(new { error = "Rapport non précisé : rechargez la page et relisez le rapport avant d'appliquer." });
            try
            {
                return service.Apply(key, request, User(req)) is { } applied
                    ? Results.Ok(new { result = applied.Result, report = ReportView(applied.Run, null, null, null) })
                    : Results.NotFound(new { error = "Source inconnue ou aucun rapprochement lancé : lancez d'abord un rapprochement." });
            }
            catch (SourceChangedException e) { return Results.Conflict(new { error = e.Message }); }
            catch (ReportChangedException e) { return Results.Conflict(new { error = e.Message }); }
        });
    }

    /// <summary>Aperçu : une seule page de l'API suffit.</summary>
    private static int ReadSize(SourceProfile profile) =>
        profile.Kind == SourceProfile.KindApi && int.TryParse(profile.Connection.GetValueOrDefault("pageSize"), out var n) ? Math.Clamp(n, 1, 1000) : 100;

    private static async Task<Stream?> BodyOrNull(HttpRequest req) => req.ContentLength is 0 ? null : await Body(req);

    /// <summary>Retrouve le profil, exécute l'action et traduit les échecs d'accès à la source en 502 sans détail technique.</summary>
    private static async Task<IResult> WithSource(string key, SourceStore store, Func<SourceSnapshot, Task<IResult>> action)
    {
        if (store.Snapshot(key) is not { } snapshot) return Results.NotFound();
        try { return await action(snapshot); }
        catch (SourceChangedException e) { return Results.Conflict(new { error = e.Message }); }
        catch (SourceAccessException e) { return Results.Json(new { error = e.Message }, statusCode: StatusCodes.Status502BadGateway); }
    }

    /// <summary>Rapport et lignes filtrées par statut et paginées : une CMDB peut compter des dizaines de milliers de lignes.</summary>
    private static object ReportView(SavedRun run, string? status, int? skip, int? take)
    {
        var r = run.Report;
        var lines = status is null ? r.Lines : r.Lines.Where(l => l.Status == status).ToList();
        return new
        {
            token = run.Token, profileKey = r.ProfileKey, at = r.At, sourceName = run.SourceName, rowsRead = run.RowsRead, sourceTotal = run.SourceTotal, truncated = run.Truncated,
            counts = r.Counts, linesTotal = lines.Count, lines = lines.Skip(Math.Max(0, skip ?? 0)).Take(Math.Clamp(take ?? DefaultTake, 1, MaxTake)),
            missing = r.Missing, unlinkedCount = r.UnlinkedCount, unlinked = r.Unlinked, issues = r.Issues, notes = r.Notes,
        };
    }
}
