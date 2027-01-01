using System.Text.Json;
using AeTool.Core;

namespace AeTool.Application.Sources;

public sealed record ExportRequest(string[] ObjectIds, string? ProjectId, string Mode,
    string[] Columns, string? ScenarioId = null, string? StepId = null, string? Token = null);

public sealed record ExportBatch(string[] Headers, List<string[]> Rows, List<string> Warnings, string Token);

public static class CmdbExport
{
    private sealed record Column(string Key, string Label);

    private static IEnumerable<Column> Columns(SourceMapping m)
    {
        yield return new("@change", "Changement");
        yield return new("@id", m.IdField);
        yield return new("@name", m.NameField);
        if (!string.IsNullOrWhiteSpace(m.TypeField)) yield return new("@category", m.TypeField);
        foreach (var f in m.Fields) yield return new("property:" + f.PropertyKey, f.SourceField);
    }

    private static IEnumerable<Scenario> Retained(Repository repo, string project) =>
        repo.Scenarios.Values.Where(s => s.ProjectId == project && s.Status == ScenarioStatus.Retained
            && Projection.ScenariosOf(repo, s).All(parent => parent.ProjectId == project));

    public static object Options(Repository repo, Analyzer analyzer, SourceProfile profile) => new
    {
        columns = Columns(profile.Mapping).ToArray(),
        projects = analyzer.Projects().OrderBy(p => p.Name).Select(p => new
        {
            p.Id, p.Name,
            steps = Retained(repo, p.Id).SelectMany(s => s.Steps.Where(t => t.Status == "Prévue")
                .OrderBy(t => t.Order).Select(t => new { scenarioId = s.Id, stepId = t.Id, label = $"{s.Name} · {t.Name}" })).ToArray()
        }).ToArray()
    };

    public static ExportBatch Prepare(Repository repo, SourceProfile profile, ExportRequest request, Guid profileRevision = default)
    {
        var selection = request.Mode == "selection";
        var projected = request.Mode is "target" or "delta";
        var delta = request.Mode == "delta";
        if (request.ObjectIds == null || request.Columns is not { Length: > 0 }
            || (!selection && !projected && request.Mode != "current")
            || selection != (request.ObjectIds.Length > 0) || selection != (request.ProjectId == null)
            || (!projected && (request.ScenarioId != null || request.StepId != null)))
            throw new ArgumentException("Vérifiez le périmètre et les colonnes.");
        var columns = Columns(profile.Mapping).ToLookup(c => c.Key);
        if (request.Columns.Any(k => k == null || columns[k].Count() != 1) || delta != request.Columns.Contains("@change"))
            throw new ArgumentException("Colonnes incompatibles avec le profil ou le mode choisi.");
        var headers = request.Columns.Select(k => columns[k].Single().Label).ToArray();
        if (headers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != headers.Length)
            throw new ArgumentException("Deux colonnes ont le même nom.");

        var ids = request.ObjectIds.ToHashSet();
        Repository target = repo;
        Dictionary<string, string> marks = new();
        var warnings = new List<string>();
        if (selection)
        {
            if (ids.Any(id => id == null || !repo.Objects.TryGetValue(id, out var o) || o.Archived))
                throw new ArgumentException("Un objet sélectionné est introuvable ou archivé.");
        }
        else
        {
            var project = request.ProjectId!;
            var analyzer = new Analyzer(repo);
            if (!analyzer.Projects().Any(p => p.Id == project)) throw new ArgumentException("Projet introuvable.");
            if (!delta) ids.UnionWith(analyzer.ImpactsOf(project).Select(i => i.ObjectId));
            var scenarios = Retained(repo, project);
            if (projected)
            {
                var scenario = scenarios.FirstOrDefault(s => s.Id == request.ScenarioId);
                if (scenario == null || !scenario.Steps.Any(t => t.Id == request.StepId && t.Status == "Prévue"))
                    throw new ArgumentException("Choisissez une étape prévue du scénario retenu pour ce projet.");
                var result = Projection.Build(repo, scenario.Id, request.StepId!);
                if (result.Issues.Any(i => i.Severity == "erreur")) throw new ArgumentException("Corrigez les erreurs de projection du scénario.");
                if (result.Issues.Count > 0) warnings.Add($"Projection à vérifier ({result.Issues.Count} avertissements).");
                target = result.Repo;
                marks = result.Marks;
                ids.UnionWith(marks.Keys);
            }
            else
            {
                foreach (var change in scenarios.SelectMany(s => s.Steps).Where(t => t.Status != "Annulée").SelectMany(t => t.Changes))
                {
                    if (change.ElementId != null) ids.Add(change.ElementId);
                    if (change.ReplacementId != null) ids.Add(change.ReplacementId);
                }
                // 042 : un élément du plan reconnu à la publication vit sous l'identifiant de sa fiche.
                foreach (var (plan, real) in scenarios.SelectMany(s => Projection.Aliases(repo, s)))
                    if (ids.Contains(plan)) ids.Add(real);
            }
            ids.Remove(project);
        }

        var rows = new List<string[]>();
        var missing = new int[headers.Length];
        foreach (var id in ids.Order(StringComparer.Ordinal))
        {
            var mark = marks.GetValueOrDefault(id, "");
            var source = delta && mark == ProjectionMarks.Removed ? repo : target;
            if (!source.Objects.TryGetValue(id, out var obj) || obj.Archived) continue;
            var external = obj.ExternalRefs.GetValueOrDefault(profile.Key);
            string? Category()
            {
                var observation = repo.FieldOrigins.GetValueOrDefault(id)?.GetValueOrDefault(FieldOrigin.Name)?.Values.GetValueOrDefault(profile.Key);
                if (external != null && observation is { Active: true, Category: not null } && observation.ExternalId == external)
                    return observation.Category;
                var matches = profile.Mapping.Types.Where(t => t.TypeKey == obj.TypeKey && !t.Descendants).ToArray();
                return matches.Length == 1 ? matches[0].SourceValue : null;
            }
            string? SingleValue(string key, int index)
            {
                // Une colonne de destination a une seule valeur. Ne pas décider à la place du gestionnaire.
                var values = obj.Properties.Where(p => p.Key == key).Take(2).ToArray();
                if (values.Length > 1)
                    throw new ArgumentException($"La colonne « {headers[index]} » contient plusieurs valeurs pour un objet. Décochez-la ou corrigez la fiche avant l’export.");
                return values.FirstOrDefault()?.Value;
            }
            rows.Add(request.Columns.Select((k, index) =>
            {
                var value = k switch
                {
                    "@name" => obj.Name, "@id" => external, "@category" => Category(),
                    "@change" => mark, _ => SingleValue(k["property:".Length..], index)
                };
                if (string.IsNullOrWhiteSpace(value)) missing[index]++;
                return value ?? "";
            }).ToArray());
        }
        for (int i = 0; i < headers.Length; i++)
            if (missing[i] > 0) warnings.Add($"{headers[i]} — {missing[i]} valeur(s) manquante(s) ou ambiguë(s).");
        if (rows.Count == 0) warnings.Add("Aucun objet à exporter dans ce périmètre.");
        var token = StableIds.Of("csv", profile.Key, profileRevision.ToString("N"), FieldOrigin.Version(profile),
            JsonSerializer.Serialize(new { scope = request with { Token = null }, headers, rows, warnings }));
        return new(headers, rows, warnings, token);
    }
}
