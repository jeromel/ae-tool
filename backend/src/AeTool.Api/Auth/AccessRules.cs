namespace AeTool.Api.Auth;

/// <summary>
/// Table des habilitations : le rôle minimal exigé pour chaque requête. Une seule fonction pure, appliquée par un
/// middleware, plutôt que des attributs semés sur chaque route : la politique d'accès se relit et se teste en un endroit,
/// et une route ajoutée plus tard est refusée par défaut tant qu'elle n'est pas prévue ici.
/// </summary>
public static class AccessRules
{
    /// <summary>Rôle minimal exigé, ou null si la requête est ouverte à un visiteur non connecté.</summary>
    public static string? MinimumRole(string method, string path)
    {
        var p = Normalize(path);
        // L'interface (fichiers statiques, index.html) reste servie sans session : c'est elle qui affiche la connexion.
        if (p != "/api" && !p.StartsWith("/api/", StringComparison.Ordinal)) return null;

        var read = IsRead(method);
        // Sonde de disponibilité : la supervision n'a pas de session, et la réponse ne dit rien du contenu.
        if (read && p == "/api/health") return null;
        if (IsUnder(p, "/api/auth")) return IsAnonymousAuth(method, p) ? null : Roles.Reader;
        if (IsUnder(p, "/api/objects") && p.EndsWith("/origins", StringComparison.Ordinal)) return Roles.Administrator;
        if (IsUnder(p, "/api/users") || IsUnder(p, "/api/admin") || IsUnder(p, "/api/sources")) return Roles.Administrator;
        // « Tout importer » : la liste dit les chemins du poste ou du serveur, et le fichier se relit tel quel.
        if (IsUnder(p, "/api/import/tout")) return Roles.Administrator;
        if (IsUnder(p, "/api/import/drawio/sessions")) return Roles.Contributor;
        if (IsUnder(p, "/api/import/qualification")) return Roles.Administrator;
        if (IsUnder(p, "/api/import/archimate")) return Roles.Administrator;
        // Aperçu d'une vue (029, sortie A) : réservé à l'administrateur, lecture du formulaire comprise.
        if (IsUnder(p, "/api/apercu")) return Roles.Administrator;
        // L'export JSON contient le référentiel hors avis, journal compris.
        if (read && p == "/api/export/json") return Roles.Administrator;
        // Le journal dit qui a fait quoi : il se consulte à partir du rôle valideur.
        if (IsUnder(p, "/api/retours-terrain")) return Roles.Validator;
        if (read && IsUnder(p, "/api/journal")) return Roles.Validator;
        // Page « À traiter » : pour qui peut modifier (032 §2 point 1).
        if (read && (IsUnder(p, "/api/a-traiter") || p == "/api/a-traiter.csv")) return Roles.Contributor;
        if (IsUnder(p, "/api/avis"))
        {
            if (read || p == "/api/avis" || p.EndsWith("/abandonner", StringComparison.Ordinal)) return Roles.Contributor;
            return p.EndsWith("/rendre", StringComparison.Ordinal) || p.EndsWith("/maintenir", StringComparison.Ordinal)
                ? Roles.Validator : Roles.Administrator;
        }
        // Registre des décisions (033 §4) : lire et consigner dès le contributeur ; un lecteur reçoit 403, même par identifiant.
        if (IsUnder(p, "/api/decisions"))
        {
            if (read) return Roles.Contributor;
            // Acter, maintenir, remplacer, annuler, clore : valideur. Signaler, corriger, consigner : contributeur.
            var action = p.Split('/') is { Length: 5 } parts ? parts[4] : null;
            return action is null or "signaler" ? Roles.Contributor : Roles.Validator;
        }
        // 042 : décider d'un scénario, constater et publier une étape. Par segments exacts : un identifiant peut porter ces mots.
        if (p.Split('/') is ["", "api", "scenarios", _, "verdict"] or ["", "api", "scenarios", _, "etapes", _, "publication", ..]) return Roles.Validator;
        if (read) return Roles.Reader;

        if (IsUnder(p, "/api/groups") || IsUnder(p, "/api/objects") || IsUnder(p, "/api/relationships") || IsUnder(p, "/api/projects") || IsUnder(p, "/api/portfolio"))
            return Roles.Contributor;
        if (IsUnder(p, "/api/validation")) return Roles.Validator;
        // Un dessin draw.io s'importe dès le rôle contributeur : les objets qu'il crée partent en validation.
        if (IsUnder(p, "/api/import/drawio")) return Roles.Contributor;
        // Réorganiser une vue (déplacer, redimensionner) : contributeur ; cela ne change aucun objet.
        if (IsUnder(p, "/api/diagrams")) return Roles.Contributor;
        // Scénarios et étapes : saisis par les chefs de projet et les architectes, dès le rôle contributeur.
        if (IsUnder(p, "/api/scenarios")) return Roles.Contributor;
        // Plan de création (lot 3) : ajouter ou modifier une étape, créer un processus ; les objets créés partent en validation.
        // La simulation (POST) n'écrit rien, mais elle se réserve aussi aux contributeurs.
        if (IsUnder(p, "/api/plan")) return Roles.Contributor;
        // Métamodèle, imports et tout chemin d'écriture inconnu : refus par défaut, administrateur seulement.
        return Roles.Administrator;
    }

    /// <summary>Requêtes d'authentification accessibles sans session : lire la session, se connecter, premier lancement, défi Entra.</summary>
    private static bool IsAnonymousAuth(string method, string p) =>
        (method.Equals("GET", StringComparison.OrdinalIgnoreCase) && (p == "/api/auth/session" || IsUnder(p, "/api/auth/entra")))
        || (method.Equals("POST", StringComparison.OrdinalIgnoreCase) && (p == "/api/auth/login" || p == "/api/auth/setup"));

    private static bool IsRead(string method) =>
        method.Equals("GET", StringComparison.OrdinalIgnoreCase) || method.Equals("HEAD", StringComparison.OrdinalIgnoreCase);

    /// <summary>Le chemin est le préfixe lui-même ou un de ses sous-chemins (« /api/objectsX » n'est pas sous « /api/objects »).</summary>
    private static bool IsUnder(string path, string prefix) =>
        path == prefix || path.StartsWith(prefix + "/", StringComparison.Ordinal);

    /// <summary>Le routage ignore la casse et le « / » final : la table doit faire de même, sinon une variante contournerait la règle.</summary>
    private static string Normalize(string path)
    {
        var p = path.ToLowerInvariant();
        return p.Length > 1 ? p.TrimEnd('/') : p;
    }
}
