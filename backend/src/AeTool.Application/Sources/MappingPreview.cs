using AeTool.Core;

namespace AeTool.Application.Sources;

public sealed record PreviewField(string Key, string? Raw, string? Value);
public sealed record PreviewLine(string Name, string? Category, string? TypeKey, List<PreviewField> Fields);
public sealed record MappingPreview(List<PreviewLine> Rows, List<SourceIssue> Issues)
{
    public static MappingPreview Simulate(Metamodel meta, SourceMapping mapping, List<Dictionary<string, string?>> rows)
    {
        var records = SourceRecords.From(rows, mapping);
        var lines = new List<PreviewLine>();
        foreach (var r in records.Records)
        {
            var type = Reconciler.ResolveType(meta, mapping, r.TypeValue);
            if (type == null)
                records.Issues.Add(new("avertissement", "type-absent", $"« {r.Name} » : aucun type actif pour cette catégorie.", r.ExternalId));
            var fields = mapping.Fields.Where(f => r.Fields.ContainsKey(f.SourceField)).Select(f =>
                new PreviewField(f.PropertyKey, r.Fields[f.SourceField], SourceConversion.Convert(f, r.Fields[f.SourceField]))).ToList();
            lines.Add(new(r.Name, r.TypeValue, type, fields));
        }
        return new(lines, records.Issues);
    }
}
