using System.Net;
using AeTool.Api.Storage;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Lot A (décision 032 §2) : page « À traiter », « Revu le », domaine déduit, départ du référent, preuves périmées.</summary>
public static class WorklistTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    public static void Run()
    {
        Console.WriteLine("Page « À traiter » (032 §2, lot A)");

        Test("domaine : la capacité de premier niveau servie, directement ou par l'application ; une technologie prend celui de ce qu'elle héberge", () =>
        {
            var repo = Bench(out var a, out var b, out var node);
            var d = Domains.Of(repo);
            Equal("Finances", Domains.First(d, a.Id), "application, par la sous-capacité");
            Equal("Finances", Domains.First(d, node.Id), "serveur, par l'application hébergée");
            Equal(Domains.None, Domains.First(d, b.Id), "application sans capacité");
            Equal("Finances", Domains.First(d, "cap-tres"), "une capacité a le domaine de sa racine");
        });

        Test("arrêtées encore hébergées : une application retirée reliée à un serveur est une anomalie ; sans serveur, rien", () =>
        {
            var repo = Bench(out var a, out var b, out _);
            var state = repo.Metamodel.Scoring.StatePropertyKey;
            a.Set(state, "Retired");
            b.Set(state, "Retirée");
            var g = Worklist.RetiredHosted(repo);
            Equal(1, g.Count, "une seule");
            True(g.Items[0].Id == a.Id && g.Items[0].Anomaly && g.Items[0].Detail.Contains("SRV-01"), "le serveur est nommé : " + g.Items[0].Detail);
        });

        Test("pas revues depuis 12 mois, par domaine : la référence est « Revu le », sinon l'entrée ; « jamais revues » à part, hors du total", () =>
        {
            var repo = Bench(out var a, out var b, out _);
            a.EnteredAt = b.EnteredAt = new DateTime(2026, 12, 11);
            Equal(0, Worklist.Unreviewed(repo, Today).Count, "entrées aujourd'hui : rien de « pas revu »");
            var never = Worklist.NeverReviewed(repo);
            True(never.Count == 2 && !never.InTotal, "jamais revues : 2, hors du total");
            b.EnteredAt = new DateTime(2025, 1, 1);
            Equal(1, Worklist.Unreviewed(repo, Today).Count, "entrée il y a près de deux ans");
            a.ReviewedAt = new DateTime(2026, 6, 1);
            b.ReviewedAt = new DateTime(2025, 1, 15);
            var g = Worklist.Unreviewed(repo, Today);
            var row = g.Domains!.Single();
            True(g.Count == 1 && row.Domain == Domains.None && row.Ids.SequenceEqual(new[] { b.Id }) && row.Oldest == "2025-01-15", "b, sans domaine, revue le 15/01/2025");
            Equal(0, Worklist.NeverReviewed(repo).Count, "toutes revues une fois");
            ArchObject.StampEntries(repo, new DateTime(2030, 1, 1));
            Equal(new DateTime(2025, 1, 1), b.EnteredAt, "une date d'entrée posée ne bouge plus");
        });

        Test("mise à niveau 10 → 11 : la date d'entrée de l'existant est sa dernière modification", () =>
        {
            var repo = Bench(out var a, out _, out _);
            a.UpdatedAt = new DateTime(2024, 3, 1);
            repo.SchemaVersion = 10;
            var read = RepositoryUpgrader.Read(new MemoryStream(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(repo)), out var upgraded);
            True(upgraded && read.Objects["a"].EnteredAt == new DateTime(2024, 3, 1), "entrée = dernière modification : " + read.Objects["a"].EnteredAt);
            True(read.Objects["b"].EnteredAt is not null, "sans date, l'entrée est posée");
        });

        Test("preuves de plus de 12 mois ; départ du référent passé ou dans 6 mois ; fins de support vides sans date", () =>
        {
            var repo = Bench(out var a, out var b, out _);
            repo.Assessments[a.Id] = new Assessment { ObjectId = a.Id, Evidences =
                { new Evidence { Code = "S1", SubCriterion = "PCA", Date = "2025-06-30", Reference = "PCA v2" }, new Evidence { Code = "S2", Date = "2026-10-01" } } };
            var e = Worklist.StaleEvidence(repo, Today);
            True(e.Count == 1 && e.Items[0].Detail.StartsWith("S1 PCA"), "une preuve périmée");
            a.Set(Worklist.ReferentLeaving, "2027-03-31");
            b.Set(Worklist.ReferentLeaving, "2028-01-01");
            var l = Worklist.Leaving(repo, Today)!;
            True(l.Count == 1 && l.Items[0].Id == a.Id, "départ dans 6 mois");
            Equal(0, Worklist.EndsOfSupport(repo, Today)!.Count, "EV-22 : le groupe existe, vide sans date de fin de support");
        });

        Test("gardes : la page exige le rôle contributeur, et elle est fermée à toute vue, export compris", () =>
        {
            foreach (var path in new[] { "/api/a-traiter", "/api/a-traiter.csv" })
            {
                Equal(AeTool.Api.Auth.Roles.Contributor, AeTool.Api.Auth.AccessRules.MinimumRole("GET", path), "rôle : " + path);
                True(AeTool.Api.ScopeContext.IsClosed(path, new Microsoft.AspNetCore.Http.QueryCollection()), "fermée à une vue : " + path);
            }
            Equal(AeTool.Api.Auth.Roles.Contributor, AeTool.Api.Auth.AccessRules.MinimumRole("POST", "/api/objects/revu"), "marquer revu");
        });

        var dir = ExampleDatasetTests.Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable, contrôles d'API ignorés)"); return; }
        var web = Path.Combine(Path.GetTempPath(), "ae-web-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(web, "statique"));
        File.WriteAllText(Path.Combine(web, "statique", "app.js"), "/* interface */");
        WorkflowApiTests.Rig Rig(Action<Repository>? more = null) => new(path =>
        {
            var repo = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
            var actor = repo.Metamodel.Transcoding.Elements.First(r => r.ArchimateType == "BusinessActor").TypeKey;
            repo.Objects["org-fa"] = new ArchObject { Id = "org-fa", Name = "Finances et achats", TypeKey = actor };
            CreationPlan.AddAlias(repo.Objects["org-fa"], "DAF", repo.Metamodel);
            more?.Invoke(repo);
            new JsonFileStore(path).Save(repo);
        }, "--webroot=" + web);
        string Id(WorkflowApiTests.Rig rig, string name) => WorkflowApiTests.Client.Json(rig.Admin.Get("/api/objects?q=" + Uri.EscapeDataString(name))).GetProperty("items").EnumerateArray()
            .First(o => o.GetProperty("name").GetString() == name).GetProperty("id").GetString()!;

        Test("API : la page pour qui peut modifier ; fermée au lecteur et à toute vue ; « Marquer revu » et une modification posent « Revu le »", () =>
        {
            using var rig = Rig();
            Equal(HttpStatusCode.Forbidden, rig.Reader.Get("/api/a-traiter").StatusCode, "lecteur");
            var page = WorkflowApiTests.Client.Json(rig.Contributor.Get("/api/a-traiter"));
            var keys = page.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("key").GetString()).ToList();
            True(keys.SequenceEqual(new[] { "decisions-a-confirmer", "decisions-a-reexaminer", "fins-de-support", "arretees-hebergees", "a-decider", "a-reporter", "depart-referent", "pas-revus", "preuves-perimees", "jamais-revues" }), "groupes : " + string.Join(", ", keys));
            var treso = Id(rig, "TRESO");
            Equal(HttpStatusCode.OK, rig.Contributor.Post("/api/objects/revu", new { ids = new[] { treso } }).StatusCode, "marquer revu");
            True(WorkflowApiTests.Client.Json(rig.Admin.Get($"/api/objects/{treso}")).GetProperty("object").GetProperty("reviewedAt").ValueKind == System.Text.Json.JsonValueKind.String, "revu le posé");
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "metier", organisation = "org-fa" }).StatusCode, "aperçu");
            Equal(HttpStatusCode.Forbidden, rig.Admin.Get("/api/a-traiter").StatusCode, "fermée dans l'aperçu");
            Equal(HttpStatusCode.Forbidden, rig.Admin.Get("/api/a-traiter.csv").StatusCode, "export fermé dans l'aperçu");
            Equal(HttpStatusCode.NoContent, rig.Admin.Send(HttpMethod.Delete, "/api/apercu").StatusCode, "quitter");
            var csv = rig.Contributor.Get("/api/a-traiter.csv").Content.ReadAsStringAsync().GetAwaiter().GetResult();
            True(csv.StartsWith("﻿\"groupe\";\"objet\"") || csv.StartsWith("\"groupe\";\"objet\""), "export, le groupe en colonne : " + csv[..Math.Min(80, csv.Length)]);
        });

        Test("export Métier (décision 988234c) : l'adresse interne ne sort pas du zip, l'adresse internet sort ; l'aperçu la garde ; recopiée dans un texte, c'est une fuite", () =>
        {
            using var rig = Rig();
            var fineo = Id(rig, "FINEO");
            Equal(HttpStatusCode.OK, rig.Admin.Post($"/api/objects/{fineo}/acces", new { address = "https://fineo.hydreane.fr", exposure = "internet" }).StatusCode, "adresse internet");
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "metier", organisation = "org-fa" });
            Equal(HttpStatusCode.OK, r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            using (var zip = new System.IO.Compression.ZipArchive(r.Content.ReadAsStream()))
            {
                var all = string.Concat(zip.Entries.Where(e => e.FullName.StartsWith("data/")).Select(e => new StreamReader(e.Open()).ReadToEnd()));
                True(all.Contains("fineo.hydreane.fr"), "l'adresse internet sort");
                True(!all.Contains("compta.intra.hydreane.local"), "l'adresse interne ne sort pas");
                True(all.Contains(AccessPoints.NotRemote), "la valeur réduite reste");
            }
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "metier", organisation = "org-fa" }).StatusCode, "aperçu");
            True(rig.Admin.Get($"/api/objects/{fineo}/acces").Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains("compta.intra.hydreane.local"), "l'aperçu garde l'adresse interne");
            Equal(HttpStatusCode.NoContent, rig.Admin.Send(HttpMethod.Delete, "/api/apercu").StatusCode, "quitter");
            using var leaky = Rig(repo => repo.ActiveObjects.First(o => o.Name == "FINEO").Documentation = "Saisie sur compta.intra.hydreane.local.");
            var refused = leaky.Admin.Post("/api/apercu/export", new { pointDeVue = "metier", organisation = "org-fa" });
            Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode, "fuite : refusé");
        });
    }

    /// <summary>Capacités Finances › Trésorerie ; A réalise Trésorerie et tourne sur SRV-01 ; B n'a ni capacité ni serveur.</summary>
    private static Repository Bench(out ArchObject a, out ArchObject b, out ArchObject node)
    {
        var repo = new Repository();
        var m = repo.Metamodel;
        var cap = m.FirstTypeWith(Roles.Capability)!.Key;
        var app = m.FirstTypeWith(Roles.Application)!.Key;
        repo.Objects["cap-fin"] = new ArchObject { Id = "cap-fin", Name = "Finances", TypeKey = cap };
        repo.Objects["cap-tres"] = new ArchObject { Id = "cap-tres", Name = "Trésorerie", TypeKey = cap };
        a = repo.Objects["a"] = new ArchObject { Id = "a", Name = "A-TRESO", TypeKey = app };
        b = repo.Objects["b"] = new ArchObject { Id = "b", Name = "B-SEULE", TypeKey = app };
        node = repo.Objects["srv"] = new ArchObject { Id = "srv", Name = "SRV-01", TypeKey = "noeud" };
        repo.Relationships["r1"] = new Relationship { Id = "r1", TypeKey = "composition", SourceId = "cap-fin", TargetId = "cap-tres" };
        repo.Relationships["r2"] = new Relationship { Id = "r2", TypeKey = "realisation", SourceId = "a", TargetId = "cap-tres" };
        repo.Relationships["r3"] = new Relationship { Id = "r3", TypeKey = "realisation", SourceId = "srv", TargetId = "a" };
        return repo;
    }
}
