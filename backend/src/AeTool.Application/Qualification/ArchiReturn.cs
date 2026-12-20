using AeTool.Core;
using System.Text.Json;

namespace AeTool.Application.Qualification;

public sealed record ReturnRow(string Id, string Name, string Key, string? Before,
    string? Current, string? Incoming, bool Conflict, bool Locked, string Kind = "field",
    string Action = "update", string? Reason = null);

public sealed record ArchiReturn(string Token, List<ReturnRow> Rows, int Skipped)
{
    private Repository? Incoming { get; init; }

    public static ArchiReturn Compare(Repository repo, Repository original, Repository returned)
    {
        if (original.ModelId != returned.ModelId || original.ModelId != (repo.ModelId == "" ? "id-ae-tool" : repo.ModelId))
            throw new ArgumentException("Les deux fichiers doivent correspondre au modèle du référentiel.");
        var rows = new List<ReturnRow>();
        var skipped = 0;
        foreach (var id in original.Objects.Keys.Union(returned.Objects.Keys).Order(StringComparer.Ordinal))
        {
            if (!original.Objects.ContainsKey(id) || !returned.Objects.ContainsKey(id)) continue;
            if (!original.Objects.TryGetValue(id, out var first) || !returned.Objects.TryGetValue(id, out var last)
                || !repo.Objects.TryGetValue(id, out var obj) || obj.Archived || first.ArchimateType != last.ArchimateType
                || first.TypeKey != last.TypeKey)
            {
                skipped++;
                continue;
            }

            var keys = first.Properties.Concat(last.Properties).Select(p => FieldOrigin.Key(p.Key))
                .Distinct().Order(StringComparer.Ordinal).Prepend(FieldOrigin.Name);
            foreach (var key in keys)
            {
                var before = FieldOrigin.Clean(FieldOrigin.Current(first, key));
                var incoming = FieldOrigin.Clean(FieldOrigin.Current(last, key));
                if (before == incoming) continue;
                var current = FieldOrigin.Clean(FieldOrigin.Current(obj, key));
                if (current == incoming) continue;
                var origin = repo.FieldOrigins.GetValueOrDefault(id)?.GetValueOrDefault(key);
                var property = FieldOrigin.Property(key);
                var locked = origin?.Authority != null || origin?.Conflict == true || (key == FieldOrigin.Name ? incoming == null :
                    repo.Metamodel.Property(property) == null || CatalogueModel.IsOwned(property)
                    || (incoming == null && repo.Metamodel.Property(property)?.DataType == PropertyTypes.Link)
                    || new[] { first, obj, last }.Any(o => o.Properties.Count(p => p.Key == property) > 1));
                rows.Add(new(id, obj.Name, key, before, current, incoming, current != before, locked));
            }
        }
        var signatures = ReturnStructure.AddRows(repo, original, returned, rows);
        var token = StableIds.Of("archi", original.ModelId, JsonSerializer.Serialize(rows), signatures);
        return new(token, rows, skipped) { Incoming = returned };
    }

    public int Apply(Repository repo, int[] indexes, string user)
    {
        if (indexes is not { Length: > 0 } || indexes.Any(i => i < 0 || i >= Rows.Count || Rows[i].Locked))
            throw new ArgumentException("Sélectionnez uniquement des champs modifiables.");
        var selected = indexes.Distinct().Select(i => Rows[i]).ToArray();
        if (selected.Any(r => r.Kind != "field"))
            ReturnStructure.Apply(repo, Incoming!, selected.Where(r => r.Kind != "field").ToArray(), user);
        foreach (var row in selected.Where(r => r.Kind == "field"))
        {
            var obj = repo.Objects[row.Id];
            FieldOrigin.Assign(obj, row.Key, row.Incoming);
            obj.UpdatedBy = user;
            obj.UpdatedAt = DateTime.UtcNow;
        }
        foreach (var group in selected.GroupBy(r => r.Id))
            repo.Log(user, "Retour Archi", group.Key, $"{Token} · {group.Count()} changements dont {group.Count(r => r.Conflict)} conflits arbitrés");
        return selected.Length;
    }
}
