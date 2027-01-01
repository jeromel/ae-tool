using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AeTool.Api.Offline;
using AeTool.Api.Storage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using AeTool.Core;
using static AeTool.Tests.Harness;
using Client = AeTool.Tests.WorkflowApiTests.Client;

namespace AeTool.Tests;

/// <summary>041 : emporter un scénario, le modifier sans serveur et trier le retour.</summary>
public static class OfflineTests
{
    private const string Trap = "</script><img src=x onerror=alert(1)> « é »";
    private const string Url = "/api/scenarios/s";

    public static void Run()
    {
        Console.WriteLine("Aller-retour hors ligne d'un scénario (041)");
        Test("Extrait : illisible sans mot de passe, limité au scénario et aux noms qu'il cite", () =>
        {
            using var rig = Rig();
            var (html, password, name) = Take(rig);
            True(html.Contains("type=\"password\"") && html.Contains("reste lisible") && html.Contains("port d’écoute"), "mot de passe masqué, limite et aide terrain");
            foreach (var secret in new[] { "Plan discret", "id-srv", "Projet retenu", "onerror=alert", "paul", password, password.Replace("-", "") })
                True(!html.Contains(secret) && !name.Contains(secret), "en clair : " + secret);
            True(!html.Contains("unsafe-inline") && html.Contains("base-uri 'none'") && html.Contains("form-action 'none'"), "politique de contenu");
            var text = Payload(html, password)["content"]!.ToJsonString(Plain);
            True(text.Contains("Plan discret") && text.Contains("Prévu"), "scénario présent");
            foreach (var other in new[] { "Voisin", "10.9.8.7", "Autre projet", "Futur confidentiel", "2031", "autre-scn", "Scénario voisin", "vieux nom" })
                True(!text.Contains(other), "hors périmètre : " + other);
            True(!Fields(html, password).ContainsKey("etape:e2:date"), "date liée à un autre projet");
            True(!Fields(html, password).Keys.Any(k => k.StartsWith("etape:e3")), "étape livrée en lecture seule");
            var journal = rig.Admin.GetJson("/api/journal?limit=5").GetRawText();
            True(journal.Contains("emporté hors ligne") && !journal.Contains(password) && !journal.Contains(password.Replace("-", "")), "départ tracé sans mot de passe");
            foreach (var file in Directory.EnumerateFiles(rig.Server.DataDirectory, "*", SearchOption.AllDirectories))
                True(!Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains(password.Replace("-", "")), "mot de passe absent du dossier");
        });

        Test("Retour : applicable, conflit, déjà fait et impossible ; seules les lignes choisies s'écrivent, dans le brouillon", () =>
        {
            using var rig = Rig();
            var before = Load(rig);
            var (html, password, _) = Take(rig);
            var file = Return(html, password, new()
            {
                ["etape:e1:date"] = "2027-05-01", ["etape:e1:description"] = "Vu sur place\nà deux", ["objet:env:nom"] = "Rapporté", ["changement:c1:note"] = Trap,
                ["etape:e2:description"] = "Perdue",
            }, "Camille");
            Equal(HttpStatusCode.OK, rig.Contributor.Put(Url + "/etapes/e1", new { description = "Changée entre-temps" }).StatusCode);
            Equal(HttpStatusCode.OK, rig.Contributor.Put(Url + "/envisages/env", new { name = "Rapporté" }).StatusCode);
            Equal(HttpStatusCode.OK, rig.Contributor.Send(HttpMethod.Delete, Url + "/etapes/e2").StatusCode);
            var review = Compare(rig, file);
            string State(string key) => review.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("key").GetString() == key).GetProperty("state").GetString()!;
            Equal("applicable", State("etape:e1:date"));
            Equal("conflit", State("etape:e1:description"));
            Equal("déjà fait", State("objet:env:nom"));
            Equal("impossible", State("etape:e2:description"));
            Equal("Camille", review.GetProperty("author").GetString());

            HttpResponseMessage Apply(JsonElement r, params string[] keys) => rig.Contributor.Post(Url + "/retour", new { file, token = r.GetProperty("token").GetString(), keys });
            Equal(HttpStatusCode.BadRequest, Apply(review).StatusCode, "aucun choix");
            Equal(HttpStatusCode.BadRequest, Apply(review, "etape:e1:date", "etape:e2:description").StatusCode, "ligne impossible");
            Equal(HttpStatusCode.BadRequest, Apply(review, "etape:e1:date", "etape:autre:date").StatusCode, "ligne inventée");
            Equal(null, Load(rig).Scenarios["s"].Steps[0].Date?.ToString(), "aucun refus n'écrit");
            Equal(HttpStatusCode.OK, Apply(review, "etape:e1:date", "changement:c1:note").StatusCode);
            Equal(HttpStatusCode.Conflict, Apply(review, "etape:e1:description").StatusCode, "comparaison dépassée");
            Equal("déjà fait", Compare(rig, file).GetProperty("rows")[0].GetProperty("state").GetString(), "un rejeu n'a plus rien à écrire");

            var after = Load(rig);
            var s = after.Scenarios["s"];
            Equal(new DateOnly(2027, 5, 1), s.Steps[0].Date);
            Equal(Trap, s.Steps[0].Changes[0].Note);
            Equal("Changée entre-temps", s.Steps[0].Description, "ligne laissée");
            Equal(Canonical(before), Canonical(after), "existant inchangé");
            Equal(JsonSerializer.Serialize(before.Scenarios["autre-scn"]), JsonSerializer.Serialize(after.Scenarios["autre-scn"]), "autre scénario inchangé");
            var entry = after.Journal.Last(j => j.Action == "Retour hors ligne repris");
            True(entry.User == "paul" && entry.Changes!.Count == 2 && entry.Detail!.Contains("non vérifié : Camille"), "trace");
            var mark = Regex.Match(entry.Detail!, "extrait ([0-9a-f]{8})").Value;
            True(mark.Length > 0 && after.Journal.Any(j => j.Action == "Scénario emporté hors ligne" && j.Detail!.Contains(mark)), "départ et retour reliés");
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/plan/annulation").StatusCode, "le contributeur annule son retour");
            var undone = Load(rig);
            True(undone.Journal[^1] is { Action: "Modification annulée", TargetKind: "scenario", TargetId: "s", Detail: "Retour hors ligne" }, "tracé sur le scénario");
        });

        Test("Retour refusé sans écriture : fichier étranger, altéré, enrichi, trop gros, échu ou scénario fermé", () =>
        {
            using var rig = Rig();
            var (html, password, _) = Take(rig);
            var values = new Dictionary<string, string?> { ["etape:e1:date"] = "2027-05-01" };
            var good = Return(html, password, values);
            var count = Load(rig).Journal.Count;
            var messages = new List<string>();
            void Refused(string file, string why, string url = Url)
            {
                var r = rig.Contributor.Post(url + "/retour/comparaison", new { file });
                Equal(HttpStatusCode.BadRequest, r.StatusCode, why);
                messages.Add(Client.Json(r).GetProperty("error").GetString()!);
            }
            var broken = JsonNode.Parse(good)!;
            var seal = Convert.FromBase64String((string)broken["seal"]!); seal[^1] ^= 1; broken["seal"] = Convert.ToBase64String(seal);
            Refused(broken.ToJsonString(), "sceau altéré");
            var data = JsonNode.Parse(good)!; var bytes = Convert.FromBase64String((string)data["data"]!); bytes[0] ^= 1; data["data"] = Convert.ToBase64String(bytes);
            Refused(data.ToJsonString(), "contenu altéré");
            var extra = JsonNode.Parse(good)!; extra["statut"] = "Retenu";
            Refused(extra.ToJsonString(), "propriété en trop");
            Refused(good, "autre scénario", "/api/scenarios/brouillon-2");
            using (var second = Rig())
            {
                var (foreign, key, _) = Take(second);
                Refused(Return(foreign, key, values), "autre référentiel");
            }
            Refused("{", "illisible"); Refused("null", "vide");
            Equal(1, messages.Distinct().Count(), "même réponse pour tous");
            foreach (var bad in new Dictionary<string, string?>[]
            {
                new() { ["etape:autre-etape:date"] = "2027-05-01" }, new() { ["objet:id-srv:nom"] = "Pris" }, new() { ["etape:e2:date"] = "2027-05-01" },
            }) Refused(Return(html, password, bad), string.Join(",", bad.Keys));
            True(!string.Concat(messages).Contains("SRV") && !string.Concat(messages).Contains("id-"), "aucun nom hors extrait");
            Refused(Return(html, password, values, twice: true), "clé en double");
            Equal(HttpStatusCode.RequestEntityTooLarge, rig.Contributor.Post(Url + "/retour/comparaison", new { file = new string('x', 5 * 1024 * 1024 + 10) }, expectContinue: true).StatusCode);

            foreach (var path in new[] { "/extrait", "/retour/comparaison", "/retour" })
                Equal(HttpStatusCode.Forbidden, rig.Reader.Post(Url + path, new { file = good }).StatusCode, "lecteur " + path);
            Equal(HttpStatusCode.Conflict, rig.Contributor.Post("/api/scenarios/autre-scn/extrait").StatusCode, "scénario décidé");
            Equal(count, Load(rig).Journal.Count, "aucune trace d'écriture");

            var token = Compare(rig, good).GetProperty("token").GetString();
            Equal(HttpStatusCode.OK, rig.Contributor.Put(Url, new { status = ScenarioStatus.Proposed }).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Contributor.Post(Url + "/retour", new { file = good, token, keys = new[] { "etape:e1:date" } }).StatusCode, "scénario proposé entre-temps");
            Equal(null, Load(rig).Scenarios["s"].Steps[0].Date?.ToString());
        });

        Test("Une valeur non valide s'écarte seule ; un caractère invisible ou un texte déjà long ne bloque rien", () =>
        {
            using var rig = Rig();
            var lengthy = new string('y', 5000);
            Equal(HttpStatusCode.OK, rig.Contributor.Put(Url + "/etapes/e2", new { description = lengthy + "\uFEFF" }).StatusCode);
            Equal(HttpStatusCode.OK, rig.Contributor.Put(Url + "/envisages/env", new { name = "Prévu\nici" }).StatusCode);
            var (html, password, _) = Take(rig);
            Equal("Prévu ici", Fields(html, password)["objet:env:nom"], "un nom tient sur une ligne");
            Equal(lengthy, Fields(html, password)["etape:e2:description"]);
            var file = Return(html, password, new()
            {
                ["etape:e1:date"] = "20000-01-01", ["objet:env:nom"] = " ", ["objet:env:description"] = new string('x', 4001),
                ["etape:e1:description"] = "copie\u200B de \u202EWord", ["etape:e2:description"] = lengthy[..4999] + "z",
            });
            var review = Compare(rig, file);
            var states = review.GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("key").GetString()!, r => r.GetProperty("state").GetString());
            foreach (var bad in new[] { "etape:e1:date", "objet:env:nom", "objet:env:description" }) Equal("non valide", states[bad], bad);
            var token = review.GetProperty("token").GetString();
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Post(Url + "/retour", new { file, token, keys = new[] { "objet:env:nom" } }).StatusCode);
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Post(Url + "/retour", new { file, token, keys = new[] { "etape:e1:description" }, statut = "Retenu" }).StatusCode, "propriété en trop");
            Equal(HttpStatusCode.OK, rig.Contributor.Post(Url + "/retour", new { file, token, keys = new[] { "etape:e1:description", "etape:e2:description" } }).StatusCode);
            Equal("copie de Word", Load(rig).Scenarios["s"].Steps[0].Description);
        });

        Test("Échéance dépassée et projet archivé : refus nets", () =>
        {
            using var rig = Rig();
            var (html, password, _) = Take(rig);
            var good = Return(html, password, new() { ["etape:e1:date"] = "2027-05-01" });
            var services = rig.Server.Services;
            var later = new OfflineFile(services.GetRequiredService<IDataProtectionProvider>(), new Later(TimeSpan.FromDays(31)));
            try { later.Open("s", Encoding.UTF8.GetBytes(good)); throw new Exception("extrait échu accepté"); }
            catch (OfflineRefused e) { True(e.Message.Contains("date de retour"), "échu"); }
            var ws = services.GetRequiredService<AeTool.Api.Workspace>();
            ws.Write(repo => { repo.Objects["id-proj"].Archived = true; return 0; });
            Equal(HttpStatusCode.Conflict, rig.Contributor.Post(Url + "/retour/comparaison", new { file = good }).StatusCode, "projet archivé");
            Equal(HttpStatusCode.Conflict, rig.Contributor.Post(Url + "/extrait").StatusCode);
        });
    }

    private sealed class Later(TimeSpan by) : TimeProvider { public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + by; }

    private static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static WorkflowApiTests.Rig Rig()
    {
        var repo = Imported(out _, Fixtures.Model(withLegacy: true));
        var server = repo.Objects["id-srv"];
        var project = "projet";
        repo.Objects["id-proj"] = new ArchObject { Id = "id-proj", Name = "Projet retenu", TypeKey = project };
        repo.Objects["voisin"] = new ArchObject { Id = "voisin", Name = "Voisin", TypeKey = server.TypeKey };
        repo.Objects["p2"] = new ArchObject { Id = "p2", Name = "Autre projet", TypeKey = project };
        server.Properties.Add(new() { Key = "adresse-ip", Value = "10.9.8.7" });
        repo.Scenarios["autre-scn"] = new Scenario { Id = "autre-scn", ProjectId = "p2", Name = "Scénario voisin", Status = ScenarioStatus.Retained,
            Steps = { new TrajectoryStep { Id = "autre-etape", Name = "Fin", Order = 1, Date = new(2031, 1, 1) } } };
        repo.Scenarios["brouillon-2"] = new Scenario { Id = "brouillon-2", ProjectId = "id-proj", Name = "Second", Steps = { new TrajectoryStep { Id = "x", Name = "X", Order = 1 } } };
        repo.Scenarios["s"] = new Scenario
        {
            Id = "s", ProjectId = "id-proj", Name = "Plan discret",
            Envisioned = { ["env"] = new ArchObject { Id = "env", Name = "Prévu", Source = "scénario", TypeKey = server.TypeKey } },
            Steps =
            {
                new TrajectoryStep { Id = "e1", Name = "Bascule", Order = 1, Description = Trap, Changes =
                {
                    new() { Id = "c1", Op = ChangeOps.Replace, ElementId = "id-srv", ReplacementId = "env", BeforeName = "vieux nom" },
                    new() { Id = "c3", Op = ChangeOps.Remove, ElementId = "p2" },
                    new() { Id = "c4", Op = ChangeOps.Modify, ElementId = "p2", NewName = "Futur confidentiel" },
                    new() { Id = "c2", Op = ChangeOps.Modify, ElementId = "id-srv", Set = [new() { Key = "adresse-ip", Value = "10.9.8.7" }] },
                } },
                new TrajectoryStep { Id = "e2", Name = "Suite", Order = 2, After = new() { ScenarioId = "autre-scn", StepId = "autre-etape" } },
                new TrajectoryStep { Id = "e3", Name = "Faite", Order = 3, Status = "Livrée" },
            },
        };
        ArchObject.StampEntries(repo, DateTime.UtcNow);
        return new WorkflowApiTests.Rig(path => new JsonFileStore(path).Save(repo));
    }

    private static Repository Load(WorkflowApiTests.Rig rig) => new JsonFileStore(Path.Combine(rig.Server.DataDirectory, "referentiel.json")).Load();

    private static (string Html, string Password, string Name) Take(WorkflowApiTests.Rig rig)
    {
        var r = rig.Contributor.Post(Url + "/extrait");
        Equal(HttpStatusCode.OK, r.StatusCode);
        True(r.Headers.CacheControl?.NoStore == true && r.Content.Headers.ContentType?.MediaType == "application/json", "réponse non conservée, jamais servie comme page");
        var j = Client.Json(r);
        return (j.GetProperty("html").GetString()!, j.GetProperty("password").GetString()!, j.GetProperty("fileName").GetString()!);
    }

    private static JsonElement Compare(WorkflowApiTests.Rig rig, string file)
    {
        var r = rig.Contributor.Post(Url + "/retour/comparaison", new { file });
        Equal(HttpStatusCode.OK, r.StatusCode);
        return Client.Json(r);
    }

    /// <summary>Ce que fait la page : dériver, déchiffrer.</summary>
    private static JsonNode Payload(string html, string password)
    {
        var box = JsonNode.Parse(Regex.Match(html, "id=\"donnees\">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value)!;
        byte[] B(string k) => Convert.FromBase64String((string)box[k]!);
        True((int)box["rounds"]! >= 600_000 && password.Replace("-", "").Length == 20, "dérivation");
        var key = Rfc2898DeriveBytes.Pbkdf2(password.Replace("-", ""), B("salt"), (int)box["rounds"]!, HashAlgorithmName.SHA256, 32);
        var data = B("data");
        var plain = new byte[data.Length - 16];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(B("iv"), data.AsSpan(0, plain.Length), data.AsSpan(plain.Length), plain);
        return JsonNode.Parse(plain)!;
    }

    private static Dictionary<string, string?> Fields(string html, string password)
    {
        var c = Payload(html, password)["content"]!;
        return c["steps"]!.AsArray().SelectMany(s => s!["fields"]!.AsArray().Concat(s["changes"]!.AsArray().Select(x => x!["note"]).Where(n => n is not null)))
            .Concat(c["objects"]!.AsArray()).ToDictionary(f => (string)f!["key"]!, f => (string?)f!["value"]);
    }

    private static string Return(string html, string password, Dictionary<string, string?> values, string? author = null, bool twice = false)
    {
        var p = Payload(html, password);
        var list = values.Select(v => new { key = v.Key, value = v.Value }).ToList();
        if (twice) list.AddRange(list);
        var plain = JsonSerializer.SerializeToUtf8Bytes(new { author, values = list });
        var (iv, data) = (RandomNumberGenerator.GetBytes(12), new byte[plain.Length + 16]);
        using var aes = new AesGcm(Convert.FromBase64String((string)p["key"]!), 16);
        aes.Encrypt(iv, plain, data.AsSpan(0, plain.Length), data.AsSpan(plain.Length));
        return JsonSerializer.Serialize(new { format = "ae-tool-retour", version = 1, seal = (string)p["seal"]!, iv = Convert.ToBase64String(iv), data = Convert.ToBase64String(data) });
    }
}
