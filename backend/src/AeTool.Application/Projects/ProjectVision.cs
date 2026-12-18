using AeTool.Core;

namespace AeTool.Application.Projects;

/// <summary>Uniquement les liens directs du référentiel déjà filtré pour le lecteur.</summary>
public static class ProjectVision
{
    public sealed record Link(string Id, string Name, string Concept);

    public static List<Link> Read(Repository repo, string projectId)
    {
        var related = repo.ActiveRelationships
            .Where(r => r.SourceId == projectId || r.TargetId == projectId)
            .Select(r => r.SourceId == projectId ? r.TargetId : r.SourceId).Distinct();
        var result = new List<Link>();
        foreach (var id in related)
        {
            if (!repo.Objects.TryGetValue(id, out var item) || item.Archived) continue;
            var concept = repo.Metamodel.ConceptOf(item.TypeKey);
            if (concept is "Goal" or "Outcome" or "Driver" or "Stakeholder" or "Constraint" or "Requirement"
                or "Capability" or "Value" or "Gap" or "Deliverable" or "WorkPackage" or "Plateau" or "Assessment")
                result.Add(new(id, item.Name, concept));
        }
        return result.OrderBy(x => x.Name).ToList();
    }
}
