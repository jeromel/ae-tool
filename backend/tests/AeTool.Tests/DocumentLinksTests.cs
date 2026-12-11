using System.Net;
using System.Text.Json;
using AeTool.Api.Storage;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Paquet L (décision 032 §1) : type « lien », réglages du métamodèle livrés, liens dans les vues et l'export.</summary>
public static class DocumentLinksTests
{
    private const string Sharepoint = "https://hydreane.sharepoint.com/sites/dsi/Dossier%20TRESO.docx";
    private const string Hidden = "https://hydreane.sharepoint.com/sites/daf/Budget%20interne.xlsx";
    private const string LocalPath = @"\\srv-fichiers\daf\Contrats\editeur-treso.pdf";

    public static void Run()
    {
        Console.WriteLine("Liens vers des documents et réglages du métamodèle (032, paquet L)");

        Test("lien : une ligne par lien ; https, http et chemin de fichier acceptés ; javascript: et data: refusés", () =>
        {
            var links = DocumentLinks.Parse($"Dossier | {Sharepoint} | exporté\nhttp://intranet/regle\nContrat | {LocalPath}");
            Equal(3, links.Count, "trois liens");
            True(links[0].Exported && links[0].IsWeb && !links[2].IsWeb && DocumentLinks.IsLocal(links[2].Address), "web, exporté, chemin");
            Equal($"Dossier | {Sharepoint} | exporté\nhttp://intranet/regle\nContrat | {LocalPath}", DocumentLinks.Format(links), "aller-retour du format");
            Equal(null, DocumentLinks.Problem($"{Sharepoint}\nC:\\Docs\\a.xlsx"), "accepté");
            True(DocumentLinks.Problem("Piège | javascript:alert(1)") is not null && DocumentLinks.Problem("data:text/html,x") is not null, "refusé");
            Equal("Dossier | " + Sharepoint + " | exporté", DocumentLinks.ForView($"Dossier | {Sharepoint} | exporté\nCaché | {Hidden}\nContrat | {LocalPath} | exporté"),
                "une vue : le lien web coché seulement ; un chemin coché ne sort pas");
        });

        Test("mise à niveau 7 → 8 : « Documents », listes de l'origine et du protocole, données et souveraineté ; un réglage local reste", () =>
        {
            var old = new Repository();
            old.Metamodel.PropertyDefinitions.RemoveAll(d => d.Key is DocumentLinks.Property or ShippedProperties.Origin or "data.temperature");
            var protocol = old.Metamodel.Property("connect.protocol")!;
            protocol.DataType = PropertyTypes.Text;
            protocol.AllowedValues.Clear();
            var custom = old.Metamodel.EnsureProperty("code.source");
            custom.Label = "Sources détenues (réglé à la main)";
            old.SchemaVersion = 7;
            var repo = RepositoryUpgrader.Read(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(old)), out var upgraded);
            True(upgraded, "mis à niveau");
            Equal(PropertyTypes.Link, repo.Metamodel.Property(DocumentLinks.Property)?.DataType, "type lien");
            var p = repo.Metamodel.Property("connect.protocol")!;
            True(p.DataType == PropertyTypes.List && p.AllowedValues.Contains("Kerberos") && p.AllowedValues.Contains("SQL direct") && p.AllowedValues.Count == 17, "liste des protocoles");
            True(repo.Metamodel.Property(ShippedProperties.Origin)!.AllowedValues.Contains(ShippedProperties.BusinessDeveloped), "origine « développement métier »");
            Equal("Développement métier", PropertyLabels.ValueLabel(ShippedProperties.Origin, ShippedProperties.BusinessDeveloped), "affichée en français");
            True(repo.Metamodel.Property("data.temperature") is not null && repo.Metamodel.Property(ShippedProperties.Directory) is not null, "données, annuaire");
            Equal("Sources détenues (réglé à la main)", repo.Metamodel.Property("code.source")!.Label, "un réglage local n'est pas écrasé");
        });

        Test("protocole : une valeur hors liste (venue d'Archi) est gardée et signalée ; la casse ne compte pas", () =>
        {
            var repo = new Repository();
            var app = repo.Metamodel.FirstTypeWith(Roles.Application)!.Key;
            repo.Objects["a"] = new ArchObject { Id = "a", Name = "A", TypeKey = app };
            repo.Objects["b"] = new ArchObject { Id = "b", Name = "B", TypeKey = app };
            var flow = repo.Metamodel.RelationshipTypes.First(t => t.Roles.Contains(Roles.Flow)).Key;
            repo.Relationships["f1"] = new Relationship { Id = "f1", TypeKey = flow, SourceId = "a", TargetId = "b", Properties = { new() { Key = "connect.protocol", Value = "Oracle Net" } } };
            repo.Relationships["f2"] = new Relationship { Id = "f2", TypeKey = flow, SourceId = "b", TargetId = "a", Properties = { new() { Key = "connect.protocol", Value = "https" } } };
            var issues = Conformity.Check(repo).Where(i => i.Code == "valeur-hors-liste").ToList();
            True(issues.Count == 1 && issues[0].Id == "f1", "signalée : " + string.Join(" ; ", issues.Select(i => i.Message)));
            Equal("Oracle Net", repo.Relationships["f1"].Properties[0].Value, "gardée");
        });

        Test("Archi : un lien part comme un texte et revient ; une ligne javascript: ne s'importe pas", () =>
        {
            var repo = Imported(out _);
            var app = repo.ActiveObjects.First(o => o.Name == "ITSM-SUITE");
            app.Set(DocumentLinks.Property, $"Dossier | {Sharepoint} | exporté\nPiège | javascript:alert(1)\nContrat | {LocalPath}");
            var xml = ArchimateExchange.Export(repo).ToString();
            True(xml.Contains("Dossier | https://"), "parti en texte");
            var back = new Repository();
            using var s = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
            ArchimateExchange.Import(s, back);
            Equal($"Dossier | {Sharepoint} | exporté\nContrat | {LocalPath}", back.ActiveObjects.First(o => o.Name == "ITSM-SUITE").Get(DocumentLinks.Property), "revenu, sans la ligne refusée");
        });

        var dir = ExampleDatasetTests.Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable, contrôles d'API ignorés)"); return; }
        var web = Path.Combine(Path.GetTempPath(), "ae-web-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(web, "statique"));
        File.WriteAllText(Path.Combine(web, "statique", "app.js"), "/* interface */");
        WorkflowApiTests.Rig Rig(string? documentation = null) => new(path =>
        {
            var repo = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
            var actor = repo.Metamodel.Transcoding.Elements.First(r => r.ArchimateType == "BusinessActor").TypeKey;
            repo.Objects["org-fa"] = new ArchObject { Id = "org-fa", Name = "Finances et achats", TypeKey = actor };
            CreationPlan.AddAlias(repo.Objects["org-fa"], "DAF", repo.Metamodel);
            var treso = repo.ActiveObjects.First(o => o.Name == "TRESO");
            treso.Set(DocumentLinks.Property, $"Dossier TRESO | {Sharepoint} | exporté\nBudget interne | {Hidden}\nContrat | {LocalPath}");
            if (documentation is not null) treso.Documentation = documentation;
            new JsonFileStore(path).Save(repo);
        }, "--webroot=" + web);
        string Treso(WorkflowApiTests.Rig rig) => WorkflowApiTests.Client.Json(rig.Admin.Get("/api/objects?q=TRESO")).GetProperty("items")[0].GetProperty("id").GetString()!;

        Test("fiche : ajouter un lien ; javascript: refusé ; un chemin ne se coche pas ; la recherche trouve l'adresse", () =>
        {
            using var rig = Rig();
            var id = Treso(rig);
            Equal(HttpStatusCode.BadRequest, rig.Admin.Post($"/api/objects/{id}/documents", new { address = "javascript:alert(1)", label = "Piège", exported = true }).StatusCode, "javascript: refusé");
            Equal(HttpStatusCode.BadRequest, rig.Admin.Post($"/api/objects/{id}/documents", new { address = "https://a.fr/x", label = "Avant | après", exported = false }).StatusCode, "« | » refusé dans le libellé");
            Equal(HttpStatusCode.BadRequest, rig.Admin.Post($"/api/objects/{id}/documents", new { address = "https://a.fr/x|y", label = "X", exported = false }).StatusCode, "« | » refusé dans l'adresse");
            var added = rig.Admin.Post($"/api/objects/{id}/documents", new { address = @"C:\Docs\note.docx", label = "Note", exported = true });
            Equal(HttpStatusCode.OK, added.StatusCode, "chemin accepté");
            Equal("Document ajouté.", WorkflowApiTests.Client.Json(added).GetProperty("message").GetString(), "réponse JSON, lue par l'interface");
            Equal(HttpStatusCode.NoContent, rig.Admin.Post($"/api/objects/{id}/documents/export", new { address = @"C:\Docs\note.docx", exported = true }).StatusCode, "un chemin ne se coche pas");
            var value = WorkflowApiTests.Client.Json(rig.Admin.Get($"/api/objects/{id}")).GetProperty("properties").EnumerateArray()
                .First(p => p.GetProperty("key").GetString() == DocumentLinks.Property).GetProperty("value").GetString()!;
            True(value.EndsWith(@"Note | C:\Docs\note.docx"), "ajouté sans la case : " + value);
            Equal(1, WorkflowApiTests.Client.Json(rig.Admin.Get("/api/objects?q=Budget%20interne")).GetProperty("total").GetInt32(), "recherche dans les liens (U14)");
            Equal(HttpStatusCode.OK, rig.Admin.Post($"/api/objects/{id}/documents/retrait", new { address = @"C:\Docs\note.docx" }).StatusCode, "retiré");
        });

        Test("vue : seul le lien coché sort, avec son adresse ; le lien non coché et le chemin ne sortent pas", () =>
        {
            using var rig = Rig();
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "metier", organisation = "org-fa" });
            Equal(HttpStatusCode.OK, r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            using var zip = new System.IO.Compression.ZipArchive(r.Content.ReadAsStream());
            var all = string.Concat(zip.Entries.Where(e => e.FullName.StartsWith("data/")).Select(e => new StreamReader(e.Open()).ReadToEnd()));
            True(all.Contains("Dossier%20TRESO.docx"), "lien coché exporté");
            True(!all.Contains("Budget%20interne") && !all.Contains("srv-fichiers"), "ni le lien non coché, ni le chemin");
        });

        Test("export : un chemin local recopié dans un texte gardé est une fuite ; l'export est refusé", () =>
        {
            using var rig = Rig("Contrat rangé sous " + LocalPath + ".");
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "metier", organisation = "org-fa" });
            Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode, "refusé");
            True(WorkflowApiTests.Client.Json(r).GetProperty("error").GetString()!.Contains("srv-fichiers"), "la chaîne trouvée est dite");
        });
    }
}
