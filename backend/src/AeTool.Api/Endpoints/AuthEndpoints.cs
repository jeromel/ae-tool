using System.Security.Claims;
using AeTool.Api.Auth;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;

namespace AeTool.Api.Endpoints;

public sealed record LoginInput(string? Login, string? Password);
public sealed record SetupInput(string? Code, string? Login, string? Name, string? Password);
public sealed record PasswordInput(string? Current, string? Next);

/// <summary>Session, connexion, déconnexion, premier lancement, mot de passe. Les droits sont ceux de AccessRules.</summary>
public static class AuthEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/auth/session", (HttpContext ctx, AuthSettings settings, AuthService auth, IAntiforgery antiforgery) =>
            Describe(ctx, settings, auth, antiforgery));

        api.MapPost("/auth/setup", (SetupInput input, AuthService auth) =>
        {
            var result = auth.Setup(input.Code, input.Login, input.Name, input.Password);
            return result.Ok ? Results.Ok(new { login = result.Value!.Login }) : Fail(result.Failure, result.Error!);
        });

        api.MapPost("/auth/login", async (LoginInput input, HttpContext ctx, AuthSettings settings, AuthService auth, IAntiforgery antiforgery) =>
        {
            if (!settings.IsLocal) return Fail(Failure.Invalid, "La connexion par identifiant et mot de passe n'est pas activée.");
            var result = auth.Login(input.Login, input.Password);
            if (!result.Ok) return Fail(result.Failure, result.Error!);
            var principal = AuthSetup.Principal(result.Value!);
            await ctx.SignInAsync(AuthSetup.CookieScheme, principal, new AuthenticationProperties { IsPersistent = false });
            ctx.User = principal; // pour que le jeton CSRF renvoyé soit celui du compte connecté
            return Results.Ok(Describe(ctx, settings, auth, antiforgery));
        });

        api.MapPost("/auth/logout", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync(AuthSetup.CookieScheme);
            return Results.NoContent();
        });

        api.MapPost("/auth/password", (PasswordInput input, HttpContext ctx, AuthSettings settings, AuthService auth) =>
        {
            if (settings.IsOpen) return Fail(Failure.Invalid, "Aucun compte en mode ouvert.");
            var result = auth.ChangePassword(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", input.Current, input.Next);
            return result.Ok ? Results.NoContent() : Fail(result.Failure, result.Error!);
        });

        // Déclenche le défi OAuth vers Microsoft ; le retour est traité par le gestionnaire sur /signin-entra.
        // « ?compte=autre » : après un refus, Microsoft propose de choisir le compte, au lieu de reprendre en silence celui
        // qui vient d'être refusé (revue de Camille, validée par Haussman).
        api.MapGet("/auth/entra/login", (AuthSettings settings, string? compte) => settings.IsEntra
            ? Results.Challenge(compte == "autre"
                ? new AuthenticationProperties(new Dictionary<string, string?> { [AuthSetup.SelectAccountItem] = "1" }) { RedirectUri = "/" }
                : new AuthenticationProperties { RedirectUri = "/" }, new[] { AuthSetup.EntraScheme })
            : Results.NotFound(new { error = "La connexion Microsoft n'est pas activée." }));
    }

    /// <summary>État de la session, avec le jeton CSRF à renvoyer dans X-CSRF-TOKEN sur les écritures.</summary>
    private static object Describe(HttpContext ctx, AuthSettings settings, AuthService auth, IAntiforgery antiforgery)
    {
        var user = ctx.User;
        var authenticated = user.Identity?.IsAuthenticated == true;
        // Pendant un aperçu, l'interface se comporte comme celle du lecteur : rôle et périmètre sont ceux de la vue.
        var preview = authenticated && user.IsInRole(Roles.Administrator)
            ? ctx.RequestServices.GetRequiredService<Preview>().Get(user.FindFirstValue(ClaimTypes.NameIdentifier)) : null;
        return new
        {
            mode = settings.Mode,
            setupRequired = auth.SetupRequired,
            authenticated,
            user = authenticated ? new
            {
                login = user.Identity!.Name,
                name = user.FindFirstValue(AuthSetup.DisplayNameClaim),
                role = preview is not null ? Roles.Reader : user.FindFirstValue(ClaimTypes.Role),
                mustChangePassword = user.HasClaim(AuthSetup.MustChangePasswordClaim, "1"),
                // Affichage seulement : c'est le serveur qui filtre (décision 012, point 3).
                readScope = preview is not null ? AeTool.Core.ReadScope.Business : user.FindFirstValue(AuthSetup.ReadScopeClaim) ?? AeTool.Core.ReadScope.All,
            } : null,
            csrfToken = settings.IsOpen ? null : antiforgery.GetAndStoreTokens(ctx).RequestToken,
            // Commit de la construction (bas du menu) : seulement avec une session. Le dépôt est public, le commit exact dirait
            // à tout client quel code tourne (revue de Colbert) ; /api/health ne rend que l'état et la version.
            construction = authenticated || settings.IsOpen ? Hosting.Construction : null,
            // 043 : après la reprise d'un ancien état, l'administrateur voit combien de comptes attendent sa revue.
            comptesARevoir = authenticated && preview is null && user.IsInRole(Roles.Administrator) ? auth.ToReview : 0,
            // Aperçu en cours (029, sortie A) : le bandeau permanent et le menu restreint de l'interface en dépendent.
            // 031b : un aperçu sur un projet le nomme (bandeau) et le transmet à l'export.
            apercu = preview is { Viewpoint: { } vp } ? new
            {
                pointDeVue = ViewpointEndpoints.Describe(vp), organisation = preview.OrgId, projet = preview.ProjectId,
                projetNom = preview.ProjectId is { } pid ? ctx.RequestServices.GetRequiredService<Workspace>().ReadCurrent((repo, _) => repo.Objects.GetValueOrDefault(pid)?.Name) : null,
            } : null,
        };
    }

    internal static IResult Fail(Failure failure, string message) => Results.Json(new { error = message }, statusCode: failure switch
    {
        Failure.Denied => StatusCodes.Status401Unauthorized,
        Failure.NotFound => StatusCodes.Status404NotFound,
        Failure.Conflict => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    });
}
