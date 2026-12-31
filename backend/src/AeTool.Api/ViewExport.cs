using System.IO.Compression;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using AeTool.Api.Auth;
using AeTool.Core;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.FileProviders;

namespace AeTool.Api;

/// <summary>Un export refusé : la route fermée, ou la chaîne trouvée par la fouille.</summary>
public sealed class ExportRefused(string message) : Exception(message);

/// <summary>
/// Sortie B de la 029 (§3) : une vue exportée en un dossier zippé qui s'ouvre par double-clic, sans serveur. Il contient
/// l'interface regroupée en un script classique (statique/, construit avec l'exe) et les instantanés des routes de lecture
/// que ses pages appellent, pris au périmètre de la vue, au format de static-data.ts.
/// - Les routes sont appelées dans le processus, sur leurs vrais gestionnaires, avec le principal « lecteur à cette vue »
///   de l'aperçu (ViewPrincipal) : l'export montre exactement ce que montre l'aperçu, pas un appel réseau, aucun jeton.
/// - Les habilitations et les routes fermées du périmètre sont appliquées comme dans la chaîne de l'application : une route
///   du manifeste fermée à la vue fait échouer l'export (revue de Colbert, 10/12, point 4).
/// - La fouille passe sur chaque fichier de données avant l'écriture ; une fuite refuse l'export avec la chaîne trouvée.
/// </summary>
public sealed class ViewExport(Workspace ws, IServiceProvider services, EndpointDataSource endpoints, IWebHostEnvironment env)
{
    public const string Jalon = "existant";

    public sealed record Result(byte[] Zip, string FileName, LeakSearch Search, int Routes, IReadOnlyList<string> Skipped);

    /// <summary>Une route sautée : non exigée, et sans objet pour cet élément (404, 400). Tout autre statut arrête l'export.</summary>
    public static bool Skippable(int status, bool required) =>
        !required && status is StatusCodes.Status404NotFound or StatusCodes.Status400BadRequest;

    /// <summary>Le statut que l'export obtiendrait pour cette route, avec le principal de cette vue (test de parité des gardes).</summary>
    public async Task<int> ProbeAsync(string pathAndQuery, ViewSpec view, ClaimsPrincipal admin, CancellationToken ct) =>
        (await InvokeAsync(pathAndQuery, ViewPrincipal.For(view, admin), view, ct)).Status;

    /// <summary>Clé de fichier d'une route : la même formule que dataKey (static-data.ts).</summary>
    public static string DataKey(string path)
    {
        var s = Uri.EscapeDataString(path.TrimStart('/'));
        var sb = new StringBuilder();
        foreach (var c in s) sb.Append(c is '!' or '\'' or '(' or ')' or '*' or '.' ? $"%{(int)c:X2}" : c.ToString());
        return sb.ToString().Replace('%', '~');
    }

    /// <summary>Les routes de lecture que les pages du point de vue appellent, pour les objets et les vues gardés.</summary>
    private static List<(string Path, bool Required)> Manifest(Viewpoint vp, Repository view, string? projectId = null)
    {
        var list = new List<(string, bool)> { ("/metamodel", true), ("/summary", true), ("/vue", true) };
        var pages = vp.Pages.ToHashSet();
        // 031b : une vue sur un projet emporte la page de ce projet ; le fichier s'ouvre dessus.
        if (projectId is not null && pages.Contains("projets")) list.Add(($"/projects/{Uri.EscapeDataString(projectId)}/page", true));
        if (pages.Contains("chaines")) list.Add(("/chaines", true));
        // U21 : la page des tableaux de bord est un instantané de plus ; sa phrase et ses libellés passent dans la fouille.
        if (pages.Contains("tableaux")) list.Add(($"/tableaux/{vp.Key}", true));
        if (pages.Contains("capacites")) list.Add(("/spaces/capabilities", true));
        if (pages.Contains("applications")) list.Add(("/spaces/applications", true));
        if (pages.Contains("flux")) list.Add(("/spaces/flows", true));
        if (pages.Contains("donnees")) list.Add(("/spaces/data", true));
        if (pages.Contains("infrastructure")) list.Add(("/spaces/infrastructure", true));
        if (pages.Contains("vues"))
        {
            list.Add(("/folders", true));
            foreach (var d in view.Diagrams.Values.Where(d => !d.Archived).OrderBy(d => d.Id, StringComparer.Ordinal))
                list.Add(($"/diagrams/{d.Id}?visuel=metamodele", true));
        }
        var m = view.Metamodel;
        foreach (var o in view.Objects.Values.Where(o => !o.Archived).OrderBy(o => o.Id, StringComparer.Ordinal))
        {
            // Une route à identifiant qui n'a pas de sens pour cet objet (404, 400) est sautée et comptée ; jamais une route fermée.
            list.Add(($"/objects/{Uri.EscapeDataString(o.Id)}", true));
            // La fiche lit aussi l'historique et les relations possibles : sans eux, elle afficherait une erreur.
            foreach (var part in new[] { "history", "allowed-relations", "relationship-sources" })
                list.Add(($"/objects/{Uri.EscapeDataString(o.Id)}/{part}", false));
            if (pages.Contains("impact")) list.Add(($"/analysis/impact/{Uri.EscapeDataString(o.Id)}?depth=3&direction=tous", false));
            if (pages.Contains("chaines"))
            {
                list.Add(($"/chaines/impact/{Uri.EscapeDataString(o.Id)}", false));
                if (m.ConceptOf(o.TypeKey) == "BusinessProcess") list.Add(($"/processus/{Uri.EscapeDataString(o.Id)}", false));
            }
            // Section « Accès » de la fiche d'une application (023) : les points passent par la projection, valeur réduite comprise.
            if (m.IsA(o.TypeKey, AeTool.Core.Roles.Application)) list.Add(($"/objects/{Uri.EscapeDataString(o.Id)}/acces", true));
            if (m.IsA(o.TypeKey, AeTool.Core.Roles.Application)) list.Add(($"/objects/{Uri.EscapeDataString(o.Id)}/echeance", true));
            if (m.IsA(o.TypeKey, AeTool.Core.Roles.Application) || m.IsA(o.TypeKey, AeTool.Core.Roles.Data)) list.Add(($"/parcours/{Uri.EscapeDataString(o.Id)}", false));
        }
        return list;
    }

    /// <summary>Vrai pendant la construction d'un fichier exporté : la lecture filtrée y retire les adresses internes.</summary>
    public static readonly AsyncLocal<bool> Exporting = new();

    public Task<Result> BuildAsync(ViewSpec view, ClaimsPrincipal admin, CancellationToken ct) => BuildAsync(view, admin, null, ct);

    /// <param name="extra">Routes ajoutées au manifeste, exigées (les tests y mettent une route fermée).</param>
    public async Task<Result> BuildAsync(ViewSpec view, ClaimsPrincipal admin, IEnumerable<string>? extra, CancellationToken ct)
    {
        var vp = view.Viewpoint ?? throw new ArgumentException("point de vue manquant");
        var principal = ViewPrincipal.For(view, admin);
        var at = DateTime.Now;

        // Ce que voit la vue, et ce que retire le point de vue seul (la fouille ne cherche pas ce qui est hors périmètre).
        Repository viewRepo, source, viewpointOnly;
        Exporting.Value = true;
        ScopeContext.View = view;
        try { viewRepo = ws.Read((repo, _) => repo); }
        finally { ScopeContext.View = null; }
        source = ws.ReadCurrent((repo, _) => repo);
        viewpointOnly = ReadScope.Project(source, vp.Filter(null) with { ForFile = true });
        var search = new LeakSearch(LeakTargets.Of(source, viewpointOnly), viewRepo);

        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var routes = 0;
        var skipped = new List<string>();
        foreach (var (path, required) in Manifest(vp, viewRepo, view.ProjectId).Concat((extra ?? []).Select(e => (e, true))))
        {
            ct.ThrowIfCancellationRequested();
            var (status, body) = await InvokeAsync(path, principal, view, ct);
            if (status == StatusCodes.Status403Forbidden) throw new ExportRefused($"La route {path} est fermée à cette vue : l'export s'arrête plutôt que de sortir une page incomplète.");
            // Seule une route qui n'a pas de sens pour cet objet (404, 400) est sautée, et dite au rapport ; une erreur du
            // serveur arrête l'export, sinon la page afficherait « donnée absente » (revue de Colbert, point 1).
            if (status != StatusCodes.Status200OK)
            {
                if (!Skippable(status, required))
                    throw new ExportRefused($"La route {path} a répondu {status} : l'export s'arrête.");
                skipped.Add($"{path} : {status}");
                continue;
            }
            routes++;
            using var doc = JsonDocument.Parse(body);
            var name = $"data/{Jalon}/{DataKey(path)}.js";
            search.Json(name, doc.RootElement);
            files[name] = Script(path, body);
        }

        // La session d'un export : un lecteur à cette vue, sans serveur. L'interface en tire le menu et le bandeau.
        var scopeId = view.ProjectId ?? view.OrgId;
        var org = scopeId is null ? null : viewRepo.Objects.TryGetValue(scopeId, out var o) ? o.Name : null;
        var session = JsonSerializer.SerializeToUtf8Bytes(new
        {
            mode = "local", setupRequired = false, authenticated = true, csrfToken = (string?)null, construction = Hosting.Construction,
            user = new { login = "lecteur", name = "Lecteur", role = AeTool.Api.Auth.Roles.Reader, mustChangePassword = false,
                // Le lecteur du dossier voit ce que la vue garde : l'infrastructure pour une vue qui la garde (Projet, case Infrastructure de P4).
                readScope = vp.IncludeInfrastructure ? ReadScope.All : ReadScope.Business },
            apercu = new { pointDeVue = Endpoints.ViewpointEndpoints.Describe(vp), organisation = view.OrgId, projet = view.ProjectId, projetNom = view.ProjectId is null ? null : org },
            statique = new { date = at.ToString("dd/MM/yyyy"), organisation = org, restreinte = vp.Restricted },
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        files[$"data/{Jalon}/{DataKey("/auth/session")}.js"] = Script("/auth/session", session);
        files[$"data/{Jalon}/{DataKey("/health")}.js"] = Script("/health", JsonSerializer.SerializeToUtf8Bytes(new { status = "ok", version = Hosting.Version }));

        var title = $"Référentiel d'architecture · {vp.Label}" + (org is null ? "" : $" · {org}");
        var start = view.ProjectId is { } pid && vp.Pages.Contains("projets") ? $"projets/{Uri.EscapeDataString(pid)}/page" : vp.Pages[0];
        var index = Index(title, vp, start);
        search.Text("index.html", index);
        if (search.Leaks.Count > 0)
        {
            var l = search.Leaks[0];
            throw new ExportRefused($"Fouille : « {l.Value} » ({l.Origin}) figure dans {l.File}, champ {l.Field}. Rien n'est écrit"
                + (search.Leaks.Count > 1 ? $" ({search.Leaks.Count} chaînes trouvées en tout)." : "."));
        }
        files["index.html"] = Encoding.UTF8.GetBytes(index);
        files["fouille.txt"] = Encoding.UTF8.GetBytes(Report(search, title, at, routes));
        files["rapport.txt"] = Encoding.UTF8.GetBytes($"Export « {title} », {at:dd/MM/yyyy HH:mm}, version {Hosting.Version}\n\n"
            + $"Routes exportées : {routes}.\nRoutes sautées, sans objet pour cet élément ({skipped.Count}) :\n" + string.Concat(skipped.Select(s => $"- {s}\n")));

        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in files) Add(archive, name, bytes, at);
            foreach (var (name, bytes) in Interface()) Add(archive, name, bytes, at);
        }
        var slug = Text.Slug(vp.Label + (org is null ? "" : "-" + org));
        return new Result(zip.ToArray(), $"vue-{slug}-{at:yyyy-MM-dd}.zip", search, routes, skipped);
    }

    private static void Add(ZipArchive archive, string name, byte[] bytes, DateTime at)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = at;
        using var s = entry.Open();
        s.Write(bytes);
    }

    /// <summary>Un instantané : un script classique qui se déclare (static-data.ts). Un script se charge en file://, un fetch non.</summary>
    private static byte[] Script(string path, byte[] json) =>
        Encoding.UTF8.GetBytes($"__aeData({JsonSerializer.Serialize(DataKey(path))},").Concat(json).Concat(Encoding.UTF8.GetBytes(");\n")).ToArray();

    private static string Index(string title, Viewpoint vp, string start)
    {
        var restricted = vp.Restricted
            ? "<div style=\"background:#7a1f1f;color:#fff;text-align:center;padding:4px;font:600 13px sans-serif\">Diffusion restreinte : ce dossier montre l'infrastructure.</div>\n  " : "";
        return $$"""
            <!doctype html>
            <html lang="fr">
            <head>
              <meta charset="utf-8">
              <title>{{System.Net.WebUtility.HtmlEncode(title)}}</title>
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <link rel="icon" href="statique/favicon.ico">
              <link rel="stylesheet" href="statique/styles.css">
            </head>
            <body>
              {{restricted}}<app-root></app-root>
              <script>window.__AE_STATIQUE__ = true; if (!location.hash) location.hash = '#/{{start}}';</script>
              <script src="statique/app.js"></script>
            </body>
            </html>
            """;
    }

    private static string Report(LeakSearch search, string title, DateTime at, int routes)
    {
        var sb = new StringBuilder($"Fouille de l'export « {title} », {at:dd/MM/yyyy HH:mm}\n\nContrôle automatique terminé sans blocage sur {routes} réponses et la page d’accueil. Relisez les textes libres avant diffusion.\n");
        sb.Append($"\nCorrespondances dans les textes et libellés autorisés ({search.Ignored.Count}) : à vérifier manuellement (026, point 4).\n");
        // Le rapport quitte le poste. La provenance peut nommer une fiche hors périmètre.
        foreach (var i in search.Ignored) sb.Append($"- {i.File}, {i.Field}\n");
        return sb.ToString();
    }

    /// <summary>L'interface regroupée (statique/), incorporée à l'exe ou servie depuis wwwroot.</summary>
    private IEnumerable<(string Name, byte[] Bytes)> Interface()
    {
        var provider = env.WebRootFileProvider;
        var dir = provider.GetDirectoryContents("statique");
        if (!dir.Exists || !dir.Any()) throw new ExportRefused("L'interface statique est absente de cette construction (statique/app.js) : relancer la construction.");
        IEnumerable<(string, byte[])> Walk(string path)
        {
            foreach (var f in provider.GetDirectoryContents(path))
            {
                var name = path + "/" + f.Name;
                if (f.IsDirectory) { foreach (var x in Walk(name)) yield return x; continue; }
                using var s = f.CreateReadStream();
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                yield return (name, ms.ToArray());
            }
        }
        return Walk("statique").ToList();
    }

    /// <summary>
    /// Appel d'une route de lecture dans le processus, avec le principal de la vue. Ce que la chaîne de l'application ferait
    /// pour ce principal est refait ici : habilitation par rôle (AccessRules), routes fermées au périmètre (ScopeContext),
    /// puis le gestionnaire de la route, avec la lecture filtrée à la vue.
    /// </summary>
    private async Task<(int Status, byte[] Body)> InvokeAsync(string pathAndQuery, ClaimsPrincipal principal, ViewSpec view, CancellationToken ct)
    {
        var q = pathAndQuery.IndexOf('?');
        var path = "/api" + (q < 0 ? pathAndQuery : pathAndQuery[..q]);
        using var scope = services.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider, User = principal, RequestAborted = ct };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        context.Request.QueryString = q < 0 ? QueryString.Empty : new QueryString(pathAndQuery[q..]);
        var body = new MemoryStream();
        context.Response.Body = body;

        if (RequestGate.Read(principal, HttpMethods.Get, path, context.Request.Query) is { } refusal) return (refusal.Status, Array.Empty<byte>());
        if (Match(path) is not var (endpoint, values)) return (404, Array.Empty<byte>());
        context.Request.RouteValues = values;
        context.SetEndpoint(endpoint);

        ScopeContext.View = view;
        try { await endpoint.RequestDelegate!(context); }
        catch (ScopeClosedException) { return (403, Array.Empty<byte>()); }
        // Paramètre manquant ou illisible : la chaîne de l'application en fait un 400 ; l'export aussi.
        catch (BadHttpRequestException e) { return (e.StatusCode, Array.Empty<byte>()); }
        finally { ScopeContext.View = null; }
        return (context.Response.StatusCode, body.ToArray());
    }

    /// <summary>La route GET qui répond à ce chemin ; à égalité, celle qui a le plus de segments littéraux (« search » avant « {id} »).</summary>
    private (RouteEndpoint, RouteValueDictionary)? Match(string path)
    {
        (RouteEndpoint, RouteValueDictionary)? best = null;
        var bestLiterals = -1;
        foreach (var e in endpoints.Endpoints.OfType<RouteEndpoint>())
        {
            if (e.Metadata.GetMetadata<HttpMethodMetadata>() is { } methods && !methods.HttpMethods.Contains(HttpMethods.Get)) continue;
            var raw = e.RoutePattern.RawText;
            if (raw is null || raw.Contains("{*")) continue;
            var values = new RouteValueDictionary();
            if (!new TemplateMatcher(TemplateParser.Parse(raw.TrimStart('/')), new RouteValueDictionary()).TryMatch(path, values)) continue;
            var literals = e.RoutePattern.PathSegments.Count(s => s.IsSimple && s.Parts[0].IsLiteral);
            if (literals > bestLiterals) { best = (e, values); bestLiterals = literals; }
        }
        return best;
    }
}
