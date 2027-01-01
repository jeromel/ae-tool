namespace AeTool.Core;

public static class LayerRules
{
    public abstract record Result;
    public sealed record Invalid(string Reason) : Result;
    public sealed record InUse(string Reason) : Result;
    public sealed record Accepted(List<Layer> Layers) : Result;

    public static Result Prepare(Metamodel model, IReadOnlyList<Layer> input)
        => Validate(input, model.ObjectTypes.Select(t => t.LayerKey), editing: true);

    // Les clés d’un fichier sont des identifiants référencés. Ne pas les renommer implicitement.
    public static Result CheckImport(IReadOnlyList<Layer>? input, IEnumerable<string> references)
        => Validate(input, references, editing: false);

    private static Result Validate(IReadOnlyList<Layer>? input, IEnumerable<string> references, bool editing)
    {
        if (input is null || input.Count == 0 || input.Any(l => l is null || string.IsNullOrWhiteSpace(l.Key) || string.IsNullOrWhiteSpace(l.Label)))
            return new Invalid("Chaque couche doit avoir une clé et un libellé.");

        // L’unicité et les références doivent porter sur les clés effectivement enregistrées.
        var layers = input.Select((l, i) => new Layer { Key = l.Key.Trim(), Label = editing ? l.Label.Trim() : l.Label, Order = editing ? i : l.Order }).ToList();
        var keys = layers.Select(l => l.Key).ToHashSet(StringComparer.Ordinal);
        if (keys.Count != layers.Count) return new Invalid("Les clés de couches doivent être uniques.");
        if (!editing && input.Any(l => l.Key != l.Key.Trim()))
            return new Invalid("Retirez les espaces en début ou fin de clé de couche dans le fichier.");
        var missing = references.Where(k => !keys.Contains(k)).Distinct().ToList();
        if (missing.Count > 0) return new InUse($"Couche encore utilisée par des types : {string.Join(", ", missing)}.");
        return new Accepted(layers);
    }
}
