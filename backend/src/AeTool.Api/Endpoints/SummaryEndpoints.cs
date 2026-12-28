using System.Security.Claims;
using System.Text;
using System.Text.Json;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

/// <summary>Synthèse du référentiel, qualité et journal.</summary>
public static class SummaryEndpoints
{
    public sealed record Pair(string Keep, string Retire, string? Token, bool ConfirmDifferentNames = false,
        Dictionary<string, string>? ImpactChoices = null);
    public sealed record IdentitySearch(string? Query, string? Keep);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/summary", (Workspace ws, HttpRequest req) => ws.Read((repo, an) => new
        {
            repo.ModelName,
            // 033 §7 : un référentiel d'une version plus récente s'ouvre en lecture seule ; le bandeau le dit.
            ReadOnly = ws.ReadOnly,
            SchemaVersion = ws.SchemaVersion,
            Objects = repo.ActiveObjects.Count(),
            Relationships = repo.ActiveRelationships.Count(),
            Diagrams = repo.ActiveDiagrams.Count(),
            Projects = an.Projects().Count(),
            Applications = repo.Assessments.Count,
            Layers = repo.Metamodel.Layers.OrderBy(l => l.Order).Select(l => new
            {
                l.Key, l.Label,
                Count = repo.ActiveObjects.Count(o => repo.Metamodel.LayerOf(o.TypeKey) == l.Key),
                Types = repo.ActiveObjects.Where(o => repo.Metamodel.LayerOf(o.TypeKey) == l.Key).GroupBy(o => o.TypeKey)
                    .Select(g => new { Key = g.Key, Label = repo.Metamodel.Type(g.Key)?.Label ?? g.Key, Count = g.Count() })
                    .OrderByDescending(t => t.Count),
            }),
            ToValidate = repo.ActiveObjects.Count(o => o.ValidationStatus == Validation.Proposed),
            // Même droit que la page du journal : il dit qui a fait quoi.
            Journal = AeTool.Api.Auth.Roles.AtLeast(req.HttpContext.User.FindFirstValue(ClaimTypes.Role), AeTool.Api.Auth.Roles.Validator)
                ? repo.Journal.AsEnumerable().Reverse().Take(8) : null,
        }));

        api.MapGet("/quality", (Workspace ws) => ws.Read((_, an) => an.Quality()));
        api.MapGet("/quality/coverage", (Workspace ws) => ws.Read((repo, _) =>
            QualityCoverage.Of(repo, DateOnly.FromDateTime(DateTime.Today))));
        // Recherche manuelle et arbitrages réservés aux administrateurs (AccessRules, écritures sous /quality).
        api.MapPost("/quality/identities/candidates", (Workspace ws, IdentitySearch search) =>
            ws.Read((repo, an) => IdentityAudit.Candidates(repo, an, search.Query, search.Keep)));
        api.MapPost("/quality/identities/preview", (Workspace ws, Pair pair) =>
            ws.Read((repo, _) => IdentityMerge.Review(repo, pair.Keep, pair.Retire)));
        api.MapPost("/quality/identities/merge", (Workspace ws, Pair pair, HttpRequest req) =>
        {
            if (string.IsNullOrEmpty(pair.Token)) return Results.BadRequest();
            var result = ws.WriteUndoable(repo => IdentityMerge.Review(repo, pair.Keep, pair.Retire, pair.Token, User(req),
                    pair.ConfirmDifferentNames, pair.ImpactChoices),
                r => r.Applied, User(req), _ => "Fusion de fiches", _ => null);
            return Results.Ok(result);
        });

        api.MapPost("/quality/identities/distinct", (Workspace ws, Pair pair, HttpRequest req) =>
        {
            if (string.IsNullOrEmpty(pair.Token)) return Results.BadRequest();
            MergeReview? result = null;
            ws.WriteDecision(repo =>
            {
                result = IdentityMerge.Review(repo, pair.Keep, pair.Retire, pair.Token, User(req), distinct: true);
                return result.Applied ? result : null;
            });
            return Results.Ok(result);
        });

        api.MapGet("/quality/identities", (Workspace ws) => ws.Read((repo, an) =>
            IdentityAudit.Find(repo).Select(m => new
            {
                m.Label, m.Type,
                Items = m.Objects.Select(o => new
                {
                    o.Id, o.Name, o.Source,
                    Refs = o.ExternalRefs.Where(p => !p.Key.StartsWith('@')).Select(p => $"{p.Key} · {p.Value}").ToArray(),
                    Incoming = an.Incoming(o.Id).Count(), Outgoing = an.Outgoing(o.Id).Count()
                }).ToArray()
            }).ToArray()));

        // Écarts au métamodèle : un résumé par code, puis les 200 premiers constats.
        api.MapGet("/quality/conformity", (Workspace ws) => ws.Read((repo, _) =>
        {
            var issues = Conformity.Check(repo);
            return new
            {
                Total = issues.Count,
                Summary = issues.GroupBy(i => i.Code).Select(g => new { Code = g.Key, Severity = g.First().Severity, Count = g.Count() }).OrderByDescending(x => x.Count),
                Issues = issues.Take(200),
            };
        }));
        // Journal filtrable et paginé (valideurs et administrateurs).
        api.MapGet("/journal", (Workspace ws, string? user, string? kind, string? q, DateTime? from, DateTime? to, int? offset, int? limit) => ws.Read((repo, _) =>
        {
            var found = JournalSearch.Apply(repo.Journal, new JournalFilter(user, kind, q, from, to)).ToList();
            var skip = Math.Max(offset ?? 0, 0);
            var take = Math.Clamp(limit ?? 50, 1, 500);
            return new
            {
                Total = found.Count, Offset = skip, Limit = take, Items = found.Skip(skip).Take(take),
                Users = repo.Journal.Select(e => e.User).Distinct().Order().ToList(), Kinds = JournalKinds.All,
            };
        }));
    }
}
