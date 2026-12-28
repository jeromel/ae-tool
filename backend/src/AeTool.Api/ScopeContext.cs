using System.Security.Claims;
using AeTool.Api.Auth;
using AeTool.Core;

namespace AeTool.Api;

/// <summary>
/// Périmètre de lecture de la requête (décision 012). Posé après les habilitations à partir du compte connecté :
/// au périmètre « métier », <see cref="Workspace.Read{T}"/> sert le référentiel sans l'infrastructure, et les routes qui
/// ne passent pas par cette lecture filtrée sont fermées ici.
/// </summary>
/// <summary>
/// SEC-01 point 9 : une lecture non filtrée demandée pendant une requête au périmètre « métier ». Le middleware la rend en
/// 403, comme une route fermée : une route qui mêlerait lecture filtrée et non filtrée ne peut plus rien laisser sortir.
/// </summary>
public sealed class ScopeClosedException() : InvalidOperationException(ScopeContext.Closed)
{
    public static void ThrowIfBusiness() { if (ScopeContext.IsBusiness) throw new ScopeClosedException(); }
}

public static class ScopeContext
{
    /// <summary>État de la requête en cours. Un objet, et non une valeur : la lecture filtrée le marque, et le middleware le voit.</summary>
    private sealed class RequestScope { public string? Scope; public ViewSpec? View; public bool Filtered; }
    private static readonly AsyncLocal<RequestScope?> State = new();

    /// <summary>« metier » pendant une requête d'un compte à ce périmètre ; null sinon (tout le référentiel).</summary>
    public static string? Current
    {
        get => State.Value?.Scope;
        set { if (State.Value is { } r) r.Scope = value; else State.Value = new RequestScope { Scope = value }; }
    }

    /// <summary>Appelé par la lecture filtrée : la requête en cours a bien lu le référentiel par le filtre.</summary>
    public static void MarkFiltered() { if (State.Value is { } r) r.Filtered = true; }

    /// <summary>
    /// Lectures servies au périmètre « métier » sans passer par la lecture filtrée (chemin de la requête). Un test vérifie
    /// qu'il ne s'agit que de routes qui ne lisent pas le référentiel (session, santé, métamodèle…) : une nouvelle route qui
    /// lirait les données autrement s'y verrait (décision 012, conséquences).
    /// </summary>
    public static System.Collections.Concurrent.ConcurrentDictionary<string, byte> Unfiltered { get; } = new();

    public static bool IsBusiness => Current == ReadScope.Business;

    /// <summary>Vue de la requête (029 §6) ; null : tout le référentiel. Toute vue ferme les mêmes routes que le « métier ».</summary>
    public static ViewSpec? View
    {
        get => State.Value?.View;
        set
        {
            if (State.Value is null) State.Value = new RequestScope();
            State.Value.View = value;
            State.Value.Scope = value is null ? null : ReadScope.Business;
        }
    }

    public const string Closed = "Cette fonction n'est pas dans votre accès en lecture.";

    /// <summary>
    /// Routes fermées au périmètre « métier » : celles qui lisent l'existant sans le filtre (scénarios et trajectoires, par
    /// <c>ReadCurrent</c>), et les exports complets. L'export d'une vue reste ouvert : il passe par la lecture filtrée.
    /// Le journal, les comptes, l'administration et toute écriture sont déjà fermés au lecteur par la table des habilitations.
    /// </summary>
    public static bool IsClosed(string path, IQueryCollection query)
    {
        var p = path.ToLowerInvariant().TrimEnd('/');
        bool Under(string prefix) => p == prefix || p.StartsWith(prefix + "/", StringComparison.Ordinal);
        if (Under("/api/retours-terrain") || Under("/api/scenarios") || Under("/api/trajectoires")) return true;
        // Plan de création (vue en couloirs) : il lit l'existant sans le filtre, et un lecteur ne modifie rien (SEC-01 point 9).
        if (Under("/api/plan")) return true;
        // Liste de travail de l'accès à distance (023, points 4 et 11) : c'est l'assemblage qui fait la carte.
        if (Under("/api/acces")) return true;
        // Page « À traiter » (032 §2 point 1) : une liste de travail, absente de toute vue.
        if (Under("/api/a-traiter") || p == "/api/a-traiter.csv") return true;
        // Registre des décisions (033 §4 point 2) : absent de toute vue, aperçu et export, même pour l'administrateur en aperçu.
        if (Under("/api/avis")) return true;
        if (Under("/api/decisions")) return true;
        // Comptes rendus d'import : servis tels quels, ils citent des objets (formes d'un dessin, profils de poste codés).
        if (Under("/api/import")) return true;
        if (p.StartsWith("/api/projects/", StringComparison.Ordinal) && p.EndsWith("/scenarios", StringComparison.Ordinal)) return true;
        if (p == "/api/export/archimate") return string.IsNullOrEmpty(query["diagram"]);
        if (Under("/api/export")) return true;
        return false;
    }

    /// <summary>
    /// La vue d'un principal. Celle d'un aperçu ou d'un export n'est lue que sur le principal « lecteur à cette vue »
    /// (ViewPrincipal) ; sinon un lecteur « métier » 012 reste à sa vue fixe, et un autre compte voit tout.
    /// </summary>
    public static ViewSpec? ViewOf(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated != true ? null
        : user.Identity.AuthenticationType == "ae-vue" ? ViewSpec.Parse(user.FindFirstValue(ViewPrincipal.ViewClaim))
        : user.FindFirstValue(AuthSetup.ReadScopeClaim) == ReadScope.Business ? ViewSpec.Business012 : null;

    public static async Task Middleware(HttpContext context, RequestDelegate next)
    {
        var user = context.User;
        // La vue d'un aperçu ou d'un export n'est lue que sur le principal « lecteur à cette vue » (ViewPrincipal) ; sinon
        // un lecteur « métier » 012 reste à sa vue fixe, et un autre compte voit tout.
        var view = ViewOf(user);
        var request = new RequestScope { View = view, Scope = view is null ? null : ReadScope.Business };
        State.Value = request;
        try
        {
            if (AeTool.Api.Auth.RequestGate.Scope(IsBusiness, context.Request.Path.Value ?? "", context.Request.Query) is { } refusal)
            {
                context.Response.StatusCode = refusal.Status;
                await context.Response.WriteAsJsonAsync(new { error = refusal.Error });
                return;
            }
            try { await next(context); }
            catch (ScopeClosedException) when (!context.Response.HasStarted)
            {
                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { error = Closed });
                return;
            }
            var path = context.Request.Path.Value ?? "";
            if (request.Scope == ReadScope.Business && !request.Filtered && HttpMethods.IsGet(context.Request.Method)
                && context.Response.StatusCode == StatusCodes.Status200OK && path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
                Unfiltered.TryAdd(path, 0);
        }
        finally { State.Value = null; }
    }
}
