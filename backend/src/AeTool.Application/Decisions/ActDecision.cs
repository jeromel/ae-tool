using AeTool.Core;

namespace AeTool.Application.Decisions;

public static class ActDecision
{
    public sealed record Result(string Id, int Version, string Status);

    public static Result? Execute(IDecisionTransaction writer, string id, int version, bool attested, bool openFollowUp, string user, string? comment) =>
        writer.Commit((book, clock) =>
        {
            var current = DecisionRegister.Find(book, id, version);
            if (current is null) return null;
            var acted = DecisionRegister.Act(book, current, attested, openFollowUp, user,
                clock.GetUtcNow().UtcDateTime, comment);
            return new Result(acted.Id, acted.Version, acted.Status);
        });
}
