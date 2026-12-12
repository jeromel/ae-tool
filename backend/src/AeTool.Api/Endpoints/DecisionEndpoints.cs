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
    public sealed record Line(string Id, string Subject, string Choice, string Nature, string Status, string? Target, bool TargetToDefine,
        string? ReviewDate, string? WhenToReturn, bool FollowUpOpen, bool ToConfirm, bool ToReview, int Version);

    public sealed record LinkView(string Id, string Name, string? TypeKey, bool Archived, bool Exists);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/decisions", (Workspace ws, string? q, string? question, string? objectId) => ws.ReadCurrent((repo, _) =>
        {
            var today = DecisionRegister.Today(ws.Clock);
            IEnumerable<ArchDecision> list = repo.Decisions.Values;
            if (!string.IsNullOrWhiteSpace(objectId)) list = list.Where(d => d.Links.Contains(objectId));
            if (!string.IsNullOrWhiteSpace(question))
            {
                if (!DecisionRegister.Questions.All.Contains(question)) return Results.BadRequest(new { error = $"Question inconnue : {question}." });
                list = list.Where(DecisionRegister.Question(question, today));
            }
            if (!string.IsNullOrWhiteSpace(q)) list = list.Where(d => DecisionRegister.Matches(repo, d, q));
            var lines = DecisionRegister.Ordered(list, today).Select(d => LineOf(d, today)).ToList();
            return Results.Ok(new { Today = today.ToString("yyyy-MM-dd"), Decisions = lines, Counts = Counts(repo, today) });
        }));

        api.MapGet("/decisions/{id}", (Workspace ws, string id, HttpRequest req) => ws.ReadCurrent((repo, _) =>
            repo.Decisions.TryGetValue(id, out var d) ? Results.Ok(Sheet(repo, d, DecisionRegister.Today(ws.Clock), req)) : Results.NotFound()));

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
            var d = ws.Write(repo => DecisionRegister.Create(repo, input.Decision ?? new DecisionInput(), status, input.Atteste, User(req), Now(ws), input.Jeton));
            return Results.Ok(new { d.Id, d.Version, d.Status });
        }));

        api.MapPut("/decisions/{id}", (Workspace ws, string id, DecisionCorrectInput input, HttpRequest req) => Guarded(req, () =>
            Act(ws, id, input.Version, (repo, d) => DecisionRegister.Correct(repo, d, input.Decision ?? new DecisionInput(), User(req), Now(ws), input.Commentaire))));

        api.MapPost("/decisions/{id}/{action}", (Workspace ws, string id, string action, DecisionActionInput input, HttpRequest req) => Guarded(req, () =>
        {
            var user = User(req);
            var today = DecisionRegister.Today(ws.Clock);
            FollowUpFate? Fate() => input.Suivi switch
            {
                "reprendre" => new FollowUpFate(true, null),
                "clore" => new FollowUpFate(false, input.Justification),
                null or "" => null,
                _ => throw new DecisionRefusedException("Suivi : reprendre ou clore.", "followUp"),
            };
            Func<Repository, ArchDecision, ArchDecision> command = action switch
            {
                "signaler" => (repo, d) => DecisionRegister.Flag(repo, d, user, Now(ws), input.Commentaire),
                "acter" => (repo, d) => DecisionRegister.Act(repo, d, input.Atteste, input.OuvrirSuivi, user, Now(ws), input.Commentaire),
                "maintenir" => (repo, d) => DecisionRegister.Maintain(repo, d, input.Motif, input.DateDeRevue, input.QuandYRevenir, today, user, Now(ws)),
                "clore" => (repo, d) => DecisionRegister.Close(repo, d, input.Justification, user, Now(ws)),
                "remplacer" => (repo, d) => DecisionRegister.Replace(repo, d, input.Successeur, input.Motif, Fate(), user, Now(ws)),
                "annuler" => (repo, d) => DecisionRegister.Cancel(repo, d, input.Motif, Fate(), user, Now(ws)),
                _ => throw new DecisionRefusedException($"Action inconnue : {action}."),
            };
            return Act(ws, id, input.Version, command);
        }));
    }

    private static DateTime Now(Workspace ws) => ws.Clock.GetUtcNow().UtcDateTime;

    private static bool IsValidator(HttpRequest req) => Auth.Roles.AtLeast(req.HttpContext.User.FindFirstValue(ClaimTypes.Role), Auth.Roles.Validator);

    /// <summary>
    /// Une écriture sur une décision, en une transaction : la version est vérifiée, puis la règle ; un refus ne laisse rien
    /// (la copie de l'état d'avant est rendue si la commande échoue en route).
    /// </summary>
    private static IResult Act(Workspace ws, string id, int version, Func<Repository, ArchDecision, ArchDecision> command)
    {
        ScopeClosedException.ThrowIfBusiness();
        var d = ws.WriteDecision(repo => DecisionRegister.Find(repo, id, version) is { } found ? command(repo, found) : null);
        return d is null ? Results.NotFound() : Results.Ok(new { d.Id, d.Version, d.Status });
    }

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

    private static Line LineOf(ArchDecision d, DateOnly today) => new(d.Id, d.Subject, d.Choice, d.Nature, d.Status, d.Target, d.TargetToDefine,
        d.FollowUp.ReviewDate?.ToString("yyyy-MM-dd"), d.FollowUp.WhenToReturn, d.Followed, DecisionRegister.ToConfirm(d), DecisionRegister.ToReview(d, today), d.Version);

    /// <summary>Les compteurs des questions : un seul calcul avec la liste filtrée et « À traiter » (032 §2 point 6).</summary>
    public static Dictionary<string, int> Counts(Repository repo, DateOnly today) =>
        DecisionRegister.Questions.All.ToDictionary(k => k, k => repo.Decisions.Values.Count(DecisionRegister.Question(k, today)));

    private static object Sheet(Repository repo, ArchDecision d, DateOnly today, HttpRequest req)
    {
        var links = d.Links.Select(id => repo.Objects.TryGetValue(id, out var o)
            ? new LinkView(id, o.Name, o.TypeKey, o.Archived, true) : new LinkView(id, id, null, false, false)).ToList();
        var successor = d.SuccessorId is { } s && repo.Decisions.TryGetValue(s, out var x) ? new { x.Id, x.Subject } : null;
        var predecessors = repo.Decisions.Values.Where(p => p.SuccessorId == d.Id).Select(p => new { p.Id, p.Subject }).ToList();
        return new
        {
            Decision = d, Links = links, Successor = successor, Predecessors = predecessors,
            Documents = DocumentLinks.Parse(d.Documents),
            ToConfirm = DecisionRegister.ToConfirm(d), ToReview = DecisionRegister.ToReview(d, today),
            CanValidate = IsValidator(req),
        };
    }
}
