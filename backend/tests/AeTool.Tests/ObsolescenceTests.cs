using System.Net;
using AeTool.Api.Storage;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>EV-22 : obsolescence des socles (périmètre de Colbert du 11/12), valeur réduite (025 §2 et §3), fouille.</summary>
public static class ObsolescenceTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);
    private static string In(int days) => Today.AddDays(days).ToString("yyyy-MM-dd");

    public static void Run()
    {
        Console.WriteLine("Obsolescence des socles (EV-22)");

        Test("échéance : le pire connu gagne ; la date est la plus proche du pire état ; sans socle ou sans date, inconnue, jamais saine", () =>
        {
            var repo = Bench();
            var d = Obsolescence.Of(repo, Today);
            True(d["a"].State == Obsolescence.OutOfSupport && d["a"].Date == In(-30), "A : hors support par SRV-ANCIEN : " + d["a"]);
            True(d["a"].Path.Select(l => l.Name).SequenceEqual(new[] { "SRV-ANCIEN", "OS-PROCHE" }), "chemin, le pire d'abord");
            True(d["b"].State == Obsolescence.Unknown && d["b"].Date is null && d["b"].Path.Count == 0, "B : aucun socle");
            True(d["c"].State == Obsolescence.Unknown && d["c"].Date is null, "C : un socle sans date et un socle lointain : inconnue");
            True(d["e"].State == Obsolescence.Later && d["e"].Date == In(900), "E : plus tard, la plus proche");
            True(d["f"].State == Obsolescence.Within12Months && d["f"].Date == In(100), "F : un équipement est un socle");
            True(d["g"].State == Obsolescence.OutOfSupport && d["g"].Date == In(-400), "G : deux socles hors support, la première date : " + d["g"]);
        });

        Test("valeur réduite : deux champs, pas un de plus (025 §3)", () =>
        {
            var fields = typeof(ReducedDeadline).GetProperties().Select(p => p.Name).OrderBy(n => n).ToList();
            True(fields.SequenceEqual(new[] { "Date", "State" }), "champs : " + string.Join(", ", fields));
            Equal(null, Obsolescence.Reduce(new Deadline(Obsolescence.Unknown, "2020-01-01", new())).Date, "inconnue : pas de date");
        });

        Test("vue sans l'infrastructure : l'application a son échéance réduite ; ni socle, ni nom, ni id, ni nombre, ni source ; une valeur posée dans la source est ignorée", () =>
        {
            var repo = Bench();
            repo.Objects["b"].Set(Obsolescence.ReducedState, Obsolescence.Later); // jamais lue dans la source
            var view = ReadScope.Project(repo, ViewFilter.Business);
            True(view.Objects["a"].Get(Obsolescence.ReducedState) == Obsolescence.OutOfSupport && view.Objects["a"].Get(Obsolescence.ReducedDate) == In(-30), "A réduite");
            True(view.Objects["b"].Get(Obsolescence.ReducedState) == Obsolescence.Unknown && view.Objects["b"].Get(Obsolescence.ReducedDate) is null, "B : inconnue, sans date");
            // Les objets et relations de la vue ; le métamodèle publie la définition des propriétés, pas leurs valeurs.
            var json = System.Text.Json.JsonSerializer.Serialize(new { view.Objects, view.Relationships });
            foreach (var leak in new[] { "SRV-ANCIEN", "OS-PROCHE", "srv-ancien", "os-proche", "éditeur, cycle de vie", Obsolescence.EndOfSupportSource, "\"" + Obsolescence.EndOfSupport + "\"" })
                True(!json.Contains(leak, StringComparison.Ordinal), "rien du socle : " + leak);
            var props = view.Objects["a"].Properties.Select(p => p.Key).Where(k => k.StartsWith("echeance-socles")).OrderBy(k => k).ToList();
            True(props.SequenceEqual(new[] { Obsolescence.ReducedState, Obsolescence.ReducedDate }.OrderBy(k => k)), "deux clés seulement : " + string.Join(", ", props));
            var full = ReadScope.Project(repo, ViewFilter.Business with { IncludeInfrastructure = true });
            Equal(null, full.Objects["a"].Get(Obsolescence.ReducedState), "avec l'infrastructure : pas de valeur réduite");
        });

        Test("« À traiter » : fins de support, hors support (⚠) puis dans 12 mois, par la même fonction ; « arrêtées hébergées » par la règle d'hébergement", () =>
        {
            var repo = Bench();
            var g = Worklist.EndsOfSupport(repo, Today)!;
            True(g.Items.Select(i => i.Id).SequenceEqual(new[] { "g", "a", "f" }) && g.Items[1].Anomaly && !g.Items[2].Anomaly, "G, A, puis F : " + string.Join(", ", g.Items.Select(i => i.Name)));
            True(g.Items[1].Detail.Contains("SRV-ANCIEN"), "le socle en cause est nommé : " + g.Items[1].Detail);
            repo.Objects["b"].Set(repo.Metamodel.Scoring.StatePropertyKey, "Retired");
            repo.Objects["a"].Set(repo.Metamodel.Scoring.StatePropertyKey, "Retired");
            var r = Worklist.RetiredHosted(repo);
            True(r.Count == 1 && r.Items[0].Id == "a", "A est hébergée, B ne l'est pas");
        });

        Test("pastille « Serveurs » : la fin de support propre des nœuds et des équipements", () =>
        {
            var s = Obsolescence.Servers(Bench(), Today);
            True(s["srv"] == Obsolescence.OutOfSupport && s["dev"] == Obsolescence.Within12Months && !s.ContainsKey("os"), "nœud, équipement ; pas le logiciel système");
        });

        Test("mise à niveau 11 → 12 : fin de support et sa source sur les socles, marquées infrastructure", () =>
        {
            var repo = new Repository();
            repo.Metamodel.PropertyDefinitions.RemoveAll(p => p.Key is Obsolescence.EndOfSupport or Obsolescence.EndOfSupportSource);
            repo.SchemaVersion = 11;
            var read = RepositoryUpgrader.Read(new MemoryStream(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(repo)), out _);
            var p = read.Metamodel.Property(Obsolescence.EndOfSupport);
            True(p is { Infrastructure: true } && p.AppliesTo.Contains("equipement") && p.AppliesTo.Contains("noeud") && p.AppliesTo.Contains("logiciel-systeme"), "fin de support");
            True(read.Metamodel.Property(Obsolescence.EndOfSupportSource) is { Infrastructure: true }, "source");
        });

        Test("clés réservées (Colbert) : au « tout », une valeur réduite dans la source ne court-circuite pas le calcul, sur la fiche comme dans la liste", () =>
        {
            var repo = Bench();
            repo.Objects["a"].Set(Obsolescence.ReducedState, Obsolescence.Later);
            Equal(null, Obsolescence.ReducedOf(repo, repo.Objects["a"]), "au « tout », rien n'est lu");
            var row = new SpaceReader(repo, new Analyzer(repo)).Applications().First(r => r.Id == "a");
            Equal(Obsolescence.OutOfSupport, row.Deadline, "liste : calculée");
            var view = ReadScope.Project(repo);
            True(view.Reduced && Obsolescence.ReducedOf(view, view.Objects["a"])?.State == Obsolescence.OutOfSupport, "vue : la valeur que la projection a posée");
        });

        Test("clés réservées (Colbert) : la mise à niveau refuse une définition du site sous une clé réservée et retire les valeurs ; l'import n'en prend aucune", () =>
        {
            var repo = Bench();
            repo.Metamodel.PropertyDefinitions.RemoveAll(d => d.Key == Obsolescence.ReducedState);
            repo.Metamodel.PropertyDefinitions.Add(new PropertyDefinition { Key = Obsolescence.ReducedState, Label = "Échéance du site", DataType = PropertyTypes.Date, Source = "archi", Infrastructure = true });
            repo.Objects["a"].Set(Obsolescence.ReducedState, Obsolescence.Later);
            repo.Relationships["r1"].Properties.Add(new PropertyValue { Key = AccessPoints.Distance, Value = "x" });
            var read = RepositoryUpgrader.Read(new MemoryStream(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(repo)), out _);
            var def = read.Metamodel.Property(Obsolescence.ReducedState);
            True(def is { Label: "Échéance", Infrastructure: false, DataType: PropertyTypes.Text }, "définition du produit : " + System.Text.Json.JsonSerializer.Serialize(def));
            True(read.Objects["a"].Get(Obsolescence.ReducedState) is null && !read.Relationships["r1"].Properties.Any(p => p.Key == AccessPoints.Distance), "valeurs retirées");
            var values = new Transcoder(read.Metamodel).Values(new[] { new ArchiProperty(Obsolescence.ReducedDate, "2020-01-01"), new ArchiProperty("Commentaire", "ok") });
            True(values.Count == 1 && values[0].Key == "Commentaire", "import : " + string.Join(", ", values.Select(v => v.Key)));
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

        Test("API et export : chemin au « tout » ; état et date seuls dans l'aperçu Métier ; le dossier ne nomme aucun socle, même recopié dans un texte", () =>
        {
            using var rig = Rig(repo =>
            {
                var vm = repo.ActiveObjects.First(o => o.Name == "VM-FACT-01");
                vm.Set(Obsolescence.EndOfSupport, In(-10));
                vm.Set(Obsolescence.EndOfSupportSource, "éditeur, cycle de vie publié");
            });
            var ondine = Id(rig, "ONDINE");
            var full = WorkflowApiTests.Client.Json(rig.Admin.Get($"/api/objects/{ondine}/echeance"));
            True(full.GetProperty("state").GetString() == Obsolescence.OutOfSupport && full.GetProperty("path").EnumerateArray().Any(l => l.GetProperty("name").GetString() == "VM-FACT-01"), "tout : chemin par VM-FACT-01");
            var row = WorkflowApiTests.Client.Json(rig.Admin.Get("/api/spaces/applications")).EnumerateArray().First(r => r.GetProperty("id").GetString() == ondine);
            Equal(Obsolescence.OutOfSupport, row.GetProperty("deadline").GetString(), "colonne de la liste");
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "metier" }).StatusCode, "aperçu");
            var answer = rig.Admin.Get($"/api/objects/{ondine}/echeance");
            var view = answer.StatusCode + " " + answer.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            True(view.Contains(Obsolescence.OutOfSupport) && view.Contains("\"path\":null") && !view.Contains("VM-FACT-01"), "aperçu : état et date seuls : " + view);
            Equal(HttpStatusCode.NoContent, rig.Admin.Send(HttpMethod.Delete, "/api/apercu").StatusCode, "quitter");
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "metier" });
            Equal(HttpStatusCode.OK, r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            using (var zip = new System.IO.Compression.ZipArchive(r.Content.ReadAsStream()))
            {
                var all = string.Concat(zip.Entries.Where(e => e.FullName.StartsWith("data/")).Select(e => new StreamReader(e.Open()).ReadToEnd()));
                True(all.Contains(Obsolescence.OutOfSupport) && !all.Contains("VM-FACT-01") && !all.Contains("cycle de vie publié"), "dossier : l'état, aucun socle, aucune source");
            }
            using var leaky = Rig(repo =>
            {
                repo.ActiveObjects.First(o => o.Name == "VM-FACT-01").Set(Obsolescence.EndOfSupport, In(-10));
                repo.ActiveObjects.First(o => o.Name == "ONDINE").Documentation = "Tourne sur VM-FACT-01, hors support.";
            });
            Equal(HttpStatusCode.UnprocessableEntity, leaky.Admin.Post("/api/apercu/export", new { pointDeVue = "metier" }).StatusCode, "socle recopié dans un texte : refusé");
            var typed = rig.Admin.Post("/api/objects", new { name = "SAISIE", typeKey = "application", properties = new[] { new { key = Obsolescence.ReducedState, value = Obsolescence.Later } } });
            Equal(HttpStatusCode.BadRequest, typed.StatusCode, "clé réservée saisie : refusée");
        });
    }

    /// <summary>
    /// A sur SRV-ANCIEN (nœud, passé) et OS-PROCHE (logiciel système, dans 12 mois) ; B sans socle ; C sur un socle sans
    /// date et un lointain ; E sur un lointain ; F sur un équipement dans 12 mois.
    /// </summary>
    private static Repository Bench()
    {
        var repo = new Repository();
        var app = repo.Metamodel.FirstTypeWith(Roles.Application)!.Key;
        ArchObject O(string id, string name, string type, string? end = null)
        {
            var o = repo.Objects[id] = new ArchObject { Id = id, Name = name, TypeKey = type };
            if (end is not null) { o.Set(Obsolescence.EndOfSupport, end); o.Set(Obsolescence.EndOfSupportSource, "éditeur, cycle de vie"); }
            return o;
        }
        foreach (var (id, name) in new[] { ("a", "A-APP"), ("b", "B-APP"), ("c", "C-APP"), ("e", "E-APP"), ("f", "F-APP"), ("g", "G-APP") }) O(id, name, app);
        O("srv", "SRV-ANCIEN", "noeud", In(-30));
        O("os", "OS-PROCHE", "logiciel-systeme", In(200));
        O("nodate", "SRV-SANS-DATE", "noeud");
        O("far", "SRV-LOINTAIN", "noeud", In(900));
        O("dev", "AUTOMATE-01", "equipement", In(100));
        O("old", "SRV-TRES-ANCIEN", "noeud", In(-400));
        var n = 0;
        void Host(string host, string target) { n++; repo.Relationships["r" + n] = new Relationship { Id = "r" + n, TypeKey = "realisation", SourceId = host, TargetId = target }; }
        Host("srv", "a"); Host("os", "a"); Host("nodate", "c"); Host("far", "c"); Host("far", "e"); Host("dev", "f"); Host("srv", "g"); Host("old", "g");
        return repo;
    }
}
