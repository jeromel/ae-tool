namespace AeTool.Core;

/// <summary>État nécessaire à l'arbitrage, indépendant du fichier du référentiel.</summary>
public sealed record DecisionToEnact(string Status, string Nature);

public sealed class EnactmentRequest(bool attested, bool openFollowUp, string? comment)
{
    public DecisionEnactment Decide(DecisionToEnact current) =>
        DecisionEnactment.Decide(current, attested, openFollowUp, comment);
}

/// <summary>Règle 3 de la décision 033. Le commentaire reste dans l'historique privé.</summary>
public sealed class DecisionEnactment
{
    public const string Attestation = "J'atteste que cet arbitrage a eu lieu";
    public bool OpenFollowUp { get; }
    public bool ClearClosure { get; }
    public string HistoryComment { get; }

    private DecisionEnactment(string nature, bool requested, string? comment)
    {
        ClearClosure = nature == DecisionNatures.Transitional;
        OpenFollowUp = ClearClosure || requested;
        HistoryComment = string.IsNullOrWhiteSpace(comment) ? Attestation : $"{Attestation}. {comment.Trim()}";
    }

    public static void RequireAttestation(bool attested)
    {
        if (!attested) throw new DecisionRefusedException($"Acter demande l'attestation : « {Attestation} ».", "attestation");
    }

    public static DecisionEnactment Decide(DecisionToEnact current, bool attested, bool openFollowUp, string? comment)
    {
        if (current.Status is not (DecisionStatuses.Track or DecisionStatuses.Reported))
            throw new DecisionRefusedException("Seule une piste ou une décision rapportée s'acte.");
        RequireAttestation(attested);
        return new(current.Nature, openFollowUp, comment);
    }

    internal static DecisionEnactment AtCreation(string nature) => new(nature, false, null);
}
