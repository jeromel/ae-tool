using AeTool.Core;

namespace AeTool.Application.Decisions;

/// <summary>La commande et le contrôle de version s'exécutent dans la même transaction.</summary>
public interface IDecisionTransaction
{
    ActDecision.Result? Commit(Func<IDecisionBook, TimeProvider, ActDecision.Result?> apply);
}

public static class ChangeDecision
{
    public abstract record Change;
    public sealed record Correct(DecisionInput Input, string? Comment) : Change;
    public sealed record Flag(string? Comment) : Change;
    public sealed record Maintain(string? Motive, string? Date, string? When) : Change;
    public sealed record Close(string? Reason) : Change;
    public sealed record Replace(string? Successor, string? Motive, string? Fate, string? Reason) : Change;
    public sealed record Cancel(string? Motive, string? Fate, string? Reason) : Change;

    public static ActDecision.Result Create(IDecisionTransaction writer, DecisionInput input, string status,
        bool attested, string user, string? token) =>
        writer.Commit((book, clock) =>
        {
            var d = DecisionRegister.Create(book, input, status, attested, user, clock.GetUtcNow().UtcDateTime, token);
            return new(d.Id, d.Version, d.Status);
        })!;

    public static ActDecision.Result? Execute(IDecisionTransaction writer, string id, int version, string user, Change change) =>
        writer.Commit((book, clock) =>
        {
            var d = DecisionRegister.Find(book, id, version);
            if (d is null) return null;
            var now = clock.GetUtcNow().UtcDateTime;
            switch (change)
            {
                case Correct c: DecisionRegister.Correct(book, d, c.Input, user, now, c.Comment); break;
                case Flag f: DecisionRegister.Flag(book, d, user, now, f.Comment); break;
                case Maintain m: DecisionRegister.Maintain(book, d, m.Motive, m.Date, m.When, DecisionRegister.Today(clock), user, now); break;
                case Close c: DecisionRegister.Close(book, d, c.Reason, user, now); break;
                case Replace r: DecisionRegister.Replace(book, d, r.Successor, r.Motive, Fate(r.Fate, r.Reason), user, now); break;
                case Cancel c: DecisionRegister.Cancel(book, d, c.Motive, Fate(c.Fate, c.Reason), user, now); break;
                default: throw new ArgumentOutOfRangeException(nameof(change));
            }
            return new(d.Id, d.Version, d.Status);
        });

    private static FollowUpFate? Fate(string? fate, string? reason) => fate switch
    {
        "reprendre" => new(true, null),
        "clore" => new(false, reason),
        null or "" => null,
        _ => throw new DecisionRefusedException("Suivi : reprendre ou clore.", "followUp"),
    };
}
