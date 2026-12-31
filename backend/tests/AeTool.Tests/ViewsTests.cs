using System.Net;
using System.Text.Json;
using AeTool.Api.Storage;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>
/// 029 lot 3 : points de vue, périmètre « ce dont O est responsable » (option A de Haussman, 10/12 : une organisation est
/// un acteur ; un rôle n'est jamais responsable), projection d'une vue, et aperçu réservé à l'administrateur.
/// </summary>
public static class ViewsTests
{
    private const string Witness = "TEMOIN-NON-CLASSEE";

    /// <summary>
    /// Hydréane (Archi et urbanisation), plus ce que le PO saisira à la recette : l'organisation « Finances et achats »,
    /// sa sous-organisation « Comptabilité et trésorerie », et une propriété libre jamais classée sur FINEO.
    /// </summary>
    private static Repository Bench(string dir)
    {
        var repo = new Repository();
        using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
        using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel-urbanisation.xlsx"))) UrbaImporter.Import(s, repo);
        var actor = repo.Metamodel.Transcoding.Elements.First(r => r.ArchimateType == "BusinessActor").TypeKey;
        repo.Objects["org-fa"] = new ArchObject { Id = "org-fa", Name = "Finances et achats", TypeKey = actor };
        repo.Objects["org-ct"] = new ArchObject { Id = "org-ct", Name = "Comptabilité et trésorerie", TypeKey = actor };
        repo.Relationships["rel-fa-ct"] = new Relationship { Id = "rel-fa-ct", TypeKey = RelType(repo, "Composition"), SourceId = "org-fa", TargetId = "org-ct" };
        Id(repo, "FINEO", out var fineo);
        repo.Objects[fineo].Properties.Add(new PropertyValue { Key = "note.libre", Value = Witness });
        return repo;
    }

    private static string RelType(Repository repo, string concept) =>
        repo.Metamodel.Transcoding.Relations.First(r => r.ArchimateType == concept && r.Principal).TypeKey;

    private static void Id(Repository repo, string name, out string id) => id = repo.ActiveObjects.First(o => o.Name == name).Id;

    private static readonly string[] DafApps = { "FINEO", "MARCHÉS+", "IMMO", "TRESO", "Frais pro", "Flotte" };

    public static void Run()
    {
        Test("Fouille : un sous-type livré reste recherché dans les données et les noms", () =>
        {
            var word = Metamodel.Default().Transcoding.Elements.First(e => e.WhenProperty == CatalogueModel.Subtype).WhenValue!;
            var targets = new LeakTargets();
            targets.Values[word] = "sous-type";
            var scan = new LeakSearch(targets);
            var data = JsonSerializer.SerializeToElement(new { objectTypes = new[] { new { label = word } } });
            scan.Json("data/existant/metamodel.js", data);
            Equal(1, scan.Ignored.Count, "libellé livré signalé");
            scan.Json("data/existant/objets.js", data);
            Equal(1, scan.Leaks.Count, "même terme dans les données");
            targets.Names[word] = "nom retiré";
            var names = new LeakSearch(targets);
            names.Json("data/existant/metamodel.js", data);
            Equal(1, names.Leaks.Count, "nom toujours contrôlé");
        });

        Test("Fouille : seul le libellé livré du bon objet visible est admis dans les champs de type", () =>
        {
            var visible = new Repository();
            var rule = visible.Metamodel.Transcoding.Elements.First(e => e.WhenProperty == CatalogueModel.Subtype);
            var label = rule.WhenValue!;
            visible.Objects["a"] = new ArchObject { Id = "a", TypeKey = rule.TypeKey, Name = "Visible" };
            visible.Objects["a.b"] = new ArchObject { Id = "a.b", TypeKey = rule.TypeKey, Name = "Visible aussi" };
            var targets = new LeakTargets();
            targets.Values[label] = "origine retirée";
            var scan = new LeakSearch(targets, visible);
            const string file = "data/existant/objects~2Fa.js";
            JsonElement Brief(string id) => JsonSerializer.SerializeToElement(new { brief = new { id, typeLabel = label } });
            scan.Json(file, Brief("a"));
            Equal(1, scan.Ignored.Count);
            scan.Json("data/existant/parcours~2Fa.js", JsonSerializer.SerializeToElement(new
            {
                symbols = new Dictionary<string, object> { ["a.b"] = new { typeLabel = label } }
            }));
            Equal(2, scan.Ignored.Count);
            scan.Json("data/existant/summary.js", JsonSerializer.SerializeToElement(new
            {
                layers = new[] { new { key = "autre-couche", types = new[] { new { key = rule.TypeKey, label } } } }
            }));
            Equal(1, scan.Leaks.Count, "couche incohérente refusée");
            scan.Json(file, Brief("hors-vue"));
            scan.Json(file, JsonSerializer.SerializeToElement(new { brief = new { id = "a", documentation = label } }));
            scan.Json("data/existant/autre.js", Brief("a"));
            Equal(4, scan.Leaks.Count);
            // Une vue porte aussi le type de ses formes : même règle, pour un objet visible et ce seul champ.
            JsonElement View(string id, string field) => JsonSerializer.SerializeToElement(new { nodes = new[] { new Dictionary<string, string> { ["elementId"] = id, [field] = label } } });
            const string view = "data/existant/diagrams~2Fv~3Fvisuel~3Dmetamodele.js";
            scan.Json(view, View("a", "typeLabel"));
            Equal(4, scan.Leaks.Count, "libellé du type d'une forme visible");
            foreach (var (id, field) in new[] { ("hors-vue", "typeLabel"), ("a", "name"), ("a", "drawn") }) scan.Json(view, View(id, field));
            Equal(7, scan.Leaks.Count, "toute autre place reste une fuite");
            targets.Names[label] = "nom retiré";
            var names = new LeakSearch(targets, visible);
            names.Json(file, Brief("a"));
            Equal(1, names.Leaks.Count);
        });

        Console.WriteLine("Points de vue et périmètre « responsable » (029 lot 3)");
        var dir = ExampleDatasetTests.Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable, contrôles ignorés)"); return; }

        Test("responsable : sans autre nom, « DAF » ne désigne aucune organisation ; rien n'est retenu, tout est au constat", () =>
        {
            var repo = Bench(dir);
            var scope = Responsibility.Of(repo, "org-fa")!;
            Equal("Comptabilité et trésorerie", string.Join(",", scope.Organisations.Skip(1).Select(o => o.Name)), "sous-organisation");
            Equal(0, scope.Applications.Count, "applications");
            // Hydréane affecte 4 processus à des acteurs externes (Abonné…) : il y a des responsables, aucun n'est Finances et achats.
            True(!scope.NoProcessHasOwner, "des processus ont un responsable");
            Equal(0, scope.Processes.Count, "processus");
            var daf = Responsibility.Unresolved(repo).Where(u => u.Text == "DAF").Select(u => u.ObjectName).OrderBy(n => n).ToList();
            Equal(string.Join(",", DafApps.OrderBy(n => n)), string.Join(",", daf), "constat « responsable métier sans organisation »");
        });

        Test("responsable : « DAF » autre nom de Finances et achats ; ses 6 applications et leurs données maîtresses sont retenues", () =>
        {
            var repo = Bench(dir);
            CreationPlan.AddAlias(repo.Objects["org-fa"], "daf", repo.Metamodel);
            var scope = Responsibility.Of(repo, "org-fa")!;
            Equal(string.Join(",", DafApps.OrderBy(n => n)), string.Join(",", scope.Applications.Select(a => a.Name).OrderBy(n => n)), "applications");
            True(scope.Applications.All(a => a.Criterion == "responsable métier (texte « DAF », autre nom de Finances et achats)"), scope.Applications[0].Criterion);
            var apps = scope.Applications.Select(a => a.Id).ToHashSet();
            True(scope.Data.All(d => DataMasters.Masters(repo, d.Id).Any(m => apps.Contains(m.AppId))), "chaque donnée a un maître retenu");
            True(!Responsibility.Unresolved(repo).Any(u => u.Text == "DAF"), "le constat est résolu");
            // Pas de cascade : aucun processus n'entre parce qu'une application retenue le sert.
            Equal(0, scope.Processes.Count, "processus");
        });

        Test("responsable : un texte qui désigne deux organisations ne retient rien et reste au constat", () =>
        {
            var repo = Bench(dir);
            CreationPlan.AddAlias(repo.Objects["org-fa"], "DAF", repo.Metamodel);
            CreationPlan.AddAlias(repo.Objects["org-ct"], "DAF", repo.Metamodel);
            Equal(0, Responsibility.Of(repo, "org-fa")!.Applications.Count, "applications");
            Equal(2, Responsibility.Unresolved(repo).First(u => u.Text == "DAF").Matches, "deux organisations");
        });

        Test("responsable : un processus affecté à la sous-organisation est retenu avec ses étapes ; un rôle ne compte pas", () =>
        {
            var repo = Bench(dir);
            var parent = repo.ActiveRelationships.First(r => repo.Metamodel.RelConceptOf(r.TypeKey) is "Composition"
                && repo.Metamodel.ConceptOf(repo.Objects[r.SourceId].TypeKey) == "BusinessProcess" && repo.Metamodel.ConceptOf(repo.Objects[r.TargetId].TypeKey) == "BusinessProcess").SourceId;
            repo.Relationships["rel-ct-p"] = new Relationship { Id = "rel-ct-p", TypeKey = RelType(repo, "Assignment"), SourceId = "org-ct", TargetId = parent };
            var scope = Responsibility.Of(repo, "org-fa")!;
            Equal(parent, scope.Processes.Single().Id, "processus");
            Equal("responsable : Comptabilité et trésorerie (lien)", scope.Processes[0].Criterion, "critère");
            True(scope.Steps.Count > 0 && scope.Steps.All(s => s.Criterion.StartsWith("étape de ")), "étapes");
            True(scope.Processes.Count == 1, "un seul processus retenu");
            var roleAssigned = repo.ActiveRelationships.Count(r => repo.Metamodel.RelConceptOf(r.TypeKey) == "Assignment" && repo.Objects[r.SourceId].TypeKey == "role");
            True(roleAssigned > 50, "Hydréane affecte ses processus à des rôles");
        });

        Test("vue Métier : objets du périmètre seulement, relations aux deux bouts gardés, propriété libre non classée retirée", () =>
        {
            var repo = Bench(dir);
            CreationPlan.AddAlias(repo.Objects["org-fa"], "DAF", repo.Metamodel);
            var scope = Responsibility.Of(repo, "org-fa")!;
            var view = ReadScope.Project(repo, Viewpoints.Find(Viewpoints.Business)!.Filter(scope.Ids));
            // Un point d'accès suit son application (023 point 4) : FINEO, dans le périmètre, garde le sien.
            var points = view.Objects.Values.Where(o => o.TypeKey == AccessPoints.TypeKey && !scope.Ids.Contains(o.Id)).ToList();
            True(points.Count == 1 && points[0].Name == "FINEO · administration", "point d'accès gardé avec son application");
            Equal(scope.Ids.Count + points.Count, view.Objects.Count, "objets");
            True(view.Objects.Keys.All(k => scope.Ids.Contains(k) || points.Any(p => p.Id == k)), "rien hors du périmètre");
            True(view.Relationships.Values.All(r => view.Objects.ContainsKey(r.SourceId) || view.Relationships.ContainsKey(r.SourceId)), "relations");
            Id(repo, "FINEO", out var fineo);
            True(!view.Objects[fineo].Properties.Any(p => p.Value == Witness), "propriété libre jamais classée : retirée (027 §1.4)");
            True(repo.Objects[fineo].Properties.Any(p => p.Value == Witness), "source intacte");
            True(ReadScope.Project(repo).Objects[fineo].Properties.Any(p => p.Value == Witness), "le « métier » 012 des comptes est inchangé");
            repo.Metamodel.PropertyDefinitions.Add(new PropertyDefinition { Key = "note.libre", Label = "Note", Infrastructure = false });
            True(ReadScope.Project(repo, Viewpoints.Find(Viewpoints.Business)!.Filter(null)).Objects[fineo].Properties.Any(p => p.Value == Witness), "classée visible : elle passe");
            var security = ReadScope.Project(repo, Viewpoints.Find(Viewpoints.Security)!.Filter(null));
            True(security.Objects.Values.Any(o => ReadScope.IsInfrastructureType(repo.Metamodel, o.TypeKey)), "Sécurité garde l'infrastructure");
        });

        RunApi(dir);
    }

    private static void RunApi(string dir)
    {
        // L'interface statique est faite par la construction (statique.mjs) : le banc lui donne une racine web minimale.
        var web = Path.Combine(Path.GetTempPath(), "ae-web-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(web, "statique"));
        File.WriteAllText(Path.Combine(web, "statique", "app.js"), "/* interface */");
        File.WriteAllText(Path.Combine(web, "statique", "styles.css"), "");
        var webroot = "--webroot=" + web;
        WorkflowApiTests.Rig Rig() => new(path => { var repo = Bench(dir); CreationPlan.AddAlias(repo.Objects["org-fa"], "DAF", repo.Metamodel); new JsonFileStore(path).Save(repo); }, webroot);
        static int Apps(WorkflowApiTests.Client c) => WorkflowApiTests.Client.Json(c.Get("/api/spaces/applications")).GetArrayLength();

        Test("aperçu : l'administrateur devient le lecteur à la vue ; ses routes réservées se ferment ; « Quitter » rend tout", () =>
        {
            using var rig = Rig();
            var all = Apps(rig.Admin);
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "metier", organisation = "org-fa" }).StatusCode, "aperçu");
            Equal(6, Apps(rig.Admin), $"applications de la vue (sur {all})");
            var session = WorkflowApiTests.Client.Json(rig.Admin.Get("/api/auth/session"));
            Equal("lecteur", session.GetProperty("user").GetProperty("role").GetString(), "rôle affiché");
            Equal("metier", session.GetProperty("apercu").GetProperty("pointDeVue").GetProperty("key").GetString(), "aperçu affiché");
            foreach (var path in new[] { "/api/users", "/api/journal", "/api/import/tout/sources", "/api/export/json", "/api/admin/backups" })
                Equal(HttpStatusCode.Forbidden, rig.Admin.Get(path).StatusCode, "fermé pendant l'aperçu : " + path);
            Equal(HttpStatusCode.Forbidden, rig.Admin.Post("/api/objects", new { name = "x", typeKey = "application" }).StatusCode, "lecture seule");
            var vue = WorkflowApiTests.Client.Json(rig.Admin.Get("/api/vue"));
            var banner = vue.GetProperty("perimetre");
            // Hors du périmètre, un type dit « hors de cette vue », jamais 0 (revue de Camille, S1).
            var outside = vue.GetProperty("horsVue").EnumerateArray().Select(x => x.GetString()).ToHashSet();
            True(outside.Contains("capacite") && outside.Contains("projet") && !outside.Contains("application"), "hors de cette vue : " + string.Join(", ", outside));
            Equal(6, banner.GetProperty("applications").GetArrayLength(), "bandeau");
            Equal(0, banner.GetProperty("processes").GetArrayLength(), "bandeau : 0 processus");
            True(!banner.GetProperty("noProcessHasOwner").GetBoolean(), "la remarque n'est faite que si elle est vraie");
            Equal(HttpStatusCode.NoContent, rig.Admin.Send(HttpMethod.Delete, "/api/apercu").StatusCode, "quitter (jeton antiforgery valide)");
            Equal(all, Apps(rig.Admin), "tout le référentiel");
            Equal(HttpStatusCode.OK, rig.Admin.Get("/api/users").StatusCode, "routes de l'administrateur rendues");
        });

        Test("export : la clé d'un instantané est celle de l'interface (static-data.ts)", () =>
        {
            Equal("objects~2Fid-1~3Fx~3D1~26y~3D~C3~A9", AeTool.Api.ViewExport.DataKey("/objects/id-1?x=1&y=é"), "accents et requête");
            Equal("diagrams~2Fa~2Eb~3Fvisuel~3Dmetamodele", AeTool.Api.ViewExport.DataKey("/diagrams/a.b?visuel=metamodele"), "point");
            Equal("x~2F~28a~29~21~2A~27~", AeTool.Api.ViewExport.DataKey("/x/(a)!*'~"), "réservés");
        });

        Test("export : un dossier zippé qui s'ouvre seul ; la fouille passe et son rapport y est ; rien hors de la vue", () =>
        {
            using var rig = Rig();
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "metier", organisation = "org-fa" });
            Equal(HttpStatusCode.OK, r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            True(r.Content.Headers.ContentDisposition?.FileName?.Contains("vue-metier-finances-et-achats") == true, "téléchargement nommé");
            using var zip = new System.IO.Compression.ZipArchive(r.Content.ReadAsStream());
            var names = zip.Entries.Select(e => e.FullName).ToHashSet();
            foreach (var f in new[] { "index.html", "fouille.txt", "statique/app.js", "data/existant/auth~2Fsession.js", "data/existant/spaces~2Fapplications.js" })
                True(names.Contains(f), "contient " + f);
            string Read(string n) { using var s = new StreamReader(zip.GetEntry(n)!.Open()); return s.ReadToEnd(); }
            True(Read("index.html").Contains("window.__AE_STATIQUE__ = true"), "ouverture sans serveur");
            True(Read("fouille.txt").Contains("Relisez les textes libres") && !Read("fouille.txt").Contains("Aucune fuite"), "rapport de fouille");
            True(Read("rapport.txt").Contains("Routes sautées"), "rapport des routes sautées");
            var apps = Read("data/existant/spaces~2Fapplications.js");
            True(apps.StartsWith("__aeData(\"spaces~2Fapplications\",") && apps.Contains("TRESO") && !apps.Contains("ONDINE"), "applications de la vue seulement");
        });

        Test("export : un nom d'infrastructure dans un texte gardé est une fuite ; l'export est refusé avec la chaîne trouvée", () =>
        {
            using var rig = new WorkflowApiTests.Rig(path =>
            {
                var repo = Bench(dir);
                CreationPlan.AddAlias(repo.Objects["org-fa"], "DAF", repo.Metamodel);
                Id(repo, "TRESO", out var treso);
                repo.Objects[treso].Documentation = "Hébergée sur VM-FACT-01, sauvegardée chaque nuit.";
                new JsonFileStore(path).Save(repo);
            }, webroot);
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "metier", organisation = "org-fa" });
            Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode, "refusé");
            var error = WorkflowApiTests.Client.Json(r).GetProperty("error").GetString()!;
            True(error.Contains("« VM-FACT-01 »") && error.Contains("objects~2F"), error);
        });

        Test("export : une valeur marquée retirée, prise dans un texte gardé, n'est pas une fuite ; son emplacement est listé sans provenance privée", () =>
        {
            using var rig = new WorkflowApiTests.Rig(path =>
            {
                var repo = Bench(dir);
                CreationPlan.AddAlias(repo.Objects["org-fa"], "DAF", repo.Metamodel);
                Id(repo, "TRESO", out var treso);
                repo.Objects["hors-perimetre"] = new ArchObject
                {
                    Id = "hors-perimetre", Name = "PROVENANCE-PRIVEE-TEST", TypeKey = repo.Objects[treso].TypeKey,
                    Properties = { new PropertyValue { Key = "product.version", Value = "Noyau 6.14" } },
                };
                repo.Objects[treso].Documentation = "Passée sous Noyau 6.14 en 2026.";
                new JsonFileStore(path).Save(repo);
            }, webroot);
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "metier", organisation = "org-fa" });
            Equal(HttpStatusCode.OK, r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            using var zip = new System.IO.Compression.ZipArchive(r.Content.ReadAsStream());
            using var report = new StreamReader(zip.GetEntry("fouille.txt")!.Open());
            var text = report.ReadToEnd();
            True(text.Contains("data/existant/objects") && text.Contains(".documentation")
                && !text.Contains("Noyau 6.14") && !text.Contains("product.version"), text);
            foreach (var entry in zip.Entries)
            {
                using var content = new StreamReader(entry.Open());
                True(!content.ReadToEnd().Contains("PROVENANCE-PRIVEE-TEST"), "provenance divulguée dans " + entry.FullName);
            }
        });

        Test("export : une route du manifeste fermée à la vue fait échouer l'export ; elle n'est pas sautée en silence", () =>
        {
            using var rig = Rig();
            var export = (AeTool.Api.ViewExport)rig.Server.Services.GetService(typeof(AeTool.Api.ViewExport))!;
            var admin = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, AeTool.Api.Auth.Roles.Administrator)], "test"));
            var view = new AeTool.Api.ViewSpec(Viewpoints.Find("metier"), "org-fa");
            var ok = export.BuildAsync(view, admin, CancellationToken.None).GetAwaiter().GetResult();
            True(ok.Routes > 0, "sans route fermée, l'export passe");
            try
            {
                export.BuildAsync(view, admin, ["/scenarios"], CancellationToken.None).GetAwaiter().GetResult();
                True(false, "l'export aurait dû échouer");
            }
            catch (AeTool.Api.ExportRefused e) { True(e.Message.Contains("/scenarios") && e.Message.Contains("fermée"), e.Message); }
        });

        Test("export : seule une route non exigée qui répond 404 ou 400 est sautée ; une erreur du serveur arrête l'export", () =>
        {
            True(AeTool.Api.ViewExport.Skippable(404, false) && AeTool.Api.ViewExport.Skippable(400, false), "404 et 400 sautés");
            True(!AeTool.Api.ViewExport.Skippable(500, false) && !AeTool.Api.ViewExport.Skippable(503, false), "5xx : export arrêté");
            True(!AeTool.Api.ViewExport.Skippable(404, true), "route exigée : jamais sautée");
            True(!AeTool.Api.ViewExport.Skippable(403, false), "route fermée : jamais sautée");
        });

        Test("export : pour chaque route GET, l'export et la chaîne de l'application ferment ou ouvrent pareil pour une vue", () =>
        {
            using var rig = Rig();
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "metier", organisation = "org-fa" }).StatusCode, "aperçu posé");
            var services = rig.Server.Services;
            var export = (AeTool.Api.ViewExport)services.GetService(typeof(AeTool.Api.ViewExport))!;
            var admin = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, AeTool.Api.Auth.Roles.Administrator)], "test"));
            var view = new AeTool.Api.ViewSpec(Viewpoints.Find("metier"), "org-fa");
            var source = (Microsoft.AspNetCore.Routing.EndpointDataSource)services.GetService(typeof(Microsoft.AspNetCore.Routing.EndpointDataSource))!;
            var paths = source.Endpoints.OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
                .Where(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
                .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/'))
                // L'aperçu garde le compte de l'administrateur sur ses propres routes et sur l'authentification (Preview.KeepsAccount).
                .Where(p => p.StartsWith("/api/") && !p.Contains("{*") && !p.StartsWith("/api/apercu") && !p.StartsWith("/api/auth"))
                .Select(p => System.Text.RegularExpressions.Regex.Replace(p, @"\{[^}]+\}", "x")).Distinct().ToList();
            True(paths.Count > 50, $"{paths.Count} routes GET parcourues");
            var differ = new List<string>();
            var closed = 0;
            foreach (var p in paths)
            {
                var http = (int)rig.Admin.Get(p).StatusCode;
                var probe = export.ProbeAsync(p["/api".Length..], view, admin, CancellationToken.None).GetAwaiter().GetResult();
                if (http == 403) closed++;
                if ((http == 403) != (probe == 403)) differ.Add($"{p} : application {http}, export {probe}");
            }
            True(closed > 0, "au moins une route fermée à la vue");
            True(differ.Count == 0, string.Join(" ; ", differ));
        });

        Test("aperçu : refusé à un lecteur ; un aperçu posé pour un lecteur ne change pas sa vue « métier » 012", () =>
        {
            using var rig = Rig();
            Equal(HttpStatusCode.Forbidden, rig.Reader.Post("/api/apercu", new { pointDeVue = "securite" }).StatusCode, "lecteur");
            var before = Apps(rig.Reader);
            var preview = (AeTool.Api.Preview)rig.Server.Services.GetService(typeof(AeTool.Api.Preview))!;
            var id = WorkflowApiTests.Client.Json(rig.Admin.Get("/api/users")).EnumerateArray().First(u => u.GetProperty("login").GetString() == "lise").GetProperty("id").GetString()!;
            preview.Set(id, new AeTool.Api.ViewSpec(Viewpoints.Find(Viewpoints.Security), null));
            Equal(before, Apps(rig.Reader), "vue du lecteur inchangée");
            True(!WorkflowApiTests.Client.Json(rig.Reader.Get("/api/spaces/infrastructure")).EnumerateArray().Any(), "toujours sans infrastructure");
            Equal(HttpStatusCode.BadRequest, rig.Admin.Post("/api/apercu", new { pointDeVue = "inconnu" }).StatusCode, "point de vue inconnu");
            Equal(HttpStatusCode.BadRequest, rig.Admin.Post("/api/apercu", new { pointDeVue = "metier", organisation = "id-inconnu" }).StatusCode, "organisation inconnue");
        });
    }
}
