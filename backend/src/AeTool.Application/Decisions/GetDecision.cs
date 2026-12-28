using AeTool.Core;

namespace AeTool.Application.Decisions;

public interface IDecisionSheetReader
{
    GetDecision.Snapshot? Find(string id, DateOnly today);
}

public static class GetDecision
{
    public sealed record FollowUp(string? Pilot, string? WhenToReturn, DateOnly? ReviewDate, string? ExitCondition,
        bool Open, string? ClosingJustification);
    public sealed record Event(DateTime At, string User, string Action, string? Comment, IReadOnlyList<FieldChange>? Changes);
    public sealed record Detail(
        string Id, string Subject, string Choice, string Nature, string Status, string? Motive, string? Frame,
        string? DecidedBy, string? Reservations, DateOnly? DecidedOn, string? Target, bool TargetToDefine,
        string Realisation, FollowUp FollowUp, bool Flagged, IReadOnlyList<string> Links, string? Documents,
        string? SuccessorId, string CreatedBy, DateTime CreatedAt, string UpdatedBy, DateTime UpdatedAt,
        int Version, IReadOnlyList<Event> History, string? OpinionId);
    public sealed record Link(string Id, string Name, string? TypeKey, bool Archived, bool Exists);
    public sealed record Related(string Id, string Subject);
    public sealed record Snapshot(Detail Decision, IReadOnlyList<Link> Links, Related? Successor,
        IReadOnlyList<Related> Predecessors, bool ToConfirm, bool ToReview);
    public sealed record Result(Detail Decision, IReadOnlyList<Link> Links, Related? Successor,
        IReadOnlyList<Related> Predecessors, IReadOnlyList<DocumentLink> Documents,
        bool ToConfirm, bool ToReview, bool CanValidate);

    public static Result? Execute(IDecisionSheetReader reader, string id, DateOnly today, bool canValidate)
    {
        var sheet = reader.Find(id, today);
        return sheet is null ? null : new Result(sheet.Decision, sheet.Links, sheet.Successor, sheet.Predecessors,
            DocumentLinks.Parse(sheet.Decision.Documents), sheet.ToConfirm, sheet.ToReview, canValidate);
    }
}
