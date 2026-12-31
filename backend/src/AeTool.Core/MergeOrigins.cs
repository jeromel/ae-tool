namespace AeTool.Core;

/// <summary>Prépare l'union par instance, puis par propriété, sans modifier les observations d'origine.</summary>
internal sealed class MergeOrigins
{
    public Dictionary<string, string> References { get; } = new();
    public Dictionary<string, FieldOrigin> Fields { get; } = new();

    public string? Prepare(Repository repo, ArchObject keep, ArchObject retire)
    {
        if (retire.ExternalRefs.Keys.Any(k => k.StartsWith('@')))
            return "La fiche à archiver a une liaison interne à un autre modèle. Vérifiez ce rattachement.";
        foreach (var (source, id) in keep.ExternalRefs.Concat(retire.ExternalRefs))
        {
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(id))
                return "Une référence externe est incomplète.";
            if (!References.TryAdd(source, id) && References[source] != id)
                return $"Deux identifiants pour la même source « {source} ». Vérifiez les rattachements.";
        }
        foreach (var other in repo.Objects.Values.Where(o => o != keep && o != retire))
            foreach (var (source, id) in other.ExternalRefs)
                if (References.TryGetValue(source, out var linked) && id == linked)
                    return $"Une autre fiche porte déjà la référence de la source « {source} ».";

        foreach (var obj in new[] { keep, retire })
        {
            if (!repo.FieldOrigins.TryGetValue(obj.Id, out var fields)) continue;
            foreach (var (key, origin) in fields)
            {
                if (!Fields.TryGetValue(key, out var field)) Fields[key] = field = new();
                if (origin.Authority != null && field.Authority != null && origin.Authority != field.Authority)
                    return $"Deux sources font foi pour « {key} ». Arbitrez l’origine de la valeur sur les fiches.";
                field.Authority ??= origin.Authority;
                foreach (var (source, observation) in origin.Values)
                {
                    if (source != observation.Source || observation.Active && obj.ExternalRefs.GetValueOrDefault(source) != observation.ExternalId)
                        return $"Provenance incompatible avec la référence « {source} » pour « {key} ».";
                    if (!field.Values.TryAdd(source, observation) && field.Values[source] != observation)
                        return $"Deux observations de « {source} » pour « {key} ». Vérifiez leur origine.";
                }
            }
        }
        return null;
    }
}
