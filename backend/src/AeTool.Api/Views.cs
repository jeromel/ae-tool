using System.Collections.Concurrent;
using System.Security.Claims;
using AeTool.Api.Auth;
using AeTool.Core;

namespace AeTool.Api;

/// <summary>
/// Vue d'une requête (029 §6) : un point de vue appliqué à un périmètre, « tout » ou « ce dont O est responsable ».
/// <see cref="Viewpoint"/> null : le périmètre « métier » d'un compte lecteur (012), inchangé.
/// </summary>
/// <param name="ProjectId">031, précision 4 : second genre de périmètre, « le projet » (ses objets touchés et leurs voisins).
/// Exclusif d'une organisation.</param>
public sealed record ViewSpec(Viewpoint? Viewpoint, string? OrgId, string? ProjectId = null)
{
    public static readonly ViewSpec Business012 = new(null, null);

    public const string ProjectPrefix = "projet:";

    /// <summary>La clé de la vue, et donc du cache : elle porte l'identifiant du projet (contrôle de Colbert).</summary>
    public string Key => $"{Viewpoint?.Key ?? "012"}|{(ProjectId is not null ? ProjectPrefix + ProjectId : OrgId)}";

    public static ViewSpec? Parse(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        var parts = key.Split('|', 2);
        if (Viewpoints.Find(parts[0]) is not { } vp) return null;
        var scope = parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null;
        if (scope is not null && scope.StartsWith(ProjectPrefix, StringComparison.Ordinal)) return new ViewSpec(vp, null, scope[ProjectPrefix.Length..]);
        return new ViewSpec(vp, scope);
    }
}

/// <summary>
/// Le principal « lecteur à cette vue », construit en un seul endroit (revue de Colbert, 10/12, point 3a) : l'aperçu et
/// l'export le reçoivent tous deux, et voient donc exactement les mêmes routes et les mêmes données. Aucune route ne
/// l'accepte d'un client : il n'est fabriqué que par le code de l'aperçu et de l'export.
/// </summary>
public static class ViewPrincipal
{
    public const string ViewClaim = "ae:vue";

    /// <param name="original">Le compte qui regarde : son identité reste, pour le journal et le jeton antiforgery.</param>
    public static ClaimsPrincipal For(ViewSpec view, ClaimsPrincipal? original)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, original?.FindFirstValue(ClaimTypes.NameIdentifier) ?? "vue"),
            new(ClaimTypes.Name, original?.Identity?.Name ?? "vue"),
            new(AuthSetup.DisplayNameClaim, original?.FindFirstValue(AuthSetup.DisplayNameClaim) ?? "Lecteur"),
            new(ClaimTypes.Role, AeTool.Api.Auth.Roles.Reader),
            new(AuthSetup.ReadScopeClaim, ReadScope.Business),
            new(ViewClaim, view.Key),
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "ae-vue", ClaimTypes.Name, ClaimTypes.Role));
    }
}

/// <summary>
/// Aperçu réservé à l'administrateur (029 §3, sortie A) : sa session bascule sur une vue, sans changer de compte. Gardé
/// côté serveur, par compte, et seulement en mémoire : un redémarrage le termine, ce qui ne montre jamais plus.
/// </summary>
public sealed class Preview
{
    private readonly ConcurrentDictionary<string, ViewSpec> _byAccount = new();

    public ViewSpec? Get(string? accountId) => accountId is not null && _byAccount.TryGetValue(accountId, out var v) ? v : null;
    public void Set(string accountId, ViewSpec view) => _byAccount[accountId] = view;
    public void Clear(string accountId) => _byAccount.TryRemove(accountId, out _);

    /// <summary>Routes que l'administrateur garde pendant l'aperçu : le quitter, et sa session.</summary>
    public static bool KeepsAccount(PathString path) => path.StartsWithSegments("/api/apercu") || path.StartsWithSegments("/api/auth");

    /// <summary>
    /// Après l'authentification, avant les habilitations : un administrateur en aperçu devient le lecteur à cette vue. Seul
    /// un administrateur est concerné ; un compte lecteur « métier » ne peut pas élargir sa vue par ce chemin.
    /// </summary>
    public static async Task Middleware(HttpContext context, RequestDelegate next)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated == true && user.IsInRole(AeTool.Api.Auth.Roles.Administrator) && !KeepsAccount(context.Request.Path)
            && context.RequestServices.GetRequiredService<Preview>().Get(user.FindFirstValue(ClaimTypes.NameIdentifier)) is { } view)
            context.User = ViewPrincipal.For(view, user);
        await next(context);
    }
}
