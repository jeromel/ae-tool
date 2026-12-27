using System.Text.Json;
using AeTool.Core;

namespace AeTool.Api.Storage;

public static class FieldVersions
{
    // Conserver les noms et l'ordre du contrat historique pour les retours déjà ouverts.
    public static string Compute(string scenario, string step, string change, Scenario s, ArchObject target,
        PropertyValue[] fields, JournalEntry? last) =>
        StableIds.Of("terrain", scenario, step, change, JsonSerializer.Serialize(new { s, target, fields, last }));
}
