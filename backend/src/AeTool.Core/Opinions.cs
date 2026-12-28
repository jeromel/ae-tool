namespace AeTool.Core;

public sealed record Reservation(string Condition, string Responsible, DateOnly Deadline);
public sealed record OpinionText(string? Alignment = null, string? Justification = null, string? Risks = null,
    Reservation[]? Reservations = null, string? Verdict = null, string? Reason = null,
    string? Missing = null, bool AgentAssisted = false)
{
    private static bool Hidden(string? text, bool lines) => text?.Any(c =>
        char.IsControl(c) && !(lines && (c is '\n' or '\r' or '\t'))
        || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069') == true;

    public void Validate(bool issue)
    {
        if (new[] { Alignment, Justification, Risks, Reason, Missing }.Any(x => x?.Length > 4000)
            || Reservations?.Length > 50 || Reservations?.Any(r => r is null || r.Condition?.Length > 1000 || r.Responsible?.Length > 200) == true)
            throw new ArgumentException("Texte ou liste de réserves trop longue ou invalide.");
        // Ces caractères changent l'ordre ou l'apparence d'un texte imprimé : l'avis lu ne serait plus l'avis saisi.
        if (new[] { Alignment, Justification, Risks, Reason, Missing }.Any(x => Hidden(x, true))
            || Reservations?.Any(r => Hidden(r.Condition, true) || Hidden(r.Responsible, false)) == true)
            throw new ArgumentException("Un texte contient un caractère invisible non permis. Ressaisissez-le.");
        if (Verdict is not (null or "favorable" or "reserves" or "defavorable" or "indetermine"))
            throw new ArgumentException("Verdict inconnu.");
        if (!issue) return;
        if (string.IsNullOrWhiteSpace(Alignment) || string.IsNullOrWhiteSpace(Justification) || Verdict is null)
            throw new ArgumentException("Précisez l’alignement, sa justification et le verdict.");
        var conditions = Reservations ?? [];
        if (conditions.Any(r => string.IsNullOrWhiteSpace(r.Condition) || string.IsNullOrWhiteSpace(r.Responsible) || r.Deadline == default))
            throw new ArgumentException("Chaque réserve exige une condition, un responsable et une échéance.");
        if (Verdict == "reserves" && conditions.Length == 0 || Verdict == "favorable" && conditions.Length != 0)
            throw new ArgumentException("Les réserves ne correspondent pas au verdict.");
        if (Verdict == "defavorable" && string.IsNullOrWhiteSpace(Reason) || Verdict == "indetermine" && string.IsNullOrWhiteSpace(Missing))
            throw new ArgumentException("Indiquez le motif défavorable ou les pièces manquantes.");
    }
}

public sealed record OpinionEvent(string Action, string Actor, DateTimeOffset At, string? Reason = null);
public sealed record ArchitectureOpinion(string Id, string ProjectId, string? ScenarioId, OpinionText Text,
    int Version, string Status, string PreparedBy, OpinionEvent[] History, Dictionary<string,string>? Basis = null);

public sealed record OpinionDecision(string Id, string Choice, string Status, string? DecidedBy, DateOnly? DecidedOn);

public interface IOpinionBook
{
    IEnumerable<ArchitectureOpinion> Entries { get; }
    ILookup<string, OpinionDecision> ReadDecisions();
    Dictionary<string,string> Capture(string projectId, string? scenarioId);
    void Save(ArchitectureOpinion opinion);
}
