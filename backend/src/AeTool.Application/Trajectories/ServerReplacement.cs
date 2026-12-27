using AeTool.Core;

namespace AeTool.Application.Trajectories;

public sealed record ServerChoice(string Id, string Name);
public sealed record ServerFlow(string Id, string? Name, string SourceName, string TargetName, string? Protocol, string? DestinationPort);
public sealed record ServerState(string Name, string[] Applications, ServerFlow[] Flows);
public sealed record ServerComparison(ServerState Before, ServerState After);

/// <summary>Prépare un remplacement dans le scénario et compare le graphe existant à celui de l'étape entière.</summary>
public static class ServerReplacement
{
    private static bool IsServer(Metamodel meta, ArchObject? obj) =>
        obj is { Archived: false } && meta.Type(obj.TypeKey) is { Archived: false } type
        && type.Roles.Contains(Roles.Infrastructure) && meta.ConceptOf(type.Key) == "Node"
        && !type.Roles.Contains(Roles.FileShare) && !type.Roles.Contains(Roles.Workstation) && !type.Roles.Contains(Roles.TechnicalFlow);

    public static ServerChoice[] Choices(Repository repo, Scenario scenario, TrajectoryStep step)
    {
        var projected = Projection.Build(repo, scenario.Id, step.Id).Repo;
        return repo.ActiveObjects.Where(o => projected.Objects[o.Id].Archived == false && IsServer(repo.Metamodel, o))
            .OrderBy(o => o.Name, Text.Order).Select(o => new ServerChoice(o.Id, o.Name)).ToArray();
    }

    public static bool CanPlan(Scenario scenario, TrajectoryStep step) =>
        scenario.Status == ScenarioStatus.Draft && step.Status == "Prévue";

    public static ScenarioRefusal? Plan(Repository repo, Scenario scenario, TrajectoryStep step, string? elementId, string? name,
                               string user, Func<string, string> newId)
    {
        if (!CanPlan(scenario, step)) return ScenarioRefusal.Conflict("Choisissez une étape prévue dans un brouillon.");
        if (elementId is null || !repo.Objects.TryGetValue(elementId, out var original) || !IsServer(repo.Metamodel, original))
            return ScenarioRefusal.Invalid("Choisissez un serveur actif de l’existant.");
        if (string.IsNullOrWhiteSpace(name) || name.Length > 160 || name.Any(char.IsControl))
            return ScenarioRefusal.Invalid("Indiquez un nom de 160 caractères maximum, sans caractère de contrôle.");
        if (string.Equals(original.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase))
            return ScenarioRefusal.Invalid("Donnez au nouveau serveur un nom différent de celui d’origine.");

        var projected = Projection.Build(repo, scenario.Id, step.Id).Repo;
        if (projected.Objects[elementId].Archived) return ScenarioRefusal.Invalid("Ce serveur est déjà retiré à cette étape.");
        // ADR 023 : une adresse peut être un objet lié. Le remplacement reporterait aussi ce lien.
        foreach (var link in projected.ActiveRelationships.Where(r => r.SourceId == elementId || r.TargetId == elementId))
        {
            var other = link.SourceId == elementId ? link.TargetId : link.SourceId;
            if (projected.Objects.TryGetValue(other, out var obj) && repo.Metamodel.ConceptOf(obj.TypeKey) == "TechnologyInterface")
                return ScenarioRefusal.Invalid("Vérifiez l’adressage et prévoyez le retrait du lien vers l’interface technique avant la duplication.");
        }

        // L'identité externe, les propriétés (IP, code matériel…), la documentation et les validations restent sur l'original.
        var replacement = new ArchObject
        {
            Id = newId("env"), TypeKey = original.TypeKey, Name = name.Trim(), Source = "scénario",
            ValidationStatus = "Envisagé", UpdatedBy = user, UpdatedAt = DateTime.UtcNow,
        };
        scenario.Envisioned.Add(replacement.Id, replacement);
        step.Changes.Add(new TrajectoryChange
        {
            Id = newId("chg"), Op = ChangeOps.Replace, ElementId = original.Id, ReplacementId = replacement.Id,
        });
        return null;
    }

    public static bool CanCompare(Repository repo, Scenario scenario, TrajectoryChange change) =>
        change is { Op: ChangeOps.Replace, ElementId: { } source, ReplacementId: { } target }
        && IsServer(repo.Metamodel, repo.Objects.GetValueOrDefault(source))
        && IsServer(repo.Metamodel, scenario.Envisioned.GetValueOrDefault(target) ?? repo.Objects.GetValueOrDefault(target));

    public static ServerComparison? Compare(Repository repo, Scenario scenario, TrajectoryStep step, string changeId)
    {
        var change = step.Changes.FirstOrDefault(c => c.Id == changeId);
        if (change is null || !CanCompare(repo, scenario, change)) return null;
        var projected = Projection.Build(repo, scenario.Id, step.Id);
        if (projected.Repo.Replacements!.GetValueOrDefault(change.ElementId!) != change.ReplacementId
            || projected.Repo.Objects[change.ReplacementId!].Archived || projected.Issues.Any(i => i.ChangeId == changeId)) return null;
        return new ServerComparison(Read(repo, change.ElementId!), Read(projected.Repo, change.ReplacementId!));
    }

    private static ServerState Read(Repository repo, string serverId)
    {
        var apps = new HostedApplications(repo).Of(serverId);
        bool Included(string id) => serverId == id || apps.Contains(id);
        var flows = new SpaceReader(repo, new Analyzer(repo)).Flows(includeServers: true)
            .Where(f => Included(f.SourceId) || Included(f.TargetId))
            .Select(f => new ServerFlow(f.Id, f.Name, f.SourceName, f.TargetName, f.Protocol, f.DestinationPort)).ToArray();
        return new ServerState(repo.Objects[serverId].Name, apps.Select(id => repo.Objects[id].Name).OrderBy(n => n, Text.Order).ToArray(), flows);
    }
}
