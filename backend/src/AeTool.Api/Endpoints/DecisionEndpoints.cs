using AeTool.Application.Decisions;
using System.Security.Claims;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

/// <summary>Consigner : la saisie, le bouton choisi (« piste », « rapportee », « actee »), l'attestation et le jeton du formulaire.</summary>
public sealed record DecisionCreateInput(DecisionInput? Decision, string? Statut, bool Atteste, string? Jeton);
public sealed record DecisionCorrectInput(int Version, DecisionInput? Decision, string? Commentaire);
/// <summary>
/// Une action de réexamen. <c>Suivi</c> : « reprendre » ou « clore » pour le suivi ouvert d'une décision remplacée ou annulée.
/// </summary>
public sealed record DecisionActionInput(int Version, bool Atteste = false, bool OuvrirSuivi = false, string? Motif = null, string? DateDeRevue = null,
    string? QuandYRevenir = null, string? Justification = null, string? Successeur = null, string? Suivi = null, string? Commentaire = null);

/// <summary>
/// Registre des décisions (033 §4) : cinq routes. La liste (avec recherche, question et objet), la fiche, consigner, corriger
/// et les actions. Toutes lisent et écrivent l'existant (<see cref="Workspace.ReadCurrent{T}"/>), fermé dans toute vue ; les
/// droits sont dans <see cref="Auth.AccessRules"/>. Une règle refusée rend 400 avec le champ fautif, une version périmée 409.
/// </summary>
public static class DecisionEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/decisions", (Workspace ws, string? q, string? question, string? objectId) => ws.ReadCurrent((repo, _) =>
        {
            var today = DecisionRegister.Today(ws.Clock);
            var result = ListDecisions.Execute(new DecisionReader(repo), today, q, question, objectId);
            return result is null
                ? Results.BadRequest(new { error = $"Question inconnue : {question}." })
                : Results.Ok(result);
        }));

        api.MapGet("/decisions/{id}", (Workspace ws, string id, HttpRequest req) =>
        {
            var sheet = ws.ReadDecisionSheet(id, IsValidator(req));
            return sheet is null ? Results.NotFound() : Results.Ok(sheet);
        });

        api.MapPost("/decisions", (Workspace ws, DecisionCreateInput input, HttpRequest req) => Guarded(req, () =>
        {
            var status = input.Statut switch
            {
                "piste" => DecisionStatuses.Track,
                "actee" => DecisionStatuses.Enacted,
                null or "" or "rapportee" => DecisionStatuses.Reported,
                _ => throw new DecisionRefusedException("Statut inconnu : piste, rapportee ou actee."),
            };
            // « Enregistrer et acter… » n'est offert qu'à qui peut acter (033 §4).
            if (status == DecisionStatuses.Enacted && !IsValidator(req)) return Results.Json(new { error = "Acter est réservé au valideur." }, statusCode: 403);
            ScopeClosedException.ThrowIfBusiness();
            return Results.Ok(ChangeDecision.Create(ws, input.Decision ?? new DecisionInput(), status,
                input.Atteste, User(req), input.Jeton));
        }));

        api.MapPut("/decisions/{id}", (Workspace ws, string id, DecisionCorrectInput input, HttpRequest req) => Guarded(req, () =>
        {
            ScopeClosedException.ThrowIfBusiness();
            var change = new ChangeDecision.Correct(input.Decision ?? new DecisionInput(), input.Commentaire);
            return Response(ChangeDecision.Execute(ws, id, input.Version, User(req), change));
        }));

        api.MapPost("/decisions/{id}/{action}", (Workspace ws, string id, string action, DecisionActionInput input, HttpRequest req) => Guarded(req, () =>
        {
            ScopeClosedException.ThrowIfBusiness();
            var user = User(req);
            if (action == "acter")
                return Response(ActDecision.Execute(ws, id, input.Version, input.Atteste, input.OuvrirSuivi, user, input.Commentaire));
            ChangeDecision.Change change = action switch
            {
                "signaler" => new ChangeDecision.Flag(input.Commentaire),
                "maintenir" => new ChangeDecision.Maintain(input.Motif, input.DateDeRevue, input.QuandYRevenir),
                "clore" => new ChangeDecision.Close(input.Justification),
                "remplacer" => new ChangeDecision.Replace(input.Successeur, input.Motif, input.Suivi, input.Justification),
                "annuler" => new ChangeDecision.Cancel(input.Motif, input.Suivi, input.Justification),
                _ => throw new DecisionRefusedException($"Action inconnue : {action}."),
            };
            return Response(ChangeDecision.Execute(ws, id, input.Version, user, change));
        }));
    }

    private static IResult Response(ActDecision.Result? result) =>
        result is null ? Results.NotFound() : Results.Ok(result);

    private static bool IsValidator(HttpRequest req) => Auth.Roles.AtLeast(req.HttpContext.User.FindFirstValue(ClaimTypes.Role), Auth.Roles.Validator);

    /// <summary>
    /// Les refus du registre : 400 sur un état projeté (les écritures portent sur l'existant, 033 §4 point 6), 400 avec le
    /// champ fautif pour une règle, 409 pour une version périmée, 409 pour un référentiel en lecture seule.
    /// </summary>
    private static IResult Guarded(HttpRequest req, Func<IResult> write)
    {
        if (req.Query.ContainsKey("etat"))
            return Results.BadRequest(new { error = "Une décision se consigne sur l'état actuel, jamais sur un état projeté." });
        try { return write(); }
        catch (DecisionRefusedException e) { return Results.BadRequest(new { error = e.Message, field = e.Field }); }
        catch (DecisionConflictException e) { return Results.Conflict(new { error = e.Message, version = e.Current }); }
        catch (ReadOnlyRepositoryException e) { return Results.Conflict(new { error = e.Message, readOnly = true }); }
    }
}
