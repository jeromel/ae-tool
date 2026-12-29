namespace AeTool.Application.Continuity;

/// <summary>Ce que le dossier ouvert dit de lui-même. Numéros au hasard, aucun contenu du référentiel.</summary>
/// <param name="State">Numéro du dernier enregistrement.</param>
/// <param name="At">Sa date, pour l'affichage seulement.</param>
/// <param name="Place">Emplacement où il a été écrit.</param>
/// <param name="Seen">Par emplacement, les états dont celui-ci descend.</param>
/// <param name="Resumed">Un ancien état a été repris un jour, avec revue des comptes. Suit le dossier, transferts compris.</param>
/// <param name="Pending">Suivi commencé, premier repère pas encore écrit : une coupure à ce moment n'est pas un repère effacé.</param>
public sealed record Track(string State, DateTime At, string? Place, Dictionary<string, string[]> Seen, bool Resumed = false, bool Pending = false);

/// <summary>Une levée, ou un refus d'expliquer, gardé dans le repère.</summary>
public sealed record Resume(DateTime At, string Reason, string? Known, DateTime? KnownAt, string? Opened, DateTime? OpenedAt, string? AccountId);

/// <summary>Le repère : dernier état connu à un emplacement, gardé hors du dossier et de son trousseau (décision 043).</summary>
public sealed record Witness(string Place, string State, DateTime At, List<Resume> Resumes);

public enum Continuity
{
    /// <summary>L'état ouvert est le dernier connu, ou sa suite.</summary>
    Follows,
    /// <summary>Dossier jamais suivi, sans repère : suivi à partir d'aujourd'hui.</summary>
    FirstTracking,
    /// <summary>L'état ouvert est plus ancien que le dernier connu, ou n'en est pas la suite.</summary>
    Behind,
    /// <summary>Dossier déjà suivi, aucun repère à cet emplacement : nouveau poste, déplacement ou repère effacé.</summary>
    NoWitness,
    /// <summary>Le repère existe mais ne se lit pas.</summary>
    Unreadable,
}

/// <summary>Règle pure : aucune heure comparée, aucune intention devinée. Une personne donne la raison.</summary>
public static class ContinuityRule
{
    public static Continuity Judge(Track? opened, Witness? known, bool unreadable) =>
        unreadable ? Continuity.Unreadable
        : known is null ? opened is null or { Pending: true } ? Continuity.FirstTracking : Continuity.NoWitness
        : opened is not null && (opened.State == known.State || opened.Seen.GetValueOrDefault(known.Place)?.Contains(known.State) == true)
            ? Continuity.Follows : Continuity.Behind;

    /// <summary>
    /// L'enregistrement suivant. <paramref name="confirmed"/> est l'état que le repère de <paramref name="place"/> porte vraiment :
    /// s'il a pris du retard, le dossier reste reconnu comme sa suite.
    /// </summary>
    public static Track Next(Track? current, string? place, string? confirmed, DateTime now)
    {
        var seen = current?.Seen.ToDictionary(p => p.Key, p => p.Value) ?? new();
        // Toujours ce que le repère d'ici porte vraiment, même si l'état ouvert vient d'un autre poste.
        if (place is not null && confirmed is not null) seen[place] = [confirmed];
        if (current?.Place is { } from) seen[from] = (seen.GetValueOrDefault(from) ?? []).Append(current.State).Distinct().ToArray();
        return new(NewId(), now, place, seen, current?.Resumed == true);
    }

    public static string NewId() => Guid.NewGuid().ToString("N");
}

/// <summary>Raisons proposées à la personne qui rouvre l'outil. Liste fermée.</summary>
public static class ResumeReasons
{
    public const string Unknown = "inconnu";
    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        ["restauration"] = "une copie plus ancienne a été remise volontairement",
        ["panne"] = "reprise après une panne",
        ["nouveau-poste"] = "nouveau poste, nouveau profil ou dossier déplacé",
        ["copie"] = "copie de travail ou essai de restauration",
        ["ancienne-version"] = "le dossier a été ouvert avec une version antérieure de l'outil",
        [Unknown] = "je ne sais pas (l'outil reste fermé)",
    };
}
