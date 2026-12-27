using System.Collections.Immutable;
using AeTool.Core;

namespace AeTool.Application.Sources;

public enum ComparisonCadence { Disabled, Daily, Weekly }

public enum ComparisonOutcome { Succeeded, NeedsReview, TransientFailure, AccessDenied, InvalidSettings }
public enum ComparisonDetail { Updated, Unchanged, Empty, Incomplete, Limit, AccessDenied, InvalidSettings, Transient, Superseded, NoChanges }

public sealed record ScheduledComparison(ComparisonCadence Cadence, string AccountScope, DateTimeOffset? NextDueAt,
    DateTimeOffset? LastRunAt = null, ComparisonOutcome? LastOutcome = null, int ConsecutiveFailures = 0, ComparisonDetail? Detail = null);

public sealed record ComparisonScheduleState
{
    public static ComparisonScheduleState Empty { get; } = new();
    public ImmutableDictionary<string, ScheduledComparison> Sources { get; init; } = ImmutableDictionary<string, ScheduledComparison>.Empty;
    public ImmutableDictionary<string, ComparisonOutcome> Suspensions { get; init; } = ImmutableDictionary<string, ComparisonOutcome>.Empty;
}

/// <summary>Transitions de planification indépendantes des lectures et du stockage.</summary>
public static class ComparisonSchedule
{
    private const int FailureLimit = 3;

    /// <param name="accountScope">Clé stable, sans secret, commune aux sources de même origine et de même compte.</param>
    public static ComparisonScheduleState Configure(ComparisonScheduleState state, string sourceKey, string sourceKind,
        string accountScope, ComparisonCadence cadence, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        state.Sources.TryGetValue(sourceKey, out var source);
        if (cadence == ComparisonCadence.Disabled)
        {
            if (source is null || source.Cadence == ComparisonCadence.Disabled) return state;
            return state with { Sources = state.Sources.SetItem(sourceKey, source with { Cadence = cadence }) };
        }

        if (sourceKind != SourceProfile.KindApi)
            throw new ArgumentException("Seule une source API peut être planifiée.", nameof(sourceKind));
        ArgumentException.ThrowIfNullOrWhiteSpace(accountScope);

        if (source is null)
        {
            source = new ScheduledComparison(cadence, accountScope, NextRegularRun(cadence, now));
        }
        else
        {
            if (source.Cadence == cadence && source.AccountScope == accountScope) return state;
            var sameAccount = source.AccountScope == accountScope;
            var failures = sameAccount ? source.ConsecutiveFailures : 0;
            var keepDueAt = sameAccount && (failures > 0 || state.Suspensions.ContainsKey(accountScope));
            var nextDueAt = keepDueAt ? source.NextDueAt : NextRegularRun(cadence, now);
            source = source with { Cadence = cadence, AccountScope = accountScope, NextDueAt = nextDueAt, ConsecutiveFailures = failures };
        }

        return state with { Sources = state.Sources.SetItem(sourceKey, source) };
    }

    public static IEnumerable<string> DueSources(ComparisonScheduleState state, DateTimeOffset now) => state.Sources
        .Where(entry => IsDue(state, entry.Value, now))
        .OrderBy(entry => entry.Value.NextDueAt)
        .ThenBy(entry => entry.Key, StringComparer.Ordinal)
        .Select(entry => entry.Key);

    public static ComparisonScheduleState RecordOutcome(ComparisonScheduleState state, string sourceKey,
        ComparisonOutcome outcome, DateTimeOffset now)
    {
        if (!state.Sources.TryGetValue(sourceKey, out var source) || !IsDue(state, source, now)) return state;

        var failures = outcome == ComparisonOutcome.TransientFailure ? source.ConsecutiveFailures + 1 : 0;
        var nextDueAt = outcome switch
        {
            ComparisonOutcome.Succeeded or ComparisonOutcome.NeedsReview => NextRegularRun(source.Cadence, now),
            ComparisonOutcome.TransientFailure => now.AddDays(1),
            ComparisonOutcome.AccessDenied or ComparisonOutcome.InvalidSettings => now,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome))
        };
        var suspensions = state.Suspensions;
        if (failures >= FailureLimit || outcome is ComparisonOutcome.AccessDenied or ComparisonOutcome.InvalidSettings)
        {
            suspensions = suspensions.SetItem(source.AccountScope, outcome);
            nextDueAt = now;
        }

        return state with
        {
            Sources = state.Sources.SetItem(sourceKey, source with
            {
                NextDueAt = nextDueAt, LastRunAt = now, LastOutcome = outcome, ConsecutiveFailures = failures
            }),
            Suspensions = suspensions
        };
    }

    /// <summary>Lève la suspension du compte. Les échéances conservées redeviennent éligibles.</summary>
    public static ComparisonScheduleState Resume(ComparisonScheduleState state, string sourceKey)
    {
        if (!state.Sources.TryGetValue(sourceKey, out var source) || !state.Suspensions.ContainsKey(source.AccountScope)) return state;

        var sources = state.Sources;
        foreach (var (key, scheduled) in state.Sources)
            if (scheduled.AccountScope == source.AccountScope && scheduled.ConsecutiveFailures != 0)
                sources = sources.SetItem(key, scheduled with { ConsecutiveFailures = 0 });

        return state with { Sources = sources, Suspensions = state.Suspensions.Remove(source.AccountScope) };
    }

    private static bool IsDue(ComparisonScheduleState state, ScheduledComparison source, DateTimeOffset now) =>
        source.Cadence != ComparisonCadence.Disabled && source.NextDueAt is { } due && due <= now
        && !state.Suspensions.ContainsKey(source.AccountScope);

    private static DateTimeOffset? NextRegularRun(ComparisonCadence cadence, DateTimeOffset now) => cadence switch
    {
        ComparisonCadence.Disabled => null,
        ComparisonCadence.Daily => now.AddDays(1),
        ComparisonCadence.Weekly => now.AddDays(7),
        _ => throw new ArgumentOutOfRangeException(nameof(cadence))
    };
}
