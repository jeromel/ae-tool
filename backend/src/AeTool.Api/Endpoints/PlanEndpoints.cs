using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

/// <summary>
/// Plan de création (lot 3, EV-14) : simuler, puis appliquer en une écriture, l'ajout ou la modification d'une étape et la
/// création d'un processus. La simulation n'écrit rien ; l'application refuse tant qu'une ligne est « à choisir ».
/// </summary>
public static class PlanEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/plan/completion", (Workspace ws, string champ, string? q) =>
            ws.ReadCurrent((repo, _) => Results.Ok(new CreationPlan(repo).Suggest(champ, q).Select(c => new
            {
                c.Id, c.Name, c.TypeKey, TypeLabel = repo.Metamodel.Type(c.TypeKey)?.Label ?? c.TypeKey,
            }))));

        api.MapPost("/plan/simulation", (Workspace ws, PlanInput input, HttpRequest req) =>
            ws.ReadCurrent((repo, _) => Results.Ok(new CreationPlan(repo, User(req)).Simulate(input))));

        api.MapPost("/plan/application", (Workspace ws, PlanInput input, HttpRequest req) => ws.Write(repo =>
        {
            var result = new CreationPlan(repo, User(req)).Apply(input);
            return result.Applied ? Results.Ok(result) : Results.UnprocessableEntity(result);
        }));

        // Tranche 1b : « Nouveau processus » par collage d'une liste (« # Phase » ouvre une phase, chaque ligne est une étape).
        api.MapPost("/plan/collage/simulation", (Workspace ws, PasteInput input, HttpRequest req) =>
            ws.ReadCurrent((repo, _) => Results.Ok(Paste(new CreationPlan(repo, User(req)), input, apply: false))));

        api.MapPost("/plan/collage/application", (Workspace ws, PasteInput input, HttpRequest req) => ws.Write(repo =>
        {
            var result = Paste(new CreationPlan(repo, User(req)), input, apply: true);
            return result.Plan.Applied ? Results.Ok(result) : Results.UnprocessableEntity(result);
        }));
    }

    public sealed class PasteInput
    {
        public string? NewProcessName { get; set; }
        public string? Capability { get; set; }
        public string? Text { get; set; }
        public Dictionary<string, string> Choices { get; set; } = new();
    }

    public sealed record PastePhase(string? Name, List<string> Steps);
    public sealed record PasteResult(PlanResult Plan, List<PastePhase> Phases, int StepCount);

    private static PasteResult Paste(CreationPlan plan, PasteInput input, bool apply)
    {
        var (result, list) = plan.PasteList(new PlanInput { NewProcessName = input.NewProcessName, Capability = input.Capability, Choices = input.Choices }, input.Text, apply);
        return new PasteResult(result, list.Phases.Select(p => new PastePhase(p.Phase, p.Steps)).ToList(), list.StepCount);
    }
}
