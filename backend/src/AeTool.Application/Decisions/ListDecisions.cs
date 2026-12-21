using AeTool.Core;

namespace AeTool.Application.Decisions;

/// <summary>Une seule lecture du registre entier, ordonnée et détachée du stockage.</summary>
public interface IDecisionReader
{
    IReadOnlyList<DecisionCandidate> Read(DateOnly today, string? query, string? objectId);
}

public sealed record DecisionCandidate(ListDecisions.Line Line, IReadOnlyList<string> Questions,
    bool MatchesText, bool MatchesObject);

public static class ListDecisions
{
    public sealed record Line(string Id, string Subject, string Choice, string Nature, string Status, string? Target, bool TargetToDefine,
        string? ReviewDate, string? WhenToReturn, bool FollowUpOpen, bool ToConfirm, bool ToReview, int Version);

    public sealed record Result(string Today, List<Line> Decisions, Dictionary<string, int> Counts);

    public static Result? Execute(IDecisionReader reader, DateOnly today, string? q, string? question, string? objectId)
    {
        if (string.IsNullOrWhiteSpace(question)) question = null;
        var counts = DecisionRegister.Questions.All.ToDictionary(key => key, _ => 0);
        if (question is not null && !counts.ContainsKey(question)) return null;

        var lines = new List<Line>();
        foreach (var candidate in reader.Read(today, q, objectId))
        {
            // Les compteurs restent globaux, même lorsque les filtres vident la liste.
            foreach (var key in candidate.Questions) counts[key]++;
            if (candidate.MatchesText && candidate.MatchesObject &&
                (question is null || candidate.Questions.Contains(question)))
                lines.Add(candidate.Line);
        }
        return new Result(today.ToString("yyyy-MM-dd"), lines, counts);
    }
}
