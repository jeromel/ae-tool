using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using AeTool.Application.Sources;

namespace AeTool.Api.Sources;

/// <summary>039 : état séparé des profils, protégé comme les autres annexes du poste.</summary>
public sealed class ComparisonScheduleStore(DataPaths paths)
{
    public const string FileName = "comparaisons.json";
    private readonly object _gate = new();
    private readonly string _file = paths.File(FileName);
    private sealed record Snapshot(int Version, ImmutableDictionary<string, ScheduledComparison> Sources,
        ImmutableDictionary<string, ComparisonOutcome> Suspensions);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public ComparisonScheduleState Read()
    {
        lock (_gate)
        {
            if (!File.Exists(_file)) return ComparisonScheduleState.Empty;
            var saved = JsonSerializer.Deserialize<Snapshot>(paths.Files.Text(_file), Json);
            if (saved is not { Version: 1, Sources: not null, Suspensions: not null })
                throw new InvalidDataException("Version de planification inconnue.");
            var state = new ComparisonScheduleState { Sources = saved.Sources, Suspensions = saved.Suspensions };
            Check(state);
            return state;
        }
    }

    public ComparisonScheduleState Update(Func<ComparisonScheduleState, ComparisonScheduleState> change)
    {
        lock (_gate)
        {
            var current = Read();
            var next = change(current);
            if (ReferenceEquals(current, next)) return current;
            Check(next);
            paths.Files.Write(_file, JsonSerializer.SerializeToUtf8Bytes(new Snapshot(1, next.Sources, next.Suspensions), Json));
            return next;
        }
    }

    private static void Check(ComparisonScheduleState state)
    {
        if (state.Sources is null || state.Suspensions is null ||
            state.Sources.Any(x => string.IsNullOrWhiteSpace(x.Key) || x.Value is null ||
                x.Value.ConsecutiveFailures < 0 ||
                (x.Value.Cadence != ComparisonCadence.Disabled &&
                    (string.IsNullOrWhiteSpace(x.Value.AccountScope) || x.Value.NextDueAt is null))) ||
            state.Suspensions.Any(x => string.IsNullOrWhiteSpace(x.Key) ||
                x.Value is not (ComparisonOutcome.TransientFailure or ComparisonOutcome.AccessDenied or ComparisonOutcome.InvalidSettings)))
            throw new InvalidDataException("État des comparaisons incohérent.");
    }
}
