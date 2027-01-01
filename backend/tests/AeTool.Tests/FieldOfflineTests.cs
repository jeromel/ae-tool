using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AeTool.Api.Offline;
using AeTool.Api.Storage;
using AeTool.Application.Trajectories;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using UserRoles = AeTool.Api.Auth.Roles;
using AeTool.Core;
using static AeTool.Tests.Harness;
using Client = AeTool.Tests.WorkflowApiTests.Client;

namespace AeTool.Tests;

/// <summary>046 : dossier de terrain complet, nouveau brouillon lié et retour à usage unique.</summary>
public static class FieldOfflineTests
{
    private const string Url = "/api/scenarios/s/terrain";

    public static void Run()
    {
        Console.WriteLine("Dossier de terrain (046)");

        Test("Proposé → trois serveurs, propriété, flux et vue → nouveau brouillon lié ; rejeu refusé sans mutation", () =>
        {
            using var rig = Rig();
            var editor = rig.Account("paul-terrain", UserRoles.Contributor, ReadScope.All);
            var origin = Load(rig).Scenarios["s"];
            var originBefore = JsonSerializer.Serialize(origin);
            var existingBefore = Canonical(Load(rig));

            var (html, password, _) = Take(editor);
            var payload = Payload(html, password);
            var content = payload["content"]!.DeepClone();
            True(content["objects"]!.AsArray().Count(o => o!["typeKey"]!.GetValue<string>() == ServerType(Load(rig))) == 2,
                "deux serveurs au départ : " + string.Join(", ", content["objects"]!.AsArray().Select(o => o!["name"]!.GetValue<string>() + "=" + o["typeKey"]!.GetValue<string>())));
            True(!content.ToJsonString().Contains("Ne-doit-pas-sortir"), "objet hors périmètre absent");

            var serverType = ServerType(Load(rig));
            var hostType = Load(rig).Relationships["id-r4"].TypeKey;
            var flowType = Load(rig).Relationships["id-r3"].TypeKey;
            content["objects"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "local-server", ["name"] = "SRV-APP-03", ["typeKey"] = serverType, ["documentation"] = "Ajouté sur site",
                ["added"] = true, ["removed"] = false, ["envisioned"] = false,
                ["properties"] = new JsonArray(new JsonObject { ["key"] = "adresse-ip", ["value"] = "10.0.0.13" }),
            });
            content["relations"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "local-host", ["typeKey"] = hostType, ["sourceId"] = "local-server", ["targetId"] = "id-itsm",
                ["name"] = "héberge", ["added"] = true, ["removed"] = false, ["properties"] = new JsonArray(),
            });
            content["relations"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "local-flow", ["typeKey"] = flowType, ["sourceId"] = "id-itsm", ["targetId"] = "id-report",
                ["name"] = "Flux constaté", ["added"] = true, ["removed"] = false,
                ["properties"] = new JsonArray(new JsonObject { ["key"] = "flow.destination-port", ["value"] = "443" }),
            });
            foreach (var item in content["objects"]!.AsArray())
                if (item!["id"]!.GetValue<string>() == "id-srv")
                    item["properties"]!.AsArray().Single(p => p!["key"]!.GetValue<string>() == "adresse-ip")!["value"] = "10.0.0.99";
            var view = content["views"]!.AsArray().Single(v => v!["id"]!.GetValue<string>() == "id-v-cible")!;
            foreach (var node in view["nodes"]!.AsArray())
                if (node!["id"]!.GetValue<string>() == "id-n4") { node["x"] = 20; node["y"] = 30; }
            view["nodes"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "local-node", ["elementId"] = "local-server", ["kind"] = "Element", ["label"] = null,
                ["x"] = 500, ["y"] = 200, ["w"] = 120, ["h"] = 55, ["added"] = true, ["removed"] = false,
            });
            view["connections"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "local-connection", ["relationshipId"] = "local-flow", ["sourceNodeId"] = "id-n4", ["targetNodeId"] = "id-n5",
                ["label"] = null, ["bendpoints"] = new JsonArray(), ["added"] = true, ["removed"] = false,
            });

            var missingAuthor = Return(payload, content, null, "2027-01-01");
            Equal(HttpStatusCode.BadRequest, editor.Post(Url + "/retour/comparaison", new { file = missingAuthor }).StatusCode, "auteur obligatoire");
            var missingDate = Return(payload, content, "Camille", null);
            Equal(HttpStatusCode.BadRequest, editor.Post(Url + "/retour/comparaison", new { file = missingDate }).StatusCode, "date obligatoire");
            var absent = content.DeepClone();
            absent["objects"]!.AsArray().Remove(absent["objects"]!.AsArray().Single(o => o!["id"]!.GetValue<string>() == "id-srv"));
            Equal(HttpStatusCode.BadRequest, editor.Post(Url + "/retour/comparaison", new { file = Return(payload, absent, "Camille", "2027-01-01") }).StatusCode, "une absence ne vaut pas suppression");
            Equal(1, Load(rig).Scenarios.Count, "les refus ne créent rien");

            var file = Return(payload, content, "Camille", "2027-01-01");
            var altered = JsonNode.Parse(file)!;
            var bytes = Convert.FromBase64String((string)altered["data"]!); bytes[0] ^= 1; altered["data"] = Convert.ToBase64String(bytes);
            Equal(HttpStatusCode.BadRequest, editor.Post(Url + "/retour/comparaison", new { file = altered.ToJsonString() }).StatusCode, "contenu altéré");
            Equal(HttpStatusCode.RequestEntityTooLarge, editor.Post(Url + "/retour/comparaison", new { file = new string('x', 5 * 1024 * 1024 + 10) }).StatusCode, "plafond HTTP");
            var later = new OfflineFile(rig.Server.Services.GetRequiredService<IDataProtectionProvider>(), new Later(TimeSpan.FromDays(31)));
            try { later.OpenField("s", Encoding.UTF8.GetBytes(file)); throw new Exception("dossier échu accepté"); }
            catch (OfflineRefused e) { True(e.Message.Contains("date de retour"), "expiration à 30 jours"); }
            var compared = editor.Post(Url + "/retour/comparaison", new { file });
            Equal(HttpStatusCode.OK, compared.StatusCode, Client.Json(compared).GetRawText());
            var review = Client.Json(compared);
            Equal("Camille", review.GetProperty("author").GetString());
            Equal("2027-01-01", review.GetProperty("interventionOn").GetString());
            var rows = review.GetProperty("rows").EnumerateArray().ToList();
            True(rows.All(r => r.TryGetProperty("start", out _) && r.TryGetProperty("current", out _) && r.TryGetProperty("returned", out _)), "trois colonnes");
            foreach (var key in new[] { "objet:local-server:ajout", "relation:local-host:ajout", "relation:local-flow:ajout", "vue:id-v-cible:noeud:id-n4:position", "vue:id-v-cible:noeud:local-node:ajout", "vue:id-v-cible:lien:local-connection:ajout" })
                True(rows.Any(r => r.GetProperty("key").GetString() == key), "ligne attendue : " + key);
            True(rows.All(r => r.GetProperty("state").GetString() is "applicable" or "conflit"),
                "états : " + string.Join(" | ", rows.Select(r => r.GetProperty("key").GetString() + "=" + r.GetProperty("state").GetString())));
            var keys = rows.Select(r => r.GetProperty("key").GetString()!).ToArray();
            var token = review.GetProperty("token").GetString();

            Equal(HttpStatusCode.BadRequest, editor.Post(Url + "/retour", new { file, token, keys = new[] { "relation:local-host:ajout" } }).StatusCode, "dépendance non choisie");
            Equal(1, Load(rig).Scenarios.Count, "refus atomique des dépendances");
            Equal(HttpStatusCode.BadRequest, editor.Post(Url + "/retour", new { file, token, keys = Array.Empty<string>() }).StatusCode, "aucun choix");
            Equal(1, Load(rig).Scenarios.Count, "aucun brouillon sans choix");
            var applied = editor.Post(Url + "/retour", new { file, token, keys });
            Equal(HttpStatusCode.OK, applied.StatusCode, Client.Json(applied).GetRawText());
            var newId = Client.Json(applied).GetProperty("scenarioId").GetString()!;
            var after = Load(rig);
            Equal(2, after.Scenarios.Count, "un seul nouveau brouillon");
            Equal(originBefore, JsonSerializer.Serialize(after.Scenarios["s"]), "scénario d'origine intact");
            Equal(existingBefore, Canonical(after), "existant et vues actuels intacts");
            var draft = after.Scenarios[newId];
            Equal(ScenarioStatus.Draft, draft.Status);
            Equal("s", draft.FieldReturn?.OriginScenarioId);
            Equal("e1", draft.FieldReturn?.OriginStepId);
            Equal("Camille", draft.FieldReturn?.Author);
            Equal(new DateOnly(2027, 1, 1), draft.FieldReturn?.InterventionOn);
            True(!string.IsNullOrWhiteSpace(draft.FieldReturn?.ReturnFingerprint), "empreinte du retour conservée");
            True(draft.StartScenarioId != "s", "la provenance terrain n'utilise pas l'héritage de variante");

            var projected = Projection.Build(after, newId, draft.Steps.OrderBy(x => x.Order).Last().Id);
            Equal(3, projected.Repo.Objects.Values.Count(o => o.TypeKey == serverType && !o.Archived), "trois serveurs projetés");
            True(projected.Repo.Objects.Values.Any(o => o.Name == "SRV-APP-03" && o.Get("adresse-ip") == "10.0.0.13"), "nouveau serveur et propriété");
            Equal("10.0.0.99", projected.Repo.Objects["id-srv"].Get("adresse-ip"), "propriété existante reprise");
            True(projected.Repo.Relationships.Values.Any(r => r.Name == "Flux constaté" && r.Properties.Any(p => p.Key == "flow.destination-port" && p.Value == "443")), "nouveau flux et propriété");
            var changedView = projected.Repo.Diagrams["id-v-cible"];
            Equal(20, changedView.AllNodes().Single(n => n.Id == "id-n4").X, "position projetée");
            True(changedView.AllNodes().Any(n => n.ElementId == draft.Envisioned.Values.Single(o => o.Name == "SRV-APP-03").Id), "nouvelle forme projetée");

            var count = after.Scenarios.Count;
            Equal(HttpStatusCode.Conflict, editor.Post(Url + "/retour/comparaison", new { file }).StatusCode, "comparaison du rejeu refusée");
            Equal(HttpStatusCode.Conflict, editor.Post(Url + "/retour", new { file, token, keys }).StatusCode, "application du rejeu refusée");
            Equal(count, Load(rig).Scenarios.Count, "rejeu sans mutation");
            Equal(HttpStatusCode.NoContent, editor.Send(HttpMethod.Delete, "/api/scenarios/" + newId).StatusCode, "le brouillon peut être supprimé");
            Equal(HttpStatusCode.Conflict, editor.Post(Url + "/retour/comparaison", new { file }).StatusCode, "le reçu survit à la suppression du brouillon");
            Equal(HttpStatusCode.Conflict, editor.Send(HttpMethod.Delete, "/api/scenarios/s").StatusCode, "la provenance impose de garder l'origine");
            Equal(1, Load(rig).Scenarios.Count, "suppression sans rejeu ni perte de provenance");
            Equal(HttpStatusCode.Forbidden, rig.Reader.Post(Url + "/extrait", new { stepId = "e1" }).StatusCode, "lecteur refusé");
        });

        Test("Un conflit est arbitré individuellement et ne modifie pas le scénario الحالي", () =>
        {
            using var rig = Rig();
            var editor = rig.Account("paul-conflit", UserRoles.Contributor, ReadScope.All);
            var (html, password, _) = Take(editor);
            var payload = Payload(html, password);
            var content = payload["content"]!.DeepClone();
            content["steps"]!.AsArray()[0]!["description"] = "Description constatée";
            var file = Return(payload, content, "Camille", "2027-01-02");
            Equal(HttpStatusCode.OK, editor.Put("/api/scenarios/s/etapes/e1", new { description = "Changement entre-temps" }).StatusCode);
            var review = Client.Json(editor.Post(Url + "/retour/comparaison", new { file }));
            var row = review.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("key").GetString() == "etape:e1:description");
            Equal("conflit", row.GetProperty("state").GetString());
            Equal("Changement entre-temps", row.GetProperty("current").GetString());
            Equal("Description constatée", row.GetProperty("returned").GetString());
            var applied = editor.Post(Url + "/retour", new { file, token = review.GetProperty("token").GetString(), keys = new[] { "etape:e1:description" } });
            Equal(HttpStatusCode.OK, applied.StatusCode, Client.Json(applied).GetRawText());
            var after = Load(rig);
            Equal("Changement entre-temps", after.Scenarios["s"].Steps[0].Description, "origine inchangée");
            var draft = after.Scenarios[Client.Json(applied).GetProperty("scenarioId").GetString()!];
            Equal("Description constatée", draft.Steps.Single(s => s.Name == "Bascule").Description, "seule la ligne choisie est reprise");
        });

        Test("L’annulation retire le brouillon sans rendre le retour rejouable", () =>
        {
            using var rig = Rig();
            var editor = rig.Account("paul-annulation", UserRoles.Contributor, ReadScope.All);
            var (html, password, _) = Take(editor);
            var payload = Payload(html, password);
            var content = payload["content"]!.DeepClone();
            content["steps"]!.AsArray()[0]!["description"] = "Constat annulé";
            var file = Return(payload, content, "Camille", "2027-01-03");
            var review = Client.Json(editor.Post(Url + "/retour/comparaison", new { file }));
            var applied = editor.Post(Url + "/retour", new
            {
                file,
                token = review.GetProperty("token").GetString(),
                keys = new[] { "etape:e1:description" },
            });
            Equal(HttpStatusCode.OK, applied.StatusCode, Client.Json(applied).GetRawText());
            Equal(2, Load(rig).Scenarios.Count, "le constat est créé");

            Equal(HttpStatusCode.OK, editor.Post("/api/plan/annulation", new { }).StatusCode, "annulation par son auteur");
            var after = Load(rig);
            Equal(1, after.Scenarios.Count, "le brouillon est retiré");
            Equal(1, after.FieldReturnReceipts.Count, "le reçu survit à l'annulation");
            Equal(HttpStatusCode.Conflict, editor.Post(Url + "/retour/comparaison", new { file }).StatusCode, "le fichier annulé reste à usage unique");
            Equal(HttpStatusCode.Conflict, editor.Post(Url + "/retour", new
            {
                file,
                token = review.GetProperty("token").GetString(),
                keys = new[] { "etape:e1:description" },
            }).StatusCode, "aucun nouveau brouillon au rejeu");
            Equal(1, Load(rig).Scenarios.Count, "rejeu après annulation sans mutation");
        });

        Test("Un scénario qui ne modifie qu’une vue reste exportable", () =>
        {
            var repo = Imported(out _, Fixtures.Model());
            var original = repo.Diagrams["id-v-cible"].AllNodes().Single(n => n.Id == "id-n4");
            repo.Scenarios["s"] = new Scenario
            {
                Id = "s", ProjectId = "id-prj1", Name = "Vue seule", Status = ScenarioStatus.Proposed,
                Steps =
                {
                    new TrajectoryStep { Id = "e1", Name = "Position", Order = 1, Changes =
                    {
                        new() { Id = "view", Op = ChangeOps.Modify, Target = "vue", ElementId = "id-v-cible", View = new PlannedView
                        {
                            Nodes = [new DiagramNode { Id = original.Id, Kind = original.Kind, ElementId = original.ElementId, X = 20, Y = 30, W = original.W, H = original.H }],
                        } },
                    } },
                },
            };
            var pack = FieldPackCapture.Capture(repo, "s", "e1", null, null);
            var view = pack.Views.Single(v => v.Id == "id-v-cible");
            True(view.Nodes.Any(n => n.Id == "id-n4" && n.X == 20), "la position modifiée est emportée sans objet changé");
        });

        Test("La capture filtrée retire l'infrastructure et les propriétés marquées", () =>
        {
            using var rig = Rig();
            var repo = Load(rig);
            var pack = FieldPackCapture.Capture(repo, "s", "e1", null, ViewFilter.Business);
            True(pack.Objects.All(o => o.TypeKey != ServerType(repo)), "aucun serveur dans le dossier métier");
            True(pack.Objects.SelectMany(o => o.Properties).All(p => p.Key != "adresse-ip"), "aucune adresse infrastructure");
            True(pack.Properties.All(p => p.Key != "adresse-ip"), "la définition technique ne sert pas à une injection");
        });

        Test("Publication séparée : une vue n'entre dans l'existant qu'après le constat valideur", () =>
        {
            var repo = Imported(out _, Fixtures.Model());
            var original = repo.Diagrams["id-v-cible"].AllNodes().Single(n => n.Id == "id-n4");
            repo.Scenarios["s"] = new Scenario
            {
                Id = "s", ProjectId = "id-prj1", Name = "Vue retenue", Status = ScenarioStatus.Retained,
                Steps =
                {
                    new TrajectoryStep { Id = "e1", Name = "Unique", Order = 1, Changes =
                    {
                        new() { Id = "view", Op = ChangeOps.Modify, Target = "vue", ElementId = "id-v-cible", View = new PlannedView
                        {
                            Nodes = [new DiagramNode { Id = original.Id, Kind = original.Kind, ElementId = original.ElementId, X = 20, Y = 30, W = original.W, H = original.H }],
                            Layout = new() { [original.Id] = new Box(20, 30, original.W, original.H) },
                        } },
                    } },
                },
            };
            var sheet = StepPublishing.Sheet(repo, "s", "e1");
            True(!sheet.Rows[0].CanDiffer && sheet.Rows[0].Fields.Count == 0, "vue comme prévu ou non réalisée");
            var input = new PublishInput(On: new DateOnly(2027, 1, 1), Lines: [new PublishLine("view", PublishVerdicts.AsPlanned, null, null)], Flows: [], Identities: null, Token: null);
            var plan = StepPublishing.Plan(repo, "s", "e1", input, "vera", new DateTime(2027, 1, 2, 10, 0, 0, DateTimeKind.Utc));
            Equal(0, plan.Problems.Count, string.Join(" | ", plan.Problems.Select(p => p.Message)));
            Equal(10, repo.Diagrams["id-v-cible"].AllNodes().Single(n => n.Id == "id-n4").X, "aperçu sans écriture");
            True(plan.Effects.Any(e => e.Kind == "vue"), "effet de vue dans l'aperçu");
            plan.Write(repo);
            var published = repo.Diagrams["id-v-cible"];
            Equal(20, published.AllNodes().Single(n => n.Id == "id-n4").X, "position publiée");
            Equal(30, published.Layout!["id-n4"].Y, "disposition publiée");
            True(repo.Journal.Any(j => j.Action == "Vue modifiée" && j.TargetId == "id-v-cible"), "journal de la vue");
        });
    }

    private sealed class Later(TimeSpan by) : TimeProvider { public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + by; }

    private static string ServerType(Repository repo) => repo.Objects["id-srv"].TypeKey;

    private static WorkflowApiTests.Rig Rig()
    {
        var repo = Imported(out _, Fixtures.Model());
        repo.Metamodel.EnsureProperty("adresse-ip", "Adresse IP").Infrastructure = true;
        var server = repo.Objects["id-srv"];
        server.Properties.Add(new() { Key = "adresse-ip", Value = "10.0.0.1" });
        repo.Objects["id-srv2"] = new ArchObject { Id = "id-srv2", Name = "SRV-APP-02", TypeKey = server.TypeKey,
            Properties = [new() { Key = "adresse-ip", Value = "10.0.0.2" }] };
        repo.Relationships["id-r7"] = new Relationship { Id = "id-r7", TypeKey = repo.Relationships["id-r4"].TypeKey, SourceId = "id-srv2", TargetId = "id-itsm" };
        repo.Objects["id-secret"] = new ArchObject { Id = "id-secret", Name = "Ne-doit-pas-sortir", TypeKey = repo.Objects["id-itsm"].TypeKey };
        repo.Scenarios["s"] = new Scenario
        {
            Id = "s", ProjectId = "id-prj1", Name = "Cible proposée", Status = ScenarioStatus.Proposed,
            Steps =
            {
                new TrajectoryStep { Id = "e1", Name = "Bascule", Order = 1, Description = "Description prévue", Changes =
                {
                    new() { Id = "c1", Op = ChangeOps.Modify, ElementId = "id-srv", BeforeName = server.Name,
                        Set = [new() { Key = "adresse-ip", Value = "10.0.0.10" }], Before = [new() { Key = "adresse-ip", Value = "10.0.0.1" }] },
                    new() { Id = "c2", Op = ChangeOps.Modify, ElementId = "id-r3", Target = "relation", NewName = "Flux prévu", BeforeName = "Tickets clos" },
                    new() { Id = "c3", Op = ChangeOps.Modify, ElementId = "id-srv2", BeforeName = "SRV-APP-02",
                        Set = [new() { Key = "adresse-ip", Value = "10.0.0.12" }], Before = [new() { Key = "adresse-ip", Value = "10.0.0.2" }] },
                } },
            },
        };
        ArchObject.StampEntries(repo, DateTime.UtcNow);
        return new WorkflowApiTests.Rig(path => new JsonFileStore(path).Save(repo));
    }

    private static Repository Load(WorkflowApiTests.Rig rig) => new JsonFileStore(Path.Combine(rig.Server.DataDirectory, "referentiel.json")).Load();

    private static (string Html, string Password, string Name) Take(Client editor)
    {
        var response = editor.Post(Url + "/extrait", new { stepId = "e1" });
        Equal(HttpStatusCode.OK, response.StatusCode, Client.Json(response).GetRawText());
        var json = Client.Json(response);
        return (json.GetProperty("html").GetString()!, json.GetProperty("password").GetString()!, json.GetProperty("fileName").GetString()!);
    }

    private static JsonNode Payload(string html, string password)
    {
        var box = JsonNode.Parse(Regex.Match(html, "id=\"donnees\">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value)!;
        byte[] B(string key) => Convert.FromBase64String((string)box[key]!);
        var key = Rfc2898DeriveBytes.Pbkdf2(password.Replace("-", ""), B("salt"), (int)box["rounds"]!, HashAlgorithmName.SHA256, 32);
        var data = B("data");
        var plain = new byte[data.Length - 16];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(B("iv"), data.AsSpan(0, plain.Length), data.AsSpan(plain.Length), plain);
        return JsonNode.Parse(plain)!;
    }

    private static string Return(JsonNode payload, JsonNode content, string? author, string? interventionOn)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(new { author, interventionOn, content });
        var (iv, data) = (RandomNumberGenerator.GetBytes(12), new byte[plain.Length + 16]);
        using var aes = new AesGcm(Convert.FromBase64String((string)payload["key"]!), 16);
        aes.Encrypt(iv, plain, data.AsSpan(0, plain.Length), data.AsSpan(plain.Length));
        return JsonSerializer.Serialize(new { format = "ae-tool-retour", version = 2, seal = (string)payload["seal"]!, iv = Convert.ToBase64String(iv), data = Convert.ToBase64String(data) });
    }
}
