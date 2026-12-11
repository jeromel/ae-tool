using System.Net;
using AeTool.Api.Storage;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>
/// U21, tranche 1 (032 §3) : I1 à I4. Chaque barre compte ce que sa liste compte ; l'inconnu est une barre, jamais retirée
/// du total ; au Portefeuille, rien d'infrastructure ; la phrase réponse et les libellés passent dans la fouille de l'export.
/// </summary>
public static class DashboardTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);

    public static void Run()
    {
        Console.WriteLine("Tableaux de bord (U21, I1 à I4)");

        Test("I4 : un usage est une paire (application, protocole) avec un annuaire, dans les deux sens ; hors liste « autre », sans protocole « non renseigné »", () =>
        {
            var repo = Bench();
            var rows = new SpaceReader(repo, new Analyzer(repo)).Applications().ToDictionary(r => r.Id);
            True(rows["a"].Directory!.SequenceEqual(new[] { "LDAPS" }), "deux flux LDAPS de A vers l'AD : un usage : " + string.Join(",", rows["a"].Directory!));
            True(rows["b"].Directory!.SequenceEqual(new[] { "LDAPS", Dashboards.Other }), "B : l'AD vers B en LDAPS, B vers l'AD en un protocole hors liste : " + string.Join(",", rows["b"].Directory!));
            True(rows["c"].Directory!.SequenceEqual(new[] { Dashboards.NotFilled }), "C : sans protocole");
            Equal(null, rows["ad"].Directory, "l'annuaire ne se compte pas lui-même");
            var i4 = Card(Dashboards.Build(Dashboards.Architecture, "Architecture", repo, new Analyzer(repo), Today), "i4");
            var bars = i4.Panes[0].Charts[0].Bars;
            True(bars.Select(b => b.Label).SequenceEqual(new[] { "LDAPS", Dashboards.Other, Dashboards.NotFilled }), "ordre : par valeur, « autre » et « non renseigné » en dernier");
            True(i4.Panes[0].Answer.StartsWith("3 applications, 4 usages"), i4.Panes[0].Answer);
        });

        Test("I3 : l'état le plus exposé des points de chaque application ; sans point, « non renseigné »", () =>
        {
            var repo = Bench();
            var rows = new SpaceReader(repo, new Analyzer(repo)).Applications().ToDictionary(r => r.Id);
            Equal(AccessPoints.Internet, rows["a"].Exposure, "A : un point internet et un point à publier");
            Equal(AccessPoints.ToPublish, rows["b"].Exposure, "B : à publier");
            Equal(Dashboards.NotFilled, rows["c"].Exposure, "C : sans point d'accès");
        });

        Test("chaque graphique compte toutes les applications : l'inconnu est une barre, comptée dans le total", () =>
        {
            var repo = Bench();
            var d = Dashboards.Build(Dashboards.Architecture, "Architecture", repo, new Analyzer(repo), Today);
            var apps = new SpaceReader(repo, new Analyzer(repo)).Applications().Count;
            foreach (var chart in d.Cards.Where(c => c.Key != "i4").SelectMany(c => c.Panes.Where(p => p.Label == "Applications")).SelectMany(p => p.Charts))
                Equal(apps, chart.Bars.Sum(b => b.Count), "total de « " + chart.Title + " »");
        });

        Test("périodes : une barre d'année couvre l'année entière ; les trimestres vont jusqu'à la fin de leur année", () =>
        {
            var repo = Bench();
            var periods = Card(Dashboards.Build(Dashboards.Architecture, "Architecture", repo, new Analyzer(repo), Today), "i1").Panes[0].Charts[1].Bars;
            foreach (var bar in periods.Where(b => System.Text.RegularExpressions.Regex.IsMatch(b.Label, @"^\d{4}$")))
                True(bar.Link.EndsWith($"&du={bar.Label}-01-01&au={bar.Label}-12-31"), bar.Label + " : " + bar.Link);
            var quarters = periods.Where(b => b.Label.StartsWith("T")).ToList();
            True(quarters.Count >= 8 && quarters[^1].Label.StartsWith("T4 "), "dernier trimestre : " + quarters[^1].Label);
        });

        Test("carte absente si sa propriété n'existe pas (032 §3.3)", () =>
        {
            var repo = Bench();
            repo.Metamodel.PropertyDefinitions.RemoveAll(p => p.Key == ShippedProperties.Directory);
            var d = Dashboards.Build(Dashboards.Architecture, "Architecture", repo, new Analyzer(repo), Today);
            True(d.Cards.All(c => c.Key != "i4"), "pas d'I4 : " + string.Join(",", d.Cards.Select(c => c.Key)));
        });

        var dir = ExampleDatasetTests.Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable, contrôles sur le jeu ignorés)"); return; }
        Repository Hydreane()
        {
            var repo = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
            return repo;
        }

        Test("Hydréane : chaque barre compte exactement ce que sa liste compte (même filtre, même nombre)", () =>
        {
            var repo = Hydreane();
            foreach (var key in Dashboards.Cards.Keys)
            {
                var view = key == Dashboards.Architecture ? repo : ReadScope.Project(repo, Viewpoints.Find(key)!.Filter(null));
                var an = new Analyzer(view);
                var reader = new SpaceReader(view, an);
                var apps = reader.Applications();
                var infra = reader.Infrastructure();
                var d = Dashboards.Build(key, key, view, an, Today);
                foreach (var bar in d.Cards.SelectMany(c => c.Panes).SelectMany(p => p.Charts).SelectMany(c => c.Bars))
                {
                    var listed = bar.Link.StartsWith("/infrastructure") ? infra.Count(r => Matches(bar.Link, r)) : apps.Count(r => Matches(bar.Link, r));
                    Equal(bar.Count, listed, $"{key} · {bar.Label} · {bar.Link}");
                }
            }
        });

        Test("Hydréane : HYDROVISION et GEST-DROITS hors support, une critique ; serveurs au « tout », jamais au Portefeuille", () =>
        {
            var repo = Hydreane();
            var arch = Dashboards.Build(Dashboards.Architecture, "Architecture", repo, new Analyzer(repo), Today);
            var i1 = Card(arch, "i1");
            True(i1.Panes.Any(p => p.Label == "Serveurs"), "pastille Serveurs au « tout »");
            var view = ReadScope.Project(repo, Viewpoints.Find(Viewpoints.Portfolio)!.Filter(null));
            var pf = Dashboards.Build(Viewpoints.Portfolio, "Portefeuille", view, new Analyzer(view), Today);
            var p1 = Card(pf, "i1");
            True(p1.Panes.Count == 1 && p1.Panes[0].Label == "Applications", "Portefeuille : la seule pastille Applications");
            var states = p1.Panes[0].Charts[0].Bars.ToDictionary(b => b.Label, b => b.Count);
            True(states[Obsolescence.OutOfSupport] == Card(arch, "i1").Panes[0].Charts[0].Bars.First(b => b.Label == Obsolescence.OutOfSupport).Count,
                "même nombre hors support dans la vue et au « tout » (valeur réduite) : " + states[Obsolescence.OutOfSupport]);
            var json = System.Text.Json.JsonSerializer.Serialize(pf);
            foreach (var socle in new[] { "SRV-SCADA-01", "Windows Server 2012", "VM-FACT-01", "Serveurs" })
                True(!json.Contains(socle), "Portefeuille : rien de « " + socle + " »");
        });

        var web = Path.Combine(Path.GetTempPath(), "ae-web-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(web, "statique"));
        File.WriteAllText(Path.Combine(web, "statique", "app.js"), "/* interface */");
        WorkflowApiTests.Rig Rig() => new(path => new JsonFileStore(path).Save(Hydreane()), "--webroot=" + web);

        Test("API : un onglet par point de vue au « tout » ; dans une vue, le sien seulement, jamais Architecture ; l'export porte la page", () =>
        {
            using var rig = Rig();
            foreach (var key in Dashboards.Cards.Keys)
                Equal(HttpStatusCode.OK, rig.Admin.Get("/api/tableaux/" + key).StatusCode, "tout : " + key);
            Equal(HttpStatusCode.NotFound, rig.Admin.Get("/api/tableaux/metier").StatusCode, "Métier : pas de carte dans cette tranche");
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "portefeuille" }).StatusCode, "aperçu");
            Equal(HttpStatusCode.OK, rig.Admin.Get("/api/tableaux/portefeuille").StatusCode, "aperçu : le sien");
            Equal(HttpStatusCode.NotFound, rig.Admin.Get("/api/tableaux/architecture").StatusCode, "aperçu : jamais Architecture");
            Equal(HttpStatusCode.NotFound, rig.Admin.Get("/api/tableaux/exploitation").StatusCode, "aperçu : pas un autre");
            Equal(HttpStatusCode.NoContent, rig.Admin.Send(HttpMethod.Delete, "/api/apercu").StatusCode, "quitter");
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "portefeuille" });
            Equal(HttpStatusCode.OK, r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            using var zip = new System.IO.Compression.ZipArchive(r.Content.ReadAsStream());
            var page = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith("/" + AeTool.Api.ViewExport.DataKey("/tableaux/portefeuille") + ".js"));
            True(page is not null, "instantané /tableaux/portefeuille : " + string.Join(" ", zip.Entries.Select(e => e.FullName).Where(n => n.Contains("tableaux"))));
            var text = new StreamReader(page!.Open()).ReadToEnd();
            True(text.Contains("fin de support") && !text.Contains("SRV-SCADA-01"), "la phrase est dans l'instantané, aucun socle");
        });
    }

    private static DashCard Card(Dashboard d, string key) => d.Cards.FirstOrDefault(c => c.Key == key) ?? throw new Exception("carte absente : " + key);

    /// <summary>Le filtre d'une adresse de liste, tel que l'interface l'applique (spaces.config.ts) : même règle, même nombre.</summary>
    public static bool Matches(string link, object row)
    {
        var q = link[(link.IndexOf('?') + 1)..].Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        string? Get(string name) => row.GetType().GetProperty(name)?.GetValue(row) as string;
        bool In(string? date, string from, string to) => date is not null && string.CompareOrdinal(date, from) >= 0 && (to == "" || string.CompareOrdinal(date, to) <= 0);
        foreach (var (k, v) in q)
        {
            var ok = k switch
            {
                "question" => true,
                "echeance" => (Get("Deadline") ?? Get("EndOfSupport")) == v,
                "du" => In(Get("DeadlineDate") ?? Get("EndDate"), v, q.GetValueOrDefault("au") ?? ""),
                "au" => true,
                "time" => Get("Time") == v,
                "exposition" => Get("Exposure") == v,
                "annuaire" => (row.GetType().GetProperty("Directory")?.GetValue(row) as List<string>)?.Contains(v) == true,
                "referent" => v == Dashboards.NotFilled ? Obsolescence.DateOf(Get("ReferentLeaving")) is null
                    : Obsolescence.DateOf(Get("ReferentLeaving")) is { } d && d < DateOnly.FromDateTime(DateTime.Today),
                "referent-du" => In(Get("ReferentLeaving"), v, q.GetValueOrDefault("referent-au") ?? ""),
                "referent-au" => true,
                _ => throw new Exception("filtre inconnu : " + k),
            };
            if (!ok) return false;
        }
        // Une liste sans filtre de valeur (« Voir les N ») : toutes ses lignes ; pour l'annuaire, celles qui en ont un usage.
        if (q.Count == 1 && q["question"] == "annuaire") return (row.GetType().GetProperty("Directory")?.GetValue(row) as List<string>) is { Count: > 0 };
        if (q.Count == 1 && q["question"] == "fin-support" && row is InfrastructureRow i) return i.EndOfSupport is not null;
        return true;
    }

    /// <summary>
    /// A : deux flux LDAPS vers l'AD, un point internet et un point à publier. B : l'AD vers B en LDAPS, B vers l'AD en un
    /// protocole hors liste, un point à publier. C : un flux sans protocole vers l'AD, aucun point d'accès.
    /// </summary>
    private static Repository Bench()
    {
        var repo = new Repository();
        var m = repo.Metamodel;
        var app = m.FirstTypeWith(Roles.Application)!.Key;
        var flow = m.RelTypeKeysWith(Roles.Flow).First();
        foreach (var (id, name) in new[] { ("a", "A-APP"), ("b", "B-APP"), ("c", "C-APP"), ("ad", "AD") })
            repo.Objects[id] = new ArchObject { Id = id, Name = name, TypeKey = app };
        repo.Objects["ad"].Set(ShippedProperties.Directory, "oui");
        var key = m.Settings.FlowProtocolKey;
        if (m.Property(key) is { } def && !def.AllowedValues.Contains("LDAPS")) def.AllowedValues.Add("LDAPS");
        var n = 0;
        void Flow(string s, string t, string? protocol)
        {
            var r = repo.Relationships["f" + ++n] = new Relationship { Id = "f" + n, TypeKey = flow, SourceId = s, TargetId = t };
            if (protocol is not null) r.Properties.Add(new PropertyValue { Key = key, Value = protocol });
        }
        Flow("a", "ad", "LDAPS"); Flow("a", "ad", "ldaps"); Flow("ad", "b", "LDAPS"); Flow("b", "ad", "Kerberos-maison"); Flow("c", "ad", null);
        void Point(string id, string owner, string? exposure, string? priv)
        {
            var p = repo.Objects[id] = new ArchObject { Id = id, Name = "point " + id, TypeKey = AccessPoints.TypeKey };
            if (exposure is not null) p.Set(AccessPoints.Exposure, exposure);
            if (priv is not null) p.Set(AccessPoints.PrivateAccess, priv);
            repo.Relationships["c" + id] = new Relationship { Id = "c" + id, TypeKey = "composition", SourceId = owner, TargetId = id };
        }
        Point("pa1", "a", AccessPoints.Internet, null); Point("pa2", "a", AccessPoints.Internal, AccessPoints.ToPublish);
        Point("pb", "b", AccessPoints.Internal, AccessPoints.ToPublish);
        return repo;
    }
}
