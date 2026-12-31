using System.Text.Json;
using AeTool.Core;

namespace AeTool.Api;

/// <summary>Copie à la demande des décisions consultées pendant une commande, sous verrou.</summary>
internal sealed class DecisionBook(Repository source) : IDecisionBook
{
    private readonly HashSet<string> _detached = new(source.Decisions.Comparer);
    public Dictionary<string, ArchDecision> Decisions { get; } = new(source.Decisions, source.Decisions.Comparer);
    public List<JournalEntry> Actions { get; } = new();

    public ArchDecision? ById(string id)
    {
        if (!Decisions.TryGetValue(id, out var current)) return null;
        if (!_detached.Add(id)) return current;
        return Decisions[id] = JsonSerializer.Deserialize<ArchDecision>(JsonSerializer.SerializeToUtf8Bytes(current))!;
    }

    public ArchDecision? ByToken(string token) =>
        Decisions.Values.FirstOrDefault(d => d.CreationToken == token) is { } existing ? ById(existing.Id) : null;

    public bool HasObject(string id) => source.Objects.ContainsKey(id);
    public string? OpinionProject(string id, bool requireCurrent) =>
        ((IDecisionBook)source).OpinionProject(id, requireCurrent);
    public void AddDecision(ArchDecision decision)
    {
        Decisions.Add(decision.Id, decision);
        _detached.Add(decision.Id);
    }

    public void RecordAction(string id, string action, string user, DateTime at) =>
        Actions.Add(new JournalEntry { At = at, User = user, Action = "Décision " + action,
            TargetKind = DecisionRegister.Kind, TargetId = id });
}
