using AeTool.Application.Projects;
using System.Text;
using System.Text.Json;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

/// <summary>Portefeuille applicatif et notation d'urbanisation.</summary>
public static class PortfolioEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/portfolio", (Workspace ws) => ws.Read((repo, an) => new
        {
            Grid = repo.Metamodel.Scoring,
            Rows = repo.Assessments.Values.Where(a => repo.Objects.TryGetValue(a.ObjectId, out var o) && !o.Archived).Select(a =>
            {
                var o = repo.Objects[a.ObjectId];
                return new
                {
                    o.Id, o.Name, UrbaId = o.Get(UrbaImporter.IdKey),
                    Domain = o.Get(UrbaImporter.Prefix + "Domaine métier"), State = o.Get(UrbaImporter.Prefix + "État actuel"),
                    KeyPerson = o.Get(UrbaImporter.Prefix + "Dépendance personne clé"),
                    Database = o.Get(UrbaImporter.Prefix + "Base de données / référentiel utilisé"),
                    Horizon = o.Get(UrbaImporter.Prefix + "Horizon connu"),
                    InArchi = o.Source == "archi",
                    a.Cm, a.Need, a.RetainedDecision,
                    Result = ScoringEngine.Evaluate(repo.Metamodel.Scoring, a, an.IsRetired(o)),
                };
            }).OrderBy(r => r.UrbaId),
            // Les applications pas encore notées : le Portefeuille montre aussi le travail qui reste (revue de Camille, 03/12).
            Unrated = repo.ActiveObjects.Where(o => Notation.IsScorable(repo, o) && !repo.Assessments.ContainsKey(o.Id))
                .Select(o => new { o.Id, o.Name, InArchi = o.Source == "archi" }).OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase),
        }));

        api.MapGet("/portfolio/{id}", (Workspace ws, string id) => ws.Read((repo, an) =>
        {
            if (!repo.Objects.TryGetValue(id, out var o)) return Results.NotFound();
            var a = repo.Assessments.GetValueOrDefault(id) ?? ScoringEngine.Blank(repo.Metamodel.Scoring, id);
            return Results.Ok(new { Assessment = a, Result = ScoringEngine.Evaluate(repo.Metamodel.Scoring, a, an.IsRetired(o)), Grid = repo.Metamodel.Scoring });
        }));

        api.MapPut("/portfolio/{id}", (Workspace ws, string id, Assessment input, HttpRequest req) =>
        {
            var outcome = ws.Write(repo => PlanningCommands.Rate(repo, id, input, User(req)));
            if (outcome.Error is { } error) return Results.BadRequest(new { error });
            return outcome.Value is null ? Results.NotFound() : Results.Ok(outcome.Value);
        });
    }
}
