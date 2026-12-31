using System.Text.Json.Serialization;

namespace AeTool.Core;

// Décision 033 : le registre des décisions d'architecture (lot 1). Un enregistrement du produit, hors du métamodèle :
// `Repository.Decisions` n'est jamais recopié par la projection d'une vue (033 §1, règle durable). Toutes les règles du
// §3 sont ici, testées sans l'API ; l'API ne fait que les appeler, avec les droits du §4.

public static class DecisionNatures
{
    public const string Transitional = "transitoire", Target = "cible", ToSpecify = "à préciser";
    public static readonly string[] All = { Transitional, Target, ToSpecify };
}

public static class DecisionStatuses
{
    /// <summary>Non tranchée : jamais présentée comme actée (033 §3 règle 1).</summary>
    public const string Track = "piste";
    /// <summary>Rapportée : à confirmer, quelle que soit sa nature (règle 2).</summary>
    public const string Reported = "rapportée";
    public const string Enacted = "actée", Replaced = "remplacée", Cancelled = "annulée";
    public static readonly string[] All = { Track, Reported, Enacted, Replaced, Cancelled };
    /// <summary>En vigueur ou en attente : ni remplacée, ni annulée.</summary>
    public static bool IsLive(string status) => status is Track or Reported or Enacted;
}

public static class DecisionRealisations
{
    public const string Unknown = "inconnue", Planned = "envisagée", InProgress = "en cours", Done = "réalisée", Abandoned = "abandonnée";
    public static readonly string[] All = { Unknown, Planned, InProgress, Done, Abandoned };
}

/// <summary>Les actions de l'historique d'une décision ; le journal général n'en reçoit que ce mot (033 §4 point 5).</summary>
public static class DecisionActions
{
    public const string Created = "consignée", Corrected = "corrigée", Flagged = "signalée à réexaminer", Enacted = "actée",
        Maintained = "maintenue", Closed = "suivi clos", Replaced = "remplacée", Cancelled = "annulée", TookOver = "suivi repris";
}

public sealed class DecisionFollowUp
{
    /// <summary>Texte libre (033, tranché par Colbert) : une personne, une équipe ou une instance, avec ou sans compte.</summary>
    public string? Pilot { get; set; }
    /// <summary>« Quand y revenir » : un rappel pour un humain, que rien ne détecte (§3 règle 4).</summary>
    public string? WhenToReturn { get; set; }
    public DateOnly? ReviewDate { get; set; }
    public string? ExitCondition { get; set; }
    /// <summary>Ouvert, une fois la décision actée (transitoire) ou à la demande ; clos avec une justification.</summary>
    public bool Open { get; set; }
    public string? ClosingJustification { get; set; }
}

public sealed class DecisionEvent
{
    public DateTime At { get; set; }
    public string User { get; set; } = "";
    public string Action { get; set; } = "";
    public string? Comment { get; set; }
    /// <summary>Une correction : l'avant et l'après de chaque champ (§3 règle 9).</summary>
    public List<FieldChange>? Changes { get; set; }
}

public sealed class ArchDecision
{
    public string Id { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Choice { get; set; } = "";
    public string Nature { get; set; } = "";
    public string Status { get; set; } = DecisionStatuses.Reported;
    public string? Motive { get; set; }
    public string? Frame { get; set; }
    public string? DecidedBy { get; set; }
    public string? Reservations { get; set; }
    public DateOnly? DecidedOn { get; set; }
    /// <summary>La cible, en texte ; ou <see cref="TargetToDefine"/>. Aucun produit ni scénario requis.</summary>
    public string? Target { get; set; }
    public bool TargetToDefine { get; set; }
    public string Realisation { get; set; } = DecisionRealisations.Unknown;
    public DecisionFollowUp FollowUp { get; set; } = new();
    /// <summary>Signalée « à réexaminer » à la main ; levé par un maintien, une clôture, un remplacement ou une annulation.</summary>
    public bool Flagged { get; set; }
    /// <summary>Objets et projets liés, par identifiant. Un objet archivé reste lié (§3 règle 10).</summary>
    public List<string> Links { get; set; } = new();
    /// <summary>Citation d'un avis rendu (039). Réservée au registre et au dossier d'avis.</summary>
    public string? OpinionId { get; set; }
    /// <summary>Format de <see cref="DocumentLinks"/>, sans la case « visible dans les vues exportées ».</summary>
    public string? Documents { get; set; }
    public string? SuccessorId { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string UpdatedBy { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
    /// <summary>Version de concurrence (033 §5) : toute écriture envoie la version lue ; une version périmée reçoit 409.</summary>
    public int Version { get; set; } = 1;
    /// <summary>Jeton du formulaire de création : un second envoi rend la décision déjà créée.</summary>
    public string? CreationToken { get; set; }
    public List<DecisionEvent> History { get; set; } = new();

    [JsonIgnore] public bool Followed => FollowUp.Open && DecisionStatuses.IsLive(Status);
}

/// <summary>Une écriture refusée par une règle (400) ; rien n'est écrit.</summary>
public sealed class DecisionRefusedException(string message, string? field = null) : InvalidOperationException(message)
{
    /// <summary>Le premier champ invalide : le formulaire y porte le curseur.</summary>
    public string? Field { get; } = field;
}

/// <summary>Une version périmée (409) ; rien n'est écrit.</summary>
public sealed class DecisionConflictException(int current) : InvalidOperationException("La décision a été modifiée depuis votre lecture.")
{
    public int Current { get; } = current;
}

/// <summary>Ce que le formulaire envoie ; null : champ non transmis (une correction ne touche que ce qu'elle transmet).</summary>
public sealed record DecisionInput(
    string? Subject = null, string? Choice = null, string? Nature = null, string? Motive = null, string? Frame = null,
    string? DecidedBy = null, string? Reservations = null, string? DecidedOn = null, string? Target = null, bool? TargetToDefine = null,
    string? Realisation = null, string? Pilot = null, string? WhenToReturn = null, string? ReviewDate = null, string? ExitCondition = null,
    List<string>? Links = null, string? Documents = null, string? OpinionId = null);

/// <summary>Le sort du suivi ouvert d'une décision qu'on remplace ou annule (§3 règles 7 et 8).</summary>
public sealed record FollowUpFate(bool TakeOver, string? Justification);

public static class DecisionRegister
{
    public const string TargetToDefineLabel = "Cible à définir";
    public const string Unset = "Non renseigné";
    public const string Attestation = DecisionEnactment.Attestation;
    public const string Kind = "décision";
    public const string OpinionChangeField = "avis d’architecture cité";
    private static readonly TimeZoneInfo Paris = FindParis();

    private static TimeZoneInfo FindParis()
    {
        foreach (var id in new[] { "Europe/Paris", "Romance Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { }
        return TimeZoneInfo.Utc;
    }

    /// <summary>Aujourd'hui, en date civile au fuseau Europe/Paris, sur une horloge qu'on remplace dans les tests (§3 règle 4).</summary>
    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Paris).DateTime);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static DateOnly? Day(string? s, string field, string label)
    {
        if (Clean(s) is not { } v) return null;
        if (DateOnly.TryParseExact(v, "yyyy-MM-dd", out var d)) return d;
        throw new DecisionRefusedException($"{label} : date attendue (AAAA-MM-JJ).", field);
    }

    // ------------------------------------------------------------ Consigner

    /// <summary>
    /// Consigne une décision. Le statut suit le bouton (033 §6) : « Enregistrer » donne « rapportée », « Ce n'est encore qu'une
    /// piste » une piste, « Enregistrer et acter… » une décision actée, avec l'attestation. Un jeton déjà vu rend la décision
    /// qu'il a créée, sans en créer une seconde (§5).
    /// </summary>
    public static ArchDecision Create(IDecisionBook repo, DecisionInput input, string status, bool attested, string user, DateTime now, string? token)
    {
        if (Clean(token) is { } t && repo.ByToken(t) is { } already) return already;
        if (status is not (DecisionStatuses.Track or DecisionStatuses.Reported or DecisionStatuses.Enacted))
            throw new DecisionRefusedException("Une décision se consigne comme piste, rapportée ou actée.");
        if (status == DecisionStatuses.Enacted) DecisionEnactment.RequireAttestation(attested);
        var d = new ArchDecision { Id = "dec-" + Guid.NewGuid().ToString("N")[..12], Status = status, CreatedBy = user, CreatedAt = now, CreationToken = Clean(token) };
        Apply(repo, d, input, creating: true);
        if (status == DecisionStatuses.Enacted) Enact(d, DecisionEnactment.AtCreation(d.Nature));
        d.UpdatedBy = user; d.UpdatedAt = now;
        d.History.Add(new DecisionEvent { At = now, User = user, Action = DecisionActions.Created, Comment = status == DecisionStatuses.Enacted ? Attestation : null });
        repo.AddDecision(d);
        Journal(repo, user, now, d.Id, DecisionActions.Created);
        if (status == DecisionStatuses.Enacted) Journal(repo, user, now, d.Id, DecisionActions.Enacted);
        return d;
    }

    /// <summary>
    /// Pose les champs transmis et vérifie la décision entière, avant toute écriture dans le référentiel : une saisie refusée
    /// ne laisse rien. Renvoie l'avant et l'après de chaque champ changé.
    /// </summary>
    private static List<FieldChange> Apply(IDecisionBook repo, ArchDecision d, DecisionInput i, bool creating)
    {
        // On travaille sur une copie : la décision n'est touchée qu'une fois tout vérifié.
        var subject = i.Subject is null ? d.Subject : Clean(i.Subject) ?? "";
        var choice = i.Choice is null ? d.Choice : Clean(i.Choice) ?? "";
        var nature = i.Nature is null ? d.Nature : Clean(i.Nature) ?? "";
        var target = i.Target is null ? d.Target : Clean(i.Target);
        var toDefine = i.TargetToDefine ?? d.TargetToDefine;
        var realisation = i.Realisation is null ? d.Realisation : Clean(i.Realisation) ?? DecisionRealisations.Unknown;
        if (subject.Length == 0) throw new DecisionRefusedException("Le sujet est obligatoire.", "subject");
        if (choice.Length == 0) throw new DecisionRefusedException(d.Status == DecisionStatuses.Track ? "Dites ce que l'on propose." : "Le choix est obligatoire.", "choice");
        if (!DecisionNatures.All.Contains(nature)) throw new DecisionRefusedException("Choisissez la nature : transitoire, cible ou à préciser.", "nature");
        if (nature == DecisionNatures.Transitional && target is null && !toDefine)
            throw new DecisionRefusedException($"Une décision transitoire dit sa cible, ou « {TargetToDefineLabel} ».", "target");
        if (!DecisionRealisations.All.Contains(realisation)) throw new DecisionRefusedException("Réalisation inconnue.", "realisation");
        // Changer un choix acté passe par un remplacement (§3 règle 9).
        if (!creating && d.Status == DecisionStatuses.Enacted && choice != d.Choice)
            throw new DecisionRefusedException("Un choix acté ne se corrige pas : remplacez la décision.", "choice");
        var decidedOn = i.DecidedOn is null ? d.DecidedOn : Day(i.DecidedOn, "decidedOn", "Date de la décision");
        var reviewDate = i.ReviewDate is null ? d.FollowUp.ReviewDate : Day(i.ReviewDate, "reviewDate", "Date de revue");
        var links = i.Links is null ? d.Links : i.Links.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
        if (i.Links is not null && links.FirstOrDefault(id => !repo.HasObject(id)) is { } unknown)
            throw new DecisionRefusedException($"Objet inconnu : {unknown}.", "links");
        var opinionId = i.OpinionId is null ? d.OpinionId : Clean(i.OpinionId);
        if (OpinionProblem(repo, opinionId, d.OpinionId, links) is { } opinionProblem)
            throw new DecisionRefusedException(opinionProblem, "opinionId");
        string? documents = d.Documents;
        if (i.Documents is not null)
        {
            if (DocumentLinks.Problem(i.Documents) is { } problem) throw new DecisionRefusedException(problem, "documents");
            // Sans la case « visible dans les vues exportées » : un registre ne sort pas (033 §2).
            var kept = DocumentLinks.Parse(i.Documents).Select(l => l with { Exported = false }).ToList();
            documents = kept.Count == 0 ? null : DocumentLinks.Format(kept);
        }

        var changes = new List<FieldChange>();
        void Set(string field, string? before, string? after, Action apply)
        {
            if (before == after) return;
            changes.Add(new FieldChange(field, before, after));
            apply();
        }
        Set("sujet", d.Subject, subject, () => d.Subject = subject);
        Set("choix", d.Choice, choice, () => d.Choice = choice);
        Set("nature", d.Nature, nature, () => d.Nature = nature);
        Set("cible", d.Target, target, () => d.Target = target);
        Set("cible à définir", d.TargetToDefine ? "oui" : null, toDefine ? "oui" : null, () => d.TargetToDefine = toDefine);
        Set("réalisation", d.Realisation, realisation, () => d.Realisation = realisation);
        Set("date de la décision", d.DecidedOn?.ToString("yyyy-MM-dd"), decidedOn?.ToString("yyyy-MM-dd"), () => d.DecidedOn = decidedOn);
        Set("date de revue", d.FollowUp.ReviewDate?.ToString("yyyy-MM-dd"), reviewDate?.ToString("yyyy-MM-dd"), () => d.FollowUp.ReviewDate = reviewDate);
        Set("éléments liés", string.Join(", ", d.Links), string.Join(", ", links), () => d.Links = links);
        Set(OpinionChangeField, d.OpinionId, opinionId, () => d.OpinionId = opinionId);
        Set("documents", d.Documents, documents, () => d.Documents = documents);
        if (i.Motive is not null) Set("motif", d.Motive, Clean(i.Motive), () => d.Motive = Clean(i.Motive));
        if (i.Frame is not null) Set("cadre", d.Frame, Clean(i.Frame), () => d.Frame = Clean(i.Frame));
        if (i.DecidedBy is not null) Set("qui a tranché", d.DecidedBy, Clean(i.DecidedBy), () => d.DecidedBy = Clean(i.DecidedBy));
        if (i.Reservations is not null) Set("réserves", d.Reservations, Clean(i.Reservations), () => d.Reservations = Clean(i.Reservations));
        if (i.Pilot is not null) Set("pilote", d.FollowUp.Pilot, Clean(i.Pilot), () => d.FollowUp.Pilot = Clean(i.Pilot));
        if (i.WhenToReturn is not null) Set("quand y revenir", d.FollowUp.WhenToReturn, Clean(i.WhenToReturn), () => d.FollowUp.WhenToReturn = Clean(i.WhenToReturn));
        if (i.ExitCondition is not null) Set("condition de sortie", d.FollowUp.ExitCondition, Clean(i.ExitCondition), () => d.FollowUp.ExitCondition = Clean(i.ExitCondition));
        return changes;
    }

    /// <summary>Une nouvelle citation désigne un avis rendu du projet lié. Un remplacement de l'avis conserve la citation existante.</summary>
    public static string? OpinionProblem(IDecisionBook book, string? opinionId, string? previous, IReadOnlyCollection<string> links)
    {
        if (opinionId is null) return null;
        var project = book.OpinionProject(opinionId, requireCurrent: opinionId != previous);
        return project is not null && links.Contains(project) ? null : "Choisissez un avis rendu d’un projet lié à la décision.";
    }

    // ------------------------------------------------------------ Les actions

    /// <summary>La décision à la version lue ; sinon 404 (null) ou 409, sans rien écrire.</summary>
    public static ArchDecision? Find(IDecisionBook repo, string id, int version)
    {
        if (repo.ById(id) is not { } d) return null;
        if (d.Version != version) throw new DecisionConflictException(d.Version);
        return d;
    }

    private static void Done(IDecisionBook repo, ArchDecision d, string user, DateTime now, string action, string? comment = null, List<FieldChange>? changes = null)
    {
        d.Version++;
        d.UpdatedBy = user; d.UpdatedAt = now;
        d.History.Add(new DecisionEvent { At = now, User = user, Action = action, Comment = comment, Changes = changes });
        Journal(repo, user, now, d.Id, action);
    }

    /// <summary>
    /// Le journal général : une ligne par action, avec la nature « décision », l'identifiant et l'action, sans aucun texte
    /// libre (033 §4 point 5) : ni sujet, ni choix, ni commentaire.
    /// </summary>
    private static void Journal(IDecisionBook repo, string user, DateTime now, string id, string action) =>
        repo.RecordAction(id, action, user, now);

    /// <summary>Corriger une erreur matérielle, avec l'avant et l'après (§3 règle 9). Contributeur.</summary>
    public static ArchDecision Correct(IDecisionBook repo, ArchDecision d, DecisionInput input, string user, DateTime now, string? comment)
    {
        if (!DecisionStatuses.IsLive(d.Status)) throw new DecisionRefusedException($"Une décision {d.Status} ne se corrige plus.");
        var changes = Apply(repo, d, input, creating: false);
        if (changes.Count > 0) Done(repo, d, user, now, DecisionActions.Corrected, Clean(comment), changes);
        return d;
    }

    /// <summary>Signaler « à réexaminer ». Contributeur.</summary>
    public static ArchDecision Flag(IDecisionBook repo, ArchDecision d, string user, DateTime now, string? comment)
    {
        if (!DecisionStatuses.IsLive(d.Status)) throw new DecisionRefusedException($"Une décision {d.Status} ne se réexamine plus.");
        if (d.Flagged) return d;
        d.Flagged = true;
        Done(repo, d, user, now, DecisionActions.Flagged, Clean(comment));
        return d;
    }

    private static void Enact(ArchDecision d, DecisionEnactment change)
    {
        d.Status = DecisionStatuses.Enacted;
        if (change.OpenFollowUp) d.FollowUp.Open = true;
        if (change.ClearClosure) d.FollowUp.ClosingJustification = null;
    }

    public static ArchDecision Act(IDecisionBook repo, ArchDecision d, bool attested, bool openFollowUp, string user, DateTime now, string? comment) =>
        Act(repo, d, new EnactmentRequest(attested, openFollowUp, comment), user, now);

    public static ArchDecision Act(IDecisionBook repo, ArchDecision d, EnactmentRequest request, string user, DateTime now)
    {
        var change = request.Decide(new DecisionToEnact(d.Status, d.Nature));
        Enact(d, change);
        Done(repo, d, user, now, DecisionActions.Enacted, change.HistoryComment);
        return d;
    }

    /// <summary>
    /// Maintenir : décider à nouveau, avec un motif et un nouveau repère, une date future ou un événement (§3 règle 5).
    /// Sans date, la décision reste dans « Sans date de revue ». Valideur.
    /// </summary>
    public static ArchDecision Maintain(IDecisionBook repo, ArchDecision d, string? motive, string? reviewDate, string? whenToReturn, DateOnly today, string user, DateTime now)
    {
        if (!d.Followed) throw new DecisionRefusedException("Seule une décision au suivi ouvert se maintient.");
        if (Clean(motive) is not { } m) throw new DecisionRefusedException("Maintenir demande un motif.", "motive");
        var date = Day(reviewDate, "reviewDate", "Date de revue");
        var when = Clean(whenToReturn);
        if (date is null && when is null) throw new DecisionRefusedException("Maintenir demande un nouveau repère : une date ou un événement.", "reviewDate");
        if (date is { } x && x <= today) throw new DecisionRefusedException("La nouvelle date de revue doit être future.", "reviewDate");
        var changes = new List<FieldChange>();
        if (date != d.FollowUp.ReviewDate) changes.Add(new FieldChange("date de revue", d.FollowUp.ReviewDate?.ToString("yyyy-MM-dd"), date?.ToString("yyyy-MM-dd")));
        if (when is not null && when != d.FollowUp.WhenToReturn) changes.Add(new FieldChange("quand y revenir", d.FollowUp.WhenToReturn, when));
        d.FollowUp.ReviewDate = date;
        if (when is not null) d.FollowUp.WhenToReturn = when;
        d.Flagged = false;
        Done(repo, d, user, now, DecisionActions.Maintained, m, changes);
        return d;
    }

    /// <summary>Clôturer le suivi, avec une justification ou un lien vers la preuve (§3 règle 6). Valideur.</summary>
    public static ArchDecision Close(IDecisionBook repo, ArchDecision d, string? justification, string user, DateTime now)
    {
        if (!d.Followed) throw new DecisionRefusedException("Le suivi n'est pas ouvert.");
        if (Clean(justification) is not { } j) throw new DecisionRefusedException("Clore le suivi demande une justification ou un lien vers la preuve.", "justification");
        CloseFollowUp(d, j);
        Done(repo, d, user, now, DecisionActions.Closed, j);
        return d;
    }

    private static void CloseFollowUp(ArchDecision d, string justification)
    {
        d.FollowUp.Open = false;
        d.FollowUp.ClosingJustification = justification;
        d.Flagged = false;
    }

    /// <summary>
    /// Le sort d'un suivi ouvert, vérifié avant toute écriture : repris par le successeur, ou clos avec une justification.
    /// </summary>
    private static void CheckFate(ArchDecision d, FollowUpFate? fate, ArchDecision? successor)
    {
        if (!d.Followed) return;
        if (fate is null) throw new DecisionRefusedException("Le suivi est ouvert : dites s'il est repris ou clos.", "followUp");
        if (fate.TakeOver)
        {
            if (successor is null) throw new DecisionRefusedException("Seul un remplacement reprend le suivi.", "followUp");
            if (successor.Followed) throw new DecisionRefusedException("Le successeur a déjà un suivi ouvert : closez celui-ci avec une justification.", "followUp");
        }
        else if (Clean(fate.Justification) is null) throw new DecisionRefusedException("Clore le suivi demande une justification.", "justification");
    }

    /// <summary>
    /// Remplacer (§3 règle 7) : le successeur est une décision actée, différente, et le remplacement ne forme pas de cycle. Le
    /// suivi ouvert est repris par le successeur ou clos, dans la même transaction : tout est vérifié avant d'écrire. Valideur.
    /// </summary>
    public static ArchDecision Replace(IDecisionBook repo, ArchDecision d, string? successorId, string? motive, FollowUpFate? fate, string user, DateTime now)
    {
        if (d.Status != DecisionStatuses.Enacted) throw new DecisionRefusedException("Seule une décision actée se remplace.");
        if (Clean(successorId) is not { } sid || repo.ById(sid) is not { } s)
            throw new DecisionRefusedException("Désignez la décision qui la remplace.", "successor");
        if (s.Id == d.Id) throw new DecisionRefusedException("Une décision ne se remplace pas par elle-même.", "successor");
        if (s.Status != DecisionStatuses.Enacted) throw new DecisionRefusedException("La décision qui remplace doit être actée.", "successor");
        // Pas de cycle : la chaîne des successeurs du successeur ne revient jamais à la décision remplacée.
        var seen = new HashSet<string>();
        for (var x = s; x.SuccessorId is { } next && seen.Add(x.Id); )
        {
            if (next == d.Id) throw new DecisionRefusedException("Ce remplacement formerait un cycle.", "successor");
            if (repo.ById(next) is not { } following) break;
            x = following;
        }
        CheckFate(d, fate, s);
        // Tout est vérifié : on écrit.
        if (d.Followed)
        {
            if (fate!.TakeOver)
            {
                s.FollowUp = new DecisionFollowUp { Pilot = d.FollowUp.Pilot, WhenToReturn = d.FollowUp.WhenToReturn, ReviewDate = d.FollowUp.ReviewDate, ExitCondition = d.FollowUp.ExitCondition, Open = true };
                d.FollowUp.Open = false;
                d.FollowUp.ClosingJustification = $"repris par la décision {s.Id}";
                d.Flagged = false;
                Done(repo, s, user, now, DecisionActions.TookOver, null);
            }
            else CloseFollowUp(d, Clean(fate.Justification)!);
        }
        d.Status = DecisionStatuses.Replaced;
        d.SuccessorId = s.Id;
        d.Flagged = false;
        Done(repo, d, user, now, DecisionActions.Replaced, Clean(motive));
        return d;
    }

    /// <summary>Annuler, avec un motif ; le suivi ouvert est clos dans la même transaction (§3 règle 8). Valideur.</summary>
    public static ArchDecision Cancel(IDecisionBook repo, ArchDecision d, string? motive, FollowUpFate? fate, string user, DateTime now)
    {
        if (!DecisionStatuses.IsLive(d.Status)) throw new DecisionRefusedException($"Une décision {d.Status} ne s'annule plus.");
        if (Clean(motive) is not { } m) throw new DecisionRefusedException("Annuler demande un motif.", "motive");
        if (fate?.TakeOver == true) throw new DecisionRefusedException("Seul un remplacement reprend le suivi.", "followUp");
        CheckFate(d, fate, null);
        if (d.Followed) CloseFollowUp(d, Clean(fate!.Justification)!);
        d.Status = DecisionStatuses.Cancelled;
        d.Flagged = false;
        Done(repo, d, user, now, DecisionActions.Cancelled, m);
        return d;
    }

    // ------------------------------------------------------------ Les questions (« À traiter », registre)

    /// <summary>« À confirmer » : toute décision rapportée, quelle que soit sa nature (§3 règle 2).</summary>
    public static bool ToConfirm(ArchDecision d) => d.Status == DecisionStatuses.Reported;

    /// <summary>
    /// « À réexaminer » : un suivi ouvert dont la date de revue est passée ou du jour, ou une décision signalée à la main. Une
    /// date inconnue ne vaut jamais retard (§3 règle 4).
    /// </summary>
    public static bool ToReview(ArchDecision d, DateOnly today) =>
        DecisionStatuses.IsLive(d.Status) && (d.Flagged || (d.Followed && d.FollowUp.ReviewDate is { } r && r <= today));

    /// <summary>« Sans pilote » : un suivi ouvert dont le pilote est vide après nettoyage des blancs.</summary>
    public static bool WithoutPilot(ArchDecision d) => d.Followed && Clean(d.FollowUp.Pilot) is null;

    /// <summary>« Sans date de revue » : un suivi ouvert sans date ; il n'est jamais en retard.</summary>
    public static bool WithoutReviewDate(ArchDecision d) => d.Followed && d.FollowUp.ReviewDate is null;

    /// <summary>« Cible à préciser » : une décision en vigueur de nature « à préciser », ou dont la cible est à définir.</summary>
    public static bool TargetToSpecify(ArchDecision d) =>
        DecisionStatuses.IsLive(d.Status) && (d.Nature == DecisionNatures.ToSpecify || (d.Nature == DecisionNatures.Transitional && d.TargetToDefine));

    public static class Questions
    {
        public const string ToConfirm = "a-confirmer", ToReview = "a-reexaminer", WithoutPilot = "sans-pilote", WithoutReviewDate = "sans-date-de-revue", TargetToSpecify = "cible-a-preciser";
        public static readonly string[] All = { ToConfirm, ToReview, WithoutPilot, WithoutReviewDate, TargetToSpecify };
    }

    /// <summary>Un seul calcul (032 §2 point 6) : les groupes de « À traiter », leurs compteurs et le registre filtré.</summary>
    public static Func<ArchDecision, bool> Question(string key, DateOnly today) => key switch
    {
        Questions.ToConfirm => ToConfirm,
        Questions.ToReview => d => ToReview(d, today),
        Questions.WithoutPilot => WithoutPilot,
        Questions.WithoutReviewDate => WithoutReviewDate,
        Questions.TargetToSpecify => TargetToSpecify,
        _ => throw new DecisionRefusedException($"Question inconnue : {key}."),
    };

    /// <summary>
    /// La recherche du registre : sans casse ni accents (<see cref="Text.Plain"/>), sur le sujet, le choix, la cible et le nom
    /// des objets liés (033 §4 point 4).
    /// </summary>
    public static bool Matches(Repository repo, ArchDecision d, string query)
    {
        var q = Text.Plain(query);
        if (q.Length == 0) return true;
        var names = d.Links.Select(id => repo.Objects.TryGetValue(id, out var o) ? o.Name : null);
        return new[] { d.Subject, d.Choice, d.Target }.Concat(names).Any(s => s is not null && Text.Plain(s).Contains(q, StringComparison.Ordinal));
    }

    /// <summary>Ordre du registre et de la fiche d'un objet : les choix en vigueur et les suivis ouverts d'abord (033 §6).</summary>
    public static IEnumerable<ArchDecision> Ordered(IEnumerable<ArchDecision> list, DateOnly today) =>
        list.OrderBy(d => DecisionStatuses.IsLive(d.Status) ? 0 : 1)
            .ThenBy(d => ToReview(d, today) ? 0 : ToConfirm(d) ? 1 : 2)
            .ThenBy(d => d.FollowUp.ReviewDate ?? DateOnly.MaxValue)
            .ThenBy(d => d.Subject, Text.Order);

    // ------------------------------------------------------------ « À traiter » (033 §6, 032 §2)

    private static WorkItem Item(ArchDecision d, string detail) => new(d.Id, d.Subject, detail, d.FollowUp.ReviewDate?.ToString("yyyy-MM-dd"), false);

    /// <summary>
    /// Les deux groupes de « À traiter » et la ligne des incomplètes. Mêmes fonctions que le registre filtré : chaque « voir »
    /// ouvre le registre sur la même question. Aucun ⚠ ; les incomplètes ne comptent pas dans le total de l'Accueil.
    /// </summary>
    public static List<WorkGroup> WorkGroups(Repository repo, DateOnly today)
    {
        var all = repo.Decisions.Values;
        List<WorkItem> Items(string key, Func<ArchDecision, string> detail) =>
            Ordered(all.Where(Question(key, today)), today).Select(d => Item(d, detail(d))).ToList();
        var confirm = Items(Questions.ToConfirm, d => $"{d.Nature}, à confirmer");
        var review = Items(Questions.ToReview, d => d.Flagged ? "signalée à réexaminer" : "date de revue atteinte");
        int Count(string key) => all.Count(Question(key, today));
        var parts = new[] { (Questions.WithoutPilot, "sans pilote"), (Questions.WithoutReviewDate, "sans date de revue"), (Questions.TargetToSpecify, "cible à préciser") }
            .Select(x => (x.Item1, x.Item2, n: Count(x.Item1))).Where(x => x.n > 0).ToList();
        var groups = new List<WorkGroup>
        {
            new("decisions-a-confirmer", "Décisions à confirmer", confirm.Count, confirm, "/decisions?question=" + Questions.ToConfirm, null),
            new("decisions-a-reexaminer", "Décisions à réexaminer", review.Count, review, "/decisions?question=" + Questions.ToReview, null),
        };
        if (parts.Count > 0)
            groups.Add(new WorkGroup("decisions-incompletes", "Décisions incomplètes", parts.Sum(p => p.n), new(), "/decisions?question=" + parts[0].Item1,
                string.Join(" · ", parts.Select(p => $"{p.n} {p.Item2}")), InTotal: false));
        return groups;
    }
}
