using AeTool.Core;

namespace AeTool.Application.Catalogue;

/// <summary>Une ligne par fiche. Les colonnes supplémentaires suivent les propriétés simples,
/// sans modifier leur position ni écraser une clé du métamodèle qui porte déjà le suffixe.</summary>
public static class ObjectTable
{
    public static IEnumerable<string?[]> Rows(IEnumerable<ArchObject> selection, Metamodel model)
    {
        var objects = selection.OrderBy(o => o.TypeKey).ThenBy(o => o.Name).ToList();
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var o in objects)
            foreach (var group in o.Properties.GroupBy(p => p.Key))
                counts[group.Key] = Math.Max(counts.GetValueOrDefault(group.Key), group.Count());

        string[] fixedNames = ["id", "type", "couche", "nom", "source", "statut"];
        var used = new HashSet<string>(fixedNames.Concat(counts.Keys), StringComparer.OrdinalIgnoreCase);
        var columns = counts.Keys.Select(k => (Key: k, Index: 0, Name: k)).ToList();
        foreach (var (key, count) in counts)
            for (int i = 1; i < count; i++)
            {
                var name = $"{key} [{i + 1}]";
                while (!used.Add(name)) name += "_";
                columns.Add((key, i, name));
            }

        yield return fixedNames.Concat(columns.Select(c => c.Name)).ToArray();
        foreach (var o in objects)
        {
            var values = o.Properties.GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.Select(p => p.Value).ToArray());
            yield return new[] { o.Id, o.TypeKey, model.LayerOf(o.TypeKey), o.Name, o.Source, o.ValidationStatus }
                .Concat(columns.Select(c => values.GetValueOrDefault(c.Key)?.ElementAtOrDefault(c.Index))).ToArray();
        }
    }
}
