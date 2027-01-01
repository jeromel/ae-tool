using AeTool.Core;

namespace AeTool.Application.Trajectories;

public sealed record ScenarioInput(string? Name, string? Description, string? Status, string? StartScenarioId, string? StartStepId, string? Motif = null);
public sealed record StepInput(string? Name, DateOnly? Date, bool? ClearDate, string? Description, int? Order, StepRef? After = null, bool? ClearAfter = null);

public enum ScenarioFailure { Invalid, Conflict, Missing }

public sealed record ScenarioRefusal(ScenarioFailure Kind, string? Message)
{
    public static ScenarioRefusal Invalid(string message) => new(ScenarioFailure.Invalid, message);
    public static ScenarioRefusal Conflict(string message) => new(ScenarioFailure.Conflict, message);
    public static ScenarioRefusal Missing(string? message = null) => new(ScenarioFailure.Missing, message);
}

/// <summary>Commandes de scénario exécutées dans la transaction de l'appelant.</summary>
public static class ScenarioEdits
{
    public static bool Editable(string status) => status is ScenarioStatus.Draft or ScenarioStatus.Proposed;

    public static ScenarioRefusal? Apply(Repository repo, string id, string user, string action,
        Func<Repository, Scenario, ScenarioRefusal?> change)
    {
        if (!repo.Scenarios.TryGetValue(id, out var scenario)) return ScenarioRefusal.Missing("Scénario introuvable.");
        if (!Editable(scenario.Status)) return ScenarioRefusal.Conflict("Ce scénario a été décidé en comité : il ne se modifie plus. Copiez-le pour proposer autre chose.");
        var failure = change(repo, scenario);
        if (failure is not null) return failure;
        scenario.Participants = (scenario.Participants ?? new ScenarioParticipants()) with { Editor = user };
        scenario.UpdatedBy = user;
        scenario.UpdatedAt = DateTime.UtcNow;
        repo.Log(user, action, "scenario", scenario.Id, null, $"« {scenario.Name} »");
        return null;
    }

    public static ScenarioRefusal? AddEnvisioned(Repository repo, Scenario scenario, EnvisionedInput input,
        string user, Func<string, string> newId)
    {
        var (obj, error) = TrajectoryChangePolicy.NewEnvisioned(repo.Metamodel, input, user, newId);
        if (obj is null) return ScenarioRefusal.Invalid(error!);
        scenario.Envisioned[obj.Id] = obj;
        return null;
    }

    public static ScenarioRefusal? AddChange(Repository repo, Scenario scenario, TrajectoryStep step,
        ChangeInput input, string user, Func<string, string> newId)
    {
        var policy = new TrajectoryChangePolicy(repo.Metamodel, repo.Objects, repo.Relationships,
            Projection.ScenariosOf(repo, scenario));
        var (plan, error) = policy.Prepare(input, user, newId);
        if (plan is null) return ScenarioRefusal.Invalid(error!);
        if (plan.Created is { } obj) scenario.Envisioned[obj.Id] = obj;
        step.Changes.Add(plan.Change);
        return null;
    }

    private static bool References(TrajectoryChange c, string id) =>
        c.ElementId == id || c.ReplacementId == id || c.Relation?.SourceId == id || c.Relation?.TargetId == id;

    public static ScenarioRefusal? Update(Repository repo, Scenario s, ScenarioInput input)
    {
        if (input.Status is { } proposed && !Editable(proposed))
            return ScenarioRefusal.Invalid("Ce statut se décide en comité, pas ici.");
        // Un lecteur voit un scénario proposé avec le contenu de son point de départ : aucun brouillon ne doit s'y trouver.
        if (input.Status == ScenarioStatus.Proposed && s.Status == ScenarioStatus.Draft
            && Projection.ScenariosOf(repo, s).FirstOrDefault(x => x.Id != s.Id && x.Status == ScenarioStatus.Draft) is { } draft)
            return ScenarioRefusal.Conflict($"Ce scénario part de « {draft.Name} », encore en brouillon : proposez d'abord celui-ci.");
        if (input.Status == ScenarioStatus.Draft && s.Status != ScenarioStatus.Draft
            && repo.Scenarios.Values.FirstOrDefault(x => x.Id != s.Id && x.Status != ScenarioStatus.Draft
                && Projection.ScenariosOf(repo, x).Any(y => y.Id == s.Id)) is { } child)
            return ScenarioRefusal.Conflict($"« {child.Name} » part de ce scénario et n'est plus en brouillon : remettez-le d'abord en brouillon.");
        if (input.Name is { } name) { if (name.Trim().Length == 0) return ScenarioRefusal.Invalid("Le nom ne peut pas être vide."); s.Name = name.Trim(); }
        if (input.Description is not null) s.Description = input.Description;
        if (input.Motif is not null) s.Motif = input.Motif.Trim().Length == 0 ? null : input.Motif.Trim().ReplaceLineEndings(" ");
        if (input.Status is { } status)
        {
            s.Status = status;
        }
        return null;
    }

    public static ScenarioRefusal? AddStep(Scenario s, StepInput input, Func<string, string> newId)
    {
        var order = s.Steps.Count == 0 ? 1 : s.Steps.Max(x => x.Order) + 1;
        s.Steps.Add(new TrajectoryStep { Id = newId("etp"), Name = string.IsNullOrWhiteSpace(input.Name) ? $"Étape {order}" : input.Name.Trim(), Order = order, Date = input.Date, Description = input.Description });
        return null;
    }

    public static ScenarioRefusal? UpdateStep(Repository repo, Scenario s, string stepId, StepInput input)
    {
        var step = s.Steps.FirstOrDefault(x => x.Id == stepId);
        if (step is null) return ScenarioRefusal.Missing();
        if (input.After is { } after)
        {
            // 031 §2 : un jalon dépend de l'étape d'un autre projet, pas d'une étape du même projet.
            if (!repo.Scenarios.TryGetValue(after.ScenarioId, out var other) || other.Steps.All(x => x.Id != after.StepId))
                return ScenarioRefusal.Invalid("L'étape dont dépend ce jalon est introuvable.");
            if (other.ProjectId == s.ProjectId) return ScenarioRefusal.Invalid("Un jalon dépend de l'étape d'un autre projet.");
        }
        if (input.Name is { Length: > 0 } n) step.Name = n.Trim();
        if (input.Description is not null) step.Description = input.Description;
        if (input.Date is not null) step.Date = input.Date;
        if (input.ClearDate == true) step.Date = null;
        if (input.ClearAfter == true) step.After = null;
        if (input.After is { } dependency)
            step.After = new StepRef { ScenarioId = dependency.ScenarioId, StepId = dependency.StepId };
        if (input.Order is { } target)
        {
            var ordered = s.Steps.OrderBy(x => x.Order).Where(x => x != step).ToList();
            ordered.Insert(Math.Clamp(target - 1, 0, ordered.Count), step);
            for (var i = 0; i < ordered.Count; i++) ordered[i].Order = i + 1;
        }
        return null;
    }

    public static ScenarioRefusal? RemoveStep(Repository repo, Scenario s, string stepId)
    {
        var step = s.Steps.FirstOrDefault(x => x.Id == stepId);
        if (step is null) return ScenarioRefusal.Missing();
        if (repo.Scenarios.Values.Any(x => x.StartStepId == stepId)) return ScenarioRefusal.Conflict("Un autre scénario part de cette étape.");
        if (s.Steps.Count == 1) return ScenarioRefusal.Invalid("Un scénario garde au moins une étape.");
        s.Steps.Remove(step);
        var i = 1;
        foreach (var x in s.Steps.OrderBy(x => x.Order)) x.Order = i++;
        return null;
    }

    public static ScenarioRefusal? UpdateEnvisioned(Repository repo, Scenario s, string objectId, EnvisionedInput input)
    {
        if (!s.Envisioned.TryGetValue(objectId, out var o)) return ScenarioRefusal.Missing();
        if (TrajectoryChangePolicy.Incomplete(input.Properties)) return ScenarioRefusal.Invalid(TrajectoryChangePolicy.IncompleteError);
        if (input.TypeKey is { } t) { if (repo.Metamodel.Type(t) is null) return ScenarioRefusal.Invalid("Type inconnu."); o.TypeKey = t; }
        if (input.Name is { Length: > 0 } n) o.Name = n.Trim();
        if (input.Documentation is not null) o.Documentation = input.Documentation;
        if (input.Properties is not null) o.Properties = input.Properties;
        return null;
    }

    public static ScenarioRefusal? RemoveEnvisioned(Repository repo, Scenario s, string objectId)
    {
        if (!s.Envisioned.ContainsKey(objectId)) return ScenarioRefusal.Missing();
        var used = repo.Scenarios.Values.SelectMany(x => x.Steps).SelectMany(x => x.Changes).Any(c => References(c, objectId));
        if (used) return ScenarioRefusal.Conflict("Des changements citent cet objet : retirez-les d'abord.");
        s.Envisioned.Remove(objectId);
        return null;
    }

    public static ScenarioRefusal? RemoveChange(Scenario s, string stepId, string changeId)
    {
        var step = s.Steps.FirstOrDefault(x => x.Id == stepId);
        if (step is null || step.Changes.RemoveAll(c => c.Id == changeId) == 0) return ScenarioRefusal.Missing();
        return null;
    }

    public static (Scenario? Scenario, ScenarioRefusal? Failure) Create(Repository repo, string id, ScenarioInput input,
        string user, Func<string, string> newId)
    {
        if (!repo.Objects.TryGetValue(id, out var project) || project.Archived || !repo.Metamodel.IsA(project.TypeKey, Roles.Project))
            return (null, ScenarioRefusal.Missing("Projet introuvable."));
        if (string.IsNullOrWhiteSpace(input.Name)) return (null, ScenarioRefusal.Invalid("Donnez un nom au scénario."));
        if (input.StartScenarioId is not null)
        {
            if (!repo.Scenarios.TryGetValue(input.StartScenarioId, out var parent) || parent.Steps.All(x => x.Id != input.StartStepId))
                return (null, ScenarioRefusal.Invalid("Point de départ introuvable."));
        }
        var now = DateTime.UtcNow;
        var s = new Scenario
        {
            Id = newId("scn"), ProjectId = id, Name = input.Name.Trim(), Description = input.Description,
            StartScenarioId = input.StartScenarioId, StartStepId = input.StartScenarioId is null ? null : input.StartStepId,
            CreatedBy = user, CreatedAt = now, Participants = new(Creator: user),
            Steps = { new TrajectoryStep { Id = newId("etp"), Name = "Étape 1", Order = 1 } },
        };
        repo.Scenarios[s.Id] = s;
        repo.Log(user, "Scénario créé", "scenario", s.Id, null, $"« {s.Name} » pour le projet « {project.Name} »");
        return (s, null);
    }

    public static ScenarioRefusal? Delete(Repository repo, string id, string user)
    {
        if (!repo.Scenarios.TryGetValue(id, out var s)) return ScenarioRefusal.Missing();
        if (!ScenarioEdits.Editable(s.Status)) return ScenarioRefusal.Conflict("Un scénario décidé en comité ne se supprime pas.");
        if (repo.Scenarios.Values.Any(x => x.StartScenarioId == id)) return ScenarioRefusal.Conflict("D'autres scénarios partent de celui-ci : supprimez-les d'abord.");
        if (repo.Scenarios.Values.Any(x => x.FieldReturn?.OriginScenarioId == id) || repo.FieldReturnReceipts.Values.Any(x => x.OriginScenarioId == id))
            return ScenarioRefusal.Conflict("Un constat de terrain cite ce scénario : conservez-le pour garder la provenance.");
        repo.Scenarios.Remove(id);
        repo.Log(user, "Scénario supprimé", "scenario", id, null, $"« {s.Name} »");
        return null;
    }

    public static Scenario Duplicate(Repository repo, Scenario s, string user, Func<string, string> newId)
    {
        var copy = Projection.CloneScenario(s, newId);
        copy.Name = s.Name + " (copie)"; copy.Status = ScenarioStatus.Draft;
        copy.Participants = new(Creator: user);
        copy.CreatedBy = user; copy.CreatedAt = DateTime.UtcNow; copy.UpdatedAt = null; copy.UpdatedBy = null;
        repo.Scenarios[copy.Id] = copy;
        repo.Log(user, "Scénario copié", "scenario", copy.Id, null, $"« {copy.Name} »");
        return copy;
    }
}
