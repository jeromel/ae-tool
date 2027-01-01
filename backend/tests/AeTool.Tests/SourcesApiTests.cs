using AeTool.Api.Sources;
using AeTool.Core;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Intégration des routes /api/sources : l'application réelle est démarrée en mémoire.</summary>
public static class SourcesApiTests
{
    private const string Secret = "S3cr3t-EV-à-ne-jamais-voir";
    private const string Csv = "id;nom;categorie;serie\n1;SRV-APP-01;Serveur;S-001\n2;ITSM-SUITE;Application;S-002\n3;NOUVEAU-SRV;Serveur;S-003\n"
        + "4;INCONNU;Imprimante;S-004\n1;SRV-APP-01 en double;Serveur;S-009\n";

    private static (HttpStatusCode Status, string Body) Send(ApiTests.Server server, HttpMethod method, string path, string? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, path.Contains("/sources/") && (path.Contains("/preview") || path.Contains("/run")) ? "text/plain" : "application/json");
        var response = server.Client.SendAsync(request).GetAwaiter().GetResult();
        return (response.StatusCode, response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
    }

    private static JsonElement Ok(ApiTests.Server server, HttpMethod method, string path, string? body = null)
    {
        var (status, text) = Send(server, method, path, body);
        Equal(HttpStatusCode.OK, status, $"{method} {path} : {text}");
        return JsonDocument.Parse(text).RootElement;
    }

    /// <summary>Identifiant du rapport affiché, que l'application renvoie.</summary>
    private static string? Token(JsonElement report) => report.TryGetProperty("token", out var token) ? token.GetString() : null;

    /// <summary>Applique des décisions au rapport affiché, comme l'interface : son identifiant est ajouté au corps.</summary>
    private static JsonElement ApplySeen(ApiTests.Server server, string source, string body)
    {
        var request = System.Text.Json.Nodes.JsonNode.Parse(body)!;
        request["reportToken"] = Token(server.GetJson(source + "/report?take=1"));
        return Ok(server, HttpMethod.Post, source + "/apply", request.ToJsonString());
    }

    /// <summary>Destinations permises des tests (décision 019) ; <paramref name="extra"/> s'y ajoute, par exemple le faux CMDB.</summary>
    private static ApiTests.Server ServerWithModel(params string[] extra)
    {
        var server = new ApiTests.Server("--" + AeTool.Connectors.SourceDestinations.ConfigKey + "=" +
            string.Join(",", new[] { "cmdb.example", "cmdb.example:8443", "autre.example", "localhost" }.Concat(extra)));
        var response = server.Client.PostAsync("/api/import/archimate", new StringContent(Fixtures.Model())).GetAwaiter().GetResult();
        Equal(HttpStatusCode.OK, response.StatusCode, "import du modèle");
        return server;
    }

    private static string TypeOf(ApiTests.Server server, string objectId) =>
        server.GetJson($"/api/objects/{objectId}").GetProperty("brief").GetProperty("typeKey").GetString()!;

    private static string FileProfile(string nodeType, string appType) => JsonSerializer.Serialize(new
    {
        label = "CMDB d'essai", kind = "fichier", sourceIsMaster = false,
        mapping = new
        {
            idField = "id", nameField = "nom", typeField = "categorie",
            types = new[] { new { sourceValue = "Serveur", typeKey = nodeType }, new { sourceValue = "Application", typeKey = appType } },
            fields = new[] { new { sourceField = "serie", propertyKey = "cmdb:serie", label = "Numéro de série" } },
        },
    });

    private static JsonElement Objects(ApiTests.Server server) => server.GetJson("/api/export/json").GetProperty("Objects");

    private static void ScheduleSource(ApiTests.Server server, string key, string url)
    {
        // RawSource expose le numéro de série. Le profil de test complet mappe aussi la localisation.
        var profile = System.Text.Json.Nodes.JsonNode.Parse(ProfileJson(TypeOf(server, "id-srv"), url, "mdp"))!;
        profile["mapping"]!["fields"]!.AsArray().RemoveAt(1);
        var path = "/api/sources/" + key;
        Ok(server, HttpMethod.Put, path, profile.ToJsonString());
        Equal("disabled", server.GetJson(path + "/schedule").GetProperty("cadence").GetString(), "planification éteinte au départ");
        Ok(server, HttpMethod.Post, path + "/schedule", """{"cadence":"daily","dedicated":true,"resume":false}""");
    }

    private static void RunScheduled(ApiTests.Server server, params string[] keys)
    {
        var due = DateTimeOffset.UtcNow.AddMinutes(-1);
        server.Services.GetRequiredService<ComparisonScheduleStore>().Update(state => state with
        {
            Sources = state.Sources.SetItems(keys.Select(key => KeyValuePair.Create(key, state.Sources[key] with { NextDueAt = due }))),
        });
        server.Services.GetRequiredService<ComparisonWorker>().RunDueAsync(default).GetAwaiter().GetResult();
    }

    public static void Run()
    {
        Console.WriteLine("API des sources externes");
        Test("Une synchronisation CMDB qui remplace une valeur publiée rouvre la correction, à faire dans cette CMDB (042)", () =>
        {
            var seed = new Repository();
            var node = seed.Metamodel.Transcoding.Elements.First(t => t.ArchimateType == "Node").TypeKey;
            seed.Objects["srv"] = new() { Id = "srv", Name = "SRV-A", TypeKey = node, Source = "archi", Properties = [new() { Key = "cmdb:serie", Value = "NEUF" }] };
            seed.Objects["proj"] = new() { Id = "proj", Name = "Projet", TypeKey = seed.Metamodel.TypeKeysWith(AeTool.Core.Roles.Project).First() };
            seed.Scenarios["s"] = new() { Id = "s", ProjectId = "proj", Name = "S", Status = ScenarioStatus.Retained, Steps = { new() { Id = "e", Name = "E", Order = 1, Status = StepStatus.Delivered,
                Publication = new() { Requests = [new() { ElementId = "srv", Label = "SRV-A", Master = "Archi", Key = "cmdb:serie", Wanted = "NEUF", Here = true }] } } } };
            using var server = new ApiTests.Server(path => new AeTool.Api.Storage.JsonFileStore(path).Save(seed));
            bool Awaiting() => server.GetJson("/api/projects/proj/scenarios")[0].GetProperty("steps")[0].GetProperty("awaiting").GetBoolean();
            True(!Awaiting(), "écrite ici");
            const string path = "/api/sources/parc";
            Ok(server, HttpMethod.Put, path, FileProfile(node, "application"));
            Ok(server, HttpMethod.Post, path + "/run", "id;nom;categorie;serie\n7;SRV-A;Serveur;ANCIEN\n");
            ApplySeen(server, path, JsonSerializer.Serialize(new { decisions = new[] { new { externalId = "7", action = "lier", objectId = "srv" } } }));
            var request = server.GetJson("/api/export/json").GetProperty("Scenarios").GetProperty("s").GetProperty("Steps")[0].GetProperty("Publication").GetProperty("Requests")[0];
            Equal("ANCIEN", server.GetJson("/api/export/json").GetProperty("Objects").GetProperty("srv").GetProperty("Properties").EnumerateArray().Single(p => p.GetProperty("Key").GetString() == "cmdb:serie").GetProperty("Value").GetString());
            True(Awaiting() && request.GetProperty("Master").GetString() == "CMDB d'essai", "rouverte chez la CMDB");
        });
        Test("Fusion multisource sans alias : choix explicites, traçabilité, annulation et réimport", () =>
        {
            using var server = ServerWithModel();
            var profile = FileProfile(TypeOf(server, "id-srv"), TypeOf(server, "id-itsm"));
            const string keep = "id-srv", retire = "id-parc-mat", project = "id-prj1";
            string CsvRow(string name) => $"id;nom;categorie;serie\nMAT;{name};Serveur;SER-01\n";
            void Source(string source, string name, string? target)
            {
                var path = "/api/sources/" + source;
                Ok(server, HttpMethod.Put, path, profile);
                Ok(server, HttpMethod.Post, path + "/run", CsvRow(name));
                ApplySeen(server, path, JsonSerializer.Serialize(new
                {
                    decisions = new[] { new { externalId = "MAT", action = target == null ? "creer" : "lier", objectId = target } }
                }));
            }
            Source("parc", "Unité centrale", null);
            Source("inventaire", "Autre libellé", retire);
            Source("exploitation", "SRV-APP-01", keep);
            void Impact(string id, string nature, string comment) =>
                Ok(server, HttpMethod.Put, $"/api/projects/{project}/impacts/{id}", JsonSerializer.Serialize(new { nature, comment }));
            Impact(keep, "Évolution", "Conserver le service");
            Impact(retire, "Retrait", "Changer le matériel");
            JsonElement Post(string action, object data) =>
                Ok(server, HttpMethod.Post, "/api/quality/identities/" + action, JsonSerializer.Serialize(data));
            JsonElement Preview() => Post("preview", new { keep, retire });
            var before = Objects(server).GetRawText();
            var preview = Preview();
            True(preview.GetProperty("token").GetString() != null, preview.GetProperty("error").GetString() ?? "aperçu");
            True(preview.GetProperty("differentNames").GetBoolean(), "sans alias");
            Equal(1, preview.GetProperty("impactConflicts").GetArrayLength(), "un choix requis");
            Equal(keep, Post("candidates", new { query = "SRV-APP" }).GetProperty("items")[0].GetProperty("id").GetString());
            Equal(retire, Post("candidates", new { query = "MAT", keep }).GetProperty("items")[0].GetProperty("id").GetString());
            var token = preview.GetProperty("token").GetString();
            var impactChoices = new Dictionary<string, string> { [project] = retire };
            bool Apply(bool confirmDifferentNames, Dictionary<string, string>? choices) =>
                Post("merge", new { keep, retire, token, confirmDifferentNames, impactChoices = choices }).GetProperty("applied").GetBoolean();
            True(!Apply(false, impactChoices), "accord explicite sur les noms");
            True(!Apply(true, null), "arbitrage obligatoire");
            True(!Apply(true, new() { [project] = "intrus" }), "choix invalide");
            True(!Apply(true, new() { [project] = keep, ["autre"] = retire }), "choix en trop");
            Equal(before, Objects(server).GetRawText(), "aucune écriture");
            True(Post("distinct", new { keep, retire, token }).GetProperty("applied").GetBoolean(), "maintien distinct");
            Equal(before, Objects(server).GetRawText(), "aucune fiche modifiée");
            True(!Apply(true, impactChoices), "maintien distinct rend l’aperçu caduc");
            token = Preview().GetProperty("token").GetString();
            True(Preview().GetProperty("previouslyDistinct").GetBoolean(), "décision antérieure signalée");
            Impact(keep, "Évolution", "Service maintenu");
            True(!Apply(true, impactChoices), "commentaire de la fiche conservée modifié");
            token = Preview().GetProperty("token").GetString();
            True(Apply(true, impactChoices), "arbitrage puis fusion");
            True(!Apply(true, impactChoices), "rejeu refusé");
            var exported = server.GetJson("/api/export/json");
            var impact = exported.GetProperty("Impacts").EnumerateArray().Single(i =>
                i.GetProperty("ProjectId").GetString() == project && i.GetProperty("ObjectId").GetString() == keep);
            Equal("Retrait", impact.GetProperty("Nature").GetString());
            var comment = impact.GetProperty("Comment").GetString()!;
            True(comment.Contains("Service maintenu") && comment.Contains("Changer le matériel"), "deux commentaires");
            True(exported.GetProperty("Journal").EnumerateArray().Any(e =>
                e.GetProperty("Action").GetString() == "Impacts arbitrés" && e.GetProperty("TargetId").GetString() == project), "journal");
            Equal(HttpStatusCode.OK, Send(server, HttpMethod.Post, "/api/plan/annulation", "{}").Status, "annulation");
            Equal(before, Objects(server).GetRawText(), "deux fiches et références restaurées");
            token = Preview().GetProperty("token").GetString();
            True(Apply(true, impactChoices), "nouvelle confirmation");
            Ok(server, HttpMethod.Post, "/api/import/archimate", Fixtures.Model());
            foreach (var source in new[] { "parc", "inventaire", "exploitation" })
            {
                var report = Ok(server, HttpMethod.Post, $"/api/sources/{source}/run", CsvRow("Nom modifié"));
                Equal(keep, report.GetProperty("lines")[0].GetProperty("objectId").GetString(), "réimport lié par instance");
            }
            var objects = Objects(server);
            Equal(3, objects.GetProperty(keep).GetProperty("ExternalRefs").EnumerateObject().Count());
            True(objects.GetProperty(retire).GetProperty("Archived").GetBoolean(), "ancienne fiche archivée");
            var fields = server.GetJson($"/api/objects/{keep}/origins").GetProperty("fields");
            True(fields.GetArrayLength() >= 2 && fields.EnumerateArray().All(f => f.GetProperty("values").GetArrayLength() == 3), "trois observations par champ");
        });

        Test("Fusion multisource : collisions, autorités, observations et vues d’origine", () =>
        {
            var repo = Imported(out _);
            var keep = repo.Objects["id-srv"];
            var retire = new ArchObject { Id = "id-externe", Source = "parc", Name = keep.Name, TypeKey = keep.TypeKey };
            repo.Objects[retire.Id] = retire;
            keep.ExternalRefs["site"] = "01";
            retire.ExternalRefs["parc"] = "01";
            FieldOrigin Observation(string source) => new()
            {
                Authority = source,
                Values = new() { [source] = new(source, source, "01", "nom", keep.Name, "IT/Hôtes", "v1", DateTime.UtcNow, true, "brut") },
            };
            var a = Observation("site");
            var b = Observation("parc");
            repo.FieldOrigins[keep.Id] = new() { [FieldOrigin.Name] = a };
            repo.FieldOrigins[retire.Id] = new() { [FieldOrigin.Name] = b };
            MergeReview Preview() => IdentityMerge.Review(repo, keep.Id, retire.Id);
            MergeReview Apply(string token) => IdentityMerge.Review(repo, keep.Id, retire.Id, token, "admin",
                impactChoices: new() { ["id-prj1"] = keep.Id });
            True(Preview().Error != null, "autorités différentes");
            b.Authority = null;
            retire.ExternalRefs["site"] = "02";
            True(Preview().Error != null, "deux identifiants pour une instance");
            retire.ExternalRefs.Remove("site");
            repo.Objects["id-cap"].ExternalRefs["parc"] = "01";
            True(Preview().Error != null, "référence attribuée à une troisième fiche");
            repo.Objects["id-cap"].ExternalRefs.Remove("parc");
            var first = new ProjectImpact { ProjectId = "id-prj1", ObjectId = keep.Id, Nature = "Évolution",
                Origin = "vue", DiagramIds = ["vue-1", "vue-2"] };
            repo.Impacts.Add(first);
            repo.Impacts.Add(new ProjectImpact { ProjectId = first.ProjectId, ObjectId = retire.Id,
                Nature = "Retrait", DiagramIds = ["vue-2", "vue-3"], Comment = "Mémoire" });
            var token = Preview().Token!;
            a.Values["site"] = a.Values["site"] with { Version = "v2" };
            True(Apply(token).Error != null && !retire.Archived, "aperçu périmé par la provenance conservée");
            True(Apply(Preview().Token!).Applied, "arbitrage côté fiche conservée");
            var origin = repo.FieldOrigins[keep.Id][FieldOrigin.Name];
            Equal("site", origin.Authority, "autorité conservée");
            Equal(a.Values["site"], origin.Values["site"], "version conservée");
            Equal(b.Values["parc"], origin.Values["parc"], "observation transférée");
            Equal("Évolution", first.Nature, "qualification de la fiche conservée");
            Equal("Mémoire", first.Comment, "commentaire de l’autre fiche");
            Equal("vue-1,vue-2,vue-3", string.Join(",", first.DiagramIds), "union des vues");
            Equal("saisie", first.Origin, "arbitrage explicite");
        });

        Test("Fusion projet : aperçu sans mutation, arbitrages, redirection et projection", () =>
        {
            var repo = Imported(out _);
            var a = repo.Objects["id-srv"];
            var b = new ArchObject { Id = "id-cmdb-mat", Name = a.Name, TypeKey = a.TypeKey, Source = "cmdb" };
            b.ExternalRefs["cmdb"] = "MAT";
            repo.Objects.Add(b.Id, b);
            var impact = new ProjectImpact { ProjectId = "projet", ObjectId = b.Id, Comment = "à migrer" };
            repo.Impacts.Add(impact);
            var edit = new TrajectoryChange { Id = "edit", Op = ChangeOps.Modify, ElementId = b.Id,
                BeforeName = b.Name, NewName = "Serveur cible" };
            var planned = new PlannedRelation { SourceId = b.Id, TargetId = "id-report", TypeKey = new Transcoder(repo.Metamodel).RelationType("Flow", Array.Empty<ArchiProperty>(), "application", "application").TypeKey };
            var link = new TrajectoryChange { Id = "link", Target = "relation", Relation = planned };
            var step = new TrajectoryStep { Id = "step", Name = "Migration", Changes = [edit, link] };
            var scenario = new Scenario { Id = "scn", Name = "Option A", ProjectId = "projet", Steps = [step] };
            repo.Scenarios.Add(scenario.Id, scenario);
            MergeReview Run(string? token = null) => IdentityMerge.Review(repo, a.Id, b.Id, token, "test");
            var snapshot = JsonSerializer.Serialize(repo);
            var preview = Run();
            Equal(3, preview.Projects!.Length, "trois usages");
            Equal(snapshot, JsonSerializer.Serialize(repo), "aperçu sans écriture");
            scenario.Status = ScenarioStatus.Done;
            True(Run(preview.Token).Error != null, "historique protégé");
            scenario.Status = ScenarioStatus.Draft;
            step.Status = "Réalisée";
            True(Run().Error != null, "étape protégée");
            step.Status = "Prévue";
            planned.TargetId = a.Id;
            True(Run().Error != null, "boucle refusée");
            planned.TargetId = "id-report";
            repo.Impacts.Add(new ProjectImpact { ProjectId = "projet", ObjectId = a.Id });
            var pending = Run();
            Equal(1, pending.ImpactConflicts!.Length, "deux impacts à arbitrer");
            True(Run(pending.Token).Error != null && !b.Archived, "aucun choix implicite");
            repo.Impacts.RemoveAt(repo.Impacts.Count - 1);
            edit.NewName = "Serveur migré";
            True(Run(preview.Token).Error != null && !b.Archived, "aperçu périmé");
            True(Run(Run().Token).Applied, "fusion");
            var changes = repo.Scenarios["scn"].Steps.Single().Changes;
            Equal(a.Id, changes[0].ElementId, "modification redirigée");
            Equal(b.Name, changes[0].BeforeName, "état initial conservé");
            Equal(a.Id, changes[1].Relation!.SourceId, "flux redirigé");
            Equal(a.Id, impact.ObjectId, "impact transféré");
            Equal("à migrer", impact.Comment, "commentaire conservé");
            var projection = Projection.Build(repo, "scn", "step");
            Equal("Serveur migré", projection.Repo.Objects[a.Id].Name, "projection de la cible");
            True(projection.Repo.ActiveRelationships.Any(r => r.SourceId == a.Id && r.TargetId == "id-report"), "flux en cible");
        });

        Test("Fusion contrôlée : propriétés, liens, dessin, conflit et rejeu", () =>
        {
            var repo = Imported(out _);
            var a = repo.Objects["id-srv"];
            var b = new ArchObject { Id = "id-cmdb-mat", Name = a.Name, TypeKey = a.TypeKey, Source = "cmdb" };
            b.ExternalRefs["cmdb"] = "MAT";
            b.Set("serie", "123");
            repo.Objects.Add(b.Id, b);
            var rel = repo.Relationships.Values.First(r => r.SourceId == a.Id);
            rel.SourceId = b.Id;
            var node = repo.Diagrams.Values.SelectMany(d => d.AllNodes()).First();
            node.ElementId = b.Id;
            MergeReview Run(string? token = null) => IdentityMerge.Review(repo, a.Id, b.Id, token, "test");
            var review = Run();
            True(review.Token != null, review.Error ?? "aperçu");
            b.Set("serie", "456");
            True(Run(review.Token).Error != null && !b.Archived, "aperçu périmé");
            a.Set("serie", "autre");
            True(Run().Error != null, "conflit");
            a.Properties.RemoveAll(p => p.Key == "serie");
            True(Run(Run().Token).Applied, "fusion");
            True(b.Archived && b.ExternalRefs.Count == 0 && a.ExternalRefs["cmdb"] == "MAT", "source transférée");
            Equal(Validation.Proposed, a.ValidationStatus, "nouvelle validation requise");
            Equal(a.Id, node.ElementId, "vue");
            Equal(a.Id, rel.SourceId, "relation");
            Equal("456", a.Get("serie"), "propriété");
            True(Run(review.Token).Error != null, "rejeu bloqué");
            AeTool.Connectors.ArchimateExchange.Import(new MemoryStream(Encoding.UTF8.GetBytes(Fixtures.Model())), repo);
            Equal("456", repo.Objects[a.Id].Get("serie"), "réimport Archi");
        });

        Test("Qualité des identités : alias, type, archivage et conservation des fiches", () =>
        {
            var repo = Imported(out _);
            var original = repo.Objects["id-srv"];
            var other = new AeTool.Core.ArchObject { Id = "machine", Name = "Hôte 1", TypeKey = original.TypeKey };
            repo.Objects.Add(other.Id, other);
            AeTool.Core.CreationPlan.AddAlias(other, original.Name.ToLowerInvariant(), repo.Metamodel);
            int Matches() => AeTool.Core.IdentityAudit.Find(repo).Count(m => m.Objects.Contains(other));
            Equal(1, Matches(), "même type et alias");
            other.Archived = true;
            Equal(0, Matches(), "archive ignorée");
            other.Archived = false;
            other.TypeKey = repo.Objects["id-itsm"].TypeKey;
            Equal(0, Matches(), "autre type ignoré");
        });

        Test("CMDB puis Archi avec arbitrage et réimport sans doublon", () =>
        {
            using var server = new ApiTests.Server();
            var types = Imported(out _);
            const string path = "/api/sources/cmdb";
            Ok(server, HttpMethod.Put, path, FileProfile(types.Objects["id-srv"].TypeKey, types.Objects["id-itsm"].TypeKey));
            void ReadCsv() => Ok(server, HttpMethod.Post, path + "/run?name=parc.csv",
                "id;nom;categorie;serie\nMAT-01;SRV-APP-01;Serveur;SER-01\n");
            ReadCsv();
            ApplySeen(server, path, JsonSerializer.Serialize(new
            {
                decisions = new[] { new { externalId = "MAT-01", action = "creer" } }
            }));
            var original = Objects(server).EnumerateObject().Single().Name;
            const string import = "/api/import/archimate";
            var xml = Fixtures.Model();
            var review = Ok(server, HttpMethod.Post, import, xml).GetProperty("identityReview");
            Equal(1, Objects(server).EnumerateObject().Count(), "aucune écriture avant arbitrage");
            Ok(server, HttpMethod.Post, import + "/resolve", JsonSerializer.Serialize(new
            {
                content = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml)),
                token = review.GetProperty("token").GetString(),
                choices = new Dictionary<string, string> { ["id-srv"] = original }
            }));
            Ok(server, HttpMethod.Post, import, xml);
            ReadCsv();
            var objects = Objects(server);
            Equal(0, server.GetJson("/api/quality/identities").GetArrayLength(), "aucun doublon après arbitrage");
            Equal(types.Objects.Count, objects.EnumerateObject().Count(), "nombre de fiches");
            Equal("MAT-01", objects.GetProperty(original).GetProperty("ExternalRefs").GetProperty("cmdb").GetString(), "code matériel");
        });

        static void AssertExpired(ApiTests.Server server, string path, string body)
        {
            using var response = server.Client.PostAsync(path + "/export.csv",
                new StringContent(body, Encoding.UTF8, "application/json")).Result;
            Equal(HttpStatusCode.Conflict, response.StatusCode);
            True(response.Headers.CacheControl?.NoStore == true, "refus non conservé");
            True(response.Content.Headers.ContentDisposition == null, "aucun fichier joint");
            using var error = JsonDocument.Parse(response.Content.ReadAsStringAsync().Result);
            Equal("Actualisez l’aperçu avant de télécharger.", error.RootElement.GetProperty("error").GetString());
        }

        static int ExportCount(ApiTests.Server server) =>
            server.GetJson("/api/export/json").GetProperty("Journal").EnumerateArray()
                .Count(entry => entry.GetProperty("Action").GetString() == "Export CSV CMDB");

        Test("CSV-1 : renommer le même objet invalide le fichier sans journaliser de succès", () =>
        {
            using var server = ServerWithModel();
            const string path = "/api/sources/cmdb-test";
            var typeKey = TypeOf(server, "id-srv");
            Ok(server, HttpMethod.Put, path, FileProfile(typeKey, TypeOf(server, "id-itsm")));
            var id = Ok(server, HttpMethod.Post, "/api/objects",
                JsonSerializer.Serialize(new { typeKey, name = "Serveur initial" })).GetProperty("id").GetString();
            string Body(string? token = null) => JsonSerializer.Serialize(new
            {
                mode = "selection", objectIds = new[] { id }, columns = new[] { "@name" }, token
            });
            var preview = Ok(server, HttpMethod.Post, path + "/export-preview", Body());
            Equal("Serveur initial", preview.GetProperty("rows")[0][0].GetString());
            Ok(server, HttpMethod.Put, "/api/objects/" + id, JsonSerializer.Serialize(new { typeKey, name = "Serveur renommé" }));
            True(!string.IsNullOrWhiteSpace(Token(preview)), "jeton avant renommage");
            AssertExpired(server, path, Body(Token(preview)));
            Equal(0, ExportCount(server), "aucun succès pour un aperçu périmé");
            var fresh = Ok(server, HttpMethod.Post, path + "/export-preview", Body());
            Equal("Serveur renommé", fresh.GetProperty("rows")[0][0].GetString());
            var file = Send(server, HttpMethod.Post, path + "/export.csv", Body(Token(fresh)));
            Equal(HttpStatusCode.OK, file.Status);
            True(file.Body.Contains("Serveur renommé") && !file.Body.Contains("Serveur initial"), "valeur actualisée");
            Equal(1, ExportCount(server), "un seul export journalisé");
        });

        Test("S4 CSV : un changement de secret invalide l’aperçu même si les cellules sont identiques", () =>
        {
            using var server = ServerWithModel();
            const string path = "/api/sources/cmdb-test";
            string Profile(string secret) => ProfileJson(TypeOf(server, "id-srv"), "https://cmdb.example", secret);
            string Body(string? token = null) => JsonSerializer.Serialize(new
            {
                mode = "selection", objectIds = new[] { "id-srv" }, columns = new[] { "@name" }, token
            });
            Ok(server, HttpMethod.Put, path, Profile(Secret));
            using var options = server.Client.GetAsync(path + "/export-options").Result;
            True(options.IsSuccessStatusCode && options.Headers.CacheControl?.NoStore == true, "options non conservées");
            using var projected = server.Client.GetAsync(path + "/export-options?etat=s:j").Result;
            True(projected.StatusCode == HttpStatusCode.Forbidden && projected.Headers.CacheControl?.NoStore == true, "options en projection refusées");
            foreach (var route in new[] { "/export-preview", "/export.csv" })
            {
                using var denied = server.Client.PostAsync(path + route + "?etat=s:j", new StringContent(Body(), Encoding.UTF8, "application/json")).Result;
                True(denied.StatusCode == HttpStatusCode.Forbidden && denied.Headers.CacheControl?.NoStore == true, "projection refusée");
            }
            using var first = server.Client.PostAsync(path + "/export-preview", new StringContent(Body(), Encoding.UTF8, "application/json")).Result;
            True(first.IsSuccessStatusCode && first.Headers.CacheControl?.NoStore == true, "aperçu non conservé");
            var token = Token(JsonDocument.Parse(first.Content.ReadAsStringAsync().Result).RootElement);
            Ok(server, HttpMethod.Put, path, Profile(Secret + "-nouveau"));
            True(!string.IsNullOrWhiteSpace(token), "jeton avant remplacement du secret");
            AssertExpired(server, path, Body(token));
            Equal(0, ExportCount(server), "projection et secret modifié sans trace de succès");
            var fresh = Ok(server, HttpMethod.Post, path + "/export-preview", Body());
            using var file = server.Client.PostAsync(path + "/export.csv", new StringContent(Body(Token(fresh)), Encoding.UTF8, "application/json")).Result;
            True(file.IsSuccessStatusCode && file.Headers.CacheControl?.NoStore == true, "CSV non conservé");
            True(!file.Content.ReadAsStringAsync().Result.Contains(Secret), "aucun secret");
            Equal(1, ExportCount(server), "un seul export après renouvellement du secret");
        });

        Test("Export CMDB : colonnes choisies, dédoublonnage, aperçu lié au périmètre", () =>
        {
            using var server = ServerWithModel();
            const string path = "/api/sources/cmdb-test";
            Ok(server, HttpMethod.Put, path, FileProfile(TypeOf(server, "id-srv"), TypeOf(server, "id-itsm")));
            string Body(string id, string? token = null) => JsonSerializer.Serialize(new
            {
                mode = "selection", objectIds = new[] { id, id }, columns = new[] { "@name" }, token
            });
            var preview = Ok(server, HttpMethod.Post, path + "/export-preview", Body("id-srv"));
            Equal(1, preview.GetProperty("total").GetInt32(), "un seul objet");
            var token = preview.GetProperty("token").GetString();
            var file = Send(server, HttpMethod.Post, path + "/export.csv", Body("id-srv", token));
            Equal(HttpStatusCode.OK, file.Status, "téléchargement");
            Equal(AeTool.Core.CsvCell.Line(new[] { "nom" }) + Environment.NewLine +
                AeTool.Core.CsvCell.Line(new[] { "SRV-APP-01" }), file.Body.TrimStart((char)0xfeff).TrimEnd(), "seul le nom");
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Post, path + "/export.csv", Body("id-itsm", token)).Status, "aperçu périmé");
            Equal(HttpStatusCode.BadRequest, Send(server, HttpMethod.Post, path + "/export-preview", Body("absent")).Status, "introuvable");
        });

        Test("CMDB : simulation sans écriture, catégories hiérarchiques et valeurs d’origine", () =>
        {
            using var server = ServerWithModel();
            var node = TypeOf(server, "id-srv");
            var app = TypeOf(server, "id-itsm");
            const string path = "/api/sources/parc";
            Ok(server, HttpMethod.Put, path, FileProfile(node, app));
            var mapping = new
            {
                idField = "id", nameField = "nom", typeField = "categorie",
                types = new[]
                {
                    new { sourceValue = "IT", typeKey = app, descendants = true },
                    new { sourceValue = "IT / Matériel", typeKey = node, descendants = true },
                    new { sourceValue = "IT/Matériel/Logiciel", typeKey = app, descendants = false }
                },
                fields = new[]
                {
                    new { sourceField = "site", propertyKey = "parc.site", transform = "leaf",
                        translations = new[] { new { from = "siège", to = "Central" } } }
                }
            };
            var rows = new[] { "IT/Matériel/Serveur", "IT/Matériel/Logiciel", "IT/Matériels", "ITO" }
                .Select((categorie,i) => new { id = i.ToString(), nom = $"Poste {i}", categorie, site = "Paris/Siège" });
            var sim = Ok(server, HttpMethod.Post, path + "/simulate", JsonSerializer.Serialize(new { mapping, rows }));
            var samples = sim.GetProperty("rows");
            Equal(node, samples[0].GetProperty("typeKey").GetString(), "ancêtre le plus précis");
            Equal(app, samples[1].GetProperty("typeKey").GetString(), "exact");
            Equal(app, samples[2].GetProperty("typeKey").GetString(), "frontière de segment");
            Equal(JsonValueKind.Null, samples[3].GetProperty("typeKey").ValueKind, "pas de préfixe partiel");
            Equal("Central", samples[0].GetProperty("fields")[0].GetProperty("value").GetString());
            Equal("serie", Ok(server, HttpMethod.Get, path).GetProperty("mapping").GetProperty("fields")[0].GetProperty("sourceField").GetString(), "profil initial inchangé");
            Ok(server, HttpMethod.Put, path, JsonSerializer.Serialize(new { label = "Parc", mapping }));
            const string input = "id;nom;categorie;site\n0;Poste 0;IT/Matériel/Serveur;Paris/Siège";
            Ok(server, HttpMethod.Post, path + "/run?name=parc.csv", input);
            var apply = ApplySeen(server, path, "{\"decisions\":[{\"externalId\":\"0\",\"action\":\"creer\"}]}");
            Equal(0, apply.GetProperty("report").GetProperty("lines")[0].GetProperty("differences").GetArrayLength(), "comparaison après transformation");
            var field = server.GetJson("/api/objects/id-parc-0/origins").GetProperty("fields").EnumerateArray()
                .Single(x => x.GetProperty("key").GetString() == "parc.site");
            Equal("Central", field.GetProperty("current").GetString());
            Equal("Paris/Siège", field.GetProperty("values")[0].GetProperty("rawValue").GetString());
            Equal("IT/Matériel/Serveur", field.GetProperty("values")[0].GetProperty("category").GetString());
            var invalid = JsonSerializer.Serialize(new { mapping, rows }).Replace("\"leaf\"", "\"autre\"");
            Equal(HttpStatusCode.BadRequest, Send(server, HttpMethod.Post, path + "/simulate", invalid).Status);
        });

        Test("fichier : profil, aperçu, rapprochement, décisions, objet lié avec propriétés, rejeu sans écart", () =>
        {
            using var server = ServerWithModel();
            var node = TypeOf(server, "id-srv");
            var app = TypeOf(server, "id-itsm");
            Equal("cmdb-test", Ok(server, HttpMethod.Put, "/api/sources/cmdb-test", FileProfile(node, app)).GetProperty("key").GetString(), "profil créé");

            var preview = Ok(server, HttpMethod.Post, "/api/sources/cmdb-test/preview?name=export.csv", Csv);
            Equal("id,nom,categorie,serie", string.Join(",", preview.GetProperty("columns").EnumerateArray().Select(c => c.GetString())), "colonnes");
            Equal(5, preview.GetProperty("rows").GetArrayLength(), "cinq premières lignes");
            Equal(5, preview.GetProperty("rowCount").GetInt32(), "lignes lues");
            Equal(HttpStatusCode.NotFound, Send(server, HttpMethod.Get, "/api/sources/cmdb-test/report").Status, "aucun rapport avant le premier rapprochement");

            var run = Ok(server, HttpMethod.Post, "/api/sources/cmdb-test/run?name=export.csv", Csv);
            var counts = run.GetProperty("counts");
            Equal(2, counts.GetProperty("proposé").GetInt32(), "proposés");
            Equal(1, counts.GetProperty("nouveau").GetInt32(), "nouveaux");
            Equal(1, counts.GetProperty("invalide").GetInt32(), "invalides");
            True(run.GetProperty("issues").EnumerateArray().Any(i => i.GetProperty("code").GetString() == "identifiant-duplique"), "doublon signalé");
            Equal("export.csv", run.GetProperty("sourceName").GetString(), "nom du fichier");

            var apply = ApplySeen(server, "/api/sources/cmdb-test",
                "{\"acceptProposals\":true,\"decisions\":[{\"externalId\":\"3\",\"action\":\"creer\"}]}");
            var result = apply.GetProperty("result");
            Equal(2, result.GetProperty("linked").GetInt32(), "liés");
            Equal(1, result.GetProperty("created").GetInt32(), "créés");
            Equal(2, result.GetProperty("updated").GetInt32(), "mis à jour");
            Equal(3, apply.GetProperty("report").GetProperty("counts").GetProperty("lié").GetInt32(), "rapport recalculé");

            var objects = Objects(server);
            Equal("1", objects.GetProperty("id-srv").GetProperty("ExternalRefs").GetProperty("cmdb-test").GetString(), "lien externe");
            Equal("S-001", objects.GetProperty("id-srv").GetProperty("Properties").EnumerateArray().Single(p => p.GetProperty("Key").GetString() == "cmdb:serie").GetProperty("Value").GetString(), "propriété reprise");
            Equal("Proposé", objects.GetProperty("id-cmdb-test-3").GetProperty("ValidationStatus").GetString(), "objet créé à valider");

            var again = Ok(server, HttpMethod.Post, "/api/sources/cmdb-test/run", Csv);
            Equal(3, again.GetProperty("counts").GetProperty("lié").GetInt32(), "rejeu : lignes liées");
            True(again.GetProperty("lines").EnumerateArray().All(l => l.GetProperty("differences").GetArrayLength() == 0), "rejeu : aucun écart");
            var replay = ApplySeen(server, "/api/sources/cmdb-test", "{\"acceptProposals\":true}").GetProperty("result");
            Equal(0, replay.GetProperty("linked").GetInt32() + replay.GetProperty("created").GetInt32() + replay.GetProperty("updated").GetInt32(), "rejeu : rien à faire");
            Equal(Objects(server).EnumerateObject().Count(), objects.EnumerateObject().Count(), "rejeu : aucun doublon");
            True(Ok(server, HttpMethod.Get, "/api/sources/cmdb-test").GetProperty("lastRunAt").ValueKind == JsonValueKind.String, "date du dernier rapprochement renseignée");
        });

        Test("rapport : filtre par statut et pagination des lignes", () =>
        {
            using var server = ServerWithModel();
            Ok(server, HttpMethod.Put, "/api/sources/cmdb", FileProfile(TypeOf(server, "id-srv"), TypeOf(server, "id-itsm")));
            Ok(server, HttpMethod.Post, "/api/sources/cmdb/run", Csv);
            var filtered = Ok(server, HttpMethod.Get, "/api/sources/cmdb/report?status=proposé");
            Equal(2, filtered.GetProperty("linesTotal").GetInt32(), "lignes du statut");
            var page = Ok(server, HttpMethod.Get, "/api/sources/cmdb/report?skip=1&take=2");
            Equal(2, page.GetProperty("lines").GetArrayLength(), "taille de page");
            Equal(4, page.GetProperty("linesTotal").GetInt32(), "total");
        });

        Test("validation du profil : type inconnu, clé invalide, source inconnue, action inconnue", () =>
        {
            using var server = ServerWithModel();
            var node = TypeOf(server, "id-srv");
            var (status, body) = Send(server, HttpMethod.Put, "/api/sources/cmdb", FileProfile("TypeQuiNExistePas", node));
            Equal(HttpStatusCode.BadRequest, status, "type inconnu");
            True(body.Contains("TypeQuiNExistePas"), "le type fautif est nommé");
            var withoutType = FileProfile("TYPE-ABSENT", node).Replace("\"TYPE-ABSENT\"", "null");
            Equal(HttpStatusCode.BadRequest, Send(server, HttpMethod.Put, "/api/sources/cmdb", withoutType).Status, "nature sans type");
            Equal(HttpStatusCode.BadRequest, Send(server, HttpMethod.Put, "/api/sources/Mauvaise%20Cle", FileProfile(node, node)).Status, "clé invalide");
            Equal(HttpStatusCode.NotFound, Send(server, HttpMethod.Get, "/api/sources/absente").Status, "source inconnue");
            Equal(HttpStatusCode.NotFound, Send(server, HttpMethod.Post, "/api/sources/absente/apply", "{\"reportToken\":\"x\"}").Status, "application sans rapprochement");
            Ok(server, HttpMethod.Put, "/api/sources/cmdb", FileProfile(node, node));
            Equal(HttpStatusCode.BadRequest, Send(server, HttpMethod.Post, "/api/sources/cmdb/apply", "{\"decisions\":[{\"externalId\":\"1\",\"action\":\"supprimer\"}]}").Status, "action inconnue");
            Equal(HttpStatusCode.BadGateway, Send(server, HttpMethod.Post, "/api/sources/cmdb/run", "").Status, "run sans fichier");
            Equal(HttpStatusCode.BadRequest, Send(server, HttpMethod.Post, "/api/sources/cmdb/test").Status, "test d'une source fichier");
        });

        Test("modèles de profils : fichier et API REST", () =>
        {
            using var server = new ApiTests.Server();
            var templates = Ok(server, HttpMethod.Get, "/api/sources/templates");
            Equal("fichier,api", string.Join(",", templates.EnumerateArray().Select(t => t.GetProperty("profile").GetProperty("kind").GetString())), "types");
        });

        Test("secret : chiffré au repos, jamais dans une réponse, inchangé si absent, effacé si vide", () =>
        {
            using var server = ServerWithModel();
            var node = TypeOf(server, "id-srv");
            var body = ProfileJson(node, "https://cmdb.example", Secret);
            var created = Ok(server, HttpMethod.Put, "/api/sources/cmdb-api", body);
            Equal(true, created.GetProperty("hasSecret").GetBoolean(), "secret enregistré");
            var responses = new[]
            {
                created.GetRawText(), Send(server, HttpMethod.Get, "/api/sources").Body, Send(server, HttpMethod.Get, "/api/sources/cmdb-api").Body,
                Send(server, HttpMethod.Get, "/api/sources/templates").Body, Send(server, HttpMethod.Get, "/api/export/json").Body,
                Send(server, HttpMethod.Post, "/api/sources/cmdb-api/test").Body,
            };
            True(responses.All(r => !r.Contains(Secret)), "secret en clair dans une réponse");

            var files = Directory.GetFiles(server.DataDirectory, "*", SearchOption.AllDirectories);
            True(files.Any(f => Path.GetFileName(f) == "sources.json"), "sources.json présent");
            True(files.Any(f => f.Contains($"{Path.DirectorySeparatorChar}cles{Path.DirectorySeparatorChar}")), "clés de chiffrement dans le dossier de données");
            True(files.All(f => !File.ReadAllText(f).Contains(Secret)), "secret en clair dans un fichier du dossier de données");
            True(File.ReadAllText(Path.Combine(server.DataDirectory, "sources.json")).Contains("protectedSecret"), "secret chiffré stocké");

            Ok(server, HttpMethod.Put, "/api/sources/cmdb-api", ProfileJson(node, "https://cmdb.example", null));
            Equal(true, Ok(server, HttpMethod.Get, "/api/sources/cmdb-api").GetProperty("hasSecret").GetBoolean(), "secret absent de la requête : inchangé");
            Ok(server, HttpMethod.Put, "/api/sources/cmdb-api", ProfileJson(node, "https://cmdb.example", ""));
            Equal(false, Ok(server, HttpMethod.Get, "/api/sources/cmdb-api").GetProperty("hasSecret").GetBoolean(), "chaîne vide : effacé");
        });

        Test("SEC-01 point 2 : le secret est lié à l'origine ; origine changée l'efface et le dit, chemin changé ou ressaisie le gardent", () =>
        {
            using var server = ServerWithModel();
            var node = TypeOf(server, "id-srv");
            JsonElement Put(string baseUrl, string? secret) => Ok(server, HttpMethod.Put, "/api/sources/cmdb-api", ProfileJson(node, baseUrl, secret));
            Put("https://cmdb.example", Secret);
            var path = Put("https://cmdb.example/autre-chemin", null);
            True(path.GetProperty("hasSecret").GetBoolean(), "chemin changé : secret gardé");
            True(path.GetProperty("notice").ValueKind == JsonValueKind.Null, "chemin changé : rien à dire");
            foreach (var (other, what) in new[] { ("https://autre.example", "hôte"), ("https://cmdb.example:8443", "port"), ("http://localhost", "schéma") })
            {
                Put("https://cmdb.example", Secret);
                var moved = Put(other, null);
                Equal(false, moved.GetProperty("hasSecret").GetBoolean(), what + " changé : secret effacé");
                Equal(AeTool.Api.Sources.SourceStore.SecretClearedNotice, moved.GetProperty("notice").GetString(), what + " changé : la réponse le dit");
            }
            Put("https://cmdb.example", Secret);
            var retyped = Put("https://autre.example", "nouveau-secret-saisi");
            True(retyped.GetProperty("hasSecret").GetBoolean() && retyped.GetProperty("notice").ValueKind == JsonValueKind.Null, "origine changée avec ressaisie : gardé");
            True(Send(server, HttpMethod.Get, "/api/journal").Body.Contains("secret effacé"), "journalisé");
        });

        Test("SEC-01 point 2 : un secret n'est jamais rendu pour une autre origine que la sienne, même enregistré avant la règle", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "ae-src-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var paths = new AeTool.Api.DataPaths(Path.Combine(dir, "referentiel.json"));
            var protection = Microsoft.AspNetCore.DataProtection.DataProtectionProvider.Create(new DirectoryInfo(Path.Combine(dir, "cles")));
            AeTool.Core.SourceProfile Profile(string url) => new() { Key = "cmdb", Label = "CMDB", Kind = AeTool.Core.SourceProfile.KindApi,
                Connection = new Dictionary<string, string> { ["url"] = url, ["login"] = "svc" } };
            var store = new AeTool.Api.Sources.SourceStore(paths, protection);
            store.Put(Profile("https://cmdb.example/api/items"), "le-secret");
            Equal("le-secret", store.Secret("cmdb"), "même origine");
            True(store.Put(Profile("https://ailleurs.example/api/items"), null), "origine changée : effacé");
            Equal(null, store.Secret("cmdb"), "rien pour la nouvelle origine");
            // Fichier d'avant la règle : secret sans origine, lié à l'origine qu'il sert au chargement.
            store.Put(Profile("https://cmdb.example/api/items"), "le-secret");
            var file = Path.Combine(dir, "sources.json");
            File.WriteAllText(file, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(file), "\"secretOrigin\":\\s*\"[^\"]*\"", "\"secretOrigin\": null"));
            True(File.ReadAllText(file).Contains("\"secretOrigin\": null"), "origine retirée du fichier");
            var reloaded = new AeTool.Api.Sources.SourceStore(paths, protection);
            Equal("le-secret", reloaded.Secret("cmdb"), "ancien secret toujours servi à son origine");
            True(reloaded.Put(Profile("https://ailleurs.example/api/items"), null), "puis effacé si l'origine change");
            try { Directory.Delete(dir, true); } catch (IOException) { }
        });

        Test("secret : adresse http distante refusée à l'enregistrement, réglage inconnu non conservé", () =>
        {
            using var server = ServerWithModel();
            var node = TypeOf(server, "id-srv");
            Equal(HttpStatusCode.BadRequest, Send(server, HttpMethod.Put, "/api/sources/cmdb-api", ProfileJson(node, "http://cmdb.example", "x")).Status, "http distant");
            var extra = ProfileJson(node, "https://cmdb.example", null).Replace("\"login\"", "\"password\":\"" + Secret + "\",\"login\"");
            var saved = Ok(server, HttpMethod.Put, "/api/sources/cmdb-api", extra);
            True(!saved.GetRawText().Contains(Secret) && !File.ReadAllText(Path.Combine(server.DataDirectory, "sources.json")).Contains(Secret), "réglage inconnu ignoré");
        });

        Test("CMDB par l'API REST : test de connexion, rapprochement, identifiants refusés", () =>
        {
            using var fake = new FakeCmdb("svc-ae", "mot-de-passe-cmdb");
            using var server = ServerWithModel(fake.Destination);
            var node = TypeOf(server, "id-srv");
            Ok(server, HttpMethod.Put, "/api/sources/cmdb-api", ProfileJson(node, fake.BaseUrl, "mot-de-passe-cmdb"));

            var test = Ok(server, HttpMethod.Post, "/api/sources/cmdb-api/test");
            Equal(true, test.GetProperty("ok").GetBoolean(), "test : ok");
            Equal(2, test.GetProperty("total").GetInt32(), "test : total annoncé");

            var preview = Ok(server, HttpMethod.Post, "/api/sources/cmdb-api/preview");
            True(preview.GetProperty("columns").EnumerateArray().Any(c => c.GetString() == "LOCATION.LOCATION_PATH"), "colonne aplatie");

            var run = Ok(server, HttpMethod.Post, "/api/sources/cmdb-api/run");
            Equal(1, run.GetProperty("counts").GetProperty("proposé").GetInt32(), "proposé");
            Equal(1, run.GetProperty("counts").GetProperty("nouveau").GetInt32(), "nouveau");
            ApplySeen(server, "/api/sources/cmdb-api", "{\"acceptProposals\":true,\"decisions\":[{\"externalId\":\"502\",\"action\":\"creer\"}]}");
            Equal("Europe/Spain/Madrid", Objects(server).GetProperty("id-srv").GetProperty("Properties").EnumerateArray()
                .Single(p => p.GetProperty("Key").GetString() == "cmdb:localisation").GetProperty("Value").GetString(), "localisation reprise");
            True(fake.OnlyGet, "l'outil n'a émis que des GET");

            Ok(server, HttpMethod.Put, "/api/sources/cmdb-api", ProfileJson(node, fake.BaseUrl, "mauvais"));
            var refused = Ok(server, HttpMethod.Post, "/api/sources/cmdb-api/test");
            Equal(false, refused.GetProperty("ok").GetBoolean(), "mauvais secret : test en échec");
            Equal("Identifiants refusés par la source.", refused.GetProperty("message").GetString(), "message traduit");
            var (status, text) = Send(server, HttpMethod.Post, "/api/sources/cmdb-api/run");
            Equal(HttpStatusCode.BadGateway, status, "run en échec : 502");
            True(text.Contains("Identifiants refusés") && !text.Contains("mauvais"), "message sans secret");
        });

        Test("lecture incomplète ou complétude non établie : le rapport le dit et ne présente pas les disparus comme fiables", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            var node = TypeOf(server, "id-srv");
            const string path = "/api/sources/cmdb-api";
            Ok(server, HttpMethod.Put, path, ProfileJson(node, raw.BaseUrl, "mdp").Replace("\"100\"", "\"2\""));
            JsonElement Read(Func<string, string> reply)
            {
                raw.Reply = reply;
                var report = Ok(server, HttpMethod.Post, path + "/run");
                True(report.GetProperty("truncated").GetBoolean(), "signalée incomplète");
                return report;
            }
            var partial = Read(line => RawSource.Page(line.Contains("offset=") ? "" : RawSource.Two, 5));
            True(partial.GetProperty("notes").EnumerateArray().Any(n => n.GetString()!.StartsWith("Lecture partielle") && n.GetString()!.Contains("disparus")), "note : lecture partielle");
            var capped = Read(_ => RawSource.Page(RawSource.One, null));
            True(capped.GetProperty("notes").EnumerateArray().Any(n => n.GetString()!.Contains("disparus")), "page courte répétée : disparus non fiables");
            var unproven = Read(_ => RawSource.Page(RawSource.Two, null));
            True(unproven.GetProperty("notes").EnumerateArray().Any(n => n.GetString()!.StartsWith("Rien n'établit") && n.GetString()!.Contains("disparus")), "note : complétude non établie");
            True(!unproven.GetProperty("notes").EnumerateArray().Any(n => n.GetString()!.StartsWith("Lecture partielle")), "une seule note");
            // Quatre lignes annoncées et reçues, dont la 502 deux fois : il en manque une.
            var overlap = Read(line => RawSource.Page(line.Contains("offset=4") ? "" : line.Contains("offset=2") ? RawSource.Two.Replace("501", "503") : RawSource.Two, 4));
            True(overlap.GetProperty("notes").EnumerateArray().Any(n => n.GetString()!.StartsWith("Rien n'établit")), "note : pages qui se chevauchent");
        });

        Test("comparaison planifiée : activation explicite et désactivation si le compte change", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string path = "/api/sources/test-plan";
            var profile = ProfileJson(TypeOf(server, "id-srv"), raw.BaseUrl, "mdp");
            Ok(server, HttpMethod.Put, path, profile);
            Equal(HttpStatusCode.BadRequest, Send(server, HttpMethod.Post, path + "/schedule", """{"cadence":"daily"}""").Status);
            Ok(server, HttpMethod.Post, path + "/schedule", """{"cadence":"weekly","dedicated":true}""");
            Ok(server, HttpMethod.Put, path, profile.Replace("svc-ae", "autre"));
            Equal("disabled", server.GetJson(path + "/schedule").GetProperty("cadence").GetString());
        });

        Test("comparaison planifiée : une réponse tardive ne remplace jamais une lecture manuelle", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string key = "test-plan";
            const string path = "/api/sources/" + key;
            ScheduleSource(server, key, raw.BaseUrl);
            using var asked = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            raw.Reply = _ => { asked.Set(); release.Wait(20_000); return RawSource.Page(RawSource.One, 1); };
            var job = Task.Run(() => RunScheduled(server, key));
            string? token;
            try
            {
                True(asked.Wait(20_000), "lecture en arrière-plan lancée");
                raw.Reply = _ => RawSource.Page(RawSource.Two, 2);
                token = Token(Ok(server, HttpMethod.Post, path + "/run"));
            }
            finally { release.Set(); }
            job.GetAwaiter().GetResult();
            Equal(token, Token(server.GetJson(path + "/report")), "rapport manuel conservé");
        });

        Test("comparaison planifiée : la réponse du profil remplacé ne crée aucun rapport", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string key = "test-plan";
            const string path = "/api/sources/" + key;
            ScheduleSource(server, key, raw.BaseUrl);
            using var asked = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            raw.Reply = _ => { asked.Set(); release.Wait(20_000); return RawSource.Page(RawSource.One, 1); };
            var job = Task.Run(() => RunScheduled(server, key));
            try
            {
                True(asked.Wait(20_000), "lecture planifiée lancée");
                var connection = JsonDocument.Parse(ProfileJson("projet", raw.BaseUrl + "/autre", null)).RootElement.GetProperty("connection");
                Ok(server, HttpMethod.Put, path, JsonSerializer.Serialize(new { label = "CMDB par API", connection }));
            }
            finally { release.Set(); }
            job.GetAwaiter().GetResult();
            Equal(HttpStatusCode.NotFound, Send(server, HttpMethod.Get, path + "/report").Status, "lecture périmée écartée");
            RunScheduled(server, key);
            True(Token(server.GetJson(path + "/report")) is { Length: > 0 }, "nouvelle lecture disponible");
        });

        Test("comparaison planifiée : expiration à 90 jours sans supprimer les rapports manuels", () =>
        {
            using var server = ServerWithModel();
            var runs = server.Services.GetRequiredService<SourceRuns>();
            runs.Put("recent", new SavedRun { ConfirmedAt = DateTimeOffset.UtcNow.AddDays(-89) });
            runs.Put("ancien", new SavedRun { ConfirmedAt = DateTimeOffset.UtcNow.AddDays(-90) });
            runs.Put("manuel", new SavedRun());
            var reopened = new SourceRuns(server.Services.GetRequiredService<AeTool.Api.DataPaths>());
            True(reopened.Get("ancien") == null, "rapport expiré");
            True(!File.Exists(Path.Combine(server.DataDirectory, "rapprochement-ancien.json")), "copie effacée");
            True(reopened.Get("recent") != null && reopened.Get("manuel") != null, "autres rapports conservés");
        });

        Test("2d : une lecture en échec, une source vide et une comparaison sans écart se distinguent", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string key = "source-etats";
            const string path = "/api/sources/" + key;
            ScheduleSource(server, key, raw.BaseUrl);
            raw.Reply = _ => RawSource.Page(RawSource.One, 1);
            var reportToken = Token(Ok(server, HttpMethod.Post, path + "/run"));
            Ok(server, HttpMethod.Post, path + "/apply", JsonSerializer.Serialize(new { reportToken, acceptProposals = true }));
            void Check(string expected)
            {
                RunScheduled(server, key);
                Equal(expected, server.GetJson(path + "/schedule").GetProperty("message").GetString(), "état de la source");
            }
            Check("Aucun écart");
            raw.Reply = _ => RawSource.Page("", 0);
            Check("Source vide, à vérifier");
            raw.Reply = _ => "HTTP/1.1 503 Service Unavailable\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
            Check("Échec de lecture");
        });

        Test("comparaison planifiée : les rapports valables restent et le référentiel est conservé", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string key = "cmdb-planifie";
            const string path = "/api/sources/" + key;
            ScheduleSource(server, key, raw.BaseUrl);
            var active = server.GetJson("/api/sources/schedules/active").EnumerateArray().Single();
            Equal(key, active.GetProperty("key").GetString(), "source planifiée");
            Equal("daily", active.GetProperty("cadence").GetString(), "cadence quotidienne");

            var initial = Ok(server, HttpMethod.Post, path + "/run");
            var token = Token(initial);
            True(token is { Length: > 0 }, "rapport initial identifié");
            var repositoryPath = Path.Combine(server.DataDirectory, "referentiel.json");
            var repository = File.ReadAllText(repositoryPath);

            foreach (var (reply, message) in new (Func<string, string>, string)[]
            {
                (_ => RawSource.Page(RawSource.Two, 2), "Rapport inchangé"),
                (_ => RawSource.Page("", 0), "Source vide, à vérifier"),
                (request => RawSource.Page(request.Contains("offset=") ? "" : RawSource.One, 2), "Lecture incomplète, à vérifier"),
            })
            {
                raw.Reply = reply;
                RunScheduled(server, key);
                Equal(message, server.GetJson(path + "/schedule").GetProperty("message").GetString(), "état du passage");
                Equal(token, Token(server.GetJson(path + "/report")), "rapport conservé après le passage");
                Equal(repository, File.ReadAllText(repositoryPath), "référentiel conservé après le passage");
            }

            raw.Reply = _ => RawSource.Page(RawSource.Two.Replace("SN502", "SN502-MODIFIÉ"), 2);
            RunScheduled(server, key);
            Equal("Nouveau rapport à consulter", server.GetJson(path + "/schedule").GetProperty("message").GetString(), "nouveau rapport annoncé");
            True(Token(server.GetJson(path + "/report")) is { Length: > 0 } next && next != token, "le rapport modifié reçoit un nouvel identifiant");
            Equal(repository, File.ReadAllText(repositoryPath), "la comparaison n'applique aucun écart");
        });

        Test("comparaison planifiée : un 403 suspend les deux sources du compte jusqu'à la reprise explicite", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string first = "cmdb-a";
            const string second = "cmdb-b";
            ScheduleSource(server, first, raw.BaseUrl);
            ScheduleSource(server, second, raw.BaseUrl + "/autre-ressource");
            var calls = 0;
            raw.Reply = _ =>
            {
                Interlocked.Increment(ref calls);
                return "HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
            };

            RunScheduled(server, first, second);
            Equal(1, Volatile.Read(ref calls), "le refus suspend aussi la deuxième lecture du compte");
            Equal("Accès refusé", server.GetJson($"/api/sources/{first}/schedule").GetProperty("message").GetString(), "motif du premier arrêt");
            var suspended = server.GetJson("/api/sources/schedules/active").EnumerateArray().ToArray();
            Equal(2, suspended.Length, "deux sources planifiées");
            True(suspended.All(s => s.GetProperty("suspended").GetBoolean()), "suspension du compte");

            raw.Reply = _ =>
            {
                Interlocked.Increment(ref calls);
                return RawSource.Page(RawSource.Two, 2);
            };
            RunScheduled(server, first, second);
            Equal(1, Volatile.Read(ref calls), "aucun nouvel appel tant que le compte est suspendu");
            Ok(server, HttpMethod.Post, $"/api/sources/{second}/schedule", """{"cadence":"daily","dedicated":true,"resume":true}""");
            RunScheduled(server, first, second);
            Equal(3, Volatile.Read(ref calls), "les deux sources sont lues après la reprise");
            foreach (var key in new[] { first, second })
            {
                Equal(false, server.GetJson($"/api/sources/{key}/schedule").GetProperty("suspended").GetBoolean(), "suspension levée");
                True(Token(server.GetJson($"/api/sources/{key}/report")) is { Length: > 0 }, "rapport produit après la reprise");
            }
        });

        Test("réponse interrompue : 502 sans détail, rapport précédent gardé ; « Tout importer » marque la source bloquée et rend son compte rendu", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string path = "/api/sources/cmdb-api";
            Ok(server, HttpMethod.Put, path, ProfileJson(TypeOf(server, "id-srv"), raw.BaseUrl, "mdp"));
            Ok(server, HttpMethod.Post, path + "/run");
            var before = Send(server, HttpMethod.Get, path + "/report").Body;
            foreach (var (what, reply) in new[]
            {
                ("flux interrompu", RawSource.Page(RawSource.Two, 2, missing: 60)),
                ("total booléen", RawSource.Page(RawSource.Two, 2).Replace("\"total_record_count\": 2", "\"total_record_count\": true").Replace("Content-Length: ", "X-Longueur: ")),
            })
            {
                raw.Reply = _ => reply;
                foreach (var route in new[] { "/run", "/preview" })
                {
                    var (status, text) = Send(server, HttpMethod.Post, path + route);
                    Equal(HttpStatusCode.BadGateway, status, what + " " + route);
                    True(JsonDocument.Parse(text).RootElement.GetProperty("error").GetString()!.Contains("source") && !text.Contains("Exception") && !text.Contains("bytes"), text);
                }
                Equal(before, Send(server, HttpMethod.Get, path + "/report").Body, what + " : rapport précédent gardé");
                Equal(HttpStatusCode.NoContent, Send(server, HttpMethod.Put, "/api/import/tout/sources",
                    "[{\"nature\":\"source\",\"path\":\"\",\"included\":true,\"sourceKey\":\"cmdb-api\"}]").Status, "liste de Tout importer");
                var run = Ok(server, HttpMethod.Post, "/api/import/tout");
                Equal("bloqué", run.GetProperty("sections")[0].GetProperty("status").GetString(), what + " : source bloquée");
                True(!run.GetRawText().Contains("Exception"), "compte rendu sans détail technique");
            }
        });

        Test("application : elle porte sur le rapport vu, sinon 409 et rien n'est écrit ; sans identifiant du rapport, 400", () =>
        {
            using var server = ServerWithModel();
            const string path = "/api/sources/cmdb";
            Ok(server, HttpMethod.Put, path, FileProfile(TypeOf(server, "id-srv"), TypeOf(server, "id-itsm")));
            string Body(string? token) => JsonSerializer.Serialize(new { acceptProposals = true, reportToken = token });
            Ok(server, HttpMethod.Post, path + "/run?name=vu.csv", "id;nom;categorie;serie\n1;SRV-APP-01;Serveur;S-001\n");
            var seen = Token(Ok(server, HttpMethod.Get, path + "/report?status=lié"));
            // Un autre utilisateur relit la source : une proposition de plus, jamais affichée au premier.
            var other = Ok(server, HttpMethod.Post, path + "/run?name=autre.csv", Csv);
            var before = Objects(server).GetRawText();
            var (status, text) = Send(server, HttpMethod.Post, path + "/apply", Body(seen));
            Equal(HttpStatusCode.Conflict, status, "rapport remplacé");
            True(seen is { Length: > 0 } && seen != Token(other), "chaque rapport a son identifiant");
            Equal(AeTool.Api.Sources.SourceService.ReportChanged, JsonDocument.Parse(text).RootElement.GetProperty("error").GetString(), "message");
            foreach (var body in new[] { Body(null), Body(""), "{\"acceptProposals\":true}" })
                Equal(HttpStatusCode.BadRequest, Send(server, HttpMethod.Post, path + "/apply", body).Status, "sans identifiant : " + body);
            Equal(before, Objects(server).GetRawText(), "rien n'est écrit");
            var applied = Ok(server, HttpMethod.Post, path + "/apply", Body(Token(other)));
            Equal(2, applied.GetProperty("result").GetProperty("linked").GetInt32(), "rapport vu : appliqué");
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Post, path + "/apply", Body(Token(other))).Status, "rejeu de l'ancien rapport");
            Ok(server, HttpMethod.Post, path + "/apply", Body(Token(applied.GetProperty("report"))));
        });

        Test("source remplacée à mappage constant : aucun projet de l’ancien rapport ne peut être créé", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string path = "/api/sources/projets";
            var project = TypeOf(server, "id-prj1");
            var profile = ProfileJson(project, raw.BaseUrl, Secret);
            Ok(server, HttpMethod.Put, path, profile);
            raw.Reply = _ => RawSource.Page(RawSource.One.Replace("SRV-APP-01", "Projet A"), 1);
            var report = Ok(server, HttpMethod.Post, path + "/run");
            var seen = Token(report);
            True(!report.TryGetProperty("profileRevision", out _), "révision interne");
            Ok(server, HttpMethod.Put, path, ProfileJson(project, raw.BaseUrl, null));
            Equal(seen, Token(server.GetJson(path + "/report")), "profil identique, jeton conservé");
            var before = Objects(server).GetRawText();
            string Create(string? token) => JsonSerializer.Serialize(new
            {
                reportToken = token, decisions = new[] { new { externalId = "501", action = "creer" } },
            });
            var changed = Ok(server, HttpMethod.Put, path, ProfileJson(project, raw.BaseUrl + "/autre", null));
            True(changed.GetProperty("hasSecret").GetBoolean(), "secret conservé à origine constante");
            True(!changed.GetProperty("hasReport").GetBoolean(), "rapport retiré au changement de chemin");
            Equal(HttpStatusCode.NotFound, Send(server, HttpMethod.Get, path + "/report").Status);
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Post, path + "/apply", Create(seen)).Status);
            Equal(before, Objects(server).GetRawText(), "aucun projet créé");
            raw.Reply = _ => RawSource.Page(RawSource.One.Replace("SRV-APP-01", "Projet B"), 1);
            var current = Token(Ok(server, HttpMethod.Post, path + "/run"));
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Post, path + "/apply", Create(seen)).Status);
            Ok(server, HttpMethod.Post, path + "/apply", Create(current));
            var names = Objects(server).EnumerateObject().Select(o => o.Value.GetProperty("Name").GetString()).ToList();
            True(names.Contains("Projet B") && !names.Contains("Projet A"), "seul le projet relu est créé");
        });

        Test("lecture en vol : remplacer le secret écarte la réponse tardive sans écraser le nouveau rapport", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string path = "/api/sources/cmdb-api";
            var type = TypeOf(server, "id-srv");
            Ok(server, HttpMethod.Put, path, ProfileJson(type, raw.BaseUrl, Secret));
            using var asked = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            raw.Reply = _ => { asked.Set(); release.Wait(20_000); return RawSource.Page(RawSource.One, 1); };
            var late = Task.Run(() => Send(server, HttpMethod.Post, path + "/run"));
            string? current;
            try
            {
                True(asked.Wait(20_000), "lecture A lancée");
                Ok(server, HttpMethod.Put, path, ProfileJson(type, raw.BaseUrl, "autre-secret-fictif"));
                raw.Reply = _ => RawSource.Page(RawSource.Two, 2);
                current = Token(Ok(server, HttpMethod.Post, path + "/run"));
            }
            finally { release.Set(); }
            Equal(HttpStatusCode.Conflict, late.GetAwaiter().GetResult().Status, "lecture A refusée");
            Equal(current, Token(server.GetJson(path + "/report")), "rapport B conservé");
        });

        Test("comptage des postes : un changement de champ pivot en vol empêche toute écriture", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string path = "/api/sources/cmdb-api";
            Ok(server, HttpMethod.Put, path, ProfileJson(TypeOf(server, "id-srv"), raw.BaseUrl, Secret));
            void Pivot(string field) => Ok(server, HttpMethod.Put, path, JsonSerializer.Serialize(new
            {
                label = "CMDB par API", workstations = new { pivotField = field },
            }));
            Pivot("SERIAL_NUMBER");
            var token = Token(Ok(server, HttpMethod.Post, path + "/run"));
            var before = server.GetJson("/api/postes").GetRawText();
            using var asked = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            raw.Reply = _ => { asked.Set(); release.Wait(20_000); return RawSource.Page(RawSource.One, 1); };
            var late = Task.Run(() => Send(server, HttpMethod.Post, path + "/postes"));
            try
            {
                True(asked.Wait(20_000), "comptage lancé");
                Pivot("NETWORK_IDENTIFIER");
            }
            finally { release.Set(); }
            Equal(HttpStatusCode.Conflict, late.GetAwaiter().GetResult().Status, "comptage refusé");
            Equal(before, server.GetJson("/api/postes").GetRawText(), "comptage inchangé");
            Equal(token, Token(server.GetJson(path + "/report")), "rapport de rapprochement inchangé");
        });

        Test("redémarrage : un rapport sans révision vérifiable exige une nouvelle lecture", () =>
        {
            using var first = ServerWithModel();
            const string path = "/api/sources/cmdb";
            Ok(first, HttpMethod.Put, path, FileProfile(TypeOf(first, "id-srv"), TypeOf(first, "id-itsm")));
            var seen = Token(Ok(first, HttpMethod.Post, path + "/run?name=parc.csv", Csv));
            var file = Path.Combine(first.DataDirectory, "rapprochement-cmdb.json");
            var legacy = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            // Simuler une interruption après remplacement du profil, avant le retrait de l'ancien rapport.
            Ok(first, HttpMethod.Put, path, """{"label":"Autre source"}""");
            File.WriteAllText(file, legacy.ToJsonString());
            using (var restarted = new ApiTests.Server("--DataPath", Path.Combine(first.DataDirectory, "referentiel.json")))
            {
                Equal(HttpStatusCode.NotFound, Send(restarted, HttpMethod.Get, path + "/report").Status);
                Equal(HttpStatusCode.Conflict, Send(restarted, HttpMethod.Post, path + "/apply",
                    JsonSerializer.Serialize(new { reportToken = seen, acceptProposals = true })).Status);
            }
            True(legacy.Remove("profileRevision"), "révision enregistrée");
            File.WriteAllText(file, legacy.ToJsonString());
            using var second = new ApiTests.Server("--DataPath", Path.Combine(first.DataDirectory, "referentiel.json"));
            True(!second.GetJson(path).GetProperty("hasReport").GetBoolean(), "ancien rapport masqué");
            Equal(HttpStatusCode.NotFound, Send(second, HttpMethod.Get, path + "/report").Status);
            var request = JsonSerializer.Serialize(new { reportToken = seen, acceptProposals = true });
            Equal(HttpStatusCode.Conflict, Send(second, HttpMethod.Post, path + "/apply", request).Status);
            Ok(second, HttpMethod.Post, path + "/run?name=parc.csv", Csv);
            True(second.GetJson(path).GetProperty("hasReport").GetBoolean(), "nouvelle lecture disponible");
        });

        Test("lecture et application croisées : l'application n'attend pas la source, la lecture tient compte des décisions prises entre-temps", () =>
        {
            using var raw = new RawSource();
            using var server = ServerWithModel(raw.Destination);
            const string path = "/api/sources/cmdb-api";
            Ok(server, HttpMethod.Put, path, ProfileJson(TypeOf(server, "id-srv"), raw.BaseUrl, "mdp"));
            var first = Ok(server, HttpMethod.Post, path + "/run");
            using var asked = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            raw.Reply = _ => { asked.Set(); release.Wait(20_000); return RawSource.Page(RawSource.Two, 2); };
            var reading = Task.Run(() => Ok(server, HttpMethod.Post, path + "/run"));
            string? between;
            try
            {
                True(asked.Wait(20_000), "la source est appelée");
                var applying = Task.Run(() => Ok(server, HttpMethod.Post, path + "/apply", JsonSerializer.Serialize(new
                {
                    reportToken = Token(first), decisions = new[] { new { externalId = "502", action = "ignorer" } },
                })));
                True(applying.Wait(10_000), "l'application n'attend pas la lecture en cours");
                between = Token(applying.Result.GetProperty("report"));
            }
            finally { release.Set(); }
            var last = reading.GetAwaiter().GetResult();
            Equal("ignoré", last.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("externalId").GetString() == "502").GetProperty("status").GetString(), "décision prise pendant la lecture");
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Post, path + "/apply", JsonSerializer.Serialize(new { reportToken = between, acceptProposals = true })).Status, "la lecture achevée a remplacé le rapport");
        });

        Test("reprise après redémarrage : profils, secret et dernier rapport relus depuis le dossier de données", () =>
        {
            using var fake = new FakeCmdb("svc-ae", "mot-de-passe-cmdb");
            using var first = ServerWithModel(fake.Destination);
            var node = TypeOf(first, "id-srv");
            Ok(first, HttpMethod.Put, "/api/sources/cmdb-api", ProfileJson(node, fake.BaseUrl, "mot-de-passe-cmdb"));
            Ok(first, HttpMethod.Post, "/api/sources/cmdb-api/run");
            Ok(first, HttpMethod.Put, "/api/sources/cmdb", FileProfile(node, TypeOf(first, "id-itsm")));
            var seen = Token(Ok(first, HttpMethod.Post, "/api/sources/cmdb/run", Csv));

            using var second = new ApiTests.Server("--DataPath", Path.Combine(first.DataDirectory, "referentiel.json"),
                "--" + AeTool.Connectors.SourceDestinations.ConfigKey + "=" + fake.Destination);
            Equal(2, Ok(second, HttpMethod.Get, "/api/sources").GetArrayLength(), "profils relus");
            Equal(2, Ok(second, HttpMethod.Get, "/api/sources/cmdb/report").GetProperty("counts").GetProperty("proposé").GetInt32(), "rapport relu");
            Equal(seen, Token(second.GetJson("/api/sources/cmdb/report")), "même identifiant de rapport");
            Equal(2, ApplySeen(second, "/api/sources/cmdb", "{\"acceptProposals\":true}").GetProperty("result").GetProperty("linked").GetInt32(), "décisions appliquées après redémarrage");
            Equal(true, Ok(second, HttpMethod.Post, "/api/sources/cmdb-api/test").GetProperty("ok").GetBoolean(), "secret déchiffré par le nouveau processus");
        });

        Test("rapport lié au profil mais sans jeton : identifiant stable à chaque redémarrage et application possible", () =>
        {
            using var first = ServerWithModel();
            foreach (var key in new[] { "cmdb", "parc" })
            {
                Ok(first, HttpMethod.Put, "/api/sources/" + key, FileProfile(TypeOf(first, "id-srv"), TypeOf(first, "id-itsm")));
                Ok(first, HttpMethod.Post, $"/api/sources/{key}/run", Csv);
                var saved = Path.Combine(first.DataDirectory, $"rapprochement-{key}.json");
                var legacy = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(saved))!.AsObject();
                True(legacy.Remove("token"), "identifiant enregistré");
                File.WriteAllText(saved, legacy.ToJsonString());
            }
            var file = Path.Combine(first.DataDirectory, "rapprochement-cmdb.json");
            var before = File.ReadAllBytes(file);
            ApiTests.Server Restart() => new("--DataPath", Path.Combine(first.DataDirectory, "referentiel.json"));
            string? seen;
            using (var second = Restart())
            {
                seen = Token(second.GetJson("/api/sources/cmdb/report"));
                True(seen is { Length: > 0 } && seen != Token(second.GetJson("/api/sources/parc/report")), "un identifiant par rapport");
            }
            using var third = Restart();
            Equal(seen, Token(third.GetJson("/api/sources/cmdb/report")), "même identifiant après redémarrage");
            True(before.SequenceEqual(File.ReadAllBytes(file)), "aucune écriture à la lecture");
            var applied = Ok(third, HttpMethod.Post, "/api/sources/cmdb/apply", JsonSerializer.Serialize(new { reportToken = seen, acceptProposals = true }));
            Equal(2, applied.GetProperty("result").GetProperty("linked").GetInt32(), "rapport vu avant le redémarrage : appliqué");
            True(Token(applied.GetProperty("report")) is { Length: > 0 } next && next != seen, "nouveau rapport, nouvel identifiant");
        });

        Test("SEC-01 point 1 : hôte hors des destinations permises refusé à l'enregistrement, et à l'appel quand la liste a rétréci", () =>
        {
            using var fake = new FakeCmdb("svc-ae", "mot-de-passe-cmdb");
            using var first = ServerWithModel(fake.Destination);
            var node = TypeOf(first, "id-srv");
            foreach (var url in new[] { "https://pas-listee.example", "https://cmdb.example:9443", "https://169.254.169.254", "https://127.0.0.1" })
            {
                var (status, text) = Send(first, HttpMethod.Put, "/api/sources/hors-liste", ProfileJson(node, url, "x"));
                Equal(HttpStatusCode.BadRequest, status, url + " refusé à l'enregistrement");
                True(text.Contains(AeTool.Connectors.SourceDestinations.Refused), url + " : message S5");
            }
            True(Send(first, HttpMethod.Put, "/api/sources/casse", ProfileJson(node, "https://CMDB.Example", "x")).Status == HttpStatusCode.OK, "casse normalisée");
            Ok(first, HttpMethod.Put, "/api/sources/cmdb-api", ProfileJson(node, fake.BaseUrl, "mot-de-passe-cmdb"));
            Equal(true, Ok(first, HttpMethod.Post, "/api/sources/cmdb-api/test").GetProperty("ok").GetBoolean(), "listé : joint");
            // Même dossier de données, configuration rétrécie : la source enregistrée est refusée à l'appel.
            var callsBefore = fake.Calls;
            using var second = new ApiTests.Server("--DataPath", Path.Combine(first.DataDirectory, "referentiel.json"));
            var refused = Ok(second, HttpMethod.Post, "/api/sources/cmdb-api/test");
            Equal(false, refused.GetProperty("ok").GetBoolean(), "liste vide : fermé");
            Equal(AeTool.Connectors.SourceDestinations.Refused, refused.GetProperty("message").GetString(), "message S5 à l'appel");
            Equal(HttpStatusCode.BadGateway, Send(second, HttpMethod.Post, "/api/sources/cmdb-api/run").Status, "rapprochement refusé");
            Equal(callsBefore, fake.Calls, "aucun appel parti vers la source refusée");
        });

        Test("suppression d'un profil : le profil et son rapport disparaissent, les liens posés restent", () =>
        {
            using var server = ServerWithModel();
            Ok(server, HttpMethod.Put, "/api/sources/cmdb", FileProfile(TypeOf(server, "id-srv"), TypeOf(server, "id-itsm")));
            Ok(server, HttpMethod.Post, "/api/sources/cmdb/run", Csv);
            ApplySeen(server, "/api/sources/cmdb", "{\"acceptProposals\":true}");
            Equal(HttpStatusCode.NoContent, Send(server, HttpMethod.Delete, "/api/sources/cmdb").Status, "suppression");
            Equal(HttpStatusCode.NotFound, Send(server, HttpMethod.Get, "/api/sources/cmdb").Status, "profil retiré");
            Equal(HttpStatusCode.NotFound, Send(server, HttpMethod.Get, "/api/sources/cmdb/report").Status, "rapport retiré");
            Equal("1", Objects(server).GetProperty("id-srv").GetProperty("ExternalRefs").GetProperty("cmdb").GetString(), "lien conservé");
            Equal(HttpStatusCode.NotFound, Send(server, HttpMethod.Delete, "/api/sources/cmdb").Status, "suppression répétée");
        });
    }

    private static string ProfileJson(string nodeType, string baseUrl, string? secret) => JsonSerializer.Serialize(new Dictionary<string, object?>
    {
        ["label"] = "CMDB par API", ["kind"] = "api", ["sourceIsMaster"] = false,
        ["connection"] = new Dictionary<string, string> { ["url"] = baseUrl + "/api/v1/demo/configuration-items", ["login"] = "svc-ae", ["authMode"] = "basic", ["pageSize"] = "100",
            ["pageSizeParam"] = "max_rows", ["itemsField"] = "records", ["totalField"] = "total_record_count", ["nextField"] = "@next", ["idField"] = "HREF" },
        ["mapping"] = new
        {
            idField = "@id", nameField = "NETWORK_IDENTIFIER", defaultTypeKey = nodeType,
            fields = new[]
            {
                new { sourceField = "SERIAL_NUMBER", propertyKey = "cmdb:numero-serie", label = "Numéro de série" },
                new { sourceField = "LOCATION.LOCATION_PATH", propertyKey = "cmdb:localisation", label = "Localisation" },
            },
        },
        ["secret"] = secret,
    }.Where(p => p.Key != "secret" || p.Value is not null).ToDictionary(p => p.Key, p => p.Value));

    /// <summary>Source locale qui rend une réponse HTTP brute, choisie d'après la requête : flux interrompu, lecture retenue.</summary>
    internal sealed class RawSource : IDisposable
    {
        private static string Record(int id, string name) => $$"""{ "HREF": "x/{{id}}", "NETWORK_IDENTIFIER": "{{name}}", "SERIAL_NUMBER": "SN{{id}}" }""";
        public static readonly string One = Record(501, "SRV-APP-01");
        public static readonly string Two = One + "," + Record(502, "SRV-EV-NOUVEAU");
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        /// <summary>Première ligne de la requête → réponse complète.</summary>
        public volatile Func<string, string> Reply = _ => Page(Two, 2);
        public string Destination { get; }
        public string BaseUrl => "http://" + Destination;

        public RawSource()
        {
            _listener.Start();
            Destination = $"localhost:{((IPEndPoint)_listener.LocalEndpoint).Port}";
            _ = Task.Run(async () =>
            {
                try { while (true) { var client = await _listener.AcceptTcpClientAsync(); _ = Task.Run(() => Serve(client)); } }
                catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException) { }
            });
        }

        private void Serve(TcpClient client)
        {
            using (client)
            {
                using var reader = new StreamReader(client.GetStream(), Encoding.ASCII, leaveOpen: true);
                var request = reader.ReadLine() ?? "";
                while (reader.ReadLine() is { Length: > 0 }) { }
                client.GetStream().Write(Encoding.UTF8.GetBytes(Reply(request)));
            }
        }

        /// <summary>Page JSON ; <paramref name="missing"/> octets annoncés n'arrivent jamais.</summary>
        public static string Page(string records, int? total, int missing = 0)
        {
            var body = "{ " + (total is null ? "" : $"\"total_record_count\": {total}, ") + $"\"records\": [ {records} ] }}";
            return $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body) + missing}\r\nConnection: close\r\n\r\n{body}";
        }

        public void Dispose() => _listener.Stop();
    }

    /// <summary>Fausse CMDB locale (HttpListener) : vérifie l'authentification Basic et sert deux éléments de configuration.</summary>
    private sealed class FakeCmdb : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly string _expected;
        private volatile bool _onlyGet = true;
        public string BaseUrl { get; }
        /// <summary>Entrée de Sources:Destinations qui permet ce faux CMDB.</summary>
        public string Destination { get; }
        public bool OnlyGet => _onlyGet;
        private int _calls;
        /// <summary>Requêtes reçues.</summary>
        public int Calls => _calls;

        public FakeCmdb(string login, string password)
        {
            _expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{login}:{password}"));
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            BaseUrl = $"http://localhost:{port}";
            Destination = $"localhost:{port}";
            _listener.Prefixes.Add(BaseUrl + "/");
            _listener.Start();
            _ = Task.Run(Serve);
        }

        private async Task Serve()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
                Interlocked.Increment(ref _calls);
                if (context.Request.HttpMethod != "GET") _onlyGet = false;
                var ok = context.Request.Headers["Authorization"] == _expected;
                var path = context.Request.Url!.AbsolutePath;
                var (status, body) = !ok ? (401, "{}") : path == "/api/v1/demo/configuration-items" ? (200, Page(context.Request.QueryString["max_rows"] == "1")) : (404, "{}");
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.StatusCode = status;
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        }

        private string Page(bool single)
        {
            string Record(int id, string name, string path) => $$"""{ "HREF": "{{BaseUrl}}/api/v1/demo/configuration-items/{{id}}", "NETWORK_IDENTIFIER": "{{name}}", "SERIAL_NUMBER": "SN{{id}}", "LOCATION": { "HREF": "{{BaseUrl}}/api/v1/demo/locations/1", "LOCATION_PATH": "{{path}}" } }""";
            var records = single ? Record(501, "SRV-APP-01", "Europe/Spain/Madrid") : Record(501, "SRV-APP-01", "Europe/Spain/Madrid") + "," + Record(502, "SRV-EV-NOUVEAU", "Europe/France/Paris");
            return $$"""{ "record_count": "{{(single ? 1 : 2)}}", "total_record_count": "2", "records": [ {{records}} ] }""";
        }

        public void Dispose() => _listener.Close();
    }
}
