using AeTool.Application.Qualification;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using AeTool.Api;
using AeTool.Api.Auth;
using AeTool.Connectors;
using AeTool.Core;
using Microsoft.AspNetCore.Http;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Export B, « Pas encore dans Archi » (maquette de Camille, décisions 014 et 015).</summary>
public static class ArchiPendingTests
{
    private static readonly XNamespace A = "http://www.opengroup.org/xsd/archimate/3.0/";
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    /// <summary>
    /// Modèle d'essai enrichi ici : une application validée reliée à une capacité d'Archi, une donnée validée reliée à un flux
    /// d'Archi (relation vers une relation), un brouillon et un proposé, et une relation qui touche le brouillon.
    /// </summary>
    private static Repository Worked()
    {
        var repo = Imported(out _);
        var app = repo.Objects["id-report"].TypeKey;
        var data = repo.Objects["id-ticket"].TypeKey;
        ArchObject Add(string id, string type, string name, string status)
        {
            var o = new ArchObject { Id = id, TypeKey = type, Name = name, Source = "saisie", ValidationStatus = status,
                Documentation = "Saisi ici.", Properties = { new PropertyValue { Key = "lifecycle.state", Value = "Projet" } } };
            repo.Objects[id] = o;
            return o;
        }
        Add("id-new", app, "NOUVELLE-APP", Validation.Validated).ValidatedBy = "valideur";
        Add("id-new-data", data, "Donnée nouvelle", Validation.Validated);
        Add("id-draft", app, "BROUILLON-APP", Validation.Draft);
        Add("id-proposed", app, "PROPOSEE-APP", Validation.Proposed);
        var realization = repo.Relationships["id-r1"].TypeKey;
        var association = repo.Relationships["id-r5"].TypeKey;
        void Rel(string id, string type, string from, string to) =>
            repo.Relationships[id] = new Relationship { Id = id, TypeKey = type, SourceId = from, TargetId = to, Source = "saisie" };
        Rel("id-n1", realization, "id-new", "id-cap");
        Rel("id-n2", association, "id-new-data", "id-r3");
        Rel("id-n3", realization, "id-draft", "id-cap");
        Rel("id-n4", association, "id-new", "id-n3"); // vise une relation qui attend : elle attend aussi
        return repo;
    }

    /// <summary>Fusion d'Archi simulée : le modèle maître reçoit ce qui manque du fichier B, sans toucher à ce qu'il a déjà.</summary>
    private static string Merge(string master, XDocument b)
    {
        var doc = XDocument.Parse(master);
        var model = doc.Root!;
        foreach (var (section, tag) in new[] { ("elements", "element"), ("relationships", "relationship") })
        {
            var target = model.Element(A + section)!;
            var known = target.Elements(A + tag).Select(e => (string)e.Attribute("identifier")!).ToHashSet();
            foreach (var e in b.Root!.Element(A + section)?.Elements(A + tag) ?? Enumerable.Empty<XElement>())
                if (!known.Contains((string)e.Attribute("identifier")!))
                {
                    var copy = new XElement(e);
                    copy.Element(A + "properties")?.Remove(); // définitions propres au fichier B : non reprises dans la simulation
                    target.Add(copy);
                }
        }
        return doc.ToString();
    }

    public static void Run()
    {
        ArchiMatchingTests.Run();
        Console.WriteLine("Export B, pas encore dans Archi");

        Test("Identité Archi : un homonyme CMDB suspend le modèle avant toute écriture", () =>
        {
            var repo = new Repository();
            var server = new ArchObject { Id = "local", Name = "SRV-APP-01", TypeKey = Imported(out _).Objects["id-srv"].TypeKey };
            server.ExternalRefs["cmdb"] = "MAT-01";
            repo.Objects.Add(server.Id, server);
            var before = JsonSerializer.Serialize(repo);
            var report = ArchimateExchange.Import(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Fixtures.Model())), repo);
            Equal(1, repo.ActiveObjects.Count(o => o.Name == server.Name), "une fiche");
            True(before == JsonSerializer.Serialize(repo), "modèle inchangé avant arbitrage");
            True(report.Anomalies.Any(a => a.Code == "identite-a-decider"), "arbitrage visible");
        });

        Test("Identité Archi : rattachement durable, relations et occurrences traduites dans les deux sens", () =>
        {
            var repo = new Repository();
            var server = new ArchObject { Id = "local", Name = "SRV-APP-01", TypeKey = Imported(out _).Objects["id-srv"].TypeKey };
            server.ExternalRefs["cmdb"] = "MAT-01";
            server.Set("site", "Paris");
            repo.Objects.Add(server.Id, server);
            var xml = Fixtures.Model().Replace("elementRef=\"id-ticket\"", "elementRef=\"id-srv\"");
            ImportReport Load(IdentityAnswers? answers = null) =>
                ArchimateExchange.Import(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)), repo, "test", answers);
            var review = Load().IdentityReview!;
            Equal("local", review.Items.Single().Candidates.Single().Id, "candidat proposé");
            var choices = new Dictionary<string,string?> { ["id-srv"] = "local" };
            server.ExternalRefs["cmdb"] = "MAT-02";
            var beforeChange = JsonSerializer.Serialize(repo);
            True(Load(new(review.Token, choices)).Anomalies.Any(a => a.Code == "identite-invalide"), "référence modifiée");
            Equal(beforeChange, JsonSerializer.Serialize(repo), "aucune écriture");
            server.ExternalRefs["cmdb"] = "MAT-01";
            True(Load(new("périmé", choices)).Counts.Count == 0, "aperçu périmé");
            True(Load(new(review.Token, new() { ["id-srv"] = "autre" })).Counts.Count == 0, "candidat non proposé");
            Equal(1, repo.Objects.Count, "pas de mutation");
            Load(new(review.Token, choices));
            server.Name = "Nouveau nom CMDB";
            Load();
            Equal(8, repo.Objects.Count, "une seule fiche");
            Equal("local", repo.Relationships["id-r4"].SourceId, "relation locale");
            Equal("local", repo.Diagrams["id-v-bi"].Nodes.Last().ElementId, "occurrence locale");
            Equal("MAT-01", server.ExternalRefs["cmdb"], "référence CMDB");
            Equal("Paris", server.Get("site"), "propriété");
            Equal("Nouveau nom CMDB", server.Name, "nom local conservé");
            var export = ArchimateExchange.Export(repo).ToString();
            True(export.Contains("source=\"id-srv\"") && export.Contains("elementRef=\"id-srv\""), "identifiant XML restitué");
            var normalized = ArchimateExchange.ReadReturn(export, repo.Metamodel, repo);
            True(normalized.Objects.ContainsKey("local") && !normalized.Objects.ContainsKey("id-srv"), "retour contrôlé");
            True(!ArchiPending.Of(repo).Objects.Any(o => o.Id == server.Id), "déjà présent dans Archi");
        });

        Test("Identité Archi : collision directe, changement de type et homonyme distinct", () =>
        {
            var repo = new Repository();
            var server = new ArchObject { Id = "id-srv", Name = "SRV-APP-01", TypeKey = Imported(out _).Objects["id-srv"].TypeKey };
            server.ExternalRefs["cmdb"] = "MAT-01";
            repo.Objects[server.Id] = server;
            var xml = Fixtures.Model();
            ImportReport Load(IdentityAnswers? answers = null) =>
                ArchimateExchange.Import(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)), repo, "test", answers);
            True(Load().Anomalies.Any(a => a.Code == "identite-invalide"), "collision directe bloquée");
            Equal(1, repo.Objects.Count, "pas d'écrasement");
            xml = xml.Replace("id-srv", "id-externe");
            var review = Load().IdentityReview!;
            Load(new(review.Token, new() { ["id-externe"] = null }));
            Load();
            Equal(2, repo.Objects.Values.Count(o => o.Name == server.Name), "choix distinct mémorisé");
            xml = xml.Replace("id-externe", "id-autre");
            review = Load().IdentityReview!;
            Load(new(review.Token, new() { ["id-autre"] = server.Id }));
            xml = xml.Replace("xsi:type=\"Node\"", "xsi:type=\"ApplicationComponent\"");
            True(Load().Anomalies.Any(a => a.Code == "identite-invalide"), "type incompatible");
        });

        Test("Retour Archi : conflit, valeur locale seule, autorité et absence sans archivage", () =>
        {
            var repo = Imported(out _);
            var first = ArchimateExchange.ReadReturn(Fixtures.Model(), repo.Metamodel);
            var last = ArchimateExchange.ReadReturn(Fixtures.Model("Version dessin", false)
                .Replace(">2</value>", ">3</value>"), repo.Metamodel);
            repo.Objects["id-itsm"].Name = "Version locale";
            repo.Objects["id-srv"].Name = "Serveur renommé";
            var diff = ArchiReturn.Compare(repo, first, last);
            True(diff.Rows.Single(r => r.Id == "id-itsm").Conflict, "deux modifications");
            True(!diff.Rows.Any(r => r.Id == "id-srv") && diff.Rows.Any(r => r.Id == "id-legacy" && r.Action == "archive"), "pas de restauration implicite");
            var property = diff.Rows.Single(r => r.Id == "id-cap");
            Equal("3", property.Incoming, "valeur du retour");
            repo.FieldOrigins["id-itsm"] = new() { [FieldOrigin.Name] = new() { Authority = "parc" } };
            var locked = ArchiReturn.Compare(repo, first, last);
            True(locked.Rows.Single(r => r.Id == "id-itsm").Locked && locked.Token != diff.Token, "autorité prioritaire");
            try { locked.Apply(repo, Enumerable.Range(0, locked.Rows.Count).ToArray(), "test"); True(false, "refus attendu"); }
            catch (ArgumentException) { }
            Equal("2", repo.Objects["id-cap"].Get(property.Key), "aucune écriture partielle");
        });

        Test("Retour Archi : version conservée, sélection entre deux exports et suppression isolée", () =>
        {
            using var server = new ApiTests.Server();
            var client = server.Client;
            const string path = "/api/import/archimate";
            client.PostAsync(path, new StringContent(Fixtures.Model())).Result.EnsureSuccessStatusCode();
            var xml = client.PostAsJsonAsync(path + "/exports", new { }).Result.EnsureSuccessStatusCode().Content.ReadAsStringAsync().Result;
            Equal(client.GetStringAsync("/api/export/archimate").Result, xml, "même export");
            var id = server.GetJson(path + "/exports")[0].GetProperty("id").GetGuid();
            client.PostAsync(path, new StringContent(Fixtures.Model("Version locale"))).Result.EnsureSuccessStatusCode();
            client.PostAsJsonAsync(path + "/exports", new { }).Result.EnsureSuccessStatusCode();
            Equal(2, server.GetJson(path + "/exports").GetArrayLength(), "deux versions");
            var returned = xml.Replace("ITSM-SUITE", "Version dessin");
            var data = new { exportId = id, returned };
            var review = client.PostAsJsonAsync(path + "/compare", data).Result.EnsureSuccessStatusCode()
                .Content.ReadFromJsonAsync<JsonElement>().Result;
            True(review.GetProperty("rows")[0].GetProperty("conflict").GetBoolean(), "conflit depuis la version sélectionnée");
            Equal(System.Net.HttpStatusCode.BadRequest, client.PostAsJsonAsync(path + "/compare", new { exportId = id, original = xml, returned }).Result.StatusCode, "sources ambiguës");
            client.PostAsJsonAsync(path + "/apply", new { exportId = id, returned, token = review.GetProperty("token").GetString(), indexes = new[] { 0 } })
                .Result.EnsureSuccessStatusCode();
            True(client.GetStringAsync("/api/export/archimate").Result.Contains("Version dessin"), "validation");
            client.DeleteAsync(path + "/exports/" + id).Result.EnsureSuccessStatusCode();
            Equal(1, server.GetJson(path + "/exports").GetArrayLength(), "autre version conservée");
            Equal(System.Net.HttpStatusCode.BadRequest, client.PostAsJsonAsync(path + "/compare", data).Result.StatusCode, "version supprimée");
        });

        Test("Retour Archi : refus atomique des dépendances manquantes puis création et archivage liés", () =>
        {
            var repo = Imported(out _);
            var first = ArchimateExchange.ReadReturn(Fixtures.Model(), repo.Metamodel);
            var xml = Fixtures.Model().Replace("id-legacy", "id-new").Replace("PORTAIL-LEGACY", "Nouveau portail")
                .Replace("id-r6", "id-r7").Replace("Tickets clos", "Tickets résolus").Replace("Cible BI", "Pilotage BI");
            var last = ArchimateExchange.ReadReturn(xml, repo.Metamodel);
            var review = ArchiReturn.Compare(repo, first, last);
            int Index(string id) => review.Rows.FindIndex(r => r.Id == id);
            foreach (var id in new[] { "id-legacy", "id-r7" })
            {
                try { review.Apply(repo, [Index("id-r3"), Index(id)], "test"); True(false, "dépendance attendue"); }
                catch (ArgumentException) { }
                Equal("Tickets clos", repo.Relationships["id-r3"].Name, "aucune écriture");
            }
            Equal(6, review.Apply(repo, Enumerable.Range(0, review.Rows.Count).ToArray(), "test"), "lot complet");
            True(repo.Objects["id-legacy"].Archived && repo.Relationships["id-r6"].Archived, "archivage");
            Equal("Nouveau portail", repo.Objects["id-new"].Name, "création");
            Equal("id-new", repo.Relationships["id-r7"].SourceId, "source");
            Equal("Tickets résolus", repo.Relationships["id-r3"].Name, "relation");
            Equal("Pilotage BI", repo.Diagrams["id-v-bi"].Name, "vue");
            Equal(0, ArchiReturn.Compare(repo, first, last).Rows.Count, "rejeu sans doublons");
        });

        Test("Retour Archi : vue et relation déplacées ensemble, créations homonymes protégées", () =>
        {
            var repo = Imported(out _);
            var first = ArchimateExchange.ReadReturn(Fixtures.Model(), repo.Metamodel);
            var last = ArchimateExchange.ReadReturn(Fixtures.Model(), repo.Metamodel);
            last.Relationships["id-r3"].TargetId = "id-legacy";
            last.Diagrams["id-v-cible"].Nodes.Single(n => n.Id == "id-n5").ElementId = "id-legacy";
            foreach (var id in new[] { "n1", "n2" })
                last.Objects[id] = new ArchObject { Id = id, TypeKey = repo.Objects["id-itsm"].TypeKey, Name = "Doublon" };
            var review = ArchiReturn.Compare(repo, first, last);
            Equal(2, review.Rows.Count(r => r.Locked && r.Action == "create"), "homonymes");
            var link = review.Rows.FindIndex(r => r.Id == "id-r3");
            var view = review.Rows.FindIndex(r => r.Id == "id-v-cible");
            foreach (var index in new[] { link, view })
            {
                try { review.Apply(repo, [index], "test"); True(false, "vue incohérente"); }
                catch (ArgumentException) { }
            }
            Equal(2, review.Apply(repo, [link, view], "test"), "liaison cohérente");
        });

        Test("Retour Archi API : export réel, validation sélective et refus du rejeu", () =>
        {
            using var server = new ApiTests.Server();
            var client = server.Client;
            client.PostAsync("/api/import/archimate", new StringContent(Fixtures.Model())).Result.EnsureSuccessStatusCode();
            var original = client.GetStringAsync("/api/export/archimate").Result;
            var returned = original.Replace("SRV-APP-01", "Serveur B");
            const string path = "/api/import/archimate/";
            var response = client.PostAsJsonAsync(path + "compare", new { original, returned }).Result;
            var review = response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>().Result;
            Equal(1, review.GetProperty("rows").GetArrayLength(), "un changement");
            var payload = new { original, returned, token = review.GetProperty("token").GetString(), indexes = new[] { 0 } };
            client.PostAsJsonAsync(path + "apply", payload).Result.EnsureSuccessStatusCode();
            True(client.GetStringAsync("/api/export/archimate").Result.Contains("Serveur B"), "modification enregistrée");
            Equal(System.Net.HttpStatusCode.Conflict, client.PostAsJsonAsync(path + "apply", payload).Result.StatusCode, "aperçu obsolète");
            Equal(System.Net.HttpStatusCode.BadRequest, client.PostAsJsonAsync(path + "compare", new { original, returned = "<xml" }).Result.StatusCode, "fichier incorrect");
        });

        Test("pas encore dans Archi : juste après l'import du modèle, rien à reporter, date du dernier import connue", () =>
        {
            var p = ArchiPending.Of(Imported(out _));
            True(p.IsEmpty, "rien à reporter");
            True(!p.NeverImported, "un modèle a été importé");
            True(p.LastImport is not null, "date du dernier import");
        });
        Test("pas encore dans Archi : sans import d'Archi, tout est nouveau, on renvoie à l'export complet", () =>
        {
            var repo = new Repository();
            repo.Objects["id-x"] = new ArchObject { Id = "id-x", TypeKey = "composant", Name = "X", Source = "saisie", ValidationStatus = Validation.Validated };
            True(ArchiPending.Of(repo).NeverImported, "jamais importé");
        });
        Test("validation des relations (Colbert, 29/11) : un contributeur fait repasser la source validée à « proposé », un valideur non, une source non validée ne bouge pas", () =>
        {
            var now = DateTime.UtcNow;
            var validated = new ArchObject { Id = "a", ValidationStatus = Validation.Validated, ValidatedBy = "v" };
            True(Validation.AfterRelationChange(validated, false, "paul", now), "contributeur");
            Equal((Validation.Proposed, "paul", (string?)null), (validated.ValidationStatus, validated.ProposedBy, validated.ValidatedBy), "source proposée");
            var byValidator = new ArchObject { Id = "b", ValidationStatus = Validation.Validated };
            True(!Validation.AfterRelationChange(byValidator, true, "vera", now) && byValidator.ValidationStatus == Validation.Validated, "valideur : inchangé");
            foreach (var status in new[] { Validation.Draft, Validation.Proposed })
            {
                var o = new ArchObject { Id = "c", ValidationStatus = status };
                True(!Validation.AfterRelationChange(o, false, "paul", now) && o.ValidationStatus == status, $"source {status} : inchangée");
            }
            var repo = Worked();
            Equal("id-new", Validation.SourceObject(repo, repo.Relationships["id-n4"])!.Id, "source d'une relation : son objet");
        });
        Test("validation des relations : une relation saisie entre deux objets d'Archi attend que sa source soit revalidée, puis elle part", () =>
        {
            var repo = Worked();
            var association = repo.Relationships["id-r5"].TypeKey;
            repo.Relationships["id-c1"] = new Relationship { Id = "id-c1", TypeKey = association, SourceId = "id-report", TargetId = "id-cap", Source = "saisie" };
            var report = repo.Objects["id-report"];
            Validation.AfterRelationChange(report, false, "paul", DateTime.UtcNow);
            var p = ArchiPending.Of(repo);
            True(p.Relations.All(r => r.Id != "id-c1"), "attend : sa source est proposée");
            Equal(3, p.ExcludedRelations, "comptée parmi les relations qui attendent");
            report.ValidationStatus = Validation.Validated;
            True(ArchiPending.Of(repo).Relations.Any(r => r.Id == "id-c1"), "part après revalidation");
        });
        Test("pas encore dans Archi : objets validés seulement, brouillons et proposés comptés, relations qui les touchent aussi", () =>
        {
            var p = ArchiPending.Of(Worked());
            Equal("Donnée nouvelle, NOUVELLE-APP", string.Join(", ", p.Objects.Select(o => o.Name)), "objets");
            Equal(1, p.ExcludedDrafts, "brouillons");
            Equal(1, p.ExcludedProposed, "proposés");
            Equal("id-n1, id-n2", string.Join(", ", p.Relations.Select(r => r.Id).OrderBy(x => x)), "relations qui partent");
            Equal(2, p.ExcludedRelations, "relation vers le brouillon, et relation vers cette relation");
        });
        Test("pas encore dans Archi : objets et relations d'Archi cités, identifiant, type et nom seulement", () =>
        {
            var p = ArchiPending.Of(Worked());
            Equal("Gérer les services numériques, ITSM-SUITE, REPORTING-SERVICE", string.Join(", ", p.CitedObjects.Select(o => o.Name)), "objets cités");
            Equal("id-r3", string.Join(", ", p.CitedRelations.Select(r => r.Id)), "relation citée (visée par une relation)");
            var xml = ArchimateExchange.Export(Worked(), pending: p);
            var elements = xml.Root!.Element(A + "elements")!.Elements(A + "element").ToDictionary(e => (string)e.Attribute("identifier")!);
            Equal(5, elements.Count, "2 objets qui partent, 3 cités");
            var cap = elements["id-cap"];
            Equal("Capability", (string?)cap.Attribute(Xsi + "type"), "type de l'objet cité");
            True(cap.Element(A + "properties") is null && cap.Element(A + "documentation") is null, "objet cité sans valeurs");
            True(elements["id-new"].Element(A + "properties") is not null && elements["id-new"].Element(A + "documentation") is not null, "objet qui part, avec ses valeurs");
            var r3 = xml.Root!.Element(A + "relationships")!.Elements(A + "relationship").Single(r => (string?)r.Attribute("identifier") == "id-r3");
            True(r3.Element(A + "name") is null, "relation citée sans nom ni propriétés");
            True(xml.Root!.Element(A + "views") is null, "aucune vue");
            True(xml.Root!.Element(A + "organizations") is null, "aucun dossier");
        });
        Test("pas encore dans Archi : un impact qualifié ici part en association, tant qu'il n'est pas revenu d'Archi", () =>
        {
            var repo = Worked();
            repo.Impacts.Add(new ProjectImpact { ProjectId = "id-prj1", ObjectId = "id-new", Nature = "Création" });
            repo.Impacts.Add(new ProjectImpact { ProjectId = "id-prj2", ObjectId = "id-draft", Nature = "Création" });
            var p = ArchiPending.Of(repo);
            Equal(1, p.Impacts.Count, "l'impact sur le brouillon attend");
            True(p.CitedObjects.Any(o => o.Id == "id-prj1"), "projet d'Archi cité");
            var ids = ArchimateExchange.Export(repo, pending: p).Root!.Element(A + "relationships")!.Elements(A + "relationship")
                .Select(r => (string?)r.Attribute("identifier")).ToList();
            True(ids.Contains(ArchiPending.ImpactId(p.Impacts[0])) && p.Impacts[0].ObjectId == "id-new", "association d'impact dans le fichier");
        });
        Test("pas encore dans Archi : fusion dans Archi puis réimport du modèle maître, la liste se vide", () =>
        {
            var repo = Worked();
            var b = ArchimateExchange.Export(repo, pending: ArchiPending.Of(repo));
            var merged = Merge(Fixtures.Model(), b);
            var report = ArchimateExchange.Import(Fixtures.Stream(merged), repo);
            var after = ArchiPending.Of(repo);
            Equal(0, after.Objects.Count + after.RelationCount, "plus rien à reporter");
            Equal(1, after.ExcludedDrafts, "le brouillon attend toujours");
            Equal(2, after.ExcludedRelations, "ses relations aussi");
            Equal("archi", repo.Objects["id-new"].Source, "objet revenu : relation d'Archi (décision 014)");
            Equal("archi", repo.Relationships["id-n2"].Source, "relation revenue : relation d'Archi (décision 015)");
            Equal("Active", repo.Objects["id-itsm"].Get("lifecycle.state"), "objet cité : valeur d'Archi intacte");
            Equal(0, report.Anomalies.Count(a => a.Code != "partage-sans-sous-type"), "aucune anomalie");
        });
        Test("pas encore dans Archi : ouvert au lecteur comme l'export complet, fermé au périmètre « métier »", () =>
        {
            Equal(AeTool.Api.Auth.Roles.Reader, AccessRules.MinimumRole("GET", "/api/export/a-reporter"), "état");
            Equal(AeTool.Api.Auth.Roles.Reader, AccessRules.MinimumRole("GET", "/api/export/a-reporter/fichier"), "fichier");
            True(ScopeContext.IsClosed("/api/export/a-reporter", new QueryCollection()), "état fermé au lecteur métier");
            True(ScopeContext.IsClosed("/api/export/a-reporter/fichier", new QueryCollection()), "fichier fermé au lecteur métier");
        });
    }
}
