using AeTool.Application.Decisions;
using AeTool.Core;

namespace AeTool.Api;

/// <summary>Utilisé uniquement dans Workspace.ReadCurrent. Aucun objet du fichier ne sort de la lecture.</summary>
internal sealed class DecisionReader(Repository repo) : IDecisionReader
{
    public IReadOnlyList<DecisionCandidate> Read(DateOnly today, string? query, string? objectId)
    {
        var rules = DecisionRegister.Questions.All
            .Select(key => (Key: key, Matches: DecisionRegister.Question(key, today))).ToArray();
        var rows = new List<DecisionCandidate>(repo.Decisions.Count);
        foreach (var d in DecisionRegister.Ordered(repo.Decisions.Values, today))
        {
            var questions = rules.Where(rule => rule.Matches(d)).Select(rule => rule.Key).ToArray();
            var line = new ListDecisions.Line(d.Id, d.Subject, d.Choice, d.Nature, d.Status, d.Target, d.TargetToDefine,
                d.FollowUp.ReviewDate?.ToString("yyyy-MM-dd"), d.FollowUp.WhenToReturn, d.Followed,
                questions.Contains(DecisionRegister.Questions.ToConfirm),
                questions.Contains(DecisionRegister.Questions.ToReview), d.Version);
            rows.Add(new DecisionCandidate(line, questions,
                string.IsNullOrWhiteSpace(query) || DecisionRegister.Matches(repo, d, query),
                string.IsNullOrWhiteSpace(objectId) || d.Links.Contains(objectId)));
        }
        return rows;
    }
}
