using AeTool.Core;

namespace AeTool.Application.Trajectories;

/// <summary>Décision d’écriture à calculer sous le même verrou que la sauvegarde.</summary>
public sealed record PublicationCheck(PublishPlan? Approved, ScenarioRefusal? Refusal = null,
    List<PublishProblem>? Problems = null)
{
    public static PublicationCheck Confirm(Repository repo, string scenarioId, string stepId,
        PublishInput input, string user, DateTime utcNow)
    {
        if (StepPublishing.Closed(repo, scenarioId, stepId) is { } closed) return new(null, closed);
        var plan = StepPublishing.Plan(repo, scenarioId, stepId, input, user, utcNow);
        if (plan.Token != input.Token)
            return new(null, ScenarioRefusal.Conflict("Le référentiel ou le constat a changé depuis l'aperçu. Relisez l'aperçu avant de publier."));
        return plan.Problems.Count > 0 ? new(null, Problems: plan.Problems) : new(plan);
    }
}
