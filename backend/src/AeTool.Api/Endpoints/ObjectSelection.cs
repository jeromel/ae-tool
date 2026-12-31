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
}
