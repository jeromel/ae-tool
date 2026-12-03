using System.Net;
using System.Text.Json;
using AeTool.Api;
using AeTool.Api.Auth;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Hébergement : sonde de disponibilité, détection d'une écoute en clair, mandataire inverse.</summary>
public static class HostingTests
{
    private static InvalidOperationException Throws(Action body)
    {
        try { body(); } catch (InvalidOperationException e) { return e; }
        throw new Exception("InvalidOperationException attendue");
    }

    public static void Run()
    {
        Console.WriteLine("Hébergement (sonde, écoute en clair, mandataire)");

        Test("EV-19 : les valeurs par défaut du mode portable n'existent que sous la marque ; la construction ordinaire ne la porte pas", () =>
        {
            Equal(0, Portable.Defaults(false, "/x", null).Count, "sans la marque : rien");
            Equal(false, Portable.IsMarked(typeof(Portable).Assembly), "l'API construite ici n'est pas portable");
            Equal(false, Portable.Current, "mode courant");
            var d = Portable.Defaults(true, "/cle/outil", null);
            Equal("http://127.0.0.1:5080", d["urls"], "boucle locale, port 5080");
            Equal("true", d[Hosting.AllowHttpKey], "HTTP permis (boucle locale)");
            Equal(Path.Combine("/cle/outil", "donnees", "referentiel.json"), d["DataPath"], "donnees à côté de l'exe");
            Equal("true", d[Portable.OpenBrowserKey], "navigateur");
            var config = new ConfigurationBuilder().AddInMemoryCollection(d).AddCommandLine(new[] { "--urls", "http://127.0.0.1:6000" }).Build();
            Equal("http://127.0.0.1:6000", config["urls"], "la ligne de commande écrase");
        });

        Test("EV-19 : ae-tool.json ne règle que le port", () =>
        {
            Equal("http://127.0.0.1:5081", Portable.Defaults(true, "/x", "{ \"port\": 5081 }")["urls"], "port changé");
            Equal(5080, Portable.PortOf("{}"), "vide : 5080");
            Equal(5080, Portable.PortOf(null), "absent : 5080");
            var other = Throws(() => Portable.PortOf("{ \"port\": 5081, \"Auth\": { \"Mode\": \"aucun\" } }"));
            Equal("ae-tool.json ne règle que le port ; « Auth » n'y a pas sa place.", other.Message, "autre champ refusé");
            True(Throws(() => Portable.PortOf("{ \"port\": 80 }")).Message.Contains("entre 1024 et 65535"), "port réservé refusé");
            True(Throws(() => Portable.PortOf("port=5081")).Message.Contains("pas lisible"), "illisible");
        });

        Test("EV-19 : le navigateur ne s'ouvre qu'en mode portable ; port pris : un message clair", () =>
        {
            var plain = new ConfigurationBuilder().Build();
            Equal(null, Portable.BrowserUrl(plain, new[] { "http://127.0.0.1:5080" }), "hors mode portable : jamais");
            var portable = new ConfigurationBuilder().AddInMemoryCollection(Portable.Defaults(true, "/x", null)).Build();
            Equal("http://127.0.0.1:5080/", Portable.BrowserUrl(portable, new[] { "http://127.0.0.1:5080" }), "mode portable : l'adresse d'écoute");
            var taken = new IOException("Failed to bind", new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.AddressAlreadyInUse));
            var message = Portable.PortTakenMessage(taken, new[] { "http://127.0.0.1:5080" });
            True(message is not null && message.StartsWith("Le port 5080 est déjà pris") && message.Contains("{ \"port\": 5081 }"), message ?? "null");
            Equal(null, Portable.PortTakenMessage(new IOException("disque plein"), new[] { "http://127.0.0.1:5080" }), "autre erreur : pas ce message");
        });

        Test("la sonde de disponibilité répond sans session, même quand les comptes sont exigés", () =>
        {
            Equal<string?>(null, AccessRules.MinimumRole("GET", "/api/health"), "lecture ouverte");
            Equal<string?>(Roles.Administrator, AccessRules.MinimumRole("POST", "/api/health"), "écriture refusée par défaut");

            using var server = new ApiTests.Server("--Auth:Mode=local");
            var response = server.Client.GetAsync("/api/health").GetAwaiter().GetResult();
            Equal(HttpStatusCode.OK, response.StatusCode, "sans session");
            var body = JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement;
            Equal("ok", body.GetProperty("status").GetString(), "état");
            Equal(Hosting.Version, body.GetProperty("version").GetString(), "version livrée");
            True(Version.TryParse(Hosting.Version, out _), "la version est un numéro, sans suffixe de construction");
            // Revue de Colbert : le dépôt est public, le commit exact dirait quel code tourne ; il ne sort qu'avec une session.
            True(!body.TryGetProperty("construction", out _), "la sonde ne donne pas le commit");
            True(Hosting.Construction is { Length: >= 7 }, "construit dans le dépôt : le commit est connu");
            var anonymous = JsonDocument.Parse(server.Client.GetStringAsync("/api/auth/session").GetAwaiter().GetResult()).RootElement;
            Equal(JsonValueKind.Null, anonymous.GetProperty("construction").ValueKind, "session anonyme : pas de commit");
            Equal(HttpStatusCode.Unauthorized, server.Client.GetAsync("/api/summary").GetAwaiter().GetResult().StatusCode, "le reste exige toujours une session");
        });

        Test("construction : 7 caractères du commit, « modifié » si l'arbre l'était ; rien hors d'un dépôt git", () =>
        {
            Equal("e8ef4eb", Hosting.BuildOf("0.15.50+e8ef4eb1234567890abcdef", false), "commit");
            Equal("e8ef4eb modifié", Hosting.BuildOf("0.15.50+e8ef4eb1234567890abcdef", true), "arbre modifié");
            Equal<string?>(null, Hosting.BuildOf("0.15.50", true), "hors dépôt : la version seule");
            Equal<string?>(null, Hosting.BuildOf(null, false), "sans version");
            Equal<string?>(null, Hosting.BuildOf("0.15.50+local", false), "suffixe qui n'est pas un commit");
        });

        Test("réglages par variables d'environnement préfixées AETOOL_ ; la ligne de commande garde le dernier mot", () =>
        {
            const string proxy = "AETOOL_Proxy__Trusted__0", mode = "AETOOL_Auth__Mode";
            try
            {
                // Lue : une adresse de mandataire invalide donnée par l'environnement empêche de démarrer.
                Environment.SetEnvironmentVariable(proxy, "pas-une-adresse");
                var refused = false;
                try { using var server = new ApiTests.Server(); }
                catch (InvalidOperationException e) { refused = e.Message.Contains("pas-une-adresse"); }
                True(refused, "la variable préfixée est lue");
                Environment.SetEnvironmentVariable(proxy, null);

                // Dominée : le mode donné en ligne de commande l'emporte sur celui de l'environnement.
                Environment.SetEnvironmentVariable(mode, "local");
                using var open = new ApiTests.Server();
                Equal("ouvert", open.GetJson("/api/auth/session").GetProperty("mode").GetString(), "la ligne de commande l'emporte");
            }
            finally
            {
                Environment.SetEnvironmentVariable(proxy, null);
                Environment.SetEnvironmentVariable(mode, null);
            }
        });

        Test("une écoute en HTTP joignable du réseau est repérée, pas la boucle locale ni HTTPS", () =>
        {
            True(Hosting.IsPlainHttpOnNetwork("http://0.0.0.0:5080"), "toutes les interfaces");
            True(Hosting.IsPlainHttpOnNetwork("http://srv-archi.entreprise.example:5080"), "nom de machine");
            True(Hosting.IsPlainHttpOnNetwork("http://[::]:5080"), "toutes les interfaces en IPv6");
            True(Hosting.IsPlainHttpOnNetwork("http://10.20.30.40:80/"), "adresse du réseau");
            True(!Hosting.IsPlainHttpOnNetwork("http://localhost:5080"), "poste local");
            True(!Hosting.IsPlainHttpOnNetwork("http://127.0.0.1:5080"), "boucle locale");
            True(!Hosting.IsPlainHttpOnNetwork("http://[::1]:5080"), "boucle locale en IPv6");
            True(!Hosting.IsPlainHttpOnNetwork("https://0.0.0.0:5443"), "HTTPS");
        });

        Test("derrière un mandataire déclaré, l'adresse et le protocole d'origine sont repris ; sinon ils sont ignorés", () =>
        {
            // Sans mandataire déclaré, un client ne peut pas se dire en HTTPS : le cookie de session n'est pas marqué « Secure ».
            using (var direct = new ApiTests.Server("--Auth:Mode=local"))
            {
                var cookie = SessionCookieAfterSetup(direct, forwardedProto: "https");
                True(!cookie.Contains("secure", StringComparison.OrdinalIgnoreCase), "en-tête ignoré sans mandataire déclaré : " + cookie);
            }
            // Mandataire déclaré sur la machine : le protocole d'origine est cru, le cookie n'est rendu qu'en HTTPS.
            using (var proxied = new ApiTests.Server("--Auth:Mode=local", "--Proxy:Trusted:0=127.0.0.1"))
            {
                var cookie = SessionCookieAfterSetup(proxied, forwardedProto: "https");
                True(cookie.Contains("secure", StringComparison.OrdinalIgnoreCase), "protocole d'origine repris : " + cookie);
            }
        });

        Test("SEC-01 point 6 : démarrage hors développement, HTTP réseau refusé, HTTP local seulement autorisé, mandataire déclaré ou IIS acceptés", () =>
        {
            string? P(string url, bool allow = false, bool proxy = false, bool iis = false, bool dev = false) => Hosting.StartupProblem(dev, new[] { url }, allow, proxy, iis);
            True(P("http://0.0.0.0:5080")?.Contains("réseau") == true, "HTTP réseau refusé");
            True(P("http://0.0.0.0:5080", allow: true)?.Contains("boucle locale") == true, "HTTP réseau refusé même autorisé");
            True(P("http://localhost:5080")?.Contains("Http:Autoriser=true") == true, "HTTP local sans autorisation refusé");
            Equal(null, P("http://localhost:5080", allow: true), "HTTP local autorisé");
            Equal(null, P("http://127.0.0.1:5080", proxy: true), "derrière un mandataire déclaré");
            Equal(null, P("https://0.0.0.0:5443"), "HTTPS");
            Equal(null, P("http://0.0.0.0:5080", iis: true), "sous IIS, les liaisons d'IIS font foi");
            Equal(null, P("http://0.0.0.0:5080", dev: true), "développement");
            Equal("http://localhost:5000", Hosting.ListenUrls(new ConfigurationBuilder().Build()).Single(), "défaut de Kestrel");
            var listed = Hosting.ListenUrls(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                { ["urls"] = "https://*:5443;http://localhost:5080", ["Kestrel:Endpoints:A:Url"] = "http://0.0.0.0:81", ["http_ports"] = "82" }).Build());
            Equal("https://*:5443 | http://localhost:5080 | http://0.0.0.0:81 | http://*:82", string.Join(" | ", listed), "adresses lues");
            // Par l'application elle-même :
            var data = Path.Combine(Path.GetTempPath(), "ae-https-" + Guid.NewGuid().ToString("N"), "referentiel.json");
            string Refused(params string[] args)
            {
                try { AppHost.Build(new[] { "--environment", "Production", "--DataPath", data }.Concat(args).ToArray()); }
                catch (InvalidOperationException e) { return e.Message; }
                throw new Exception("le démarrage aurait dû être refusé : " + string.Join(" ", args));
            }
            True(Refused("--urls", "http://0.0.0.0:5080").Contains("réseau"), "application : HTTP réseau");
            True(Refused("--urls", "http://localhost:5080").Contains("Http:Autoriser"), "application : HTTP local sans autorisation");
            True(Refused("--urls", "http://0.0.0.0:5080", "--Http:Autoriser=true").Contains("boucle locale"), "application : HTTP réseau autorisé");
            True(Refused().Contains("localhost:5000"), "application : défaut de Kestrel, en HTTP");
            True(Refused("--urls", "http://localhost:5080", "--Http:Autoriser=oui").Contains("« oui »"), "valeur inconnue");
            AppHost.Build(new[] { "--environment", "Production", "--DataPath", data, "--urls", "http://localhost:5080", "--Http:Autoriser=true" });
            AppHost.Build(new[] { "--environment", "Production", "--DataPath", data, "--urls", "http://127.0.0.1:5080", "--Proxy:Trusted:0=127.0.0.1" });
        });

        Test("SEC-01 point 6 : cookies « Secure » toujours en production, selon la requête avec l'autorisation ; mandataire en http refusé", () =>
        {
            CookieSecurePolicy Policy(ApiTests.Server s) => s.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(AuthSetup.CookieScheme).Cookie.SecurePolicy;
            CookieSecurePolicy Csrf(ApiTests.Server s) => s.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value.Cookie.SecurePolicy;
            using (var production = new ApiTests.Server("--environment", "Production", "--Auth:Mode=local", "--Proxy:Trusted:0=127.0.0.1"))
            {
                Equal(CookieSecurePolicy.Always, Policy(production), "session, production");
                Equal(CookieSecurePolicy.Always, Csrf(production), "protection CSRF, production");
                var cookie = SessionCookieAfterSetup(production, forwardedProto: "https");
                True(cookie.Contains("secure", StringComparison.OrdinalIgnoreCase), "cookie de session reçu « Secure » : " + cookie);
                var http = new HttpRequestMessage(HttpMethod.Get, "/api/auth/session");
                http.Headers.Add("X-Forwarded-Proto", "http");
                var refused = production.Client.SendAsync(http).GetAwaiter().GetResult();
                Equal(HttpStatusCode.BadRequest, refused.StatusCode, "requête d'origine en http refusée");
                True(refused.Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains("HTTPS"), "message");
                var health = new HttpRequestMessage(HttpMethod.Get, "/api/health");
                Equal(HttpStatusCode.OK, production.Client.SendAsync(health).GetAwaiter().GetResult().StatusCode, "la sonde de disponibilité reste joignable en direct");
            }
            using (var local = new ApiTests.Server("--environment", "Production", "--Auth:Mode=local", "--Http:Autoriser=true"))
            {
                Equal(CookieSecurePolicy.SameAsRequest, Policy(local), "poste local autorisé : selon la requête");
                var cookie = SessionCookieAfterSetup(local, forwardedProto: "https");
                True(!cookie.Contains("secure", StringComparison.OrdinalIgnoreCase), "en HTTP local, pas « Secure » (sans quoi le navigateur ne le renverrait pas) : " + cookie);
            }
        });

        Test("SEC-01 point 6 (revue de Colbert) : sous IIS, /api hors HTTPS répond 400, la sonde de disponibilité reste joignable", () =>
        {
            // Le module ASP.NET Core d'IIS pose APP_POOL_ID : on le simule le temps du démarrage.
            var before = Environment.GetEnvironmentVariable("APP_POOL_ID");
            Environment.SetEnvironmentVariable("APP_POOL_ID", "ae-tool-essai");
            try
            {
                True(Hosting.UnderIis(), "IIS détecté");
                using var iis = new ApiTests.Server("--Auth:Mode=local");
                var session = iis.Client.GetAsync("/api/auth/session").GetAwaiter().GetResult();
                Equal(HttpStatusCode.BadRequest, session.StatusCode, "liaison HTTP : 400 dès le premier appel");
                True(session.Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains("HTTPS"), "message");
                Equal(HttpStatusCode.OK, iis.Client.GetAsync("/api/health").GetAwaiter().GetResult().StatusCode, "sonde");
            }
            finally { Environment.SetEnvironmentVariable("APP_POOL_ID", before); }
            True(!Hosting.UnderIis() || before is not null, "hors IIS après l'essai");
        });

        Test("SEC-01 point 6 : lancer.sh et lancer.ps1 écoutent sur la boucle locale avec l'autorisation explicite", () =>
        {
            DirectoryInfo? d = new(AppContext.BaseDirectory);
            while (d is not null && !File.Exists(Path.Combine(d.FullName, "lancer.sh"))) d = d.Parent;
            if (d is null) { Console.WriteLine("        (scripts de lancement introuvables : contrôle ignoré)"); return; }
            foreach (var script in new[] { "lancer.sh", "lancer.ps1" })
            {
                var text = File.ReadAllText(Path.Combine(d.FullName, script));
                True(text.Contains("--urls \"http://localhost:") && text.Contains("--Http:Autoriser=true"), script);
            }
        });

        Test("une adresse de mandataire illisible arrête le démarrage avec un message clair", () =>
        {
            try
            {
                using var server = new ApiTests.Server("--Proxy:Trusted:0=pas-une-adresse");
                True(false, "le démarrage aurait dû échouer");
            }
            catch (InvalidOperationException e)
            {
                True(e.Message.Contains("pas-une-adresse"), e.Message);
            }
        });
    }

    /// <summary>Crée le premier compte puis se connecte en annonçant un protocole d'origine ; renvoie l'en-tête du cookie de session reçu.</summary>
    private static string SessionCookieAfterSetup(ApiTests.Server server, string forwardedProto)
    {
        var code = File.ReadAllText(Path.Combine(server.DataDirectory, "code-installation.txt")).Trim();
        using var client = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = server.BaseAddress };
        // Toute écriture exige le jeton antifalsification : on lit la session, puis on renvoie le jeton et son cookie.
        var session = Send(client, HttpMethod.Get, "/api/auth/session", forwardedProto);
        var token = JsonDocument.Parse(Body(session)).RootElement.GetProperty("csrfToken").GetString()!;
        var antiforgery = session.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("ae.csrf=", StringComparison.Ordinal)).Split(';')[0];

        const string password = "Mot-de-passe-solide-2026";
        var setup = Send(client, HttpMethod.Post, "/api/auth/setup", forwardedProto, new { code, login = "admin", name = "Administrateur", password }, token, antiforgery);
        Equal(HttpStatusCode.OK, setup.StatusCode, "premier lancement : " + Body(setup));
        var login = Send(client, HttpMethod.Post, "/api/auth/login", forwardedProto, new { login = "admin", password }, token, antiforgery);
        Equal(HttpStatusCode.OK, login.StatusCode, "connexion : " + Body(login));
        return login.Headers.GetValues("Set-Cookie").First(c => c.StartsWith(AuthSetup.CookieName + "=", StringComparison.Ordinal));
    }

    private static HttpResponseMessage Send(HttpClient client, HttpMethod method, string path, string forwardedProto, object? body = null, string? token = null, string? cookie = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Forwarded-Proto", forwardedProto);
        if (token is not null) request.Headers.Add(AuthSetup.CsrfHeader, token);
        if (cookie is not null) request.Headers.Add("Cookie", cookie);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
        return client.SendAsync(request).GetAwaiter().GetResult();
    }

    private static string Body(HttpResponseMessage response) => response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
}
