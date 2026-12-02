namespace AeTool.Api.Auth;

/// <summary>Modes d'authentification, réglés par la configuration <c>Auth:Mode</c>.</summary>
public static class AuthMode
{
    public const string Local = "local";
    public const string Entra = "entra";
    /// <summary>Aucune authentification : tout le monde est administrateur. Réservé au développement et aux tests.</summary>
    public const string Open = "ouvert";
}

/// <summary>
/// Paramètres de la connexion Microsoft Entra ID. <see cref="TenantId"/> est un GUID (décision 018) ;
/// <see cref="AutoCreate"/> (<c>Auth:Entra:CreationAutomatique</c>) rouvre l'ancien comportement : toute personne du
/// locataire reçoit un compte au rôle <see cref="DefaultRole"/>. Par défaut, mode strict.
/// </summary>
public sealed record EntraSettings(string TenantId, string ClientId, string ClientSecret, string DefaultRole, IReadOnlyList<string> Administrators,
    bool AutoCreate = false);

/// <summary>Configuration d'authentification, validée une fois au démarrage : une configuration dangereuse empêche de démarrer.</summary>
public sealed record AuthSettings(string Mode, EntraSettings? Entra)
{
    public bool IsLocal => Mode == AuthMode.Local;
    public bool IsEntra => Mode == AuthMode.Entra;
    public bool IsOpen => Mode == AuthMode.Open;

    /// <summary>Lit et valide la configuration. Lève une <see cref="InvalidOperationException"/> au message explicite si elle est inacceptable.</summary>
    public static AuthSettings Load(IConfiguration config, bool isDevelopment)
    {
        var mode = (config["Auth:Mode"] ?? AuthMode.Local).Trim().ToLowerInvariant();
        switch (mode)
        {
            case AuthMode.Local:
                return new AuthSettings(mode, null);
            case AuthMode.Open:
                if (!isDevelopment)
                    throw new InvalidOperationException("Le mode d'authentification « ouvert » n'est accepté qu'en environnement Development. "
                        + "Réglez Auth:Mode sur « local » ou « entra ».");
                return new AuthSettings(mode, null);
            case AuthMode.Entra:
                return new AuthSettings(mode, LoadEntra(config.GetSection("Auth:Entra")));
            default:
                throw new InvalidOperationException($"Auth:Mode « {mode} » inconnu : valeurs acceptées « local », « entra » et « ouvert » (développement).");
        }
    }

    private static EntraSettings LoadEntra(IConfigurationSection section)
    {
        string Required(string key) => string.IsNullOrWhiteSpace(section[key])
            ? throw new InvalidOperationException($"Le mode « entra » exige le paramètre Auth:Entra:{key}.")
            : section[key]!.Trim();
        var defaultRole = (section["DefaultRole"] ?? Roles.Reader).Trim().ToLowerInvariant();
        if (!Roles.IsValid(defaultRole))
            throw new InvalidOperationException($"Auth:Entra:DefaultRole « {defaultRole} » inconnu : valeurs acceptées {string.Join(", ", Roles.All)}.");
        var administrators = section.GetSection("Administrators").GetChildren()
            .Select(c => (c.Value ?? "").Trim().ToLowerInvariant()).Where(v => v.Length > 0).Distinct().ToList();
        var (tenant, client, secret) = (Required("TenantId"), Required("ClientId"), Required("ClientSecret"));
        // Décision 018 : « common », « organizations », « consumers » ou un nom de domaine ouvriraient la connexion à
        // d'autres organisations, ou laisseraient l'identifiant d'objet ambigu. Seul l'identifiant du locataire est accepté.
        if (!Guid.TryParse(tenant, out var tenantId))
            throw new InvalidOperationException($"Auth:Entra:TenantId « {tenant} » n'est pas un identifiant de locataire : donnez le GUID de votre "
                + "locataire (« ID de l'annuaire (locataire) » dans l'inscription d'application). « common », « organizations » et les noms de "
                + "domaine sont refusés : ils ouvriraient la connexion à d'autres organisations.");
        var autoCreate = (section["CreationAutomatique"] ?? "false").Trim().ToLowerInvariant() switch
        {
            "true" => true,
            "false" or "" => false,
            var v => throw new InvalidOperationException($"Auth:Entra:CreationAutomatique « {v} » : valeurs acceptées « true » et « false »."),
        };
        return new EntraSettings(tenantId.ToString("D"), client, secret, defaultRole, administrators, autoCreate);
    }
}
