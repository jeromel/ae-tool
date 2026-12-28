namespace AeTool.Core;

/// <summary>Capacités du registre pendant une transaction. Les objets du SI sont seulement référencés.</summary>
public interface IDecisionBook
{
    ArchDecision? ById(string id);
    ArchDecision? ByToken(string token);
    bool HasObject(string id);
    string? OpinionProject(string id, bool requireCurrent);
    void AddDecision(ArchDecision decision);
    void RecordAction(string id, string action, string user, DateTime at);
}
