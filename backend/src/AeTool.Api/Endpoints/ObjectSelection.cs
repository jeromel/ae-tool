using AeTool.Connectors;
using AeTool.Core;

namespace AeTool.Api.Endpoints;

/// <summary>Critères communs à la liste et aux fichiers, avant la limite d’affichage.</summary>
internal static class ObjectSelection
{
    internal static IEnumerable<ArchObject> Filter(Repository repo, string? type, string? layer, string? q, string? status)
    {
        var query = repo.ActiveObjects;
        if (!string.IsNullOrEmpty(type)) query = query.Where(o => o.TypeKey == type);
        if (!string.IsNullOrEmpty(layer)) query = query.Where(o => repo.Metamodel.LayerOf(o.TypeKey) == layer);
        if (!string.IsNullOrEmpty(status)) query = query.Where(o => o.ValidationStatus == status);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var needle = UrbaImporter.Normalize(q);
            query = query.Where(o => UrbaImporter.Normalize(o.Name).Contains(needle)
                                     || o.Properties.Any(p => p.Value is not null && UrbaImporter.Normalize(p.Value).Contains(needle)));
        }
        return query;
    }

    internal static IEnumerable<string?[]> Rows(IEnumerable<ArchObject> selection, Repository repo)
    {
        var objects = selection.OrderBy(o => o.TypeKey).ThenBy(o => o.Name).ToList();
        var keys = objects.SelectMany(o => o.Properties.Select(p => p.Key)).Distinct().OrderBy(k => k).ToList();
        yield return new[] { "id", "type", "couche", "nom", "source", "statut" }.Concat(keys).ToArray();
        foreach (var o in objects)
            yield return new[] { o.Id, o.TypeKey, repo.Metamodel.LayerOf(o.TypeKey), o.Name, o.Source, o.ValidationStatus }
                .Concat(keys.Select(k => o.Get(k))).ToArray();
    }
}
