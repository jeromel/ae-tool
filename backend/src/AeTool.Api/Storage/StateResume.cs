using System.Globalization;
using AeTool.Api.Auth;
using AeTool.Api.Sources;
using AeTool.Application.Continuity;

namespace AeTool.Api.Storage;

/// <summary>
/// Rouvrir l'outil après un retour en arrière constaté (décision 043) : commande lancée sur la machine, outil arrêté. Sans
/// raison elle montre l'état et ne change rien. Aucun compte de l'outil ne peut la remplacer.
/// </summary>
public static class StateResume
{
    public const string Command = "--reprendre-etat";
    public const int Done = 0, Failed = 1, ReasonNeeded = 2, StillClosed = 3;

    public static int Run(IConfiguration config, DataPaths paths, Action<string> say, bool redirected = false)
    {
        using var hold = ProtectedStore.Hold(paths, config);
        if (hold is null) { say("Ce dossier n'est pas protégé : l'installation standard ne suit pas le dernier état connu."); return Failed; }
        ContinuityException found;
        try { ProtectedStore.Open(paths, config, null, false, StorageOpening.Source); say("Rien à reprendre : le dossier fait suite au dernier état connu."); return Done; }
        catch (ContinuityException e) { found = e; }

        foreach (var line in Explain(found)) say(line);
        var reason = config["Raison"]?.Trim();
        var login = config["Administrateur"]?.Trim();
        if (string.IsNullOrEmpty(reason) || !ResumeReasons.All.ContainsKey(reason))
        {
            if (!string.IsNullOrEmpty(reason)) say("Raison non reconnue.");
            foreach (var line in Help(found.Found)) say(line);
            return ReasonNeeded;
        }
        var witness = LastKnownState.For(paths, config["Storage:KeyDirectory"]!, config);
        var known = witness.Read().Known;
        if (reason == ResumeReasons.Unknown)
        {
            if (known is not null) witness.Write(known with { Resumes = [.. known.Resumes, new(DateTime.UtcNow, reason, known.State, known.At, null, found.OpenedAt, null)] });
            say("L'outil reste fermé. N'effacez rien, gardez les deux dossiers tels quels et prévenez votre responsable sécurité.");
            return StillClosed;
        }

        var store = (ProtectedStore)ProtectedStore.Open(paths, config, null, false, StorageOpening.Resume);
        var files = paths.Files;
        var opened = files.Track;
        var users = new JsonUserStore(paths.File("utilisateurs.json"), files);
        string? accountId = null, password = null;
        // Un état plus ancien peut rendre un accès retiré. Un dossier vide de comptes n'a personne à désigner.
        if (string.IsNullOrEmpty(login) && NeedsReview(found.Found, reason) && users.Count > 0)
        {
            say("Indiquez aussi qui entrera en premier : --Administrateur=IDENTIFIANT. Les autres comptes attendront sa revue.");
            return ReasonNeeded;
        }
        if (!string.IsNullOrEmpty(login))
        {
            var entra = AuthMode.Entra.Equals(config["Auth:Mode"]?.Trim(), StringComparison.OrdinalIgnoreCase);
            // Vérifié sur une copie d'abord : un identifiant erroné n'écrit rien.
            var trial = AuthService.Designate([.. users.All()], login, entra);
            if (!trial.Ok) { say(trial.Error!); return ReasonNeeded; }
            // Même règle que le code de première connexion : un mot de passe ne part pas dans un fichier ni dans une trace.
            if (redirected && trial.Value.Password is not null) { say("Un mot de passe sera affiché : lancez la commande dans une fenêtre, sans rediriger sa sortie."); return ReasonNeeded; }
            var chosen = users.Write(list => AuthService.Designate(list, login, entra));
            (accountId, password) = chosen.Value;
            // Sessions ouvertes et secrets des sources : ils dépendent de ces clés, mises de côté et non effacées.
            var sessions = Path.Combine(files.KeyDirectory!, KeyStorage.DirectoryName);
            if (Directory.Exists(sessions)) AtomicFile.SetAside(sessions, $"{sessions}-ecartees-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}");
            var schedule = paths.File(ComparisonScheduleStore.FileName);
            if (File.Exists(schedule)) files.Delete(schedule);
        }
        var repo = store.Load();
        repo.Log("exploitation", "État du dossier repris", null,
            $"{ResumeReasons.All[reason]} ; état ouvert du {Date(found.OpenedAt)}, dernier état connu du {Date(found.KnownAt)}"
            + (accountId is null ? "" : $" ; comptes à revoir par {AuthService.NormalizeLogin(login)}"));
        store.Save(repo);
        if (password is not null) say($"Mot de passe temporaire de {AuthService.NormalizeLogin(login)}, affiché une seule fois : {password}");
        // En dernier : tant que cette ligne n'est pas passée, l'outil reste fermé et la commande se relance.
        files.Accept(new(DateTime.UtcNow, reason, known?.State, known?.At, opened?.State, opened?.At, accountId),
            // Une reprise interrompue puis relancée autrement garde sa revue.
            reviewed: users.All().Any(u => u.AwaitingReview) || accountId is not null);
        say(accountId is null
            ? "Dossier confirmé. Vous pouvez relancer l'outil."
            : "Dossier repris. Vous pouvez relancer l'outil. Cet administrateur doit revoir les comptes, ressaisir les secrets des sources et reprogrammer les comparaisons."
                + $" Il se connecte en mode {(AuthMode.Entra.Equals(config["Auth:Mode"]?.Trim(), StringComparison.OrdinalIgnoreCase) ? "annuaire Microsoft" : "local")} : relancez l'outil dans ce mode.");
        return Done;
    }

    /// <summary>
    /// Un accès retiré a pu revenir : un administrateur est désigné. Seuls un nouveau poste et une copie de travail, sans aucun
    /// repère, se confirment sans revue des comptes.
    /// </summary>
    private static bool NeedsReview(Continuity found, string reason) => found != Continuity.NoWitness || reason is not ("nouveau-poste" or "copie");

    /// <summary>Le constat, pour la console de la machine : jamais une accusation, jamais le chemin ni un compte.</summary>
    public static IEnumerable<string> Explain(ContinuityException found)
    {
        yield return found.Found switch
        {
            Continuity.NoWitness => "Ce dossier est déjà suivi, mais ce poste n'a aucun repère de son dernier état : nouveau poste, dossier déplacé ou repère effacé.",
            Continuity.Unreadable => "Le repère du dernier état connu existe sur ce poste mais ne se lit pas, ou d'autres comptes peuvent le modifier.",
            _ => "Le dossier ouvert ne fait pas suite au dernier état connu sur ce poste. Ce qui a été enregistré entre les deux n'y figure pas.",
        };
        if (found.OpenedAt is not null) yield return $"Dossier ouvert : dernier enregistrement le {Date(found.OpenedAt)} (horloge du poste).";
        else yield return "Dossier ouvert : aucune date de suivi. Il vient d'avant ce contrôle, ou d'une version antérieure de l'outil.";
        if (found.KnownAt is not null) yield return $"Dernier état connu : le {Date(found.KnownAt)}.";
        yield return "Rien n'a été modifié. Un retour en arrière de toute la machine ne serait pas détecté.";
    }

    public static IEnumerable<string> Help(Continuity found)
    {
        yield return "Si vous retrouvez l'état récent, remettez-le à sa place et relancez l'outil : aucune commande n'est nécessaire.";
        yield return $"Sinon, outil arrêté, relancez avec les mêmes réglages que d'habitude et {Command} --Raison=RAISON"
            + (found != Continuity.NoWitness ? " --Administrateur=IDENTIFIANT" : "");
        if (found == Continuity.NoWitness)
            yield return "Pour nouveau-poste et copie, la raison suffit. Pour toute autre raison, ou si cette copie est plus ancienne que votre dernier travail, ajoutez --Administrateur=IDENTIFIANT : lui seul entrera, et reverra les autres comptes.";
        foreach (var (key, label) in ResumeReasons.All) yield return $"  {key} : {label}";
    }

    private static string Date(DateTime? at) =>
        at is { } d ? DateTime.SpecifyKind(d, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy 'à' HH:mm", CultureInfo.InvariantCulture) : "date inconnue";
}
