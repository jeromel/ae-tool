using AeTool.Core;

namespace AeTool.Application.Decisions;

/// <summary>Vérifier la version, décider et enregistrer sous le même verrou.
/// Une absence renvoie null. Un refus ne produit aucune écriture.</summary>
public interface IDecisionWriter
{
    ActDecision.Result? Enact(string id, int version, string user, EnactmentRequest request);
}

public static class ActDecision
{
    public sealed record Result(string Id, int Version, string Status);

    public static Result? Execute(IDecisionWriter writer, string id, int version, bool attested, bool openFollowUp, string user, string? comment) =>
        writer.Enact(id, version, user, new EnactmentRequest(attested, openFollowUp, comment));
}
