namespace AeTool.Core;

public sealed record GroupCriterion(string Field, string Operator, string Value);
public sealed record GroupRule(string TypeKey, bool MatchAny, List<GroupCriterion> Criteria, List<string> Include, List<string> Exclude);
public sealed record GroupRow(string Id, string Name, string Reason);
public sealed record GroupResult(List<GroupRow> Members, List<GroupRow> Unknown, List<GroupRow> Excluded, int Total);

/// <summary>Une appartenance est calculée. Elle ne crée aucune relation technique ou observation de flux.</summary>
public static class DynamicGroups
{
    public static string? Validate(Repository repo, string id, GroupRule rule)
    {
        if (string.IsNullOrWhiteSpace(rule.TypeKey) || repo.Metamodel.Type(rule.TypeKey) is not { Archived: false })
            return "Choisissez un type actif pour les membres.";
        if (rule.Criteria is not { Count: > 0 and <= 50 } || rule.Include == null || rule.Exclude == null)
            return "Indiquez entre 1 et 50 critères et les listes d’exceptions.";
        foreach (var c in rule.Criteria)
        {
            if (c == null || string.IsNullOrWhiteSpace(c.Field) || string.IsNullOrWhiteSpace(c.Value)
                || c.Operator is not ("equals" or "starts" or "contains")) return "Complétez chaque critère.";
            if (c.Field is "@name" or "@source") continue;
            var def = repo.Metamodel.Property(c.Field);
            if (def == null || def.AppliesTo.Count > 0 && !def.AppliesTo.Contains(rule.TypeKey))
                return $"Propriété indisponible pour ce type : {c.Field}.";
        }
        if (rule.Include.Intersect(rule.Exclude).Any()) return "Un objet ne peut pas être à la fois inclus et exclu.";
        foreach (var key in rule.Include.Concat(rule.Exclude))
            if (string.IsNullOrEmpty(key) || !repo.Objects.TryGetValue(key, out var item) || !Eligible(repo, id, rule, item))
                return "Une exception ne correspond plus à un objet actif du type choisi.";
        return null;
    }

    private static bool Eligible(Repository repo, string id, GroupRule rule, ArchObject item) =>
        !item.Archived && item.TypeKey == rule.TypeKey && item.Id != id && !repo.DynamicGroups.ContainsKey(item.Id);

    public static GroupResult Evaluate(Repository repo, string id, GroupRule rule)
    {
        var include = rule.Include.ToHashSet();
        var exclude = rule.Exclude.ToHashSet();
        var members = new List<GroupRow>();
        var unknown = new List<GroupRow>();
        var excluded = new List<GroupRow>();
        var total = 0;
        var tests = rule.Criteria.Select(c => (Criterion: c, Label: c.Field switch
        {
            "@name" => "Nom", "@source" => "Source", _ => repo.Metamodel.Property(c.Field)?.Label ?? c.Field
        })).ToList();
        foreach (var obj in repo.ActiveObjects.Where(o => Eligible(repo, id, rule, o)).OrderBy(o => o.Name, Text.Order).ThenBy(o => o.Id, StringComparer.Ordinal))
        {
            total++;
            GroupRow Row(string why) => new(obj.Id, obj.Name, why);
            if (exclude.Contains(obj.Id)) { excluded.Add(Row("Exclusion manuelle")); continue; }
            if (include.Contains(obj.Id)) { members.Add(Row("Inclusion manuelle")); continue; }
            var missing = new List<string>();
            var matches = new List<string>();
            foreach (var (c, label) in tests)
            {
                IEnumerable<string?> values = c.Field switch
                {
                    "@name" => [obj.Name],
                    "@source" => obj.ExternalRefs.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).Select(kv => kv.Key),
                    _ => obj.Properties.Where(p => p.Key == c.Field).Select(p => p.Value)
                };
                var known = false;
                foreach (var value in values)
                {
                    if (string.IsNullOrWhiteSpace(value)) continue;
                    known = true;
                    if (!Matches(value.Trim(), c)) continue;
                    matches.Add($"{label} = {value}");
                    break;
                }
                if (!known) missing.Add(label);
            }
            // En ET, un échec certain l'emporte sur un manque. En OU, une réussite suffit.
            if (rule.MatchAny ? matches.Count > 0 : matches.Count == tests.Count)
                members.Add(Row(string.Join(" · ", matches)));
            else if (missing.Count > 0 && (rule.MatchAny || matches.Count + missing.Count == tests.Count))
                unknown.Add(Row("À renseigner : " + string.Join(", ", missing.Distinct())));
        }
        return new(members, unknown, excluded, total);
    }

    private static bool Matches(string actual, GroupCriterion c) => c.Operator switch
    {
        "equals" => actual.Equals(c.Value.Trim(), StringComparison.OrdinalIgnoreCase),
        "starts" => actual.StartsWith(c.Value.Trim(), StringComparison.OrdinalIgnoreCase),
        "contains" => actual.Contains(c.Value.Trim(), StringComparison.OrdinalIgnoreCase),
        _ => false
    };
}
