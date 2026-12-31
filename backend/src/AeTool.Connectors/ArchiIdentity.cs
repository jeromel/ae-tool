using System.Text.Json;
using System.Xml.Linq;
using AeTool.Core;

namespace AeTool.Connectors;

public sealed record IdentityCandidate(string Id, string Name, string Source, string[] Refs);
public sealed record IdentityQuestion(string Id, string Name, string TypeLabel, IdentityCandidate[] Candidates);
public sealed record IdentityReview(string Token, List<IdentityQuestion> Items);
public sealed record IdentityAnswers(string Token, Dictionary<string,string?> Choices);

public static partial class ArchimateExchange
{
    private static string ModelKey(string model) => "@archi/" + model;
    internal static bool Bound(ArchObject obj, string model) => obj.ExternalRefs.ContainsKey(ModelKey(model));

    private static Dictionary<string,string> Links(Repository repo, string model) =>
        repo.Objects.Values.Where(o => Bound(o, model)).ToDictionary(o => o.ExternalRefs[ModelKey(model)], o => o.Id);

    private static bool Resolve(XElement model, string modelId, Repository repo, ImportReport report,
        IdentityAnswers? answers, string user)
    {
        bool Stop(string message)
        {
            report.Error("identite-invalide", message);
            return false;
        }
        var links = Links(repo, modelId);
        if (answers == null && links.Count == 0 && !repo.Objects.Values.Any(o => o.Source != SourceTag)) return true;

        // Lire le modèle à part pour ne modifier ni la matrice ni les fiches avant la décision.
        var staged = new Repository { Metamodel = JsonSerializer.Deserialize<Metamodel>(JsonSerializer.Serialize(repo.Metamodel))! };
        var reader = new Transcoder(staged.Metamodel);
        var checks = new ImportReport();
        var properties = ImportPropertyDefinitions(model, checks, reader);
        ImportElements(model, staged, checks, properties, reader, user);
        if (checks.Anomalies.Any(a => a.Severity == "erreur"))
        {
            report.Anomalies.AddRange(checks.Anomalies);
            return false;
        }
        var candidates = repo.ActiveObjects.Where(o => o.Source != SourceTag && !staged.Objects.ContainsKey(o.Id)
            && !repo.DynamicGroups.ContainsKey(o.Id) && !Bound(o, modelId))
            .SelectMany(o => CreationPlan.Aliases(o).Prepend(o.Name).Select(name => (Name: Core.Text.Key(name), Object: o)))
            .Where(x => x.Name.Length > 0).ToLookup(x => (x.Name, x.Object.TypeKey), x => x.Object);
        var items = new List<IdentityQuestion>();
        foreach (var obj in staged.Objects.Values)
        {
            if (repo.Objects.TryGetValue(obj.Id, out var direct) && direct.Source != SourceTag &&
                (direct.ExternalRefs.Keys.Any(k => !k.StartsWith(DrawioMemory.Prefix, StringComparison.Ordinal)) || repo.FieldOrigins.ContainsKey(obj.Id)))
                return Stop($"Identifiant {obj.Id} déjà utilisé par une fiche d’une autre source. Vérifiez le modèle avant import.");
            if (links.ContainsKey(obj.Id) || repo.Objects.ContainsKey(obj.Id)) continue;
            var found = candidates[(Core.Text.Key(obj.Name), obj.TypeKey)].DistinctBy(o => o.Id).OrderBy(o => o.Id, StringComparer.Ordinal)
                .Select(o => new IdentityCandidate(o.Id, o.Name, o.Source,
                    o.ExternalRefs.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key} · {p.Value}").ToArray())).ToArray();
            if (found.Length != 0) items.Add(new(obj.Id, obj.Name, repo.Metamodel.Type(obj.TypeKey)?.Label ?? obj.TypeKey, found));
        }
        if (items.Count != 0 || answers != null)
        {
            var token = StableIds.Of("identity", model.ToString(SaveOptions.DisableFormatting), JsonSerializer.Serialize(items), JsonSerializer.Serialize(links));
            if (answers == null)
            {
                report.IdentityReview = new(token, items);
                report.Error("identite-a-decider", $"{items.Count} rapprochement(s) à décider dans Imports › Modèle Archi. Aucun élément du modèle importé.");
                return false;
            }
            if (items.Count == 0 || token != answers.Token || answers.Choices?.Count != items.Count)
                return Stop("Les rapprochements ont changé ou la sélection est incomplète. Rechargez le modèle.");
            var used = new HashSet<string>();
            foreach (var question in items)
            {
                if (!answers.Choices.TryGetValue(question.Id, out var selected))
                    return Stop("Décidez pour chaque homonyme.");
                if (selected == null) continue;
                if (string.IsNullOrWhiteSpace(modelId) || !question.Candidates.Any(c => c.Id == selected) || !used.Add(selected))
                    return Stop("Chaque rattachement exige un modèle identifié et une fiche proposée unique.");
                links.Add(question.Id, selected);
            }
        }
        foreach (var (external, target) in links)
        {
            if (!staged.Objects.ContainsKey(external)) continue;
            if (repo.Objects[target].TypeKey != staged.Objects[external].TypeKey)
                return Stop($"Le type de {external} ne correspond plus à la fiche {target}. Vérifiez la qualification avant import.");
            if (repo.Objects[target].Archived || staged.Objects.ContainsKey(target) || repo.Objects.ContainsKey(external))
                return Stop($"La fiche associée à {external} est archivée ou son identifiant est en conflit.");
        }
        Translate(model, links);
        if (answers != null)
            foreach (var (external, target) in answers.Choices)
            {
                if (target != null) repo.Objects[target].ExternalRefs[ModelKey(modelId)] = external;
                repo.Log(user, target == null ? "Homonyme Archi distinct" : "Rattachement Archi", target ?? external, $"{modelId} · {external}");
            }
        return true;
    }

    // Les extrémités des connexions graphiques désignent des occurrences, jamais les fiches.
    private static void Translate(XElement model, Dictionary<string,string> map)
    {
        if (map.Count == 0) return;
        void Rewrite(XAttribute? attribute)
        {
            if (attribute != null && map.TryGetValue(attribute.Value, out var id)) attribute.Value = id;
        }
        foreach (var element in model.Descendants(A + "element")) Rewrite(element.Attribute("identifier"));
        foreach (var relation in model.Descendants(A + "relationship"))
        {
            Rewrite(relation.Attribute("source"));
            Rewrite(relation.Attribute("target"));
        }
        foreach (var node in model.Descendants(A + "node")) Rewrite(node.Attribute("elementRef"));
        foreach (var item in model.Descendants(A + "item")) Rewrite(item.Attribute("identifierRef"));
    }
}
