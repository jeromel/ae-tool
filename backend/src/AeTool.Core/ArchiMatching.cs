namespace AeTool.Core;

public sealed record IdentityCandidate(string Id, string Name, string Source, string[] Refs);
public sealed record IdentityQuestion(string Id, string Name, string TypeLabel, IdentityCandidate[] Candidates);
public sealed record IdentityReview(string Token, List<IdentityQuestion> Items);
public sealed record IdentityAnswers(string Token, Dictionary<string,string?> Choices);

/// <summary>Décide des correspondances sans modifier les fiches ni le modèle entrant.</summary>
public static class ArchiMatching
{
    public abstract record Result;
    public sealed record Refused(string Message) : Result;
    public sealed record Pending(IdentityReview Review) : Result;
    public sealed record Ready(Dictionary<string,string> Links) : Result;

    public static string ModelKey(string model) => "@archi/" + model;
    public static bool Bound(ArchObject obj, string model) => obj.ExternalRefs.ContainsKey(ModelKey(model));

    public static Dictionary<string,string> Links(Repository repo, string model) =>
        TryLinks(repo, model) ?? throw new InvalidDataException(AmbiguousLink);

    private const string AmbiguousLink = "Identifiant Archi vide ou partagé entre plusieurs fiches pour ce modèle. Vérifiez les rattachements.";

    private static Dictionary<string,string>? TryLinks(Repository repo, string model)
    {
        var key = ModelKey(model);
        var links = new Dictionary<string,string>();
        foreach (var obj in repo.Objects.Values)
            if (obj.ExternalRefs.TryGetValue(key, out var external) &&
                (string.IsNullOrWhiteSpace(external) || !links.TryAdd(external, obj.Id))) return null;
        return links;
    }

    // Le connecteur fournit la révision du document et des propositions avant tout choix.
    public static Result Evaluate(Repository repo, Repository staged, string modelId, IdentityAnswers? answers,
        Func<List<IdentityQuestion>, Dictionary<string,string>, string> revision)
    {
        var links = TryLinks(repo, modelId);
        if (links == null) return new Refused(AmbiguousLink);
        var candidates = repo.ActiveObjects.Where(o => o.Source != Mastery.Archi && !staged.Objects.ContainsKey(o.Id)
            && !repo.DynamicGroups.ContainsKey(o.Id) && !Bound(o, modelId))
            .SelectMany(o => CreationPlan.Aliases(o).Prepend(o.Name).Select(name => (Name: Text.Key(name), Object: o)))
            .Where(x => x.Name.Length > 0).ToLookup(x => (x.Name, x.Object.TypeKey), x => x.Object);
        var items = new List<IdentityQuestion>();
        foreach (var obj in staged.Objects.Values)
        {
            if (repo.Objects.TryGetValue(obj.Id, out var direct) && direct.Source != Mastery.Archi &&
                (direct.ExternalRefs.Keys.Any(k => !k.StartsWith(DrawioMemory.Prefix, StringComparison.Ordinal)) || repo.FieldOrigins.ContainsKey(obj.Id)))
                return new Refused($"Identifiant {obj.Id} déjà utilisé par une fiche d’une autre source. Vérifiez le modèle avant import.");
            if (links.ContainsKey(obj.Id) || repo.Objects.ContainsKey(obj.Id)) continue;
            var found = candidates[(Text.Key(obj.Name), obj.TypeKey)].DistinctBy(o => o.Id).OrderBy(o => o.Id, StringComparer.Ordinal)
                .Select(o => new IdentityCandidate(o.Id, o.Name, o.Source,
                    o.ExternalRefs.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key} · {p.Value}").ToArray())).ToArray();
            if (found.Length != 0) items.Add(new(obj.Id, obj.Name, repo.Metamodel.Type(obj.TypeKey)?.Label ?? obj.TypeKey, found));
        }
        if (items.Count != 0 || answers != null)
        {
            var token = revision(items, links);
            if (answers == null) return new Pending(new(token, items));
            if (items.Count == 0 || token != answers.Token || answers.Choices?.Count != items.Count)
                return new Refused("Les rapprochements ont changé ou la sélection est incomplète. Rechargez le modèle.");
            var used = new HashSet<string>();
            foreach (var question in items)
            {
                if (!answers.Choices.TryGetValue(question.Id, out var selected))
                    return new Refused("Décidez pour chaque homonyme.");
                if (selected == null) continue;
                if (string.IsNullOrWhiteSpace(modelId) || !question.Candidates.Any(c => c.Id == selected) || !used.Add(selected))
                    return new Refused("Chaque rattachement exige un modèle identifié et une fiche proposée unique.");
                links.Add(question.Id, selected);
            }
        }
        foreach (var (external, target) in links)
        {
            if (!staged.Objects.ContainsKey(external)) continue;
            if (repo.Objects[target].TypeKey != staged.Objects[external].TypeKey)
                return new Refused($"Le type de {external} ne correspond plus à la fiche {target}. Vérifiez la qualification avant import.");
            if (repo.Objects[target].Archived || staged.Objects.ContainsKey(target) || repo.Objects.ContainsKey(external))
                return new Refused($"La fiche associée à {external} est archivée ou son identifiant est en conflit.");
        }
        return new Ready(links);
    }
}
