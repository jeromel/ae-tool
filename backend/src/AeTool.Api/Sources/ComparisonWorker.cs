using System.Security.Cryptography;
using System.Text;
using AeTool.Application.Sources;
using AeTool.Connectors;
using AeTool.Core;

namespace AeTool.Api.Sources;

public sealed record ScheduleInput(string Cadence, bool Dedicated = false, bool Resume = false);
public sealed record ScheduleView(string Key, string Label, string Cadence, bool Suspended,
    DateTimeOffset? NextDueAt, DateTimeOffset? LastRunAt, string Message);

/// <summary>039. Aucun secret, identifiant de compte ou texte de la source dans les états rendus.</summary>
public sealed class ComparisonWorker(SourceStore profiles, ComparisonScheduleStore schedules,
    SourceService service, SourceRuns runs, Workspace workspace, TimeProvider clock, ILogger<ComparisonWorker> log) : BackgroundService
{
    private DateTimeOffset _nextCleanup;
    private readonly SemaphoreSlim _single = new(1, 1);

    // Les jetons porteurs ne permettent pas de connaître le compte : suspension commune à cette origine.
    internal static string Scope(SourceProfile p)
    {
        var bearer = string.Equals(p.Connection.GetValueOrDefault("authMode")?.Trim(), "bearer", StringComparison.OrdinalIgnoreCase);
        var account = bearer ? "bearer" : "basic:" + p.Connection.GetValueOrDefault("login")?.Trim();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(SourceStore.Origin(p) + "\n" + account)));
    }

    private static string Message(ComparisonDetail? detail) => detail switch
    {
        ComparisonDetail.Updated => "Nouveau rapport à consulter",
        ComparisonDetail.Unchanged => "Rapport inchangé",
        ComparisonDetail.NoChanges => "Aucun écart",
        ComparisonDetail.Empty => "Source vide, à vérifier",
        ComparisonDetail.Incomplete => "Lecture incomplète, à vérifier",
        ComparisonDetail.Limit => "Plafond de lecture atteint, à vérifier",
        ComparisonDetail.AccessDenied => "Accès refusé",
        ComparisonDetail.InvalidSettings => "Configuration à vérifier",
        ComparisonDetail.Transient => "Échec de lecture",
        ComparisonDetail.Superseded => "Lecture dépassée, rapport conservé",
        _ => "Aucun passage"
    };

    private static ScheduleView View(SourceProfile p, ComparisonScheduleState state)
    {
        var s = state.Sources.GetValueOrDefault(p.Key);
        var enabled = s is { Cadence: not ComparisonCadence.Disabled };
        var stopped = enabled && state.Suspensions.ContainsKey(s!.AccountScope);
        return new(p.Key, p.Label, (s?.Cadence ?? ComparisonCadence.Disabled).ToString().ToLowerInvariant(),
            stopped, enabled && !stopped ? s!.NextDueAt : null, s?.LastRunAt, Message(s?.Detail));
    }

    public ScheduleView[] List(bool activeOnly)
    {
        var state = schedules.Read();
        return profiles.List().Where(p => p.Kind == SourceProfile.KindApi).Select(p => View(p, state))
            .Where(s => !activeOnly || s.Cadence != "disabled").ToArray();
    }

    public IResult Configure(string key, ScheduleInput input)
    {
        if (profiles.Snapshot(key) is not { } snapshot || snapshot.Profile.Kind != SourceProfile.KindApi)
            return Results.NotFound();
        var p = snapshot.Profile;
        var cadence = input.Cadence switch { "weekly" => ComparisonCadence.Weekly, "daily" => ComparisonCadence.Daily,
            "disabled" => ComparisonCadence.Disabled, _ => (ComparisonCadence?)null };
        if (cadence is null || input.Resume && cadence == ComparisonCadence.Disabled)
            return Results.BadRequest(new { error = "Fréquence invalide." });
        if (cadence != ComparisonCadence.Disabled && (!input.Dedicated || !profiles.HasSecret(key)))
            return Results.BadRequest(new { error = "Enregistrez le secret et confirmez le compte de lecture dédié." });
        return profiles.IfCurrent<IResult>(key, snapshot.Revision, () =>
        {
            var next = schedules.Update(state =>
            {
                var configured = ComparisonSchedule.Configure(state, key, p.Kind, Scope(p), cadence.Value, clock.GetUtcNow());
                return input.Resume ? ComparisonSchedule.Resume(configured, key) : configured;
            });
            return Results.Ok(View(p, next));
        }, Results.Conflict());
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunDueAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception) { log.LogError("État des comparaisons indisponible."); }
            await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
        }
    }

    public async Task RunDueAsync(CancellationToken ct)
    {
        if (workspace.ReadOnly || !await _single.WaitAsync(0, ct)) return;
        try
        {
            var state = schedules.Read();
            if (_nextCleanup <= clock.GetUtcNow())
            {
                foreach (var key in state.Sources.Keys.Where(SourceValidator.IsValidKey))
                {
                    ct.ThrowIfCancellationRequested();
                    try { runs.Expire(key); }
                    catch (Exception) { log.LogError("Vérification de la conservation impossible."); }
                }
                _nextCleanup = clock.GetUtcNow().AddHours(1);
            }
            foreach (var key in ComparisonSchedule.DueSources(state, clock.GetUtcNow()))
            {
                ct.ThrowIfCancellationRequested();
                try { await RunOneAsync(key, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception) { log.LogError("Passage de comparaison non enregistré."); }
            }
        }
        finally { _single.Release(); }
    }

    private async Task RunOneAsync(string key, CancellationToken ct)
    {
        var initial = schedules.Read();
        var start = clock.GetUtcNow();
        if (!ComparisonSchedule.DueSources(initial, start).Contains(key)) return;
        var expected = initial.Sources[key];
        bool Current(ComparisonScheduleState s) => s.Sources.GetValueOrDefault(key) == expected
            && !s.Suspensions.ContainsKey(expected.AccountScope);
        ComparisonDetail detail;
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(30), clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, ct);
        try
        {
            detail = profiles.Snapshot(key) is { } snapshot && snapshot.Profile.Kind == SourceProfile.KindApi
                && Scope(snapshot.Profile) == expected.AccountScope
                ? await service.CompareOnlyAsync(snapshot.Profile, snapshot.Revision,
                    () => Current(schedules.Read()) && !linked.IsCancellationRequested, linked.Token)
                : ComparisonDetail.InvalidSettings;
        }
        catch (SourceAccessException e)
        {
            detail = e.Failure switch
            {
                SourceFailure.AccessDenied => ComparisonDetail.AccessDenied,
                SourceFailure.InvalidSettings => ComparisonDetail.InvalidSettings,
                SourceFailure.Limit => ComparisonDetail.Limit,
                _ => ComparisonDetail.Transient
            };
        }
        catch (Exception) { detail = ComparisonDetail.Transient; }
        ct.ThrowIfCancellationRequested();
        var outcome = detail switch
        {
            ComparisonDetail.AccessDenied => ComparisonOutcome.AccessDenied,
            ComparisonDetail.InvalidSettings => ComparisonOutcome.InvalidSettings,
            ComparisonDetail.Transient => ComparisonOutcome.TransientFailure,
            ComparisonDetail.Updated or ComparisonDetail.NoChanges or ComparisonDetail.Unchanged => ComparisonOutcome.Succeeded,
            _ => ComparisonOutcome.NeedsReview
        };
        var now = clock.GetUtcNow();
        schedules.Update(state =>
        {
            if (!Current(state)) return state;
            var next = ComparisonSchedule.RecordOutcome(state, key, outcome, now);
            return next with { Sources = next.Sources.SetItem(key, next.Sources[key] with { Detail = detail }) };
        });
        workspace.Append(new JournalEntry { At = now.UtcDateTime, User = "système", Action = "Comparaison planifiée",
            TargetKind = "source", Detail = "Passage terminé" });
    }
}
