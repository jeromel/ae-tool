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
        services.AddSingleton<ImportAll>();
        services.AddSingleton<Preview>();
        services.AddSingleton<ViewExport>();
        return services;
    }
}

/// <summary>Le rapport vu par l'utilisateur n'est plus le dernier : rien n'a été appliqué.</summary>
public sealed class ReportChangedException() : Exception(SourceService.ReportChanged);

/// <summary>Orchestration : lire la source, rapprocher, appliquer. La source n'est jamais modifiée.</summary>
public sealed class SourceService
{
    public const int MaxRecords = 100_000;
    public const string ReportChanged = "Le rapprochement a changé depuis votre lecture : rien n'a été appliqué. Relisez le rapport avant de décider.";
    private readonly Workspace _ws;
    private readonly SourceStore _store;
    private readonly SourceRuns _runs;
    private readonly RestSourceClient _api;
    private readonly object _applyGate = new();

    public SourceService(Workspace ws, SourceStore store, SourceRuns runs, RestSourceClient api)
    { _ws = ws; _store = store; _runs = runs; _api = api; }

    /// <summary>Lit la source : le fichier reçu, ou l'API (une seule page si maxRecords est petit).</summary>
    public async Task<SourceTable> ReadAsync(SourceProfile profile, Stream? file, string? fileName, int maxRecords, CancellationToken ct)
    {
        if (profile.Kind == SourceProfile.KindApi)
            return await _api.FetchAsync(profile.Connection, _store.Secret(profile.Key), maxRecords, ct);
        if (file is null || file.Length == 0) throw new SourceAccessException("Aucun fichier reçu : envoyez le fichier dans le corps de la requête.");
        return TabularReader.Read(file, fileName);
    }

    public async Task<(bool Ok, long? Total, string Message)> TestAsync(SourceProfile profile, CancellationToken ct)
    {
        try
        {
            var total = await _api.ProbeAsync(profile.Connection, _store.Secret(profile.Key), ct);
            return (true, total, total is null ? "Connexion réussie." : $"Connexion réussie : {total} élément(s) disponibles.");
        }
        catch (SourceAccessException e) { return (false, null, e.Message); }
    }

    public async Task<SavedRun> RunAsync(SourceProfile profile, Stream? file, string? fileName, string user, CancellationToken ct)
    {
        var table = await ReadAsync(profile, file, fileName, MaxRecords, ct);
        var set = SourceRecords.From(table.Rows, profile.Mapping);
        // La source est lue hors du verrou. La comparaison et le dépôt du rapport y entrent : ils ne croisent pas une application.
        lock (_applyGate)
        {
            // Des lignes ont pu être ignorées ou rétablies pendant la lecture.
            if (_store.Get(profile.Key) is { } current) profile.IgnoredIds = current.IgnoredIds;
            var report = _ws.Read((repo, _) => Reconciler.Compare(repo, profile, set.Records));
            report.Issues = table.Issues.Concat(set.Issues).ToList();
            if (table.Truncated)
                report.Notes.Add((table.Issues.Any(i => i.Code == RestSourceClient.Unproven) ? "Rien n'établit que la source a été lue en entier" : "Lecture partielle de la source")
                    + " : la liste des objets disparus n'est pas fiable.");
            var run = new SavedRun { MappingVersion = FieldOrigin.Version(profile), Report = report, Records = set.Records, SourceName = fileName, RowsRead = table.Rows.Count, SourceTotal = table.Total, Truncated = table.Truncated };
            _runs.Put(profile.Key, run);
            profile.LastRunAt = DateTime.UtcNow;
            profile.LastRunBy = user;
            Persist(profile);
            return run;
        }
    }

    /// <summary>
    /// Applique les décisions au référentiel (écriture), garde le profil à jour, puis recalcule le rapport, qui change d'identifiant.
    /// Lève <see cref="ReportChangedException"/> si les décisions ne portent pas sur le dernier rapport.
    /// </summary>
    public (ApplyResult Result, SavedRun Run)? Apply(string key, ApplyRequest request, string user)
    {
        lock (_applyGate)
        {
            var profile = _store.Get(key);
            var run = _runs.Get(key);
            if (profile is null || run is null) return null;
            // Une lecture achevée après une modification du profil ne peut pas appliquer les nouvelles règles.
            if (run.MappingVersion != null && run.MappingVersion != FieldOrigin.Version(profile)) return null;
            if (run.Token != request.ReportToken) throw new ReportChangedException();
            var result = _ws.Write(repo => Reconciler.Apply(repo, profile, run.Report, run.Records, request, user));
            _store.Save(profile);
            var report = _ws.Read((repo, _) => Reconciler.Compare(repo, profile, run.Records));
            report.Issues = run.Report.Issues;
            report.Notes = run.Report.Notes;
            var updated = new SavedRun
            {
                MappingVersion = FieldOrigin.Version(profile), Report = report, Records = run.Records, SourceName = run.SourceName, RowsRead = run.RowsRead,
                SourceTotal = run.SourceTotal, Truncated = run.Truncated,
            };
            _runs.Put(key, updated);
            return (result, updated);
        }
    }

    // Le profil peut avoir été modifié (PUT) pendant la lecture : on ne réécrit que la date et l'auteur du dernier rapprochement.
    private void Persist(SourceProfile read)
    {
        var current = _store.Get(read.Key);
        if (current is null) return;
        current.LastRunAt = read.LastRunAt;
        current.LastRunBy = read.LastRunBy;
        _store.Save(current);
    }
}
