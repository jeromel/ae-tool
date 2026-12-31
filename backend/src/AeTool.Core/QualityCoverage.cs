namespace AeTool.Core;

/// <summary>Une fiche active dans le périmètre de lecture. Les trois responsabilités restent distinctes.</summary>
public sealed record CoverageItem(string Id, string Name, string TypeKey, string TypeLabel,
    string? Owner, string? BusinessOwner, string? BusinessKey, string? DataOwner, bool Documented, bool? Complete,
    DateOnly? Reviewed, string Freshness);

public sealed record QualityCoverage(DateOnly Today, DateOnly Cutoff, int Months, List<CoverageItem> Items)
{
    public static QualityCoverage Of(Repository repo, DateOnly today)
    {
        var cutoff = today.AddMonths(-Worklist.ReviewMonths);
        var m = repo.Metamodel;
        var required = m.PropertyDefinitions.Where(p => p.Required).ToArray();
        var orgs = repo.ActiveObjects.Where(o => Responsibility.IsOrganisation(repo, o)).ToDictionary(o => o.Id);
        var names = orgs.Values.SelectMany(o => CreationPlan.Aliases(o).Prepend(o.Name)
            .Select(name => (Key: Text.Key(name), o.Id))).Where(x => x.Key.Length > 0).ToLookup(x => x.Key, x => x.Id);
        var links = repo.ActiveRelationships.Where(r => orgs.ContainsKey(r.SourceId) && m.RelConceptOf(r.TypeKey) == "Assignment")
            .ToLookup(r => r.TargetId, r => r.SourceId);

        (string? Label, string? Key) Business(ArchObject o)
        {
            var text = Clean(o.Get(CatalogueModel.BusinessOwner));
            var ids = new HashSet<string>();
            if (m.IsA(o.TypeKey, Roles.Application) || m.ConceptOf(o.TypeKey) == "BusinessProcess")
                ids.UnionWith(links[o.Id]);
            if (text is not null) ids.UnionWith(names[Text.Key(text)]);
            if (ids.Count > 1 || (ids.Count == 1 && text is not null && !names[Text.Key(text)].Any()))
                return ("Attribution à clarifier", "ambiguous");
            if (ids.Count == 1)
            {
                var id = ids.Single();
                return (orgs[id].Name, "org:" + id);
            }
            return text is null ? (null, null) : (text + " (texte)", "text:" + text);
        }

        var rows = new List<CoverageItem>();
        foreach (var group in repo.ActiveObjects.GroupBy(o => o.TypeKey))
        {
            var fields = required.Where(p => p.AppliesToType(group.Key)).ToArray();
            var label = m.Type(group.Key)?.Label ?? group.Key;
            foreach (var o in group)
            {
                DateOnly? reviewed = o.ReviewedAt is { } at ? DateOnly.FromDateTime(at) : null;
                // Une date d’entrée ou de synchronisation ne prouve pas une revue humaine.
                var freshness = reviewed is null ? "missing" : reviewed > today ? "future" :
                    reviewed < cutoff ? "old" : "recent";
                var business = Business(o);
                rows.Add(new(o.Id, o.Name, group.Key, label, Clean(o.Owner),
                    business.Label, business.Key, Clean(o.Get(CatalogueModel.DataOwner)),
                    !string.IsNullOrWhiteSpace(o.Documentation),
                    fields.Length == 0 ? null : Conformity.MissingRequired(m, o, fields).Count == 0,
                    reviewed, freshness));
            }
        }
        return new(today, cutoff, Worklist.ReviewMonths, rows);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
