using AeTool.Application.Sources;
using AeTool.Connectors;
using AeTool.Core;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AeTool.Api.Sources;

/// <summary>Enregistrement des services des sources externes dans la composition de l'application.</summary>
public static class SourceServices
{
    public static IServiceCollection AddSources(this IServiceCollection services, DataPaths paths, IConfiguration configuration)
    {
        // Décision 019 : destinations permises, réglées dans la configuration du serveur seulement. Une entrée illisible
        // empêche de démarrer ; liste vide = aucune source REST utilisable.
        var destinations = new SourceDestinations(configuration.GetSection(SourceDestinations.ConfigKey).GetChildren()
            .Select(c => c.Value ?? "").Concat(configuration[SourceDestinations.ConfigKey]?.Split(',') ?? []));
        services.AddSingleton(destinations);
        // Le chiffrement des secrets s'appuie sur les clés de l'application (voir KeyStorage).
        services.AddSingleton<SourceStore>();
        services.AddSingleton<ComparisonScheduleStore>();
        services.AddSingleton<SourceRuns>();
        // Pas de redirection suivie : les identifiants ne doivent jamais partir vers un autre serveur que celui configuré.
        // Chaque connexion passe par le contrôle de l'adresse jointe (ConnectCallback).
        // Décision 019, point 4 : MaxResponseContentBufferSize en second rempart de la lecture bornée du client.
        services.AddSingleton(new RestSourceClient(new HttpClient(destinations.CreateHandler())
        { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = RestSourceClient.MaxPageBytes }, destinations));
        services.AddSingleton<SourceService>();
        services.AddSingleton<ComparisonWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<ComparisonWorker>());
        services.AddSingleton<ImportAll>();
        services.AddSingleton<Preview>();
        services.AddSingleton<ViewExport>();
        return services;
    }
}

/// <summary>Le rapport vu par l'utilisateur n'est plus le dernier : rien n'a été appliqué.</summary>
public sealed class ReportChangedException() : Exception(SourceService.ReportChanged);

public sealed class SourceChangedException() : Exception("Le profil de la source a changé. Relancez le rapprochement avant de décider.");

/// <summary>Orchestration : lire la source, rapprocher, appliquer. La source n'est jamais modifiée.</summary>
public sealed class SourceService
{
    public const int MaxRecords = 100_000;
    public const string ReportChanged = "Le rapprochement a changé depuis votre lecture : rien n'a été appliqué. Relisez le rapport avant de décider.";
    private readonly Workspace _ws;
    private readonly SourceStore _store;
    private readonly SourceRuns _runs;
    private readonly RestSourceClient _api;

    public SourceService(Workspace ws, SourceStore store, SourceRuns runs, RestSourceClient api)
    { _ws = ws; _store = store; _runs = runs; _api = api; }

    // Vérifier le profil et prendre son secret en une seule opération avant de sortir du verrou.
    private string? Secret(SourceSnapshot snapshot)
    {
        lock (_store.Gate)
        {
            if (!_store.IsCurrent(snapshot)) throw new SourceChangedException();
            return _store.Secret(snapshot.Profile.Key);
        }
    }

    /// <summary>Lit la source : le fichier reçu, ou l'API (une seule page si maxRecords est petit).</summary>
    internal async Task<SourceTable> ReadAsync(SourceSnapshot snapshot, Stream? file, string? fileName, int maxRecords, CancellationToken ct)
    {
        var profile = snapshot.Profile;
        if (profile.Kind == SourceProfile.KindApi)
            return await _api.FetchAsync(profile.Connection, Secret(snapshot), maxRecords, ct);
        if (file is null || file.Length == 0) throw new SourceAccessException("Aucun fichier reçu : envoyez le fichier dans le corps de la requête.");
        return TabularReader.Read(file, fileName);
    }

    internal async Task<(bool Ok, long? Total, string Message)> TestAsync(SourceSnapshot snapshot, CancellationToken ct)
    {
        try
        {
            var total = await _api.ProbeAsync(snapshot.Profile.Connection, Secret(snapshot), ct);
            return (true, total, total is null ? "Connexion réussie." : $"Connexion réussie : {total} élément(s) disponibles.");
        }
        catch (SourceAccessException e) { return (false, null, e.Message); }
    }

    // Aucun appel à Apply, Write ou Persist ici. Une lecture manuelle terminée entre-temps reste prioritaire.
    internal async Task<ComparisonDetail> CompareOnlyAsync(SourceSnapshot snapshot,
        Func<bool> stillDue, CancellationToken ct)
    {
        var profile = snapshot.Profile;
        var revision = snapshot.Revision;
        var key = profile.Key;
        var before = _store.CurrentReport(key, _runs);
        var secret = _store.IfCurrent(key, revision, () => _store.Secret(key), null);
        if (secret == null || _ws.ReadCurrent((repo, _) => SourceValidator.MappingError(profile.Mapping, repo.Metamodel)) != null)
            return ComparisonDetail.InvalidSettings;
        var table = await _api.FetchAsync(profile.Connection, secret, MaxRecords, ct, maxBytes: 200L * 1024 * 1024);
        if (table.Truncated || table.Issues.Count != 0) return ComparisonDetail.Incomplete;
        if (table.Rows.Count == 0) return ComparisonDetail.Empty;
        var records = SourceRecords.From(table.Rows, profile.Mapping);
        if (records.Issues.Count != 0 || records.Records.Count == 0) return ComparisonDetail.Incomplete;
        ct.ThrowIfCancellationRequested();
        lock (_store.Gate)
        {
            if (!_store.IsCurrent(snapshot)) return ComparisonDetail.Superseded;
            var report = _ws.ReadCurrent((repo, _) => Reconciler.Compare(repo, profile, records.Records));
            var next = new SavedRun { ProfileRevision = snapshot.ProfileRevision, Report = report, Records = records.Records, RowsRead = table.Rows.Count,
                SourceTotal = table.Total, MappingVersion = FieldOrigin.Version(profile) };
            var same = before != null && SourceRuns.Equivalent(before, next);
            ct.ThrowIfCancellationRequested();
            return _store.IfCurrent(key, revision, () =>
            {
                if (!ReferenceEquals(before, _store.CurrentReport(key, _runs)) || !stillDue()) return ComparisonDetail.Superseded;
                if (!same || before!.ConfirmedAt != null)
                    _runs.PutScheduled(key, next, same ? before!.Token : null);
                if (report.Missing.Count == 0 && report.Lines.All(l => l.Status == LineStatus.Ignored ||
                    (l.Status == LineStatus.Linked && l.Differences.Count == 0))) return ComparisonDetail.NoChanges;
                return same ? ComparisonDetail.Unchanged : ComparisonDetail.Updated;
            }, ComparisonDetail.Superseded);
        }
    }

    internal async Task<SavedRun> RunAsync(SourceSnapshot snapshot, Stream? file, string? fileName, string user, CancellationToken ct)
    {
        var profile = snapshot.Profile;
        var table = await ReadAsync(snapshot, file, fileName, MaxRecords, ct);
        var set = SourceRecords.From(table.Rows, profile.Mapping);
        // La source est lue hors du verrou. La comparaison et le dépôt du rapport y entrent : ils ne croisent pas une application.
        lock (_store.Gate)
        {
            // Des lignes ont pu être ignorées ou rétablies pendant la lecture.
            if (!_store.IsCurrent(snapshot)) throw new SourceChangedException();
            profile = _store.Get(profile.Key)!;
            var report = _ws.Read((repo, _) => Reconciler.Compare(repo, profile, set.Records));
            report.Issues = table.Issues.Concat(set.Issues).ToList();
            if (table.Truncated)
                report.Notes.Add((table.Issues.Any(i => i.Code == RestSourceClient.Unproven) ? "Rien n'établit que la source a été lue en entier" : "Lecture partielle de la source")
                    + " : la liste des objets disparus n'est pas fiable.");
            var run = new SavedRun { ProfileRevision = snapshot.ProfileRevision, MappingVersion = FieldOrigin.Version(profile), Report = report, Records = set.Records, SourceName = fileName, RowsRead = table.Rows.Count, SourceTotal = table.Total, Truncated = table.Truncated };
            _runs.Put(profile.Key, run);
            profile.LastRunAt = DateTime.UtcNow;
            profile.LastRunBy = user;
            _store.Save(profile);
            return run;
        }
    }

    /// <summary>
    /// Applique les décisions au référentiel (écriture), garde le profil à jour, puis recalcule le rapport, qui change d'identifiant.
    /// Lève <see cref="ReportChangedException"/> si les décisions ne portent pas sur le dernier rapport.
    /// </summary>
    public (ApplyResult Result, SavedRun Run)? Apply(string key, ApplyRequest request, string user)
    {
        lock (_store.Gate)
        {
            var profile = _store.Get(key);
            if (profile is null) return null;
            var run = _store.CurrentReport(key, _runs);
            if (run is null || run.MappingVersion != FieldOrigin.Version(profile)) throw new SourceChangedException();
            if (run.Token != request.ReportToken) throw new ReportChangedException();
            var result = _ws.Write(repo =>
            {
                using var published = MasterRequest.Importing(repo, string.IsNullOrWhiteSpace(profile.Label) ? profile.Key : profile.Label);
                return Reconciler.Apply(repo, profile, run.Report, run.Records, request, user);
            });
            _store.Save(profile);
            var report = _ws.Read((repo, _) => Reconciler.Compare(repo, profile, run.Records));
            report.Issues = run.Report.Issues;
            report.Notes = run.Report.Notes;
            var updated = new SavedRun
            {
                ProfileRevision = run.ProfileRevision, MappingVersion = FieldOrigin.Version(profile), Report = report, Records = run.Records, SourceName = run.SourceName, RowsRead = run.RowsRead,
                SourceTotal = run.SourceTotal, Truncated = run.Truncated, ConfirmedAt = run.ConfirmedAt,
            };
            _runs.Put(key, updated);
            return (result, updated);
        }
    }
}
