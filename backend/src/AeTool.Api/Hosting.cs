using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.HttpOverrides;

namespace AeTool.Api;

/// <summary>
/// Réglages d'hébergement, séparés de la composition : mandataire inverse, HTTPS, sonde de disponibilité,
/// et les avertissements de démarrage qui évitent les deux accidents classiques d'une mise en service
/// (mots de passe en clair sur le réseau, données rangées dans le dossier du programme).
/// </summary>
public static class Hosting
{
    private const string TrustedProxies = "Proxy:Trusted";
    /// <summary>Décision 020 : HTTP permis sur la boucle locale seulement, par ce réglage explicite (lancer.sh, lancer.ps1).</summary>
    public const string AllowHttpKey = "Http:Autoriser";
    public const string HttpsOnly = "L'outil n'est servi qu'en HTTPS : le mandataire doit transmettre la requête d'origine en HTTPS (X-Forwarded-Proto).";

    /// <summary>HTTP accepté : en Development, ou par <c>Http:Autoriser = true</c>. Les cookies suivent alors la requête ; sinon, toujours « Secure ».</summary>
    public static bool HttpAllowed(IConfiguration configuration, IHostEnvironment environment) =>
        environment.IsDevelopment() || ParseAllowHttp(configuration);

    private static bool ParseAllowHttp(IConfiguration configuration) => (configuration[AllowHttpKey] ?? "false").Trim().ToLowerInvariant() switch
    {
        "true" => true,
        "false" or "" => false,
        var v => throw new InvalidOperationException($"{AllowHttpKey} « {v} » : valeurs acceptées « true » et « false »."),
    };

    /// <summary>
    /// Adresses d'écoute annoncées par la configuration (« urls », « http_ports », « https_ports », points d'écoute
    /// Kestrel), ou celle de Kestrel par défaut. Sous IIS, sans objet : IIS porte les liaisons.
    /// </summary>
    public static List<string> ListenUrls(IConfiguration configuration)
    {
        var urls = (configuration["urls"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        urls.AddRange(configuration.GetSection("Kestrel:Endpoints").GetChildren().Select(e => e["Url"]).Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u!.Trim()));
        foreach (var (key, scheme) in new[] { ("http_ports", "http"), ("https_ports", "https") })
            urls.AddRange((configuration[key] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => $"{scheme}://*:{p}"));
        return urls.Count > 0 ? urls : new List<string> { "http://localhost:5000" };
    }

    /// <summary>
    /// Décision 020, points 1 et 3 : hors Development, une écoute en HTTP n'est acceptée que derrière un mandataire déclaré,
    /// ou sur la boucle locale avec <c>Http:Autoriser = true</c>. Sous IIS, les liaisons d'IIS font foi (HTTPS exigé par la
    /// procédure d'installation). Renvoie le problème à dire, ou null.
    /// </summary>
    public static string? StartupProblem(bool development, IReadOnlyList<string> urls, bool allowHttp, bool behindProxy, bool underIis)
    {
        if (development || underIis || behindProxy) return null;
        var plain = urls.Where(u => u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)).ToList();
        var network = plain.Where(IsPlainHttpOnNetwork).ToList();
        if (network.Count > 0)
            return $"Écoute en HTTP sur le réseau refusée ({string.Join(", ", network)}) : mots de passe et sessions y circuleraient en clair. "
                + "Placez l'outil derrière un mandataire HTTPS et déclarez-le (Proxy:Trusted), ou servez-le en HTTPS (voir docs/installation.md). "
                + $"{AllowHttpKey} ne vaut que pour la boucle locale.";
        if (plain.Count > 0 && !allowHttp)
            return $"Écoute en HTTP refusée ({string.Join(", ", plain)}) hors développement. Sur ce poste seul, réglez {AllowHttpKey}=true "
                + "(lancer.sh et lancer.ps1 le font) ; derrière un mandataire, déclarez-le (Proxy:Trusted).";
        return null;
    }

    /// <summary>Lancé dans IIS (en processus ou hors processus) : le module ASP.NET Core pose ces variables.</summary>
    public static bool UnderIis() =>
        new[] { "ASPNETCORE_IIS_PHYSICAL_PATH", "ASPNETCORE_TOKEN", "APP_POOL_ID" }.Any(v => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(v)));

    /// <summary>Contrôle de démarrage (décision 020) : lève une exception au message explicite si l'écoute n'est pas acceptable.</summary>
    public static void CheckTransport(this WebApplicationBuilder builder)
    {
        var problem = StartupProblem(builder.Environment.IsDevelopment(), ListenUrls(builder.Configuration), ParseAllowHttp(builder.Configuration),
            ProxyAddresses(builder.Configuration).Count > 0, UnderIis());
        if (problem is not null) throw new InvalidOperationException(problem);
    }

    /// <summary>Préfixe des variables d'environnement propres à l'outil.</summary>
    public const string EnvironmentPrefix = "AETOOL_";

    /// <summary>
    /// Réglages par variables d'environnement préfixées (AETOOL_DataPath, AETOOL_Auth__Mode…) : un serveur se règle sans
    /// fichier dans le dossier du programme, que chaque mise à jour remplace, et sans nom de variable trop général.
    /// La ligne de commande garde le dernier mot.
    /// </summary>
    public static void AddToolEnvironment(this WebApplicationBuilder builder, string[] args)
    {
        builder.Configuration.AddEnvironmentVariables(EnvironmentPrefix);
        builder.Configuration.AddCommandLine(args);
    }

    /// <summary>Version livrée, lue dans l'assemblage (réglée dans Directory.Build.props).</summary>
    public static string Version { get; } =
        (typeof(Hosting).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+')[0];

    /// <summary>
    /// Construction : les 7 premiers caractères du commit, suivis de « modifié » si l'arbre avait des changements non
    /// commités (Directory.Build.targets). Null hors d'un dépôt git : la version seule fait foi (exe d'une Release).
    /// </summary>
    public static string? Construction { get; } = BuildOf(
        typeof(Hosting).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        typeof(Hosting).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(m => m.Key == "ConstructionModifiee" && m.Value == "true"));

    public static string? BuildOf(string? informationalVersion, bool modified)
    {
        var plus = informationalVersion?.IndexOf('+') ?? -1;
        if (plus < 0) return null;
        var commit = informationalVersion![(plus + 1)..];
        if (commit.Length < 7 || !commit.All(Uri.IsHexDigit)) return null;
        return commit[..7] + (modified ? " modifié" : "");
    }

    /// <summary>
    /// Derrière un mandataire inverse (nginx, IIS hors processus…), l'adresse du client et le protocole d'origine
    /// arrivent dans les en-têtes X-Forwarded-*. Ils ne sont lus que si Proxy:Trusted est renseigné, et crus seulement
    /// quand ils viennent d'une adresse de cette liste ou de la machine elle-même : sans cela, n'importe quel client
    /// pourrait se faire passer pour un autre.
    /// </summary>
    public static void AddProxySupport(this WebApplicationBuilder builder)
    {
        var trusted = ProxyAddresses(builder.Configuration);
        if (trusted.Count == 0) return;
        builder.Services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            foreach (var address in trusted.Where(a => !o.KnownProxies.Contains(a))) o.KnownProxies.Add(address);
        });
    }

    /// <summary>À placer en tête de la chaîne de traitement : le reste doit voir la vraie adresse et le vrai protocole.</summary>
    public static void UseHosting(this WebApplication app, DataPaths paths)
    {
        var behindProxy = ProxyAddresses(app.Configuration).Count > 0;
        if (behindProxy) app.UseForwardedHeaders();
        // Décision 020, point 5 : derrière un mandataire, la requête d'origine doit être en HTTPS. Sous IIS aussi (revue de
        // Colbert) : sur une liaison HTTP seule, le 400 rend la panne explicite dès le premier appel de l'interface, avant
        // qu'un mot de passe parte en clair. La sonde de disponibilité reste ouverte : la supervision l'appelle souvent en
        // direct, et elle ne dit rien du contenu.
        if (behindProxy || UnderIis())
        {
            app.Use(async (context, next) =>
            {
                var path = context.Request.Path;
                if (!context.Request.IsHttps && path.StartsWithSegments("/api") && !path.StartsWithSegments("/api/health"))
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await context.Response.WriteAsJsonAsync(new { error = HttpsOnly });
                    return;
                }
                await next();
            });
        }
        // L'en-tête HSTS n'est émis que sur une réponse HTTPS : sans effet sur un poste local en HTTP.
        if (!app.Environment.IsDevelopment()) app.UseHsts();
        app.Lifetime.ApplicationStarted.Register(() => Announce(app, paths, behindProxy));
    }

    /// <summary>Sonde de disponibilité pour la supervision : ne dit rien du contenu, ne demande pas de session.</summary>
    public static void MapHealth(RouteGroupBuilder api) =>
        api.MapGet("/health", () => Results.Ok(new { status = "ok", version = Version }));

    private static List<IPAddress> ProxyAddresses(IConfiguration configuration)
    {
        var values = configuration.GetSection(TrustedProxies).Get<string[]>() ?? Array.Empty<string>();
        return values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => IPAddress.TryParse(v.Trim(), out var address)
            ? address
            : throw new InvalidOperationException($"{TrustedProxies} : « {v} » n'est pas une adresse IP.")).ToList();
    }

    private static void Announce(WebApplication app, DataPaths paths, bool behindProxy)
    {
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Installation");
        log.LogInformation("Version {Version}. Dossier de données : {Directory}", Version, paths.Directory);
        if (app.Environment.IsDevelopment()) return;

        // EV-19 : en mode portable, donnees\ à côté de l'exe est attendu ; la console dit l'adresse, les données et l'arrêt.
        if (Portable.Current)
        {
            var url = Portable.BrowserUrl(app.Configuration, app.Urls) ?? app.Urls.FirstOrDefault() ?? "";
            Console.WriteLine(Portable.Banner(url, paths.Directory, Portable.FileSystemOf(paths.Directory)));
            if (Portable.BrowserUrl(app.Configuration, app.Urls) is { } open) Portable.OpenBrowser(open);
        }
        else if (IsUnder(paths.Directory, AppContext.BaseDirectory))
            log.LogWarning("Le dossier de données est dans le dossier du programme : une mise à jour ou un nettoyage peut l'effacer. "
                           + "Réglez DataPath vers un dossier à part (voir docs/installation.md).");
        var exposed = app.Urls.Where(IsPlainHttpOnNetwork).ToList();
        if (exposed.Count > 0 && !behindProxy)
            log.LogWarning("Écoute en HTTP sans chiffrement sur {Urls} : mots de passe et sessions circulent en clair. "
                           + "Placez l'outil derrière HTTPS (voir docs/installation.md).", string.Join(", ", exposed));
    }

    private static bool IsUnder(string directory, string parent) =>
        Path.GetFullPath(directory + Path.DirectorySeparatorChar).StartsWith(Path.GetFullPath(parent), StringComparison.OrdinalIgnoreCase);

    /// <summary>Vrai pour une adresse d'écoute en HTTP joignable depuis le réseau (tout sauf la boucle locale).</summary>
    public static bool IsPlainHttpOnNetwork(string url)
    {
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return false;
        var host = url["http://".Length..].Split('/')[0];
        if (host.StartsWith('[')) host = host[1..host.IndexOf(']')];
        else if (host.Contains(':')) host = host[..host.LastIndexOf(':')];
        return !(host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip)));
    }
}
