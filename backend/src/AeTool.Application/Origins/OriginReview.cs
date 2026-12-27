using AeTool.Core;
using System.Text.Json;

namespace AeTool.Application.Origins;

public sealed record OriginField(string Key, string Label, string? Current, string? Authority, bool Conflict,
    string Token, IReadOnlyList<FieldObservation> Values);
public sealed record OriginChoice(string Key, string? Authority, string Token);

public static class OriginReview
{
    public static IReadOnlyList<OriginField> Read(Repository repo, ArchObject obj)
    {
        if (!repo.FieldOrigins.TryGetValue(obj.Id, out var fields)) return [];
        return fields.Select(pair =>
        {
            var (key, field) = pair;
            var label = key == FieldOrigin.Name ? "Nom" : repo.Metamodel.Property(FieldOrigin.Property(key))?.Label ?? FieldOrigin.Property(key);
            var current = FieldOrigin.Current(obj, key);
            var observations = field.Values.Values.OrderBy(v => v.Source, StringComparer.Ordinal).ToList();
            var token = StableIds.Of("origin", obj.Id, key, current, field.Authority, JsonSerializer.Serialize(observations));
            return new OriginField(key, label, current, field.Authority, field.Conflict, token, observations.AsReadOnly());
        }).OrderByDescending(f => f.Conflict).ThenBy(f => f.Label, Text.Order).ToList().AsReadOnly();
    }

    public static bool Decide(Repository repo, ArchObject obj, OriginChoice choice, string user)
    {
        var row = Read(repo, obj).SingleOrDefault(f => f.Key == choice.Key);
        if (row == null || choice.Token != row.Token) return false;
        var source = row.Values.FirstOrDefault(v => v.Source == choice.Authority && v.Active
            && obj.ExternalRefs.GetValueOrDefault(v.Source) == v.ExternalId);
        if (choice.Authority is not (null or FieldOrigin.Local) && source == null) return false;
        var before = ChangeSet.Capture(obj);
        var field = repo.FieldOrigins[obj.Id][choice.Key];
        var changed = source != null && FieldOrigin.Assign(obj, choice.Key, source.Value);
        if (!changed && field.Authority == choice.Authority) return true;
        field.Authority = choice.Authority;
        obj.UpdatedAt = DateTime.UtcNow;
        obj.UpdatedBy = user;
        var changes = ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(obj)).ToList();
        changes.Add(new FieldChange("Autorité · " + row.Label, row.Authority ?? "Automatique", choice.Authority ?? "Automatique"));
        repo.Log(user, "Origine de la valeur arbitrée", JournalKinds.Object, obj.Id, changes, row.Label);
        return true;
    }
}
