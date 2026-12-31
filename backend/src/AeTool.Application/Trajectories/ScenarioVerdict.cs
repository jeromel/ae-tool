using System.Text.Json.Serialization;
using AeTool.Core;

namespace AeTool.Application.Trajectories;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VerdictInput(string? Verdict, string? Reason, bool? Attested, string? Token);

/// <summary>042 : consigner la décision du comité. L'outil n'en débat pas : le valideur atteste qu'elle a eu lieu et en donne le motif.</summary>
public static class ScenarioVerdict
{
    public static ScenarioRefusal? Closed(Repository repo, string id) =>
        !repo.Scenarios.TryGetValue(id, out var s) ? ScenarioRefusal.Missing("Scénario introuvable.")
        : s.Status != ScenarioStatus.Proposed ? ScenarioRefusal.Conflict("Seul un scénario proposé peut être retenu ou écarté.") : null;

    /// <summary>Empreinte de ce que le comité a vu, scénarios de départ compris.</summary>
    public static string Token(Repository repo, string id) => StepPublishing.Stamp(Projection.ScenariosOf(repo, repo.Scenarios[id]));

    public static bool SamePerson(Scenario s, string user) => s.Participants?.PreparedBy(user) == true;

    public static ScenarioRefusal? Apply(Repository repo, string id, VerdictInput input, string user, DateTime now)
    {
        if (Closed(repo, id) is { } closed) return closed;
        if (input.Token != Token(repo, id)) return ScenarioRefusal.Conflict("Le scénario a changé depuis son ouverture. Relisez-le avant de décider.");
        if (input.Verdict is not (ScenarioStatus.Retained or ScenarioStatus.Rejected)) return ScenarioRefusal.Invalid("Choisissez « Retenu » ou « Écarté ».");
        if (input.Attested != true) return ScenarioRefusal.Invalid("Attestez que la décision a été prise en comité.");
        var reason = Text.Visible(input.Reason ?? "").Trim().ReplaceLineEndings(" ");
        if (reason.Length is < 3 or > 1000) return ScenarioRefusal.Invalid("Donnez le motif de la décision, en 1 000 caractères au plus.");
        var s = repo.Scenarios[id];
        if (input.Verdict == ScenarioStatus.Retained && s.StartScenarioId is { } from
            && repo.Scenarios.GetValueOrDefault(from) is { Status: not (ScenarioStatus.Retained or ScenarioStatus.Done) } start)
            return ScenarioRefusal.Conflict($"Ce scénario part de « {start.Name} », qui n'est pas retenu : décidez d'abord de celui-ci.");
        var alone = SamePerson(s, user);
        s.Participants = (s.Participants ?? new ScenarioParticipants()) with { Decider = user };
        var before = s.Motif;
        (s.Status, s.Motif, s.UpdatedBy, s.UpdatedAt) = (input.Verdict, reason, user, now);
        repo.Log(user, input.Verdict == ScenarioStatus.Retained ? "Scénario retenu" : "Scénario écarté", "scenario", id, [new("Motif", before, reason)],
            $"« {s.Name} » · décision du comité attestée" + (alone ? " · même personne pour le plan et la décision" : ""));
        return null;
    }
}
