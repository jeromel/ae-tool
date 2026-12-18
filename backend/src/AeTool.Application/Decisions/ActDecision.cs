using AeTool.Core;

namespace AeTool.Application.Decisions;

/// <summary>Exécute la commande sous verrou, annule ses changements en cas d'exception et ne sauvegarde que les résultats non nuls.</summary>
public interface IDecisionWriter
{
    TimeProvider Clock { get; }
    T? WriteDecision<T>(Func<Repository, T?> command) where T : class;
}

public static class ActDecision
{
    public sealed record Result(string Id, int Version, string Status);

    public static Result? Execute(IDecisionWriter writer, string id, int version, bool attested, bool openFollowUp, string user, string? comment) =>
        writer.WriteDecision(repo =>
        {
            var decision = DecisionRegister.Find(repo, id, version);
            if (decision is null) return null;
            var acted = DecisionRegister.Act(repo, decision, attested, openFollowUp, user, writer.Clock.GetUtcNow().UtcDateTime, comment);
            return new Result(acted.Id, acted.Version, acted.Status);
        });
}
