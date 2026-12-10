using System.Security.Claims;
using AeTool.Core;

namespace AeTool.Api.Auth;

/// <summary>
/// Les gardes de lecture de la chaîne, en une fonction : habilitation par rôle (AccessRules), puis routes fermées à une
/// lecture filtrée (ScopeContext.IsClosed). Les deux middlewares l'appellent, et l'export d'une vue aussi : une garde
/// ajoutée ici vaut partout (revue de Colbert sur le 029 lot 3, point 2).
/// </summary>
public static class RequestGate
{
    public const string Denied = "Votre rôle ne permet pas cette action.";

    public readonly record struct Refusal(int Status, string Error);

    /// <summary>Habilitation : 401 sans session, 403 si le mot de passe temporaire n'est pas changé ou le rôle insuffisant.</summary>
    public static Refusal? Role(ClaimsPrincipal user, string method, string path)
    {
        if (AccessRules.MinimumRole(method, path) is not { } minimum) return null;
        if (user.Identity?.IsAuthenticated != true) return new(StatusCodes.Status401Unauthorized, "Authentification requise.");
        // Tant que le mot de passe temporaire n'est pas changé, seules les routes d'authentification répondent.
        if (user.HasClaim(AuthSetup.MustChangePasswordClaim, "1") && !path.StartsWith("/api/auth/", StringComparison.OrdinalIgnoreCase))
            return new(StatusCodes.Status403Forbidden, "Vous devez d'abord changer votre mot de passe temporaire.");
        if (!Roles.AtLeast(user.FindFirstValue(ClaimTypes.Role), minimum)) return new(StatusCodes.Status403Forbidden, Denied);
        return null;
    }

    /// <summary>Routes fermées à une lecture filtrée (vue d'un lecteur « métier », d'un aperçu ou d'un export).</summary>
    public static Refusal? Scope(bool filtered, string path, IQueryCollection query) =>
        filtered && ScopeContext.IsClosed(path, query) ? new(StatusCodes.Status403Forbidden, ScopeContext.Closed) : null;

    /// <summary>Les deux, dans l'ordre de la chaîne, pour un principal dont la vue se déduit comme dans ScopeContext.</summary>
    public static Refusal? Read(ClaimsPrincipal user, string method, string path, IQueryCollection query) =>
        Role(user, method, path) ?? Scope(ScopeContext.ViewOf(user) is not null, path, query);
}
