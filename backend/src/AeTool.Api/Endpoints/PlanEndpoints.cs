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
    }
}
