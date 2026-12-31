using System.Security.Cryptography;
using System.Text.Json;

namespace AeTool.Core;

/// <summary>Empreintes internes du dossier examiné pour un avis d’architecture (ADR 039).</summary>
public static class OpinionBasis
{
    public static Dictionary<string, string> Capture(Repository repo, string projectId, string? scenarioId)
    {
        if (string.IsNullOrWhiteSpace(projectId) || !repo.Objects.TryGetValue(projectId, out var project)
            || project.Archived || !repo.Metamodel.IsA(project.TypeKey, Roles.Project))
            throw new ArgumentException("Projet introuvable.", nameof(projectId));
        Scenario? selected = null;
        if (scenarioId is not null && (string.IsNullOrWhiteSpace(scenarioId)
            || !repo.Scenarios.TryGetValue(scenarioId, out selected) || selected.ProjectId != projectId))
            throw new ArgumentException("Scénario introuvable pour ce projet.", nameof(scenarioId));

        var scenarios = ExaminedScenarios(repo, projectId, selected);
        var analyzer = new Analyzer(repo);
        var basis = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Projet"] = Hash(new
            {
                project.Id, project.TypeKey, project.Name, project.Documentation, project.Owner,
                Code = Excluded(repo, projectId, "project.id") ? null : project.Get("project.id"),
                Status = Excluded(repo, projectId, "project.status") ? null : project.Get("project.status"),
            }),
            ["Scénarios et étapes"] = Hash(scenarios.Select(s => new
            {
                s.Id, s.ProjectId, s.Name, s.Status, s.Description, s.Motif, s.StartScenarioId, s.StartStepId,
                Steps = s.Steps.Select(step =>
                {
                    var (date, afterLabel) = Milestones.DateOf(repo, step);
                    return new
                    {
                        step.Id, step.Name, step.Order, step.Date, step.Description, step.Status, step.After,
                        EffectiveDate = date, AfterLabel = afterLabel, step.Changes,
                    };
                }),
                Envisioned = s.Envisioned.Values.OrderBy(o => o.Id, StringComparer.Ordinal).Select(o => new
                {
                    o.Id, o.TypeKey, o.Name, o.Documentation, o.Owner, o.Properties,
                }),
            })),
            ["Impacts"] = HashRows(repo.Impacts.Where(i => i.ProjectId == projectId && repo.Objects.TryGetValue(i.ObjectId, out var o) && !o.Archived)
                .Select(i => new
                {
                    i.ObjectId, i.Nature, i.Origin, i.Comment,
                    repo.Objects[i.ObjectId].Name, repo.Objects[i.ObjectId].TypeKey,
                    Diagrams = i.DiagramIds.Order(StringComparer.Ordinal),
                })),
            ["Adhérences"] = HashRows(analyzer.Adherences().Where(a => a.ProjectA == projectId || a.ProjectB == projectId)
                .Select(a => new
                {
                    OtherProject = a.ProjectA == projectId ? a.ProjectB : a.ProjectA,
                    Shared = a.SharedObjectIds.Order(StringComparer.Ordinal),
                    Linked = a.LinkedPairs.Select(p => a.ProjectA == projectId ? p : new[] { p[1], p[0] })
                        .OrderBy(p => p[0], StringComparer.Ordinal).ThenBy(p => p[1], StringComparer.Ordinal),
                })),
        };
        if (selected?.Status == ScenarioStatus.Retained)
            basis["Points d’attention"] = AttentionHash(repo, projectId, scenarios);
        return basis;
    }

    private static List<Scenario> ExaminedScenarios(Repository repo, string projectId, Scenario? selected)
    {
        List<Scenario> roots = selected is null ? repo.Scenarios.Values.Where(s => s.ProjectId == projectId).ToList() : [selected];
        var stepsByScenario = roots.ToDictionary(s => s.Id, s => s.Steps.Select(step => step.Id).ToHashSet());
        foreach (var root in roots)
        {
            var last = root.Steps.MaxBy(step => step.Order);
            if (last is null) continue;
            foreach (var (owner, step) in Milestones.ChainWithOwner(repo, root, last))
            {
                if (!stepsByScenario.TryGetValue(owner.Id, out var steps)) stepsByScenario.Add(owner.Id, steps = new());
                steps.Add(step.Id);
            }
        }
        return stepsByScenario.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry =>
        {
            var scenario = repo.Scenarios[entry.Key].Copy();
            scenario.Steps = scenario.Steps.Where(step => entry.Value.Contains(step.Id)).OrderBy(step => step.Order).ToList();
            foreach (var step in scenario.Steps)
            foreach (var change in step.Changes)
            {
                change.Before = Properties(repo, change.ElementId, change.Before);
                change.Set = Properties(repo, change.ElementId, change.Set);
                if (change.Relation is { } relation) relation.Properties = Properties(repo, null, relation.Properties);
            }
            foreach (var obj in scenario.Envisioned.Values)
                obj.Properties = Properties(repo, obj.Id, obj.Properties);
            return scenario;
        }).ToList();
    }

    private static string AttentionHash(Repository repo, string projectId, List<Scenario> scenarios)
    {
        var dossier = new Repository
        {
            Metamodel = repo.Metamodel,
            Objects = repo.Objects.OrderBy(entry => entry.Key, StringComparer.Ordinal).ToDictionary(entry => entry.Key, entry =>
            {
                var obj = entry.Value;
                if (!obj.Properties.Any(p => Excluded(repo, obj.Id, p.Key))) return obj;
                var copy = obj.Copy();
                copy.Properties = Properties(repo, obj.Id, copy.Properties);
                return copy;
            }),
            Relationships = repo.Relationships.OrderBy(entry => entry.Key, StringComparer.Ordinal).ToDictionary(entry => entry.Key, entry => entry.Value),
            Scenarios = scenarios.ToDictionary(s => s.Id),
        };
        var scope = ProjectScope.Build(dossier, projectId);
        // E2 est le seul point qui dépend des échéances de support.
        var points = Attention.Of(dossier, scope, DateOnly.MinValue).Where(p => p.Code != "E2");
        return HashRows(points.Select(p => new
        {
            p.Code, p.StepId, p.Message, p.Subject, p.Count,
            Ids = p.Ids.Order(StringComparer.Ordinal),
        }));
    }

    private static bool Excluded(Repository repo, string? objectId, string key)
    {
        if (key.StartsWith("cmdb:", StringComparison.OrdinalIgnoreCase) || key is Obsolescence.EndOfSupport
            or Obsolescence.EndOfSupportSource or Obsolescence.ReducedDate or Obsolescence.ReducedState) return true;
        if (objectId is null || repo.FieldOrigins.GetValueOrDefault(objectId)?.GetValueOrDefault(FieldOrigin.Key(key)) is not { } field)
            return false;
        return field.Authority != FieldOrigin.Local && (field.Authority is not null || field.Values.Count > 0);
    }

    private static List<PropertyValue> Properties(Repository repo, string? objectId, List<PropertyValue>? values) =>
        values?.Where(p => !Excluded(repo, objectId, p.Key)).OrderBy(p => p.Key, StringComparer.Ordinal).ToList() ?? [];

    private static string HashRows<T>(IEnumerable<T> rows) =>
        Hash(rows.Select(row => JsonSerializer.Serialize(row)).Order(StringComparer.Ordinal));

    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
