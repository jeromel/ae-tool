namespace AeTool.Core;

/// <summary>Une même désignation peut correspondre à plusieurs équipements légitimes.</summary>
public static class IdentityAudit
{
    public sealed record Match(string Label, string Type, ArchObject[] Objects);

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
