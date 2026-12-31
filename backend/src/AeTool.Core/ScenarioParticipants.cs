namespace AeTool.Core;

/// <summary>La dernière écriture du scénario peut être un verdict ou une publication.
/// Elle ne prouve donc pas à elle seule une intervention sur le plan.</summary>
public sealed record ScenarioParticipants(string? Creator = null, string? Editor = null, string? Decider = null)
{
    public bool PreparedBy(string user) => user == Creator || user == Editor;
    public bool PreviouslyInvolved(string user) => PreparedBy(user) || user == Decider;

    public string PublicationNote(string user) =>
        (PreparedBy(user) ? " · même personne pour le plan et la publication" : "") +
        (Decider == user ? " · même personne pour la décision et la publication" : "");
}
