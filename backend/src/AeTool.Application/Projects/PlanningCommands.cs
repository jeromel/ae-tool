using AeTool.Core;

namespace AeTool.Application.Projects;

public static class PlanningCommands
{
    public sealed record Rating(Assessment Assessment, ScoringResult Result);
    public sealed record Outcome<T>(T? Value, string? Error = null) where T : class;

    public static Outcome<ProjectImpact> Qualify(Repository repo, string id, string objectId,
        string nature, string? comment, string user)
    {
        if (!repo.Objects.ContainsKey(id) || !repo.Objects.TryGetValue(objectId, out var item)) return new(null);
        if (PlanningRules.CheckImpact(nature) is { } error) return new(null, error);
        var impact = repo.Impacts.FirstOrDefault(i => i.ProjectId == id && i.ObjectId == objectId);
        var changes = new List<FieldChange>();
        if (impact?.Nature != nature) changes.Add(new("Nature de l'impact", impact?.Nature, nature));
        if ((impact?.Comment ?? "").Trim() != (comment ?? "").Trim())
            changes.Add(new("Commentaire de l'impact", impact?.Comment, comment));
        if (impact is null) repo.Impacts.Add(impact = new ProjectImpact { ProjectId = id, ObjectId = objectId });
        impact.Nature = nature;
        impact.Comment = comment;
        if (changes.Count > 0)
            repo.Log(user, "Impact projet qualifié", JournalKinds.Impact, id, changes, $"{item.Name} : {nature}");
        return new(impact);
    }

    public static Outcome<Rating> Rate(Repository repo, string id, Assessment input, string user)
    {
        if (!repo.Objects.TryGetValue(id, out var item)) return new(null);
        if (PlanningRules.CheckAssessment(input) is { } error) return new(null, error);
        foreach (var evidence in input.Evidences) evidence.Value = PlanningRules.Normalize(evidence.Value);
        input.ObjectId = id;
        var grid = repo.Metamodel.Scoring;
        ScoringEngine.Complete(grid, input);
        var changes = ChangeSet.Between(repo.Assessments.GetValueOrDefault(id), input);
        repo.Assessments[id] = input;
        if (changes.Count > 0) repo.Log(user, "Notation modifiée", JournalKinds.Assessment, id, changes, item.Name);
        return new(new Rating(input, ScoringEngine.Evaluate(grid, input, new Analyzer(repo).IsRetired(item))));
    }
}
