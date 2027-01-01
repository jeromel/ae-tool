namespace AeTool.Core;

public static class LayerRules
{
    public abstract record Result;
    public sealed record Invalid(string Reason) : Result;
    public sealed record InUse(string Reason) : Result;
    public sealed record Accepted(List<Layer> Layers) : Result;

    public static Result Prepare(Metamodel model, IReadOnlyList<Layer> input)
    {
        if (input.Count == 0 || input.Any(l => l is null || string.IsNullOrWhiteSpace(l.Key) || string.IsNullOrWhiteSpace(l.Label)))
            return new Invalid("Chaque couche doit avoir une clé et un libellé.");

        // L’unicité et les références doivent porter sur les clés effectivement enregistrées.
        var layers = input.Select((l, i) => new Layer { Key = l.Key.Trim(), Label = l.Label.Trim(), Order = i }).ToList();
        var keys = layers.Select(l => l.Key).ToHashSet(StringComparer.Ordinal);
        if (keys.Count != layers.Count) return new Invalid("Les clés de couches doivent être uniques.");
        var missing = model.ObjectTypes.Select(t => t.LayerKey).Where(k => !keys.Contains(k)).Distinct().ToList();
        if (missing.Count > 0) return new InUse($"Couche encore utilisée par des types : {string.Join(", ", missing)}.");
        return new Accepted(layers);
    }
}
