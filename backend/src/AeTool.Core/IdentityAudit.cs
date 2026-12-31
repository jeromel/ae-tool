namespace AeTool.Core;

/// <summary>Une même désignation peut correspondre à plusieurs équipements légitimes.</summary>
public static class IdentityAudit
{
    public sealed record Match(string Label, string Type, ArchObject[] Objects);

    public sealed record Card(string Id, string Name, string Type, string Source, string[] Refs, string[] Aliases,
        int Incoming, int Outgoing);
    public sealed record Selection(int Total, Card[] Items);
    public static bool IsExternal(ArchObject obj) =>
        obj.Source != "archi" && !obj.Source.StartsWith('@') && obj.ExternalRefs.ContainsKey(obj.Source);

    public static Card Describe(Repository repo, Analyzer analyzer, ArchObject obj) =>
        new(obj.Id, obj.Name, repo.Metamodel.Type(obj.TypeKey)?.Label ?? obj.TypeKey, obj.Source,
            obj.ExternalRefs.Where(p => !p.Key.StartsWith('@')).Select(p => $"{p.Key} · {p.Value}").ToArray(),
            CreationPlan.Aliases(obj).ToArray(), analyzer.Incoming(obj.Id).Count(), analyzer.Outgoing(obj.Id).Count());

    /// <summary>Recherche dirigée par l'administrateur, sans générer toutes les paires de même type.</summary>
    public static Selection Candidates(Repository repo, Analyzer analyzer, string? query, string? keep)
    {
        ArchObject? selected = null;
        if (keep != null && (!repo.Objects.TryGetValue(keep, out selected) || selected.Archived ||
            selected.Source != "archi" || repo.DynamicGroups.ContainsKey(keep))) return new(0, []);
        var key = Text.Plain(query?.Trim());
        bool Matches(string value) => Text.Plain(value).Contains(key, StringComparison.Ordinal);
        var found = repo.ActiveObjects.Where(o => !repo.DynamicGroups.ContainsKey(o.Id) &&
            (selected == null ? o.Source == "archi" : IsExternal(o) && o.TypeKey == selected.TypeKey))
            .Where(o => key.Length == 0 || Matches(o.Id) || Matches(o.Name) || CreationPlan.Aliases(o).Any(Matches)
                || o.ExternalRefs.Any(p => !p.Key.StartsWith('@') && (Matches(p.Key) || Matches(p.Value))))
            .OrderByDescending(o => o.Id == query).ThenBy(o => o.Name, Text.Order).ThenBy(o => o.Id, StringComparer.Ordinal).ToList();
        return new(found.Count, found.Take(30).Select(o => Describe(repo, analyzer, o)).ToArray());
    }

    public static IEnumerable<Match> Find(Repository repo)
    {
        var entries = repo.ActiveObjects.Where(o => !repo.DynamicGroups.ContainsKey(o.Id))
            .SelectMany(o => CreationPlan.Aliases(o).Prepend(o.Name)
                .Select(label => new { Label = label, Key = Text.Key(label), Object = o })
                .Where(e => e.Key.Length > 0).DistinctBy(e => e.Key));
        return entries.GroupBy(e => (e.Object.TypeKey, e.Key))
            .Where(g => g.Count() > 1)
            .Select(g => new Match(g.First().Label, repo.Metamodel.Type(g.Key.TypeKey)?.Label ?? g.Key.TypeKey,
                g.Select(e => e.Object).OrderBy(o => o.Id, StringComparer.Ordinal).ToArray()))
            .OrderByDescending(m => m.Objects.Length).ThenBy(m => m.Label);
    }
}
