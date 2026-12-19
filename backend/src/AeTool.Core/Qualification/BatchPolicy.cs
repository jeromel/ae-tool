namespace AeTool.Core.Qualification;

public enum BatchDecision { Add, Unchanged, ExistingConflict, IdentifierConflict, NameConflict }

/// <summary>Décide sans écrire. Les homonymes du même lot sont tous signalés, quel que soit leur ordre.</summary>
public sealed class BatchPolicy
{
    private readonly HashSet<string> _ambiguous;
    private readonly Repository _repo;

    public BatchPolicy(Repository repo, IEnumerable<ArchObject> incoming)
    {
        _repo = repo;
        _ambiguous = repo.Objects.Values.Concat(incoming.Where(o => !repo.Objects.ContainsKey(o.Id)))
            .GroupBy(o => o.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Skip(1).Any()).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public BatchDecision Evaluate(ArchObject item, string typeKey)
    {
        if (_repo.Relationships.ContainsKey(item.Id) || _repo.Diagrams.ContainsKey(item.Id))
            return BatchDecision.IdentifierConflict;
        if (_repo.Objects.TryGetValue(item.Id, out var current))
            return current.Archived || current.TypeKey != typeKey || current.Name != item.Name
                || current.Source != item.Source || current.ArchimateType != item.ArchimateType
                || current.Documentation != item.Documentation || !Values(current).SequenceEqual(Values(item))
                ? BatchDecision.ExistingConflict : BatchDecision.Unchanged;
        return _ambiguous.Contains(item.Name.Trim()) ? BatchDecision.NameConflict : BatchDecision.Add;
    }

    private static IEnumerable<(string, string?)> Values(ArchObject item) =>
        item.Properties.OrderBy(p => p.Key, StringComparer.Ordinal).ThenBy(p => p.Value, StringComparer.Ordinal)
            .Select(p => (p.Key, p.Value));
}
