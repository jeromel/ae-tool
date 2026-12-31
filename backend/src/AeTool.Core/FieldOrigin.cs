using System.Text.Json;

namespace AeTool.Core;

public sealed record FieldObservation(string Source, string SourceLabel, string ExternalId, string Column,
    string? Value, string? Category, string Version, DateTime At, bool Active, string? RawValue = null);

/// <summary>Dernière valeur observée pour chaque profil, indépendamment de la valeur consolidée.</summary>
public sealed class FieldOrigin
{
    public const string Local = "@local";
    public const string Name = "@name";
    public string? Authority { get; set; }
    public Dictionary<string, FieldObservation> Values { get; set; } = new();

    public static string Version(SourceProfile p) =>
        StableIds.Of("v1", JsonSerializer.Serialize(p.Mapping), p.SourceIsMaster.ToString());

    public static string Key(string property) => property.StartsWith('@') ? "@" + property : property;
    public static string Property(string key) => key.StartsWith("@@", StringComparison.Ordinal) ? key[1..] : key;
    public static string? Current(ArchObject obj, string key) => key == Name ? obj.Name : obj.Get(Property(key));
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static bool Assign(ArchObject obj, string key, string? raw)
    {
        var value = Clean(raw);
        if (Clean(Current(obj, key)) == value) return false;
        if (key == Name)
        {
            if (value == null) return false;
            obj.Name = value;
        }
        else if (value == null) obj.Properties.RemoveAll(p => p.Key == Property(key));
        else obj.Set(Property(key), value);
        return true;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Conflict => Values.Values.Where(v => v.Active).Select(v => Clean(v.Value)).Distinct().Skip(1).Any();

    public static void Deactivate(Dictionary<string, FieldOrigin> fields, string source, HashSet<string>? keep = null)
    {
        foreach (var (key, field) in fields)
            if (keep?.Contains(key) != true && field.Values.TryGetValue(source, out var old))
                field.Values[source] = old with { Active = false };
    }

    public static bool Observe(Repository repo, ArchObject obj, SourceProfile profile, SourceRecord row,
        string version, bool sync, List<string> messages)
    {
        if (!repo.FieldOrigins.TryGetValue(obj.Id, out var fields)) repo.FieldOrigins[obj.Id] = fields = new();
        var seen = new HashSet<string>();
        var updated = false;
        void Record(string key, string column, string? value, string? raw)
        {
            seen.Add(key);
            if (!fields.TryGetValue(key, out var field)) fields[key] = field = new();
            var old = field.Values.GetValueOrDefault(profile.Key);
            var observation = new FieldObservation(profile.Key, profile.Label, row.ExternalId, column,
                value, row.TypeValue, version, old?.At ?? DateTime.UtcNow, true, raw);
            if (observation != old) field.Values[profile.Key] = observation with { At = DateTime.UtcNow };
            if (!sync) return;
            if (field.Authority == null)
            {
                if (field.Conflict)
                {
                    messages.Add($"{obj.Name} · {column} : sources en désaccord, valeur conservée. Consultez l’origine des valeurs.");
                    return;
                }
                if (key == Name && !profile.SourceIsMaster) return;
            }
            else if (field.Authority != profile.Key) return;
            updated |= Assign(obj, key, value);
        }
        Record(Name, profile.Mapping.NameField, row.Name, row.Name);
        foreach (var f in profile.Mapping.Fields)
            if (row.Fields.TryGetValue(f.SourceField, out var value)) Record(Key(f.PropertyKey), f.SourceField, SourceConversion.Convert(f, value), value);
        Deactivate(fields, profile.Key, seen);
        return updated;
    }
}
