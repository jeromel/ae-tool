namespace AeTool.Core;

public sealed record ValueTranslation(string From, string To);

/// <summary>Règles communes à la simulation, au rapprochement et à la synchronisation.</summary>
public static class SourceConversion
{
    public static string CategoryKey(string value) =>
        string.Join("/", value.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Text.Key));

    public static string? Category(List<TypeMapping> rules, string value)
    {
        var path = CategoryKey(value);
        TypeMapping? best = null;
        var length = 0;
        foreach (var rule in rules)
        {
            var key = CategoryKey(rule.SourceValue);
            if (path == key) return rule.TypeKey;
            if (rule.Descendants && key.Length > length && path.StartsWith(key + "/", StringComparison.Ordinal))
            {
                best = rule;
                length = key.Length;
            }
        }
        return best?.TypeKey;
    }

    public static string Normalize(string transform, string raw)
    {
        var value = raw.Trim();
        return transform switch
        {
            "upper" => value.ToUpperInvariant(),
            "lower" => value.ToLowerInvariant(),
            "leaf" => value.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? value,
            _ => value
        };
    }

    public static string? Convert(FieldMapping field, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var value = Normalize(field.Transform, raw);
        var translation = field.Translations.FirstOrDefault(t =>
            string.Equals(Normalize(field.Transform, t.From), value, StringComparison.OrdinalIgnoreCase));
        return translation?.To.Trim() ?? value;
    }
}
