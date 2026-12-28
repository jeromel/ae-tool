using AeTool.Application.Decisions;
using AeTool.Core;

namespace AeTool.Api;

/// <summary>Utilisé uniquement dans Workspace.ReadCurrent. Aucun objet du fichier ne sort de la lecture.</summary>
internal sealed class DecisionReader(Repository repo) : IDecisionReader, IDecisionSheetReader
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

    public GetDecision.Snapshot? Find(string id, DateOnly today)
    {
        if (!repo.Decisions.TryGetValue(id, out var d)) return null;

        var f = d.FollowUp;
        var followUp = new GetDecision.FollowUp(f.Pilot, f.WhenToReturn, f.ReviewDate, f.ExitCondition,
            f.Open, f.ClosingJustification);
        var history = d.History.Select(e => new GetDecision.Event(e.At, e.User, e.Action, e.Comment,
            e.Changes?.ToArray())).ToArray();
        // Contrat explicite : le jeton de création reste dans le stockage.
        var detail = new GetDecision.Detail(d.Id, d.Subject, d.Choice, d.Nature, d.Status, d.Motive, d.Frame,
            d.DecidedBy, d.Reservations, d.DecidedOn, d.Target, d.TargetToDefine, d.Realisation, followUp,
            d.Flagged, d.Links.ToArray(), d.Documents, d.SuccessorId, d.CreatedBy, d.CreatedAt, d.UpdatedBy,
            d.UpdatedAt, d.Version, history, d.OpinionId);
        var links = d.Links.Select(key => repo.Objects.TryGetValue(key, out var o)
            ? new GetDecision.Link(key, o.Name, o.TypeKey, o.Archived, true)
            : new GetDecision.Link(key, key, null, false, false)).ToArray();
        var successor = d.SuccessorId is { } next && repo.Decisions.TryGetValue(next, out var x)
            ? new GetDecision.Related(x.Id, x.Subject) : null;
        var predecessors = repo.Decisions.Values.Where(p => p.SuccessorId == d.Id)
            .Select(p => new GetDecision.Related(p.Id, p.Subject)).ToArray();
        return new GetDecision.Snapshot(detail, links, successor, predecessors,
            DecisionRegister.ToConfirm(d), DecisionRegister.ToReview(d, today));
    }
}
