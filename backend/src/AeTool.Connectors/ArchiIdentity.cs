using static AeTool.Core.ArchiMatching;
using System.Text.Json;
using System.Xml.Linq;
using AeTool.Core;

namespace AeTool.Connectors;

public static partial class ArchimateExchange
{
    private static bool Resolve(XElement model, string modelId, Repository repo, ImportReport report,
        IdentityAnswers? answers, string user)
    {
        if (answers == null && !repo.Objects.Values.Any(o => o.Source != SourceTag || Bound(o, modelId))) return true;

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
        var result = ArchiMatching.Evaluate(repo, staged, modelId, answers, (items, links) =>
            StableIds.Of("identity", model.ToString(SaveOptions.DisableFormatting), JsonSerializer.Serialize(items), JsonSerializer.Serialize(links)));
        switch (result)
        {
            case ArchiMatching.Refused refusal:
                report.Error("identite-invalide", refusal.Message);
                return false;
            case ArchiMatching.Pending pending:
                report.IdentityReview = pending.Review;
                report.Error("identite-a-decider", $"{pending.Review.Items.Count} rapprochement(s) à décider dans Imports › Modèle Archi. Aucun élément du modèle importé.");
                return false;
            case ArchiMatching.Ready ready:
                Translate(model, ready.Links);
                break;
            default:
                throw new InvalidOperationException("Résultat de rapprochement inconnu.");
        }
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
