using AeTool.Core;

namespace AeTool.Application.Decisions;

public static class ListDecisions
{
    public sealed record Line(string Id, string Subject, string Choice, string Nature, string Status, string? Target, bool TargetToDefine,
        string? ReviewDate, string? WhenToReturn, bool FollowUpOpen, bool ToConfirm, bool ToReview, int Version);

    public sealed record Result(string Today, List<Line> Decisions, Dictionary<string, int> Counts);

    // Les compteurs portent sur le registre entier, même lorsque la liste est filtrée.
    public static Result? Execute(Repository repo, DateOnly today, string? q, string? question, string? objectId)
    {
        IEnumerable<ArchDecision> list = repo.Decisions.Values;
        if (!string.IsNullOrWhiteSpace(objectId)) list = list.Where(d => d.Links.Contains(objectId));
        if (!string.IsNullOrWhiteSpace(question))
        {
            if (!DecisionRegister.Questions.All.Contains(question)) return null;
            list = list.Where(DecisionRegister.Question(question, today));
        }
        if (!string.IsNullOrWhiteSpace(q)) list = list.Where(d => DecisionRegister.Matches(repo, d, q));
        var lines = DecisionRegister.Ordered(list, today).Select(d => LineOf(d, today)).ToList();
        return new Result(today.ToString("yyyy-MM-dd"), lines, Counts(repo, today));
    }

    private static Line LineOf(ArchDecision d, DateOnly today) => new(d.Id, d.Subject, d.Choice, d.Nature, d.Status, d.Target, d.TargetToDefine,
        d.FollowUp.ReviewDate?.ToString("yyyy-MM-dd"), d.FollowUp.WhenToReturn, d.Followed, DecisionRegister.ToConfirm(d), DecisionRegister.ToReview(d, today), d.Version);

    /// <summary>Les compteurs des questions : un seul calcul avec la liste filtrée et « À traiter » (032 §2 point 6).</summary>
    public static Dictionary<string, int> Counts(Repository repo, DateOnly today) =>
        DecisionRegister.Questions.All.ToDictionary(k => k, k => repo.Decisions.Values.Count(DecisionRegister.Question(k, today)));
}
