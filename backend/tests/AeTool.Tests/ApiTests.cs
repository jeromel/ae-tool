using System.Net;
using System.Text.Json;
using AeTool.Api;
using AeTool.Connectors;
using AeTool.Core;
using Microsoft.AspNetCore.Builder;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>
/// Tests d'intégration : l'application réelle est démarrée en mémoire sur un port libre, avec un dossier de données temporaire,
/// puis interrogée en HTTP comme le ferait l'interface.
/// </summary>
public static class ApiTests
{
    /// <summary>Démarre l'application sur un port libre et fournit un client HTTP pointé dessus. À libérer après usage.</summary>
    public sealed class Server : IDisposable
    {
        private readonly WebApplication _app;
        private readonly List<HttpClient> _clients = new();
        public HttpClient Client { get; }
        public string DataDirectory { get; }
        public Uri BaseAddress { get; }
        /// <summary>Services de l'application démarrée (liste des routes, par exemple).</summary>
        public IServiceProvider Services => _app.Services;

        /// <summary>
        /// Par défaut : environnement Development et mode ouvert (aucune connexion), pour les tests qui ne portent pas sur les comptes.
        /// Les paramètres supplémentaires s'appliquent après et l'emportent, par exemple <c>--Auth:Mode=local</c>.
        /// </summary>
        public Server(params string[] extraArgs) : this(null, extraArgs) { }

        /// <summary>Comme ci-dessus, avec un référentiel préparé : <paramref name="seed"/> reçoit le chemin du fichier à écrire avant le démarrage.</summary>
        public Server(Action<string>? seed, params string[] extraArgs)
        {
            DataDirectory = Path.Combine(Path.GetTempPath(), "ae-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(DataDirectory);
            seed?.Invoke(Path.Combine(DataDirectory, "referentiel.json"));
            var args = new List<string> { "--urls", "http://127.0.0.1:0", "--DataPath", Path.Combine(DataDirectory, "referentiel.json"),
                "--Logging:LogLevel:Default", "Error", "--environment", "Development", "--Auth:Mode=ouvert" };
            args.AddRange(extraArgs);
            _app = AppHost.Build(args.ToArray());
            _app.StartAsync().GetAwaiter().GetResult();
            BaseAddress = new Uri(_app.Urls.First());
            Client = NewClient();
        }

        /// <summary>Nouveau client HTTP qui garde ses cookies, comme un navigateur. Plusieurs clients = plusieurs utilisateurs simultanés.</summary>
        public HttpClient NewClient(bool followRedirects = true)
        {
            var client = new HttpClient(new HttpClientHandler { UseCookies = true, AllowAutoRedirect = followRedirects }) { BaseAddress = BaseAddress };
            _clients.Add(client);
            return client;
        }

        public JsonElement GetJson(string path)
        {
            var response = Client.GetAsync(path).GetAwaiter().GetResult();
            Equal(HttpStatusCode.OK, response.StatusCode, $"GET {path}");
            return JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement;
        }

        public void Dispose()
        {
            foreach (var client in _clients) client.Dispose();
            _app.StopAsync().GetAwaiter().GetResult();
            _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            try { Directory.Delete(DataDirectory, recursive: true); } catch (IOException) { /* fichier encore tenu : sans conséquence pour le test */ }
        }
    }

    public static void Run()
    {
        Console.WriteLine("API (application démarrée en mémoire)");

        Test("référentiel vide : la synthèse répond et le métamodèle par défaut est servi", () =>
        {
            using var server = new Server();
            Equal(0, server.GetJson("/api/summary").GetProperty("objects").GetInt32(), "objets");
            True(server.GetJson("/api/metamodel").GetProperty("objectTypes").GetArrayLength() > 20, "types du métamodèle par défaut");
        });

        Test("EV-19 : hors de l'exe portable, l'exemple incorporé n'existe pas ; le charger est réservé à l'administrateur", () =>
        {
            using var server = new Server();
            var x = server.GetJson("/api/import/exemple");
            Equal(false, x.GetProperty("available").GetBoolean(), "pas de ressource dans la construction ordinaire");
            Equal(true, x.GetProperty("empty").GetBoolean(), "référentiel vide");
            Equal(HttpStatusCode.NotFound, server.Client.PostAsync("/api/import/exemple", new StringContent("{}")).GetAwaiter().GetResult().StatusCode, "rien à charger");
            Equal(AeTool.Api.Auth.Roles.Administrator, AeTool.Api.Auth.AccessRules.MinimumRole("POST", "/api/import/exemple"), "administrateur");
        });

        // Régression du 03/12 (PO) : une application jamais notée n'avait aucune porte vers sa notation. La fiche dit qu'elle se
        // note, le portefeuille la liste parmi les non notées, et la noter la fait passer dans les notées.
        Test("régression du 03/12 : une application jamais notée se note depuis sa fiche et le portefeuille la montre", () =>
        {
            var dir = ExampleDatasetTests.Locate();
            if (dir is null) return;
            using var server = new Server();
            var xml = new StringContent(File.ReadAllText(Path.Combine(dir, "hydreane-referentiel.xml")));
            Equal(HttpStatusCode.OK, server.Client.PostAsync("/api/import/archimate", xml).GetAwaiter().GetResult().StatusCode, "import du modèle seul");
            var crm = server.GetJson("/api/objects?limit=5000").GetProperty("items").EnumerateArray().Single(o => o.GetProperty("name").GetString() == "CRM Usagers").GetProperty("id").GetString()!;
            var card = server.GetJson($"/api/objects/{crm}");
            Equal("True False", $"{card.GetProperty("scorable").GetBoolean()} {card.GetProperty("hasAssessment").GetBoolean()}", "CRM Usagers : notable, pas encore notée");
            var capability = server.GetJson("/api/objects?limit=5000").GetProperty("items").EnumerateArray().First(o => o.GetProperty("typeKey").GetString() == "capacite").GetProperty("id").GetString()!;
            Equal(false, server.GetJson($"/api/objects/{capability}").GetProperty("scorable").GetBoolean(), "une capacité ne se note pas");
            var portfolio = server.GetJson("/api/portfolio");
            Equal(0, portfolio.GetProperty("rows").GetArrayLength(), "aucune notation");
            True(portfolio.GetProperty("unrated").EnumerateArray().Any(u => u.GetProperty("id").GetString() == crm), "CRM Usagers parmi les non notées");
            // Noter depuis une notation vierge, comme le fait l'écran.
            var blank = System.Text.Json.Nodes.JsonNode.Parse(server.GetJson($"/api/portfolio/{crm}").GetProperty("assessment").GetRawText())!;
            blank["cm"] = 3;
            var put = server.Client.PutAsync($"/api/portfolio/{crm}", new StringContent(blank.ToJsonString(), System.Text.Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
            Equal(HttpStatusCode.OK, put.StatusCode, "première notation enregistrée");
            Equal(true, server.GetJson($"/api/objects/{crm}").GetProperty("hasAssessment").GetBoolean(), "notée");
            True(server.GetJson("/api/portfolio").GetProperty("unrated").EnumerateArray().All(u => u.GetProperty("id").GetString() != crm), "sortie des non notées");
        });

        // Régression du 03/12 : l'exemple de l'exe chargeait le modèle seul, aucune application n'était notée. Il charge le jeu
        // comme le README le fait faire à la main, et le compare : même nombre de notations (38).
        Test("EV-19 : l'exemple de l'exe charge le jeu entier, comme le README ; 38 applications notées, autant qu'à la main", () =>
        {
            var dir = ExampleDatasetTests.Locate();
            if (dir is null) return;
            var files = new Dictionary<string, string>
            {
                [AeTool.Api.ExampleDataset.Resource] = "hydreane-referentiel.xml",
                [AeTool.Api.ExampleDataset.Urbanisation] = "hydreane-referentiel-urbanisation.xlsx",
            };
            var exe = new Repository();
            foreach (var step in AeTool.Api.ExampleDataset.Steps)
            {
                using var s = File.OpenRead(Path.Combine(dir, files[step.Resource]));
                Equal(0, step.Import(s, exe, "test").Anomalies.Count(a => a.Severity == "erreur"), "sans erreur : " + step.Resource);
            }
            var byHand = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, byHand);
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel-urbanisation.xlsx"))) UrbaImporter.Import(s, byHand);
            Equal(38, exe.Assessments.Count, "notations de l'exemple de l'exe");
            Equal(byHand.Assessments.Count, exe.Assessments.Count, "autant que le chargement à la main");
            Equal(byHand.ActiveObjects.Count(), exe.ActiveObjects.Count(), "mêmes objets");
        });

        Test("EV-19 : le fournisseur incorporé sert index.html et les fichiers de wwwroot, et rien d'autre", () =>
        {
            var files = new Dictionary<string, byte[]>
            {
                ["wwwroot/index.html"] = "<html>"u8.ToArray(), ["wwwroot\\media\\logo.svg"] = "<svg/>"u8.ToArray(),
                ["exemples/hydreane-referentiel.xml"] = "<model/>"u8.ToArray(), ["AeTool.Api.secret"] = "x"u8.ToArray(),
            };
            var root = new EmbeddedWebRoot(files.Keys, n => files.TryGetValue(n, out var b) ? new MemoryStream(b) : null, DateTimeOffset.UnixEpoch);
            var index = root.GetFileInfo("/index.html");
            True(index.Exists && index.Length == 6 && index.PhysicalPath is null, "index.html, sans chemin physique");
            Equal("<html>", new StreamReader(index.CreateReadStream()).ReadToEnd(), "contenu");
            True(root.GetFileInfo("/media/logo.svg").Exists, "sous-dossier, nom de ressource écrit avec « \\ » (publication sous Windows)");
            foreach (var bad in new[] { "/exemples/hydreane-referentiel.xml", "/../exemples/hydreane-referentiel.xml", "/AeTool.Api.secret", "/../wwwroot/index.html", "/absent.js", "" })
                True(!root.GetFileInfo(bad).Exists, "pas servi : " + bad);
            True(!root.GetDirectoryContents("/").Exists, "aucun parcours de dossier");
            True(EmbeddedWebRoot.Of(typeof(EmbeddedWebRoot).Assembly).IsEmpty, "l'API ordinaire n'incorpore pas l'interface");
        });

        Test("import d'un modèle Archi par l'API, puis lecture d'un objet", () =>
        {
            using var server = new Server();
            var content = new StringContent(Fixtures.Model());
            var response = server.Client.PostAsync("/api/import/archimate", content).GetAwaiter().GetResult();
            Equal(HttpStatusCode.OK, response.StatusCode, "import");
            Equal("ITSM-SUITE", server.GetJson("/api/objects/id-itsm").GetProperty("brief").GetProperty("name").GetString(), "nom de l'objet importé");
        });

        // Revue de navigation du 28/11 (porte F3) : chaque écran à adresse ouvert avec un objet de chaque type d'Hydréane, par
        // les appels que fait l'interface. Une route qui casse pour un type se voit au build.
        Test("revue de navigation : chaque écran s'ouvre avec un objet de chaque type, sans erreur (F3)", () =>
        {
            var dir = ExampleDatasetTests.Locate();
            if (dir is null) return;
            using var server = new Server();
            var xml = new StringContent(File.ReadAllText(Path.Combine(dir, "hydreane-referentiel.xml")));
            Equal(HttpStatusCode.OK, server.Client.PostAsync("/api/import/archimate", xml).GetAwaiter().GetResult().StatusCode, "import");
            var failures = new List<string>();
            void Open(string path)
            {
                var r = server.Client.GetAsync(path).GetAwaiter().GetResult();
                if (r.StatusCode != HttpStatusCode.OK) failures.Add($"{(int)r.StatusCode} {path}");
            }
            foreach (var path in new[] { "/api/summary", "/api/metamodel", "/api/chaines", "/api/projects", "/api/portfolio", "/api/objects?limit=50" }) Open(path);
            var objects = server.GetJson("/api/objects?limit=5000").GetProperty("items").EnumerateArray()
                .GroupBy(o => o.GetProperty("typeKey").GetString()).Select(g => g.First()).ToList();
            True(objects.Count > 30, $"un objet par type : {objects.Count} types");
            foreach (var o in objects)
            {
                var id = o.GetProperty("id").GetString()!;
                var card = server.GetJson($"/api/objects/{id}");
                if (card.GetProperty("lineage").GetBoolean()) Open($"/api/parcours/{id}");
                Open($"/api/analysis/impact/{id}?depth=3&direction=tous");
                Open($"/api/chaines/impact/{id}");
                var type = o.GetProperty("typeKey").GetString();
                if (o.GetProperty("layer").GetString() == "transformation" && type == "projet") Open($"/api/projects/{id}");
            }
            foreach (var p in server.GetJson("/api/chaines").GetProperty("processes").EnumerateArray()) Open($"/api/processus/{p.GetProperty("id").GetString()}");
            Equal("", string.Join(" ; ", failures), "aucun écran ne casse");
        });

        // Anomalie du 28/11 (B1 à B3) : « Voir le parcours » depuis la fiche. La fiche dit si le parcours a un sens, et le
        // parcours d'un objet métier suit les objets de données qui le réalisent.
        Test("fiche → « Voir le parcours » : proposé seulement s'il a un sens, et le parcours d'un objet métier n'est pas vide (B1 à B3)", () =>
        {
            var dir = ExampleDatasetTests.Locate();
            if (dir is null) return;
            using var server = new Server();
            var xml = new StringContent(File.ReadAllText(Path.Combine(dir, "hydreane-referentiel.xml")));
            Equal(HttpStatusCode.OK, server.Client.PostAsync("/api/import/archimate", xml).GetAwaiter().GetResult().StatusCode, "import");
            bool Offered(string id) => server.GetJson($"/api/objects/{id}").GetProperty("lineage").GetBoolean();
            string Names(string id, string band) => string.Join(", ", server.GetJson($"/api/parcours/{id}").GetProperty(band).EnumerateArray()
                .Select(x => x.GetProperty("name").GetString()).OrderBy(n => n));
            const string declaration = "id-b64821afae5b580f843fd8ee84f13438", dictExpress = "id-1d3bbe6f614153069e52b2337c2fa86a", dict = "id-53bcd5be32ae5c60803dc0c84edf2aa9";
            True(Offered(declaration), "B1 : proposé sur la donnée");
            Equal("Déclaration de travaux, Déclarations de travaux reçues", Names(declaration, "data"), "B1 : l'objet métier suit l'objet de données qui le réalise");
            Equal("DICT Express", Names(declaration, "applications"), "B1 : l'application qui la tient");
            var card = server.GetJson($"/api/parcours/{declaration}").GetProperty("data").EnumerateArray().Single(x => x.GetProperty("id").GetString() == declaration);
            Equal("DICT Express", string.Join(", ", card.GetProperty("roles").EnumerateArray().Select(r => r.GetProperty("appName").GetString())), "B1 : la fiche ne contredit pas le parcours");
            True(Offered(dictExpress), "B2 : proposé sur une application");
            True(server.GetJson($"/api/parcours/{dictExpress}").GetProperty("flows").GetArrayLength() > 0, "B2 : l'application a ses flux");
            True(!Offered(dict), "B2 : pas proposé sur un processus, où il n'a pas de sens");
            // Inventaire des liens de Camille (F4) : un nom par destination, une action seulement si elle mène à quelque chose.
            JsonElement Card(string id) => server.GetJson($"/api/objects/{id}");
            Equal("Voir le parcours", Card(declaration).GetProperty("lineageLabel").GetString(), "F4 : une donnée");
            Equal("Voir ses données", Card(dictExpress).GetProperty("lineageLabel").GetString(), "F4 : une application");
            True(Card(dictExpress).GetProperty("onChains").GetBoolean(), "F4 : DICT Express touche des étapes (hors chaîne)");
            True(!Card(dict).GetProperty("onChains").GetBoolean(), "F4 : pas « Voir sur les chaînes » sur un processus");
            string Id(string name) => server.GetJson($"/api/objects?q={Uri.EscapeDataString(name)}&limit=50").GetProperty("items").EnumerateArray()
                .First(x => x.GetProperty("name").GetString() == name).GetProperty("id").GetString()!;
            var facture = Id("Du raccordement à la facture");
            Equal(facture, Card(facture).GetProperty("chain").GetString(), "F4 : « Voir la chaîne » sur une chaîne");
            Equal(facture, Card(Id("Compter l'eau distribuée")).GetProperty("chain").GetString(), "F4 : « Voir sur la chaîne » pour une capacité qui la sert");
            True(!Card(Id("Chef de projet travaux")).GetProperty("impactUseful").GetBoolean(), "F4 : pas d'impact sur un acteur");
            Equal("Serveur", server.GetJson($"/api/objects/{Id("VM-SIG-01")}").GetProperty("brief").GetProperty("typeLabel").GetString(), "N6 : « Serveur »");
            Equal("Node", Card(Id("VM-SIG-01")).GetProperty("concept").GetString(), "N6 : le concept ArchiMate en infobulle");
        });
    }
}
