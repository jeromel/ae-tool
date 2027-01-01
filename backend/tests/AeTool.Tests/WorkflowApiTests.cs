using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AeTool.Api.Auth;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>
/// Circuit de validation, historique, journal et administration du stockage, par l'API démarrée en mémoire
/// en mode local, avec de vrais comptes de chaque rôle.
/// </summary>
public static class WorkflowApiTests
{
    private const string Password = "Utilisateur-2024!";

    internal sealed class Client
    {
        private readonly HttpClient _http;
        public Client(ApiTests.Server server) => _http = server.NewClient();

        public HttpResponseMessage Get(string path) => _http.GetAsync(path).GetAwaiter().GetResult();

        public HttpResponseMessage Send(HttpMethod method, string path, object? body = null, bool expectContinue = false)
        {
            var token = Json(Get("/api/auth/session")).GetProperty("csrfToken").GetString();
            var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
            request.Headers.ExpectContinue = expectContinue;
            if (token is not null) request.Headers.Add("X-CSRF-TOKEN", token);
            return _http.SendAsync(request).GetAwaiter().GetResult();
        }

        public HttpResponseMessage SendRaw(HttpRequestMessage request) => _http.SendAsync(request).GetAwaiter().GetResult();

        public HttpResponseMessage Post(string path, object? body = null, bool expectContinue = false) => Send(HttpMethod.Post, path, body, expectContinue);
        public HttpResponseMessage Put(string path, object? body) => Send(HttpMethod.Put, path, body);
        public JsonElement GetJson(string path) { var r = Get(path); Equal(HttpStatusCode.OK, r.StatusCode, "GET " + path); return Json(r); }

        public static JsonElement Json(HttpResponseMessage r) => JsonDocument.Parse(r.Content.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement.Clone();
    }

    /// <summary>Serveur en mode local avec un administrateur et un compte par rôle.</summary>
    internal sealed class Rig : IDisposable
    {
        public ApiTests.Server Server { get; }
        public Client Admin { get; }
        public Client Reader { get; }
        public Client Contributor { get; }
        public Client Validator { get; }

        public Rig() : this(null) { }

        /// <param name="seed">Référentiel écrit avant le démarrage (029 lot 3 : Hydréane et ses organisations).</param>
        public Rig(Action<string>? seed, params string[] extra)
        {
            Server = new ApiTests.Server(seed, extra.Prepend("--Auth:Mode=local").ToArray());
            var code = File.ReadAllText(Path.Combine(Server.DataDirectory, "code-installation.txt")).Trim();
            Admin = new Client(Server);
            Equal(HttpStatusCode.OK, Admin.Post("/api/auth/setup", new { code, login = "admin", name = "Administrateur", password = "Administrateur-2024" }).StatusCode, "premier lancement");
            Equal(HttpStatusCode.OK, Admin.Post("/api/auth/login", new { login = "admin", password = "Administrateur-2024" }).StatusCode, "connexion");
            Reader = Account("lise", Roles.Reader);
            Contributor = Account("paul", Roles.Contributor);
            Validator = Account("vera", Roles.Validator);
        }

        /// <param name="readScope">Pour un lecteur : « tout » ou « metier » (défaut du serveur : « metier »).</param>
        public Client Account(string login, string role, string? readScope = null)
        {
            var created = Admin.Post("/api/users", new { login, name = login, role, readScope });
            Equal(HttpStatusCode.Created, created.StatusCode, "compte " + login);
            var temporary = Client.Json(created).GetProperty("temporaryPassword").GetString()!;
            var client = new Client(Server);
            Equal(HttpStatusCode.OK, client.Post("/api/auth/login", new { login, password = temporary }).StatusCode, "connexion " + login);
            Equal(HttpStatusCode.NoContent, client.Post("/api/auth/password", new { current = temporary, next = Password }).StatusCode, "mot de passe " + login);
            return client;
        }

        public string TypeKey() => Admin.GetJson("/api/metamodel").GetProperty("objectTypes")[0].GetProperty("key").GetString()!;

        /// <summary>Objet créé par le contributeur (donc en brouillon).</summary>
        public string NewObject(string name = "Objet de test")
        {
            var response = Contributor.Post("/api/objects", new { name, typeKey = TypeKey() });
            Equal(HttpStatusCode.OK, response.StatusCode, "création");
            return Client.Json(response).GetProperty("id").GetString()!;
        }

        public string Status(string id) => Admin.GetJson("/api/objects/" + id).GetProperty("object").GetProperty("validationStatus").GetString()!;

        public void Dispose() => Server.Dispose();
    }

    private static HttpStatusCode Code(HttpResponseMessage r) => r.StatusCode;

    public static void Run()
    {
        Console.WriteLine("Validation, historique, journal et administration (API, comptes de chaque rôle)");

        Test("un objet créé dans l'outil est un brouillon ; un objet importé d'Archi est validé", () =>
        {
            using var rig = new Rig();
            Equal("Brouillon", rig.Status(rig.NewObject()), "objet saisi");
            Equal(HttpStatusCode.OK, ImportAsAdmin(rig).StatusCode, "import Archi");
            Equal("Validé", rig.Status("id-itsm"), "objet importé");
        });

        Test("circuit : proposer (contributeur), refuser sans commentaire, refuser avec commentaire, reproposer, valider (valideur)", () =>
        {
            using var rig = new Rig();
            var id = rig.NewObject();
            Equal(HttpStatusCode.Forbidden, Code(rig.Reader.Post($"/api/objects/{id}/propose")), "un lecteur ne propose pas");
            Equal(HttpStatusCode.OK, Code(rig.Contributor.Post($"/api/objects/{id}/propose")), "proposer");
            Equal("Proposé", rig.Status(id), "état proposé");
            Equal(HttpStatusCode.Conflict, Code(rig.Contributor.Post($"/api/objects/{id}/propose")), "proposer deux fois");
            Equal(HttpStatusCode.Forbidden, Code(rig.Contributor.Post($"/api/validation/objects/{id}/validate")), "un contributeur ne valide pas");
            Equal(HttpStatusCode.Forbidden, Code(rig.Contributor.Post($"/api/validation/objects/{id}/reject", new { comment = "non" })), "un contributeur ne refuse pas");
            var noComment = rig.Validator.Post($"/api/validation/objects/{id}/reject", new { comment = "  " });
            Equal(HttpStatusCode.Conflict, noComment.StatusCode, "refus sans commentaire");
            True(Client.Json(noComment).GetProperty("error").GetString()!.Contains("obligatoire"), "message");
            Equal("Proposé", rig.Status(id), "état inchangé");
            Equal(HttpStatusCode.OK, Code(rig.Validator.Post($"/api/validation/objects/{id}/reject", new { comment = "Ajoutez un responsable." })), "refus");
            var o = rig.Admin.GetJson("/api/objects/" + id).GetProperty("object");
            Equal(("Brouillon", "Ajoutez un responsable."), (o.GetProperty("validationStatus").GetString()!, o.GetProperty("validationComment").GetString()!), "brouillon avec le commentaire");
            Equal(HttpStatusCode.Conflict, Code(rig.Validator.Post($"/api/validation/objects/{id}/reject", new { comment = "encore" })), "refuser un brouillon");
            rig.Contributor.Post($"/api/objects/{id}/propose");
            Equal(HttpStatusCode.OK, Code(rig.Validator.Post($"/api/validation/objects/{id}/validate")), "valider");
            o = rig.Admin.GetJson("/api/objects/" + id).GetProperty("object");
            Equal(("Validé", "vera"), (o.GetProperty("validationStatus").GetString()!, o.GetProperty("validatedBy").GetString()!), "validé par vera");
            Equal(JsonValueKind.Null, o.GetProperty("validationComment").ValueKind, "commentaire effacé");
            Equal(HttpStatusCode.Conflict, Code(rig.Validator.Post($"/api/validation/objects/{id}/validate")), "valider deux fois");
            Equal(HttpStatusCode.NotFound, Code(rig.Validator.Post("/api/validation/objects/id-inconnu/validate")), "objet inconnu");
        });

        Test("mes saisies : refusées avec le commentaire et le valideur, à proposer, en attente, validées ; rien pour un autre compte", () =>
        {
            using var rig = new Rig();
            var refused = rig.NewObject("Refusé");
            var draft = rig.NewObject("Brouillon");
            var pending = rig.NewObject("En attente");
            var validated = rig.NewObject("Validé");
            foreach (var id in new[] { refused, pending, validated }) rig.Contributor.Post($"/api/objects/{id}/propose");
            rig.Validator.Post($"/api/validation/objects/{refused}/reject", new { comment = "Reprendre le nom du marché." });
            rig.Validator.Post($"/api/validation/objects/{validated}/validate");
            var mine = rig.Contributor.GetJson("/api/mes-saisies");
            string Names(string group) => string.Join(",", mine.GetProperty(group).EnumerateArray().Select(e => e.GetProperty("brief").GetProperty("name").GetString()));
            Equal("Refusé", Names("refused"), "refusées");
            Equal("Brouillon", Names("toPropose"), "à proposer");
            Equal("En attente", Names("pending"), "en attente");
            Equal("Validé", Names("recentlyValidated"), "validées");
            var line = mine.GetProperty("refused")[0];
            Equal(("Reprendre le nom du marché.", "vera"), (line.GetProperty("validationComment").GetString()!, line.GetProperty("refusedBy").GetString()!), "commentaire et valideur");
            var theirs = rig.Validator.GetJson("/api/mes-saisies");
            Equal(0, new[] { "refused", "toPropose", "pending", "recentlyValidated" }.Sum(g => theirs.GetProperty(g).GetArrayLength()), "valider ou refuser n'en fait pas une saisie du valideur");
        });

        Test("un valideur peut valider directement un brouillon ; validation par lot : les objets déjà validés sont signalés sans bloquer les autres", () =>
        {
            using var rig = new Rig();
            var a = rig.NewObject("A");
            var b = rig.NewObject("B");
            var c = rig.NewObject("C");
            Equal(HttpStatusCode.OK, Code(rig.Validator.Post($"/api/validation/objects/{c}/validate")), "brouillon → validé");
            Equal(HttpStatusCode.Forbidden, Code(rig.Contributor.Post("/api/validation/validate", new { ids = new[] { a } })), "lot : contributeur refusé");
            Equal(HttpStatusCode.BadRequest, Code(rig.Validator.Post("/api/validation/validate", new { ids = Array.Empty<string>() })), "lot vide");
            var result = Client.Json(rig.Validator.Post("/api/validation/validate", new { ids = new[] { a, b, c, "id-inconnu" } }));
            Equal(2, result.GetProperty("validated").GetInt32(), "validés");
            Equal(2, result.GetProperty("refused").GetArrayLength(), "refusés (déjà validé, inconnu)");
            Equal("Validé", rig.Status(a), "a");
            Equal("Validé", rig.Status(b), "b");
        });

        Test("modification d'un objet validé : un contributeur le renvoie à « proposé », le visuel non, un valideur non", () =>
        {
            using var rig = new Rig();
            var id = rig.NewObject();
            rig.Validator.Post($"/api/validation/objects/{id}/validate");
            Equal(HttpStatusCode.OK, Code(rig.Contributor.Put($"/api/objects/{id}", new { visualOverride = new { fill = "#ff0000" } })), "visuel");
            Equal("Validé", rig.Status(id), "le visuel ne change pas l'état");
            Equal(HttpStatusCode.OK, Code(rig.Validator.Put($"/api/objects/{id}", new { name = "Renommé par le valideur" })), "valideur");
            Equal("Validé", rig.Status(id), "un valideur ne change pas l'état");
            Equal(HttpStatusCode.OK, Code(rig.Contributor.Put($"/api/objects/{id}", new { name = "Renommé par Paul" })), "contributeur");
            var o = rig.Admin.GetJson("/api/objects/" + id).GetProperty("object");
            Equal(("Proposé", "paul"), (o.GetProperty("validationStatus").GetString()!, o.GetProperty("proposedBy").GetString()!), "renvoyé à la validation");
            Equal(1, rig.Admin.GetJson("/api/validation/pending").GetProperty("total").GetInt32(), "dans la file");
        });

        Test("validation des relations (Colbert, 29/11) : la relation d'un contributeur renvoie sa source à « proposé » ; « À valider » dit « Relation ajoutée : source verbe cible »", () =>
        {
            using var rig = new Rig();
            var a = rig.NewObject("Portail");
            var b = rig.NewObject("Annuaire");
            rig.Validator.Post($"/api/validation/objects/{a}/validate");
            rig.Validator.Post($"/api/validation/objects/{b}/validate");
            var created = rig.Contributor.Post("/api/relationships", new { typeKey = "association", sourceId = a, targetId = b });
            Equal(HttpStatusCode.OK, created.StatusCode, "relation créée");
            Equal("Proposé", rig.Status(a), "source renvoyée à la validation");
            Equal("Validé", rig.Status(b), "cible inchangée");
            var pending = rig.Admin.GetJson("/api/validation/pending");
            var item = pending.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("brief").GetProperty("id").GetString() == a);
            var first = item.GetProperty("recent")[0];
            Equal("Relation ajoutée", first.GetProperty("action").GetString(), "action");
            Equal("Portail est associé à Annuaire", first.GetProperty("changes")[0].GetProperty("after").GetString(), "phrase");
            var id = Client.Json(created).GetProperty("id").GetString()!;
            rig.Validator.Post($"/api/validation/objects/{a}/validate");
            Equal(HttpStatusCode.NoContent, Code(rig.Validator.Send(HttpMethod.Delete, $"/api/relationships/{id}")), "retrait par un valideur");
            Equal("Validé", rig.Status(a), "un valideur ne change pas l'état");
            var history = rig.Admin.GetJson($"/api/objects/{a}/history");
            Equal("Relation retirée", history[0].GetProperty("action").GetString(), "entrée de journal pour tout auteur");
        });

        Test("le statut ne peut plus être forcé par PUT /api/objects/{id}", () =>
        {
            using var rig = new Rig();
            var id = rig.NewObject();
            Equal(HttpStatusCode.OK, Code(rig.Contributor.Put($"/api/objects/{id}", new { validationStatus = "Validé", documentation = "texte" })), "PUT");
            Equal("Brouillon", rig.Status(id), "statut inchangé");
            Equal(HttpStatusCode.OK, Code(rig.Validator.Put($"/api/objects/{id}", new { validationStatus = "Validé" })), "PUT par un valideur");
            Equal("Brouillon", rig.Status(id), "même pour un valideur");
        });

        Test("historique : création puis modification donnent avant/après avec libellés ; rien n'est journalisé quand rien ne change", () =>
        {
            using var rig = new Rig();
            var id = rig.NewObject("Portail");
            rig.Contributor.Put($"/api/objects/{id}", new { name = "Portail agents", owner = "Dupont" });
            var count = rig.Admin.GetJson($"/api/objects/{id}/history").GetArrayLength();
            Equal(HttpStatusCode.OK, Code(rig.Contributor.Put($"/api/objects/{id}", new { name = "Portail agents", owner = "Dupont" })), "PUT identique");
            Equal(count, rig.Admin.GetJson($"/api/objects/{id}/history").GetArrayLength(), "aucune entrée de plus");
            var history = rig.Admin.GetJson($"/api/objects/{id}/history");
            var modified = history[0];
            Equal(("Objet modifié", "paul"), (modified.GetProperty("action").GetString()!, modified.GetProperty("user").GetString()!), "la plus récente d'abord");
            var name = modified.GetProperty("changes").EnumerateArray().Single(c => c.GetProperty("field").GetString() == "Nom");
            Equal(("Portail", "Portail agents"), (name.GetProperty("before").GetString()!, name.GetProperty("after").GetString()!), "avant/après du nom");
            var created = history[1];
            Equal("Objet créé", created.GetProperty("action").GetString(), "création");
            True(created.GetProperty("changes").EnumerateArray().Any(c => c.GetProperty("field").GetString() == "Type"), "type lisible à la création");
            Equal(HttpStatusCode.NotFound, Code(rig.Admin.Get("/api/objects/id-inconnu/history")), "objet inconnu");
            True(!rig.Admin.Get($"/api/objects/{id}/history").Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains("avant :"), "plus de JSON brut « avant : »");
        });

        Test("historique : transitions de validation, relation, archivage et notation sont journalisés avec leur avant/après", () =>
        {
            using var rig = new Rig();
            var a = rig.NewObject("A");
            var b = rig.NewObject("B");
            rig.Contributor.Post($"/api/objects/{a}/propose");
            rig.Validator.Post($"/api/validation/objects/{a}/reject", new { comment = "Incomplet" });
            var history = rig.Admin.GetJson($"/api/objects/{a}/history").EnumerateArray().ToList();
            var refusal = history.First(e => e.GetProperty("action").GetString() == "Objet refusé");
            True(refusal.GetProperty("changes").EnumerateArray().Any(c => c.GetProperty("field").GetString() == "Commentaire du refus" && c.GetProperty("after").GetString() == "Incomplet"), "commentaire du refus");
            True(refusal.GetProperty("changes").EnumerateArray().Any(c => c.GetProperty("field").GetString() == "État de validation" && c.GetProperty("before").GetString() == "Proposé"), "transition");
            var relType = rig.Admin.GetJson("/api/metamodel").GetProperty("relationshipTypes").EnumerateArray().First(t => t.GetProperty("allowedPairs").GetArrayLength() == 0).GetProperty("key").GetString();
            var rel = rig.Contributor.Post("/api/relationships", new { typeKey = relType, sourceId = a, targetId = b, name = "lien" });
            Equal(HttpStatusCode.OK, rel.StatusCode, "relation");
            var relId = Client.Json(rel).GetProperty("id").GetString()!;
            Equal(HttpStatusCode.NoContent, Code(rig.Contributor.Send(HttpMethod.Delete, $"/api/relationships/{relId}")), "archivage de la relation");
            Equal(HttpStatusCode.NoContent, Code(rig.Contributor.Send(HttpMethod.Delete, $"/api/objects/{b}")), "archivage de l'objet");
            var journal = rig.Admin.GetJson("/api/journal?limit=100").GetProperty("items").EnumerateArray().ToList();
            Equal("Relation archivée", journal.First(e => e.GetProperty("targetId").GetString() == relId).GetProperty("action").GetString(), "relation archivée");
            var archived = journal.First(e => e.GetProperty("targetId").GetString() == b && e.GetProperty("action").GetString() == "Objet archivé");
            Equal(("Actif", "Archivé"), (archived.GetProperty("changes")[0].GetProperty("before").GetString()!, archived.GetProperty("changes")[0].GetProperty("after").GetString()!), "archivage");
        });

        Test("journal : réservé aux valideurs, filtres par auteur, nature, texte et période, pagination", () =>
        {
            using var rig = new Rig();
            var id = rig.NewObject("Portail Hélène");
            rig.Contributor.Put($"/api/objects/{id}", new { owner = "Dupont" });
            rig.Validator.Put($"/api/objects/{id}", new { documentation = "Validée" });
            Equal(HttpStatusCode.Forbidden, Code(rig.Reader.Get("/api/journal")), "lecteur");
            Equal(HttpStatusCode.Forbidden, Code(rig.Contributor.Get("/api/journal")), "contributeur");
            Equal(HttpStatusCode.OK, Code(rig.Validator.Get("/api/journal")), "valideur");
            foreach (var client in new[] { rig.Reader, rig.Contributor })
                True(!client.GetJson("/api/summary").TryGetProperty("journal", out var hidden) || hidden.ValueKind == JsonValueKind.Null, "accueil sans journal");
            True(rig.Validator.GetJson("/api/summary").GetProperty("journal").GetArrayLength() > 0, "accueil d'un valideur");
            var all = rig.Validator.GetJson("/api/journal?limit=500");
            True(all.GetProperty("total").GetInt32() >= 3, "total");
            True(all.GetProperty("users").EnumerateArray().Any(u => u.GetString() == "paul"), "liste des auteurs");
            Equal(2, rig.Validator.GetJson("/api/journal?user=paul&kind=objet").GetProperty("total").GetInt32(), "auteur et nature (création et modification)");
            Equal(1, rig.Validator.GetJson("/api/journal?user=vera&kind=objet").GetProperty("total").GetInt32(), "auteur vera");
            Equal(1, rig.Validator.GetJson("/api/journal?q=dupont&kind=objet").GetProperty("total").GetInt32(), "texte dans une valeur modifiée");
            Equal(1, rig.Validator.GetJson("/api/journal?q=helene&kind=objet&user=paul&limit=1&offset=1").GetProperty("items").GetArrayLength(), "texte sans accents, page");
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
            True(rig.Validator.GetJson($"/api/journal?from={today}&to={today}").GetProperty("total").GetInt32() >= 3, "période du jour");
            Equal(0, rig.Validator.GetJson("/api/journal?to=2000-01-01").GetProperty("total").GetInt32(), "période ancienne");
            var page = rig.Validator.GetJson("/api/journal?limit=2&offset=0");
            Equal(2, page.GetProperty("items").GetArrayLength(), "taille de page");
            Equal(HttpStatusCode.OK, Code(rig.Validator.Get("/api/journal?limit=100000&offset=-5")), "bornes absurdes tolérées");
        });

        Test("file des objets à valider, filtre par état et compteur de la synthèse", () =>
        {
            using var rig = new Rig();
            var a = rig.NewObject("A");
            var b = rig.NewObject("B");
            rig.Contributor.Post($"/api/objects/{a}/propose");
            Equal(1, rig.Reader.GetJson("/api/summary").GetProperty("toValidate").GetInt32(), "compteur");
            var pending = rig.Reader.GetJson("/api/validation/pending");
            Equal(1, pending.GetProperty("total").GetInt32(), "file");
            var item = pending.GetProperty("items")[0];
            Equal(("A", "paul"), (item.GetProperty("brief").GetProperty("name").GetString()!, item.GetProperty("proposedBy").GetString()!), "objet et auteur de la proposition");
            Equal(1, rig.Reader.GetJson("/api/objects?status=Proposé").GetProperty("total").GetInt32(), "filtre Proposé");
            Equal(1, rig.Reader.GetJson("/api/objects?status=Brouillon").GetProperty("total").GetInt32(), "filtre Brouillon");
            Equal("Brouillon", rig.Status(b), "autre objet");
        });

        Test("administration : réservée aux administrateurs ; état du stockage complet", () =>
        {
            using var rig = new Rig();
            foreach (var client in new[] { rig.Reader, rig.Contributor, rig.Validator })
            {
                Equal(HttpStatusCode.Forbidden, Code(client.Get("/api/admin/status")), "état");
                Equal(HttpStatusCode.Forbidden, Code(client.Get("/api/admin/backups")), "liste");
                Equal(HttpStatusCode.Forbidden, Code(client.Post("/api/admin/backups")), "création");
            }
            rig.NewObject();
            var status = rig.Admin.GetJson("/api/admin/status");
            Equal(Repository_CurrentVersion, status.GetProperty("schemaVersion").GetInt32(), "version de schéma");
            Equal("local", status.GetProperty("authMode").GetString(), "mode d'authentification");
            Equal(1, status.GetProperty("backupCount").GetInt32(), "sauvegarde automatique du jour");
            True(status.GetProperty("lastBackup").GetProperty("name").GetString()!.Contains("-auto"), "dernière sauvegarde");
            True(status.GetProperty("journalEntries").GetInt32() > 0, "entrées du journal");
            var files = status.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("path").GetString()!).ToList();
            True(files.Contains("referentiel.json") && files.Contains("journal.jsonl") && files.Any(f => f.StartsWith("sauvegardes/")), "fichiers du dossier : " + string.Join(", ", files));
            True(files.Any(f => f.StartsWith("cles/")) || files.Contains("utilisateurs.json"), "comptes et clés listés pour que l'exploitant les sauvegarde");
            True(status.GetProperty("files").EnumerateArray().All(f => f.GetProperty("size").GetInt64() >= 0), "tailles");
        });

        Test("sauvegardes : création, liste, téléchargement gzip, restauration qui rend l'état d'origine, noms malveillants refusés", () =>
        {
            using var rig = new Rig();
            var id = rig.NewObject("Version 1");
            var created = rig.Admin.Post("/api/admin/backups");
            Equal(HttpStatusCode.OK, created.StatusCode, "création");
            var name = Client.Json(created).GetProperty("name").GetString()!;
            True(name.EndsWith("-manuelle.json.gz"), "motif manuel : " + name);
            rig.Contributor.Put($"/api/objects/{id}", new { name = "Version 2" });
            rig.NewObject("Autre");
            Equal(true, rig.Admin.GetJson("/api/admin/backups").EnumerateArray().Any(b => b.GetProperty("name").GetString() == name), "dans la liste");
            foreach (var client in new[] { rig.Reader, rig.Contributor, rig.Validator })
            {
                Equal(HttpStatusCode.Forbidden, Code(client.Get("/api/admin/backups/" + name)), "téléchargement réservé");
                Equal(HttpStatusCode.Forbidden, Code(client.Post($"/api/admin/backups/{name}/restore")), "restauration réservée");
            }
            var download = rig.Admin.Get("/api/admin/backups/" + name);
            Equal(HttpStatusCode.OK, download.StatusCode, "téléchargement");
            var bytes = download.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            Equal((byte)0x1f, bytes[0], "signature gzip, octet 1");
            Equal((byte)0x8b, bytes[1], "signature gzip, octet 2");
            // Repartir du téléchargement seul, sans le référentiel ni le journal du serveur.
            var target = Directory.CreateTempSubdirectory("ae-reprise-");
            try
            {
                var store = new AeTool.Api.Storage.JsonFileStore(Path.Combine(target.FullName, "referentiel.json"));
                var backups = target.CreateSubdirectory("sauvegardes");
                File.WriteAllBytes(Path.Combine(backups.FullName, name), bytes);
                var workspace = new AeTool.Api.Workspace(store, TimeProvider.System);
                Equal(name, workspace.Restore(name, "secours")?.Name);
                var reopened = store.Load();
                Equal("Version 1", reopened.Objects[id].Name);
                Equal(1, reopened.ActiveObjects.Count(), "aucune modification postérieure à la copie");
                True(reopened.Journal.Any(j => j.TargetId == id), "historique de création récupéré");
                Equal("Sauvegarde restaurée", reopened.Journal.Last().Action);
            }
            finally { target.Delete(true); }
            foreach (var bad in new[] { "..%2F..%2Freferentiel.json", "..%5Creferentiel.json", "referentiel.json", "inconnue.json.gz", "referentiel-20250101-000000-auto.json.gz" })
            {
                Equal(HttpStatusCode.NotFound, Code(rig.Admin.Get("/api/admin/backups/" + bad)), "téléchargement de " + bad);
                Equal(HttpStatusCode.NotFound, Code(rig.Admin.Post($"/api/admin/backups/{bad}/restore")), "restauration de " + bad);
            }
            Equal(HttpStatusCode.OK, Code(rig.Admin.Post($"/api/admin/backups/{name}/restore")), "restauration");
            Equal("Version 1", rig.Admin.GetJson("/api/objects/" + id).GetProperty("brief").GetProperty("name").GetString(), "état d'origine rendu");
            Equal(1, rig.Admin.GetJson("/api/objects").GetProperty("total").GetInt32(), "l'objet créé après la sauvegarde a disparu");
            var names = rig.Admin.GetJson("/api/admin/backups").EnumerateArray().Select(b => b.GetProperty("name").GetString()!).ToList();
            True(names.Any(n => n.Contains("-avant-restauration")), "sauvegarde de précaution : " + string.Join(", ", names));
            var journal = rig.Validator.GetJson("/api/journal?limit=500").GetProperty("items").EnumerateArray().Select(e => e.GetProperty("action").GetString()).ToList();
            True(journal.Contains("Sauvegarde restaurée") && journal.Contains("Objet modifié"), "journal complet après restauration");
        });

        Test("opération risquée par l'API : l'import Archi est précédé d'une sauvegarde", () =>
        {
            using var rig = new Rig();
            Equal(HttpStatusCode.OK, ImportAsAdmin(rig).StatusCode, "import Archi");
            var names = rig.Admin.GetJson("/api/admin/backups").EnumerateArray().Select(b => b.GetProperty("name").GetString()!).ToList();
            True(names.Any(n => n.EndsWith("-import-archi.json.gz")), "sauvegarde avant import Archi : " + string.Join(", ", names));
        });

        Test("événements de comptes : une ligne ajoutée au journal, le fichier du référentiel n'est pas réécrit", () =>
        {
            using var rig = new Rig();
            rig.NewObject();
            var referentiel = Path.Combine(rig.Server.DataDirectory, "referentiel.json");
            var journal = Path.Combine(rig.Server.DataDirectory, "journal.jsonl");
            var (bytesBefore, linesBefore) = (File.ReadAllBytes(referentiel), File.ReadAllLines(journal).Length);
            var again = new Client(rig.Server);
            Equal(HttpStatusCode.OK, again.Post("/api/auth/login", new { login = "admin", password = "Administrateur-2024" }).StatusCode, "connexion");
            True(File.ReadAllLines(journal).Length == linesBefore + 1, "une ligne de plus");
            True(File.ReadAllBytes(referentiel).SequenceEqual(bytesBefore), "référentiel intact");
            True(File.ReadAllText(journal).Contains("\"TargetKind\":\"compte\""), "nature « compte »");
        });
        Test("API plan de création (lot 3) : un lecteur ne peut pas ; un contributeur simule, applique, complète ; « à choisir » refusé", () =>
        {
            using var rig = new Rig();
            var input = new { newProcessName = "Traiter une demande", step = new { name = "Recevoir", roles = new[] { "Accueil" }, tool = "GESTDEM", writes = new[] { "Demande" } } };
            Equal(HttpStatusCode.Forbidden, rig.Reader.Post("/api/plan/simulation", input).StatusCode, "lecteur refusé");
            var sim = Client.Json(rig.Contributor.Post("/api/plan/simulation", input));
            Equal(false, sim.GetProperty("applied").GetBoolean(), "simulation");
            Equal(4, sim.GetProperty("new").GetInt32(), "quatre nouveaux");
            var applied = rig.Contributor.Post("/api/plan/application", input);
            Equal(HttpStatusCode.OK, applied.StatusCode, "appliqué");
            var processId = Client.Json(applied).GetProperty("processId").GetString();
            var view = rig.Contributor.GetJson($"/api/processus/{processId}");
            Equal("Recevoir", view.GetProperty("columns")[0].GetProperty("name").GetString(), "l'étape est dans la vue");
            var completion = rig.Contributor.GetJson("/api/plan/completion?champ=role&q=acc");
            Equal("Accueil", completion[0].GetProperty("name").GetString(), "complétion");
            // Deux rôles du même nom : « à choisir », l'application est refusée (422) et rien n'est écrit.
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/application", new { processId, step = new { name = "B", roles = new[] { "Doublon" } } }).StatusCode, "premier Doublon");
            var roleType = rig.Contributor.GetJson("/api/plan/completion?champ=role&q=doublon")[0].GetProperty("typeKey").GetString();
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/objects", new { typeKey = roleType, name = "Doublon" }).StatusCode, "second Doublon");
            var refused = rig.Contributor.Post("/api/plan/application", new { processId, step = new { name = "C", roles = new[] { "Doublon" } } });
            Equal((HttpStatusCode)422, refused.StatusCode, "à choisir : refusé");
            Equal(2, rig.Contributor.GetJson($"/api/processus/{processId}").GetProperty("columns").GetArrayLength(), "rien d'écrit");
        });
        Test("API, EV-05 R4 : la fiche montre l'autre nom et sa provenance ; il se retire, et le retrait s'annule", () =>
        {
            using var rig = new Rig();
            var id = rig.NewObject("Mon Espace Eau");
            var drawing = "<mxfile><diagram id=\"p\" name=\"P\"><mxGraphModel><root><mxCell id=\"0\"/><mxCell id=\"1\" parent=\"0\"/>"
                + "<mxCell id=\"s\" value=\"Portail\" style=\"rounded=0;\" vertex=\"1\" parent=\"1\"><mxGeometry x=\"0\" y=\"0\" width=\"80\" height=\"40\" as=\"geometry\"/></mxCell>"
                + "</root></mxGraphModel></diagram></mxfile>";
            var imported = rig.Admin.Post("/api/import/drawio", new { name = "facturation-cible.drawio", content = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(drawing)),
                decisions = new Dictionary<string, object> { ["p/s"] = new { action = "lier", targetId = id, keepAlias = true } } });
            Equal(HttpStatusCode.OK, imported.StatusCode, "import");
            var aliases = rig.Contributor.GetJson($"/api/objects/{id}").GetProperty("aliases");
            Equal(1, aliases.GetArrayLength(), "un autre nom");
            Equal("Portail", aliases[0].GetProperty("name").GetString());
            True(aliases[0].GetProperty("origin").GetString()!.StartsWith("depuis le dessin « facturation-cible.drawio », "), aliases[0].ToString());
            Equal(HttpStatusCode.Forbidden, rig.Reader.Post($"/api/objects/{id}/autres-noms/retrait", new { name = "Portail" }).StatusCode, "lecteur : refusé");
            var removed = rig.Contributor.Post($"/api/objects/{id}/autres-noms/retrait", new { name = "Portail" });
            Equal(HttpStatusCode.OK, removed.StatusCode, "retiré");
            Equal("Autre nom retiré : « Portail ». Les prochains dessins ne le reconnaîtront plus.", Client.Json(removed).GetProperty("message").GetString());
            Equal(0, rig.Contributor.GetJson($"/api/objects/{id}").GetProperty("aliases").GetArrayLength(), "plus d'autre nom");
            // Revue de Colbert (point 3) : une tentative refusée, qui ne change rien, n'efface pas ce que « Annuler » annulerait.
            Equal(HttpStatusCode.Conflict, rig.Contributor.Post($"/api/objects/{id}/autres-noms/retrait", new { name = "Portail" }).StatusCode, "déjà retiré : refusé");
            Equal("Retrait de l'autre nom « Portail »", rig.Contributor.GetJson("/api/plan/annulation").GetProperty("label").GetString(), "ce que « Annuler » annulerait, après le refus");
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/annulation", new { }).StatusCode, "annulé");
            Equal("Portail", rig.Contributor.GetJson($"/api/objects/{id}").GetProperty("aliases")[0].GetProperty("name").GetString(), "l'autre nom revient");
            Equal(HttpStatusCode.Conflict, rig.Contributor.Post($"/api/objects/{id}/autres-noms/retrait", new { name = "Mon Espace" }).StatusCode, "pas un autre nom");
        });
        Test("API, refonte lot 1 : retenir un autre nom, y compris sur un objet venu d'Archi ; déjà connu : rien ; lecteur refusé", () =>
        {
            var dir = ExampleDatasetTests.Locate();
            if (dir is null) return;
            using var rig = new Rig();
            var token = rig.Admin.GetJson("/api/auth/session").GetProperty("csrfToken").GetString();
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/import/archimate") { Content = new StringContent(File.ReadAllText(Path.Combine(dir, "hydreane-referentiel.xml"))) };
            request.Headers.Add("X-CSRF-TOKEN", token);
            Equal(HttpStatusCode.OK, rig.Admin.SendRaw(request).StatusCode, "import d'Hydréane");
            var crm = rig.Admin.GetJson("/api/objects?limit=5000").GetProperty("items").EnumerateArray()
                .Single(o => o.GetProperty("name").GetString() == "CRM Usagers").GetProperty("id").GetString()!;
            Equal(HttpStatusCode.Forbidden, rig.Reader.Post($"/api/objects/{crm}/autres-noms", new { name = "Relation usagers" }).StatusCode, "lecteur : refusé");
            Equal(HttpStatusCode.OK, rig.Contributor.Post($"/api/objects/{crm}/autres-noms", new { name = "Relation usagers" }).StatusCode, "objet d'Archi : accepté");
            Equal("Relation usagers", rig.Contributor.GetJson($"/api/objects/{crm}").GetProperty("aliases")[0].GetProperty("name").GetString());
            Equal(HttpStatusCode.NoContent, rig.Contributor.Post($"/api/objects/{crm}/autres-noms", new { name = "relation USAGERS" }).StatusCode, "déjà connu, à la casse près");
            Equal(HttpStatusCode.NoContent, rig.Contributor.Post($"/api/objects/{crm}/autres-noms", new { name = "CRM Usagers" }).StatusCode, "son propre nom");
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Post($"/api/objects/{crm}/autres-noms", new { name = " " }).StatusCode, "vide");
            Equal(HttpStatusCode.NotFound, rig.Contributor.Post("/api/objects/absent/autres-noms", new { name = "x" }).StatusCode, "objet absent");
        });
        Test("API, EV-23 D1 D2 : désigner le maître d'une donnée ; question s'il y en a un, remplacer ou ajouter, retirer, annuler ; M6", () =>
        {
            var dir = ExampleDatasetTests.Locate();
            if (dir is null) return;
            using var rig = new Rig();
            var token = rig.Admin.GetJson("/api/auth/session").GetProperty("csrfToken").GetString();
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/import/archimate") { Content = new StringContent(File.ReadAllText(Path.Combine(dir, "hydreane-referentiel.xml"))) };
            request.Headers.Add("X-CSRF-TOKEN", token);
            Equal(HttpStatusCode.OK, rig.Admin.SendRaw(request).StatusCode, "import d'Hydréane");
            var items = rig.Admin.GetJson("/api/objects?limit=5000").GetProperty("items").EnumerateArray().ToList();
            string Id(string name) => items.Single(o => o.GetProperty("name").GetString() == name).GetProperty("id").GetString()!;
            var data = Id("Référentiel abonnés et contrats");
            var (crm, mee, fineo) = (Id("CRM Usagers"), Id("Mon Espace Eau"), Id("FINEO"));
            string Masters() => string.Join(", ", rig.Contributor.GetJson($"/api/objects/{data}").GetProperty("dataMaster").GetProperty("masters").EnumerateArray().Select(m => m.GetProperty("appName").GetString()));
            Equal("", Masters(), "Hydréane : aucun maître déclaré");
            Equal("Validé", rig.Status(data), "donnée importée d'Archi : validée");

            Equal(HttpStatusCode.Forbidden, rig.Reader.Put($"/api/objects/{data}/maitre", new { applicationId = crm }).StatusCode, "lecteur : refusé");
            var done = rig.Contributor.Put($"/api/objects/{data}/maitre", new { applicationId = crm });
            Equal(HttpStatusCode.OK, done.StatusCode, "désigné");
            Equal("Maître : CRM Usagers.", Client.Json(done).GetProperty("message").GetString());
            Equal("CRM Usagers", Masters(), "D1 : enregistré");
            True(rig.Contributor.GetJson($"/api/objects/{crm}").GetProperty("masterOf").EnumerateArray().Any(d => d.GetProperty("id").GetString() == data), "D2 : la fiche du CRM le dit");
            var journal = rig.Admin.GetJson("/api/journal?limit=50").ToString();
            True(journal.Contains("Maître de Référentiel abonnés et contrats : CRM Usagers (avant : aucun)"), "D1 : le journal le dit");
            Equal("Proposé", rig.Status(data), "M6 : le maître changé par un contributeur renvoie la donnée à la validation");
            True(rig.Admin.GetJson($"/api/parcours/{data}").ToString().Contains("Maître"), "le parcours lit le même rôle");

            var question = rig.Contributor.Put($"/api/objects/{data}/maitre", new { applicationId = mee });
            Equal(HttpStatusCode.Conflict, question.StatusCode, "déjà un maître : la question, sans réponse d'avance");
            Equal("CRM Usagers", string.Join(", ", Client.Json(question).GetProperty("masters").EnumerateArray().Select(m => m.GetProperty("appName").GetString())), "le maître actuel est dit");
            Equal("Maître : CRM Usagers", rig.Contributor.GetJson("/api/plan/annulation").GetProperty("label").GetString(), "la question n'efface pas ce que « Annuler » annulerait");
            Equal(HttpStatusCode.OK, rig.Contributor.Put($"/api/objects/{data}/maitre", new { applicationId = mee, mode = "ajouter" }).StatusCode, "ajouter");
            Equal("CRM Usagers, Mon Espace Eau", Masters(), "deux maîtres : permis");
            Equal(HttpStatusCode.OK, rig.Contributor.Put($"/api/objects/{data}/maitre", new { applicationId = fineo, mode = "remplacer" }).StatusCode, "remplacer");
            Equal("FINEO", Masters(), "un seul maître");
            var copies = rig.Contributor.GetJson($"/api/objects/{data}").GetProperty("dataMaster").GetProperty("copies").EnumerateArray()
                .Select(c => $"{c.GetProperty("appName").GetString()} ({c.GetProperty("role").GetString()})").Order().ToList();
            True(copies.Contains("CRM Usagers (Relais)") && copies.Contains("Mon Espace Eau (Relais)"), "les anciens maîtres deviennent des copies, en relais : " + string.Join(", ", copies));

            Equal(HttpStatusCode.OK, rig.Contributor.Send(HttpMethod.Delete, $"/api/objects/{data}/maitre/{fineo}").StatusCode, "retirer");
            Equal("", Masters(), "plus de maître ; l'accès reste");
            Equal(HttpStatusCode.Conflict, rig.Contributor.Send(HttpMethod.Delete, $"/api/objects/{data}/maitre/{fineo}").StatusCode, "pas maître : refusé");
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/annulation", new { }).StatusCode, "annuler le retrait");
            Equal("FINEO", Masters(), "le maître revient");
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Put($"/api/objects/{data}/maitre", new { applicationId = data }).StatusCode, "le maître est une application");
            Equal(HttpStatusCode.NotFound, rig.Contributor.Put($"/api/objects/{crm}/maitre", new { applicationId = fineo }).StatusCode, "une application n'a pas de maître");

            // D5 : « FINEO » saisi en texte sur Écritures comptables est reconnu à l'identique ; confirmé, il devient le maître et le texte part.
            var entries = Id("Écritures comptables");
            var legacy = rig.Contributor.GetJson($"/api/objects/{entries}").GetProperty("dataMaster").GetProperty("legacy");
            Equal("FINEO", legacy.GetProperty("text").GetString(), "le texte est montré");
            Equal(fineo, legacy.GetProperty("exactId").GetString(), "reconnu à l'identique");
            Equal(HttpStatusCode.OK, rig.Contributor.Put($"/api/objects/{entries}/maitre", new { applicationId = fineo, fromText = true }).StatusCode, "confirmé");
            var after = rig.Contributor.GetJson($"/api/objects/{entries}");
            Equal(JsonValueKind.Null, after.GetProperty("dataMaster").GetProperty("legacy").ValueKind, "le texte repris est retiré");
            Equal("FINEO", after.GetProperty("dataMaster").GetProperty("masters")[0].GetProperty("appName").GetString(), "le maître est la relation");
        });
        Test("API plan, EV-18 E2 : annuler la dernière modification ; son auteur seul, une fois, et pas si quelqu'un a écrit depuis", () =>
        {
            using var rig = new Rig();
            var created = Client.Json(rig.Contributor.Post("/api/plan/application", new { newProcessName = "Traiter une demande", step = new { name = "Recevoir", roles = new[] { "Accueil" } } }));
            var processId = created.GetProperty("processId").GetString();
            var objects = rig.Contributor.GetJson("/api/objects?limit=5000").GetProperty("items").GetArrayLength();
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/application", new { processId, step = new { name = "Répondre", roles = new[] { "Instructeur" }, writes = new[] { "Réponse" } } }).StatusCode, "deuxième étape");
            var undoable = rig.Contributor.GetJson("/api/plan/annulation");
            Equal("étape « Répondre » ajoutée", undoable.GetProperty("label").GetString(), "ce que « Annuler » annulerait");
            Equal(HttpStatusCode.NoContent, rig.Admin.Get("/api/plan/annulation").StatusCode, "rien pour un autre");
            Equal(HttpStatusCode.Conflict, rig.Admin.Post("/api/plan/annulation", new { }).StatusCode, "un autre n'annule pas");
            var undone = rig.Contributor.Post("/api/plan/annulation", new { });
            Equal(HttpStatusCode.OK, undone.StatusCode, "annulé");
            Equal(objects, rig.Contributor.GetJson("/api/objects?limit=5000").GetProperty("items").GetArrayLength(), "l'étape, le rôle et la donnée ont disparu");
            Equal("Recevoir", string.Join(",", rig.Contributor.GetJson($"/api/processus/{processId}").GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString())), "la vue d'avant");
            Equal(HttpStatusCode.Conflict, rig.Contributor.Post("/api/plan/annulation", new { }).StatusCode, "une seule fois");
            True(rig.Admin.GetJson("/api/journal?limit=50").ToString().Contains("Modification annulée"), "le journal garde l'annulation");
            // Quelqu'un écrit entre-temps : l'annulation est refusée, rien n'est perdu.
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/application", new { processId, step = new { name = "Clore" } }).StatusCode, "troisième étape");
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/plan/application", new { processId, step = new { name = "Archiver" } }).StatusCode, "un autre écrit");
            Equal(HttpStatusCode.NoContent, rig.Contributor.Get("/api/plan/annulation").StatusCode, "plus rien à annuler");
            Equal(HttpStatusCode.Conflict, rig.Contributor.Post("/api/plan/annulation", new { }).StatusCode, "refusé");
            Equal(3, rig.Contributor.GetJson($"/api/processus/{processId}").GetProperty("columns").GetArrayLength(), "les deux étapes restent");
        });
        Test("API plan, EV-18 E3 : retirer une étape ; un lecteur ne peut pas ; ce qui en dépend est dit avant ; « Défaire » la remet", () =>
        {
            using var rig = new Rig();
            var processId = Client.Json(rig.Contributor.Post("/api/plan/application", new { newProcessName = "Traiter une demande", step = new { name = "Recevoir" } })).GetProperty("processId").GetString();
            var second = Client.Json(rig.Contributor.Post("/api/plan/application", new { processId, step = new { name = "Répondre", roles = new[] { "Instructeur" }, writes = new[] { "Réponse" } } }));
            var stepId = second.GetProperty("stepId").GetString();
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/application", new { processId, step = new { name = "Clore" } }).StatusCode, "troisième étape");
            var input = new { processId, stepId };
            Equal(HttpStatusCode.Forbidden, rig.Reader.Post("/api/plan/retrait/simulation", input).StatusCode, "lecteur refusé");
            Equal(HttpStatusCode.Forbidden, rig.Reader.Post("/api/plan/retrait/application", input).StatusCode, "lecteur refusé");
            var sim = Client.Json(rig.Contributor.Post("/api/plan/retrait/simulation", input));
            Equal(2, sim.GetProperty("number").GetInt32(), "étape 2");
            var effects = sim.GetProperty("effects").ToString();
            True(effects.Contains("l'enchaînement 1 → 3 sera créé") && effects.Contains("« Réponse » n'est plus lu ni écrit") && effects.Contains("« Instructeur » reste au référentiel"), effects);
            Equal(3, rig.Contributor.GetJson($"/api/processus/{processId}").GetProperty("columns").GetArrayLength(), "la simulation n'écrit rien");
            Equal(HttpStatusCode.UnprocessableEntity, rig.Contributor.Post("/api/plan/retrait/application", new { processId, stepId = "inconnue" }).StatusCode, "étape inconnue : 422");
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/retrait/application", input).StatusCode, "retirée");
            string Names() => string.Join(",", rig.Contributor.GetJson($"/api/processus/{processId}").GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
            Equal("Recevoir,Clore", Names(), "la vue sans l'étape");
            Equal("étape « Répondre » retirée", rig.Contributor.GetJson("/api/plan/annulation").GetProperty("label").GetString(), "ce que « Défaire » défait");
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/annulation", new { }).StatusCode, "défait");
            Equal("Recevoir,Répondre,Clore", Names(), "l'étape est revenue, à sa place");
            // Camille : la case vidée par Suppr dit ce que « Défaire » défera.
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/application", new { processId, step = new { stepId, name = "Répondre" }, undoLabel = "acteurs de l'étape 2 vidés" }).StatusCode, "case vidée");
            Equal("acteurs de l'étape 2 vidés", rig.Contributor.GetJson("/api/plan/annulation").GetProperty("label").GetString(), "libellé de Défaire");
        });
        Test("API plan, EV-18 E5 : coller deux étapes entre deux autres ; simulation sans écriture, lecteur refusé, un seul « Défaire » les retire", () =>
        {
            using var rig = new Rig();
            var created = Client.Json(rig.Contributor.Post("/api/plan/application", new { newProcessName = "Traiter une demande", step = new { name = "Recevoir" } }));
            var processId = created.GetProperty("processId").GetString();
            var first = created.GetProperty("stepId").GetString();
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/application", new { processId, step = new { name = "Clore" } }).StatusCode, "deuxième étape");
            int Count() => rig.Contributor.GetJson($"/api/processus/{processId}").GetProperty("columns").EnumerateArray()
                .Count(c => c.GetProperty("name").GetString()!.StartsWith("Instruire", StringComparison.Ordinal));
            var body = new { processId, at = new { afterStepId = first }, text = "Instruire\nInstruire encore" };
            Equal(HttpStatusCode.Forbidden, rig.Reader.Post("/api/plan/insertion/simulation", body).StatusCode, "lecteur refusé");
            var sim = Client.Json(rig.Contributor.Post("/api/plan/insertion/simulation", body));
            Equal(2, sim.GetProperty("stepCount").GetInt32(), "deux étapes lues");
            Equal(0, Count(), "la simulation n'écrit rien");
            Equal((HttpStatusCode)422, rig.Contributor.Post("/api/plan/insertion/application", new { processId, at = new { afterStepId = first }, text = "# P\nX" }).StatusCode, "phase refusée : 422");
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/insertion/application", body).StatusCode, "collé");
            Equal(2, Count(), "deux étapes");
            Equal("2 étapes collées", rig.Contributor.GetJson("/api/plan/annulation").GetProperty("label").GetString(), "Défaire");
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/annulation", new { }).StatusCode, "défait");
            Equal(0, Count(), "les deux retirées d'un coup");
        });

        Test("API plan, EV-18 E4 : nom proche, question puis renommage partout ; renommer depuis le menu, dit avant ; « Défaire » le remet", () =>
        {
            using var rig = new Rig();
            var created = Client.Json(rig.Contributor.Post("/api/plan/application", new { newProcessName = "Traiter une demande", step = new { name = "Recevoir", tool = "Gestion des dossiers" } }));
            var processId = created.GetProperty("processId").GetString();
            var stepId = created.GetProperty("stepId").GetString();
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/application", new { processId, step = new { name = "Clore", tool = "Gestion des dossiers" } }).StatusCode, "deuxième étape");
            var input = new { processId, step = new { stepId, name = "Recevoir", tools = new[] { "Gestion des dossiers DICT" } } };
            var sim = Client.Json(rig.Contributor.Post("/api/plan/simulation", input));
            var q = sim.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("field").GetString() == "renommage");
            Equal("a-choisir", q.GetProperty("state").GetString(), "question");
            Equal("sert aussi à 1 autre étape dans 1 processus : Traiter une demande", q.GetProperty("candidates")[0].GetProperty("where").GetString(), "où elle sert");
            Equal((HttpStatusCode)422, rig.Contributor.Post("/api/plan/application", input).StatusCode, "sans réponse : 422");
            var appId = q.GetProperty("candidates")[0].GetProperty("id").GetString();
            var key = q.GetProperty("key").GetString()!;
            var answered = new { processId, step = input.step, choices = new Dictionary<string, string> { [key] = appId! } };
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/application", answered).StatusCode, "renommé partout");
            Equal("Gestion des dossiers DICT", rig.Contributor.GetJson($"/api/objects/{appId}").GetProperty("object").GetProperty("name").GetString(), "même objet, nouveau nom");
            // Depuis le menu : dit avant, puis appliqué ; « Défaire » remet le nom.
            Equal(HttpStatusCode.Forbidden, rig.Reader.Post("/api/plan/renommage/simulation", new { objectId = appId, name = "GDD" }).StatusCode, "lecteur refusé");
            Equal(AeTool.Api.Hosting.Construction, rig.Reader.GetJson("/api/auth/session").GetProperty("construction").GetString(), "avec une session, le commit (bas du menu)");
            var ren = Client.Json(rig.Contributor.Post("/api/plan/renommage/simulation", new { objectId = appId, name = "GDD" }));
            Equal("2 Traiter une demande", $"{ren.GetProperty("steps").GetInt32()} {ren.GetProperty("processes")[0].GetString()}", "dit avant");
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/renommage/application", new { objectId = appId, name = "GDD" }).StatusCode, "renommé");
            Equal("« Gestion des dossiers DICT » renommé en « GDD »", rig.Contributor.GetJson("/api/plan/annulation").GetProperty("label").GetString(), "Défaire");
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/annulation", new { }).StatusCode, "défait");
            Equal("Gestion des dossiers DICT", rig.Contributor.GetJson($"/api/objects/{appId}").GetProperty("object").GetProperty("name").GetString(), "nom remis");
        });
    }

    private static int Repository_CurrentVersion => AeTool.Core.Repository.CurrentSchemaVersion;

    private static HttpResponseMessage ImportAsAdmin(Rig rig)
    {
        var token = rig.Admin.GetJson("/api/auth/session").GetProperty("csrfToken").GetString();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/import/archimate") { Content = new StringContent(Fixtures.Model()) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return rig.Admin.SendRaw(request);
    }
}
