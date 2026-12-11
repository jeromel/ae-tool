using System.Net;
using System.Text;
using AeTool.Api.Storage;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>EV-20, chemin juste (décision 023 ; 025 point 2 bis) : points d'accès, accès à distance, import de l'inventaire.</summary>
public static class AccessPointsTests
{
    private const string SolutionName = "Passerelle Hydréane";

    public static void Run()
    {
        Console.WriteLine("Points d'accès des applications (EV-20, chemin juste)");

        Test("forme normale : schéma et hôte en minuscules, hôte en ASCII, port gardé ; javascript: et un texte refusés", () =>
        {
            Equal("https://dict.hydreane.com", AccessPoints.Normalize(" HTTPS://DICT.Hydreane.COM "), "URL");
            Equal("dict.hydreane.com", AccessPoints.Normalize("Dict.Hydreane.com"), "nom nu");
            Equal("https://xn--hydrane-eya.fr/portail", AccessPoints.Normalize("https://hydréane.fr/portail"), "nom accentué");
            Equal("http://gmao.intra.local:8443/app", AccessPoints.Normalize("http://GMAO.intra.local:8443/app"), "port");
            var refused = new[] { "javascript:alert(1)", "ftp://x.fr", "deux mots", "", "https://user:pw@x.fr" }.Where(a => AccessPoints.Normalize(a) is not null).ToList();
            True(refused.Count == 0, "refusées : " + string.Join(", ", refused));
            Equal("HTTP", AccessPoints.ProtocolOf(AccessPoints.Normalize("http://a.fr")), "protocole déduit");
        });

        Test("CSV (028 §3) : une valeur qui commence par =, +, -, @, tabulation ou retour chariot sort préfixée d'une apostrophe", () =>
        {
            Equal("\"'=HYPERLINK(\"\"http://x\"\")\"", CsvCell.Escape("=HYPERLINK(\"http://x\")"), "formule neutralisée, guillemets doublés");
            foreach (var v in new[] { "+1", "-2", "@SOMME(A1)", "\tx", "\rx" }) Equal("\"'" + v + "\"", CsvCell.Escape(v), "préfixée : " + v);
            Equal("\"TRESO\"", CsvCell.Escape("TRESO"), "inchangée");
            Equal("\"\"", CsvCell.Escape(null), "vide");
        });

        Test("import : le nom de l'application se rapproche à la casse et aux accents près (029 §6)", () =>
        {
            var repo = Seeded(out var app, out _);
            repo.Objects["sec"] = new ArchObject { Id = "sec", Name = "Sécurité des accès", TypeKey = app.TypeKey };
            var table = new SourceTable { Columns = { "URL", "Application" } };
            table.Rows.Add(new() { ["URL"] = "https://securite.intra.local", ["Application"] = "SECURITE DES ACCES" });
            var r = AccessImport.Run(table, repo, "test", new DateOnly(2026, 12, 11), false);
            Equal(AccessImport.New, r.Lines[0].State, "rapprochée : " + r.Lines[0].Note);
            Equal("sec", r.Lines[0].ApplicationId, "Sécurité des accès");
        });

        Test("valeur réduite (025 point 2 bis) : rien sur internet ; « par l'accès privé » si publié ; sinon « non accessible à distance »", () =>
        {
            Equal(null, AccessPoints.Reduced(AccessPoints.Internet, AccessPoints.Published), "internet");
            Equal(AccessPoints.ByPrivateAccess, AccessPoints.Reduced(AccessPoints.Internal, "Publié"), "publié");
            foreach (var s in new[] { AccessPoints.ToPublish, AccessPoints.NotConcerned })
                Equal(AccessPoints.NotRemote, AccessPoints.Reduced(AccessPoints.Internal, s), "état " + s);
            // Écart 2 de U21 : sans état, l'inconnu se dit.
            Equal(AccessPoints.NotFilled, AccessPoints.Reduced(AccessPoints.Internal, null), "état vide");
            Equal(AccessPoints.NotFilled, AccessPoints.Reduced(null, " "), "ni exposition, ni état");
            Equal(AccessPoints.NotFilled, AccessPoints.Reduced(AccessPoints.Internal, "en cours d'étude"), "hors de la liste : non renseigné");
        });

        Test("projection sans l'infrastructure : ni état brut, ni solution, ni date ; la valeur réduite à la place ; la source intacte", () =>
        {
            var repo = Seeded(out var app, out var point);
            var view = ReadScope.Project(repo);
            var p = view.Objects[point];
            True(p.Get(AccessPoints.PrivateAccess) is null && p.Get(AccessPoints.Solution) is null && p.Get(AccessPoints.VerifiedOn) is null, "retirés");
            Equal(AccessPoints.NotRemote, p.Get(AccessPoints.Distance), "valeur réduite");
            Equal("https://rh.intra.local", p.Get(AccessPoints.Address), "l'adresse reste (023 point 4)");
            Equal(AccessPoints.ToPublish, repo.Objects[point].Get(AccessPoints.PrivateAccess), "source intacte");
            True(repo.Objects[point].Get(AccessPoints.Distance) is null, "la source ne porte pas la valeur réduite");
            Equal(0, view.Metamodel.Property(AccessPoints.Solution)!.AllowedValues.Count, "la liste des solutions n'est pas servie");
            Equal(1, repo.Metamodel.Property(AccessPoints.Solution)!.AllowedValues.Count, "elle reste dans la source");
            Equal(AccessPoints.ToPublish, ReadScope.Project(repo, new ViewFilter(true, null, null, new HashSet<string>())).Objects[point].Get(AccessPoints.PrivateAccess), "« tout » garde l'état");
        });

        Test("import : l'application par son nom ou un autre nom ; inconnue ou ambiguë « à décider » ; un second import vérifie sans doubler", () =>
        {
            var repo = Seeded(out var app, out _);
            var other = repo.ActiveObjects.First(o => o.TypeKey == app.TypeKey && o.Id != app.Id);
            CreationPlan.AddAlias(other, "Appli RH", repo.Metamodel);
            var twin = new ArchObject { Id = "twin", Name = "Jumelle", TypeKey = app.TypeKey };
            repo.Objects[twin.Id] = twin;
            repo.Objects["twin2"] = new ArchObject { Id = "twin2", Name = "jumelle", TypeKey = app.TypeKey };
            var table = new SourceTable { Columns = { "URL", "Application", "Interne ou internet", "Statut accès privé", "Commentaire" } };
            void Row(string url, string name, string expo, string priv) => table.Rows.Add(new() { ["URL"] = url, ["Application"] = name, ["Interne ou internet"] = expo, ["Statut accès privé"] = priv });
            Row("HTTPS://RH.intra.local", app.Name, "interne", "publié");
            Row("https://paie.intra.local", "appli rh", "sur site", "à publier");
            Row("https://inconnue.fr", "Personne", "internet", "");
            Row("https://jumelle.fr", "Jumelle", "internet", "");
            Row("pas une adresse", app.Name, "interne", "");
            Row("https://paie.intra.local", "Appli RH", "interne", "");
            var first = AccessImport.Run(table, repo, "test", new DateOnly(2026, 12, 11), true);
            Equal("Interne ou internet", first.Columns["exposition"], "colonne reconnue");
            True(first.Ignored.SequenceEqual(new[] { "Commentaire" }), "colonne ignorée");
            Equal(1, first.Created, "créée : paie (rh est déjà connue)");
            Equal(1, first.Verified, "rh vérifiée");
            Equal(2, first.ToDecide, "inconnue et ambiguë");
            Equal(AccessImport.Known, first.Lines[0].State, "rh, adresse normale, déjà connue");
            Equal(AccessImport.Rejected, first.Lines[4].State, "texte refusé");
            Equal(AccessImport.Rejected, first.Lines[5].State, "doublon du fichier");
            var paie = AccessPoints.Of(repo, other.Id).Single();
            Equal(AccessPoints.ToPublish, paie.PrivateAccess, "état importé");
            Equal(Validation.Proposed, repo.Objects[paie.Id].ValidationStatus, "arrive « Proposé »");
            Equal(AccessPoints.Published, AccessPoints.Of(repo, app.Id).Single().PrivateAccess, "rh mise à jour");
            Equal("2026-12-11", AccessPoints.Of(repo, app.Id).Single().VerifiedOn, "vérifiée à la date de l'import");
            var count = repo.Objects.Count;
            var second = AccessImport.Run(table, repo, "test", new DateOnly(2026, 12, 12), true);
            True(second.Created == 0 && second.Verified == 2 && repo.Objects.Count == count, "rien de doublé");
        });

        var dir = ExampleDatasetTests.Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable, contrôles d'API ignorés)"); return; }
        var web = Path.Combine(Path.GetTempPath(), "ae-web-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(web, "statique"));
        File.WriteAllText(Path.Combine(web, "statique", "app.js"), "/* interface */");
        WorkflowApiTests.Rig Rig() => new(path =>
        {
            var repo = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
            var actor = repo.Metamodel.Transcoding.Elements.First(r => r.ArchimateType == "BusinessActor").TypeKey;
            repo.Objects["org-fa"] = new ArchObject { Id = "org-fa", Name = "Finances et achats", TypeKey = actor };
            CreationPlan.AddAlias(repo.Objects["org-fa"], "DAF", repo.Metamodel);
            repo.Metamodel.Property(AccessPoints.Solution)!.AllowedValues.Add(SolutionName);
            new JsonFileStore(path).Save(repo);
        }, "--webroot=" + web);
        string Treso(WorkflowApiTests.Rig rig) => App(rig, "TRESO");
        string App(WorkflowApiTests.Rig rig, string name) => WorkflowApiTests.Client.Json(rig.Admin.Get("/api/objects?q=" + name)).GetProperty("items").EnumerateArray()
            .First(o => o.GetProperty("name").GetString() == name).GetProperty("id").GetString()!;

        Test("fiche : ajouter une adresse ; doublon refusé ; déjà déclarée ailleurs, confirmée ; marquer publiée ; retirer", () =>
        {
            using var rig = Rig();
            var id = Treso(rig);
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Post($"/api/objects/{id}/acces", new { address = "https://treso.intra.local" }).StatusCode, "exposition à choisir");
            var added = rig.Contributor.Post($"/api/objects/{id}/acces", new { address = "HTTPS://Treso.intra.local", exposure = "réseau interne", privateAccess = "à publier", solution = SolutionName });
            Equal(HttpStatusCode.OK, added.StatusCode, added.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Post($"/api/objects/{id}/acces", new { address = "https://treso.intra.local", exposure = "internet" }).StatusCode, "doublon");
            var other = App(rig, "GEST-DROITS");
            Equal(HttpStatusCode.Conflict, rig.Contributor.Post($"/api/objects/{other}/acces", new { address = "https://treso.intra.local", exposure = "réseau interne" }).StatusCode, "déjà déclarée ailleurs");
            Equal(HttpStatusCode.OK, rig.Contributor.Post($"/api/objects/{other}/acces", new { address = "https://treso.intra.local", exposure = "réseau interne", force = true }).StatusCode, "confirmée");
            var point = WorkflowApiTests.Client.Json(rig.Admin.Get($"/api/objects/{id}/acces")).GetProperty("points")[0];
            Equal("HTTPS", point.GetProperty("protocol").GetString(), "protocole déduit");
            var list = WorkflowApiTests.Client.Json(rig.Admin.Get("/api/acces/distance"));
            Equal("a-publier", list[0].GetProperty("group").GetString(), "à publier d'abord");
            Equal(HttpStatusCode.OK, rig.Contributor.Post($"/api/objects/{id}/acces/publie", new { pointId = point.GetProperty("id").GetString() }).StatusCode, "marquer publiée");
            Equal("publié", WorkflowApiTests.Client.Json(rig.Admin.Get($"/api/objects/{id}/acces")).GetProperty("points")[0].GetProperty("privateAccess").GetString(), "publiée");
            var csv = rig.Admin.Get("/api/acces/distance.csv?groupe=publies").Content.ReadAsStringAsync().GetAwaiter().GetResult();
            True(csv.Contains("\"hôte\";\"protocole\";\"port\";\"application\"") && csv.Contains("\"treso.intra.local\";\"HTTPS\";\"443\""), "export dans l'ordre de configuration : " + csv);
            Equal(HttpStatusCode.OK, rig.Contributor.Post($"/api/objects/{id}/acces/retrait", new { pointId = point.GetProperty("id").GetString() }).StatusCode, "retirée");
            Equal(0, WorkflowApiTests.Client.Json(rig.Admin.Get($"/api/objects/{id}/acces")).GetProperty("points").GetArrayLength(), "plus d'adresse");
        });

        Test("vue Métier : l'adresse et la valeur réduite ; ni état, ni solution, ni date ; la liste A10 et l'import répondent 403", () =>
        {
            using var rig = Rig();
            var id = Treso(rig);
            Equal(HttpStatusCode.OK, rig.Admin.Post($"/api/objects/{id}/acces", new { address = "https://treso.intra.local", exposure = "réseau interne", privateAccess = "à publier", solution = SolutionName }).StatusCode, "ajoutée");
            Equal(HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "metier", organisation = "org-fa" }).StatusCode, "aperçu");
            var body = rig.Admin.Get($"/api/objects/{id}/acces").Content.ReadAsStringAsync().GetAwaiter().GetResult();
            True(body.Contains("treso.intra.local") && body.Contains(AccessPoints.NotRemote), "adresse et valeur réduite : " + body);
            True(!body.Contains("à publier") && !body.Contains(SolutionName) && !body.Contains("\"verifiedOn\":\"20"), "ni état, ni solution, ni date : " + body);
            Equal(HttpStatusCode.Forbidden, rig.Admin.Get("/api/acces/distance").StatusCode, "A10 fermée");
            Equal(HttpStatusCode.Forbidden, rig.Admin.Get("/api/acces/distance.csv").StatusCode, "export fermé");
            Equal(HttpStatusCode.Forbidden, rig.Admin.Post("/api/import/acces/analyse?name=a.csv", new { }).StatusCode, "import fermé");
            Equal(HttpStatusCode.NoContent, rig.Admin.Send(HttpMethod.Delete, "/api/apercu").StatusCode, "quitter");
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "metier", organisation = "org-fa" });
            Equal(HttpStatusCode.OK, r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            using var zip = new System.IO.Compression.ZipArchive(r.Content.ReadAsStream());
            var all = string.Concat(zip.Entries.Where(e => e.FullName.StartsWith("data/")).Select(e => new StreamReader(e.Open()).ReadToEnd()));
            // Décision 988234c : l'adresse interne ne sort pas du fichier ; la valeur réduite, si.
            True(!all.Contains("treso.intra.local") && all.Contains(AccessPoints.NotRemote) && !all.Contains("Passerelle"), "export : ni l'adresse interne, ni la solution");
        });

        Test("import par l'API : analyse sans écrire, puis import ; réservé à l'administrateur", () =>
        {
            using var rig = Rig();
            var csv = "URL;Application;Interne ou internet;Accès privé\nhttps://treso.intra.local;TRESO;interne;à publier\nhttps://x.fr;Inconnue;internet;\n";
            var bytes = Encoding.UTF8.GetBytes(csv);
            var token = WorkflowApiTests.Client.Json(rig.Admin.Get("/api/auth/session")).GetProperty("csrfToken").GetString()!;
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/import/acces/analyse?name=inventaire.csv") { Content = new ByteArrayContent(bytes) };
            request.Headers.Add("X-CSRF-TOKEN", token);
            var analysed = WorkflowApiTests.Client.Json(rig.Admin.SendRaw(request));
            True(analysed.GetProperty("created").GetInt32() == 1 && analysed.GetProperty("toDecide").GetInt32() == 1 && !analysed.GetProperty("applied").GetBoolean(), "analyse");
            Equal(0, WorkflowApiTests.Client.Json(rig.Admin.Get($"/api/objects/{Treso(rig)}/acces")).GetProperty("points").GetArrayLength(), "rien d'écrit");
            Equal(HttpStatusCode.Forbidden, rig.Contributor.Post("/api/import/acces", new { name = "inventaire.csv", content = Convert.ToBase64String(bytes) }).StatusCode, "contributeur refusé");
            var done = WorkflowApiTests.Client.Json(rig.Admin.Post("/api/import/acces", new { name = "inventaire.csv", content = Convert.ToBase64String(bytes) }));
            Equal(1, done.GetProperty("created").GetInt32(), "importée");
            Equal(1, WorkflowApiTests.Client.Json(rig.Admin.Get($"/api/objects/{Treso(rig)}/acces")).GetProperty("points").GetArrayLength(), "point créé");
            var undecided = rig.Admin.Post("/api/import/acces/a-decider", new { name = "inventaire.csv", content = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv + "https://y.fr;=Inconnue();internet;\n")) });
            var text = undecided.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            True(text.Contains("\"Inconnue\"") && text.Contains("\"'=Inconnue()\"") && !text.Contains("TRESO"), "lignes à décider, formule neutralisée : " + text);
        });
    }

    /// <summary>Un référentiel neuf avec deux applications, dont une avec un point interne « à publier » et sa solution.</summary>
    private static Repository Seeded(out ArchObject app, out string point)
    {
        var repo = new Repository();
        var type = repo.Metamodel.FirstTypeWith(Roles.Application)!.Key;
        app = new ArchObject { Id = "rh", Name = "RH-PAIE", TypeKey = type };
        repo.Objects[app.Id] = app;
        repo.Objects["gmao"] = new ArchObject { Id = "gmao", Name = "GMAO", TypeKey = type };
        repo.Metamodel.Property(AccessPoints.Solution)!.AllowedValues.Add(SolutionName);
        point = AccessPoints.Upsert(repo, app, null, new AccessValues("https://rh.intra.local", null, AccessPoints.Internal, "agents", AccessPoints.ToPublish, SolutionName,
            new DateOnly(2026, 11, 2)), "test", Validation.Draft, "test");
        return repo;
    }
}
