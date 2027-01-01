using AeTool.Application.Qualification;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using System.IO.Compression;
using System.Text;
using AeTool.Api.Auth;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Import des dessins draw.io : lecture des formats, reconnaissance ArchiMate, rapprochement, vues et rejeu.</summary>
public static class DrawioTests
{
    private const string App = "html=1;whiteSpace=wrap;fillColor=#99ffff;shape=mxgraph.archimate3.application;appType=comp;archiType=square;";
    private const string FlowLine = "html=1;endArrow=block;dashed=1;elbow=vertical;endFill=1;";

    /// <summary>Une page : ITSM-SUITE (existe), PORTAIL CLIENT (nouveau), un rectangle ordinaire, un conteneur et ses enfants, des liens.</summary>
    public static string Page(string extraCells = "") => $"""
        <mxGraphModel><root>
          <mxCell id="0"/><mxCell id="1" parent="0"/>
          <mxCell id="a" value="ITSM-SUITE" style="{App}" vertex="1" parent="1"><mxGeometry x="40" y="40" width="120" height="55" as="geometry"/></mxCell>
          <mxCell id="b" value="&lt;b&gt;Portail&lt;/b&gt;&lt;br&gt;client" style="{App}" vertex="1" parent="1"><mxGeometry x="300" y="40" width="120" height="55" as="geometry"/></mxCell>
          <mxCell id="c" value="Note libre" style="rounded=0;whiteSpace=wrap;html=1;" vertex="1" parent="1"><mxGeometry x="40" y="200" width="100" height="40" as="geometry"/></mxCell>
          <mxCell id="z" value="Zone usine" style="swimlane;" vertex="1" parent="1"><mxGeometry x="500" y="200" width="200" height="120" as="geometry"/></mxCell>
          <mxCell id="z1" value="REPORTING-SERVICE" style="rounded=1;" vertex="1" parent="z"><mxGeometry x="20" y="40" width="120" height="50" as="geometry"/></mxCell>
          <mxCell id="e1" value="tickets" style="{FlowLine}" edge="1" parent="1" source="a" target="b"><mxGeometry relative="1" as="geometry"><Array as="points"><mxPoint x="230" y="20"/></Array></mxGeometry></mxCell>
          <mxCell id="e2" style="endArrow=classic;html=1;" edge="1" parent="1" source="a" target="c"><mxGeometry relative="1" as="geometry"/></mxCell>
          <mxCell id="e3" style="endArrow=block;dashed=1;endFill=1;" edge="1" parent="1" source="a" target="z1"><mxGeometry relative="1" as="geometry"/></mxCell>
          <mxCell id="e4" style="endArrow=classic;" edge="1" parent="1" source="a"><mxGeometry relative="1" as="geometry"><mxPoint x="10" y="10" as="targetPoint"/></mxGeometry></mxCell>
          {extraCells}
        </root></mxGraphModel>
        """;

    /// <summary>Schéma BPMN dessiné avec des formes ordinaires, comme le font beaucoup d'équipes : pool, couloirs, cercles, losange.</summary>
    private const string Bpmn = """
        <mxGraphModel><root>
          <mxCell id="0"/><mxCell id="1" parent="0"/>
          <mxCell id="pool" value="Pool" style="swimlane;html=1;childLayout=stackLayout;horizontal=0;startSize=20;" vertex="1" parent="1"><mxGeometry x="120" y="120" width="450" height="360" as="geometry"/></mxCell>
          <mxCell id="l1" value="Demandeur" style="swimlane;html=1;startSize=20;horizontal=0;" vertex="1" parent="pool"><mxGeometry x="20" width="430" height="120" as="geometry"/></mxCell>
          <mxCell id="start" value="" style="ellipse;whiteSpace=wrap;html=1;" vertex="1" parent="l1"><mxGeometry x="40" y="40" width="40" height="40" as="geometry"/></mxCell>
          <mxCell id="t1" value="Créer demande d'achat" style="rounded=0;whiteSpace=wrap;html=1;" vertex="1" parent="l1"><mxGeometry x="120" y="30" width="80" height="60" as="geometry"/></mxCell>
          <mxCell id="t2" value="Acheter produit" style="rounded=0;whiteSpace=wrap;html=1;" vertex="1" parent="l1"><mxGeometry x="240" y="30" width="80" height="60" as="geometry"/></mxCell>
          <mxCell id="l2" value="Valideur" style="swimlane;html=1;startSize=20;horizontal=0;" vertex="1" parent="pool"><mxGeometry x="20" y="120" width="430" height="120" as="geometry"/></mxCell>
          <mxCell id="gw" value="Valide ?" style="rhombus;whiteSpace=wrap;html=1;" vertex="1" parent="l2"><mxGeometry x="260" y="40" width="40" height="40" as="geometry"/></mxCell>
          <mxCell id="l3" value="Lane 3" style="swimlane;html=1;startSize=20;horizontal=0;" vertex="1" parent="pool"><mxGeometry x="20" y="240" width="430" height="120" as="geometry"/></mxCell>
          <mxCell id="s1" style="endArrow=classic;html=1;" edge="1" parent="l1" source="start" target="t1"><mxGeometry relative="1" as="geometry"/></mxCell>
          <mxCell id="s2" style="endArrow=classic;html=1;" edge="1" parent="pool" source="gw" target="t2"><mxGeometry relative="1" as="geometry"/></mxCell>
        </root></mxGraphModel>
        """;

    private static string File(params (string Id, string Name, string Content)[] pages) =>
        "<mxfile host=\"drawio\">" + string.Concat(pages.Select(p => $"<diagram id=\"{p.Id}\" name=\"{p.Name}\">{p.Content}</diagram>")) + "</mxfile>";

    /// <summary>Compression telle que draw.io l'écrit : encodage d'URL, deflate brut, base64.</summary>
    private static string Packed(string xml)
    {
        using var ms = new MemoryStream();
        using (var deflate = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            deflate.Write(Encoding.UTF8.GetBytes(Uri.EscapeDataString(xml)));
        return Convert.ToBase64String(ms.ToArray());
    }

    private static Stream S(string text) => new MemoryStream(Encoding.UTF8.GetBytes(text));
    private static DrawioItem Item(DrawioAnalysis a, string key) => a.Items.Single(i => i.Key == key);

    public static void Run()
    {
        Test("Retour draw.io : propriété métier concurrente et autorité CMDB", () =>
        {
            var repo = new Repository();
            repo.Metamodel.PropertyDefinitions.Add(new PropertyDefinition { Key = "suivi", Label = "Suivi" });
            var obj = new ArchObject { Id = "fiche", Name = "Facturation", TypeKey = "application" };
            obj.Set("suivi", "Local");
            repo.Objects[obj.Id] = obj;
            var view = new Diagram { Id = "vue", Nodes = [new DiagramNode { Id = "app", ElementId = obj.Id, W = 100, H = 50 }] };
            var page = new DrawingPage("v", [new("app", obj.Id, obj.Name, new Box(0,0,100,50), "1")], []);
            var baseline = new DrawingBaseline("", new() { [obj.Id] = [new() { Key = "suivi", Value = "Initial" }] });
            DrawingReturn Compare() => new(repo, view, page, page, baseline, new()
            {
                ["app"] = new("app", obj.Name, obj.TypeKey, obj.Id, null, null, null, null, null, null, "",
                    new() { ["suivi"] = "Dessin", ["inconnue"] = "ignorée" })
            });
            var diff = Compare();
            True(diff.Rows.Single().Conflict, "conflit de propriété");
            Equal("Initial", diff.Rows.Single().Before, "valeur à l’export");
            repo.FieldOrigins[obj.Id] = new() { ["suivi"] = new() { Authority = "cmdb" } };
            var locked = Compare();
            True(locked.Token != diff.Token && locked.Rows.Single().Locked, "autorité prioritaire");
            try { locked.Apply(repo, view, [0], "test"); throw new Exception("écriture acceptée"); }
            catch (ArgumentException) { }
            Equal("Local", obj.Get("suivi"), "valeur intacte");
            repo.FieldOrigins.Clear();
            Compare().Apply(repo, view, [0], "test");
            Equal("Dessin", obj.Get("suivi"), "arbitrage");
            True(obj.Get("inconnue") == null, "pas de création hors métamodèle");
        });

        Test("Retour draw.io : séquence BPMN, validation atomique, condition et renommage liés", () =>
        {
            using var server = new ApiTests.Server();
            var client = server.Client;
            var content = Convert.ToBase64String(Encoding.UTF8.GetBytes(File(("p1", "Atelier", Page()))));
            var import = client.PostAsJsonAsync("/api/import/drawio", new { name = "atelier.drawio", content }).Result;
            var id = import.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>().Result.GetProperty("views")[0].GetString();
            var path = "/api/import/qualification/drawing/" + id;
            XElement Export() => XElement.Parse(client.PostAsJsonAsync(path + "/export", new { }).Result.EnsureSuccessStatusCode().Content.ReadAsStringAsync().Result);
            JsonElement Compare(XElement xml) => client.PostAsJsonAsync(path + "/compare", new { content = xml.ToString() })
                .Result.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>().Result;
            System.Net.HttpStatusCode Apply(XElement xml, JsonElement review, params int[] indexes) =>
                client.PostAsJsonAsync(path + "/apply", new { content = xml.ToString(), token = review.GetProperty("token").GetString(), indexes }).Result.StatusCode;
            var xml = Export();
            var root = xml.Descendants("root").Single();
            foreach (var name in new[] { "Contrôler la facture", "Valider le montant", "Demander un avis" })
                root.Add(new XElement("mxCell", new XAttribute("id", "n" + name[0]), new XAttribute("value", name),
                    new XAttribute("style", "shape=mxgraph.bpmn.task;"), new XAttribute("vertex", "1"), new XAttribute("parent", "1"),
                    new XElement("mxGeometry", new XAttribute("width", "150"), new XAttribute("height", "50"), new XAttribute("as", "geometry"))));
            root.Add(XElement.Parse("""<mxCell id="sequence" value="Conforme" source="nC" target="nV" edge="1" parent="1" style="endArrow=classic;"/>"""));
            var review = Compare(xml);
            Equal(4, review.GetProperty("rows").GetArrayLength(), review.ToString());
            Equal(System.Net.HttpStatusCode.BadRequest, Apply(xml, review, 0, 3), "extrémité manquante");
            Equal(4, Compare(xml).GetProperty("rows").GetArrayLength(), "aucune écriture partielle");
            Equal(System.Net.HttpStatusCode.OK, Apply(xml, review, 0, 1, 2, 3), "créations");
            Equal(0, Compare(xml).GetProperty("rows").GetArrayLength(), "rejeu");
            var next = Export();
            XElement Find(string key) => next.Descendants("object").Single(n => (string?)n.Attribute("id") == key);
            Find("nC").SetAttributeValue("label", "Examiner la facture");
            Find("sequence").SetAttributeValue("label", "Avis requis");
            Find("sequence").Element("mxCell")!.SetAttributeValue("target", "nD");
            var second = Compare(next);
            Equal(2, second.GetProperty("rows").GetArrayLength(), second.ToString());
            Equal(System.Net.HttpStatusCode.OK, Apply(next, second, 0, 1), "renommage et redirection");
            next = Export();
            Equal("Avis requis", (string?)Find("sequence").Attribute("label"), "condition");
            Equal("nD", (string?)Find("sequence").Element("mxCell")!.Attribute("target"), "destination");
            Equal("Examiner la facture", (string?)Find("nC").Attribute("label"), "nom");
        });

        Test("Retour draw.io : groupe déplacé en bloc et enfant regroupé localement", () =>
        {
            var repo = new Repository();
            var child = new DiagramNode { Id = "child", X = 20, Y = 40, W = 50, H = 30 };
            var group = new DiagramNode { Id = "group", W = 120, H = 100, Children = [child] };
            var view = new Diagram { Id = "vue", Nodes = [group] };
            DrawingPage PageAt(int x) => new("v", [
                new("group", null, "Couloir", new Box(x, 0, 120, 100), "1"),
                new("child", null, "Tâche", new Box(x + 20, 40, 50, 30), "group")], []);
            var review = new DrawingLayout(repo, view, PageAt(0), PageAt(50));
            try { review.Apply(repo, view, [0], "test"); throw new Exception("sélection partielle acceptée"); }
            catch (ArgumentException) { }
            True(view.Layout == null, "aucune écriture");
            Equal(2, review.Apply(repo, view, [0, 1], "test"), "groupe complet");
            Equal(70, view.Placed(child).X, "coordonnée absolue enfant");
            group.Children.Clear();
            view.Nodes.Add(child);
            var next = new DrawingLayout(repo, view, PageAt(50), PageAt(100));
            True(next.Rows.All(r => r.Id != "child"), "parent modifié localement");
        });

        Test("Retour draw.io : copie, groupe, conflit, sélection, rejeu et version étrangère", () =>
        {
            using var server = new ApiTests.Server();
            var client = server.Client;
            var content = Convert.ToBase64String(Encoding.UTF8.GetBytes(File(("p1", "Atelier", Page()), ("p2", "Autre", Page()))));
            var import = client.PostAsJsonAsync("/api/import/drawio", new { name = "atelier.drawio", content }).Result;
            var views = import.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>().Result.GetProperty("views");
            var id = views[0].GetString();
            const string root = "/api/import/qualification/drawing/";
            var path = root + id;
            var xml = client.PostAsJsonAsync(path + "/export", new { }).Result.EnsureSuccessStatusCode().Content.ReadAsStringAsync().Result;
            var page = DrawioReader.Read(S(xml)).Single();
            var doc = XElement.Parse(xml);
            var shape = doc.Descendants("object").Single(n => (string?)n.Attribute("label") == "Note libre");
            var key = (string)shape.Attribute("id")!;
            shape.Descendants("mxGeometry").Single().SetAttributeValue("x", 98);
            shape.SetAttributeValue("label", "Ne pas renommer");
            var changed = new { content = doc.ToString() };
            var box = new Box(60, 200, 100, 40);
            client.PutAsJsonAsync($"/api/diagrams/{id}/layout", new { boxes = new Dictionary<string,Box> { [key] = box } }).Result.EnsureSuccessStatusCode();
            var review = client.PostAsJsonAsync(path + "/compare", changed).Result.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>().Result;
            Equal(1, review.GetProperty("rows").GetArrayLength(), "géométrie absolue des enfants inchangée");
            True(review.GetProperty("rows")[0].GetProperty("conflict").GetBoolean(), "conflit de position");
            Equal(1, review.GetProperty("warnings").GetArrayLength(), "libellé ignoré");
            var payload = new { changed.content, token = review.GetProperty("token").GetString(), indexes = new[] { 0 } };
            client.PostAsJsonAsync(path + "/apply", payload).Result.EnsureSuccessStatusCode();
            Equal(System.Net.HttpStatusCode.Conflict, client.PostAsJsonAsync(path + "/apply", payload).Result.StatusCode, "aperçu périmé");
            Equal(System.Net.HttpStatusCode.BadRequest, client.PostAsJsonAsync(root + views[1].GetString() + "/compare", changed).Result.StatusCode, "autre vue");
            var next = client.PostAsJsonAsync(path + "/export", new { }).Result.EnsureSuccessStatusCode().Content.ReadAsStringAsync().Result;
            var cell = DrawioReader.Read(S(next)).Single().Cells.Single(c => c.Id == key);
            Equal(98d, cell.X, "position enregistrée");
            Equal("Note libre", cell.Label, "libellé conservé");
            var packed = new { content = File((page.Id, page.Name, Packed(doc.Descendants("mxGraphModel").Single().ToString()))) };
            client.PostAsJsonAsync(path + "/compare", packed).Result.EnsureSuccessStatusCode();
        });

        Console.WriteLine("Import draw.io");

        Test("lecture : page en clair, page compressée et SVG modifiable donnent le même dessin", () =>
        {
            var plain = DrawioReader.Read(S(File(("p1", "Vue SI", Page()))));
            var packed = DrawioReader.Read(S(File(("p1", "Vue SI", Packed(Page())))));
            var svgContent = System.Security.SecurityElement.Escape(File(("p1", "Vue SI", Packed(Page()))));
            var svg = DrawioReader.Read(S($"<svg xmlns=\"http://www.w3.org/2000/svg\" content=\"{svgContent}\"><g/></svg>"));
            foreach (var pages in new[] { packed, svg })
            {
                Equal(1, pages.Count, "pages");
                Equal(plain[0].Cells.Count, pages[0].Cells.Count, "cellules");
                Equal("Vue SI", pages[0].Name, "nom de page");
            }
            var bare = DrawioReader.Read(S(Page()));
            Equal(plain[0].Cells.Count, bare[0].Cells.Count, "mxGraphModel seul");
        });

        Test("lecture : libellé HTML en texte brut, enfant en coordonnées de page", () =>
        {
            var page = DrawioReader.Read(S(File(("p1", "Vue", Page()))))[0];
            Equal("Portail\nclient", page.Cells.Single(c => c.Id == "b").Label, "libellé");
            var child = page.Cells.Single(c => c.Id == "z1");
            Equal(520.0, child.X, "x absolu"); Equal(240.0, child.Y, "y absolu");
        });

        Test("lecture : un fichier qui n'est pas un dessin est refusé avec un message clair", () =>
        {
            try { DrawioReader.Read(S("<html><body/></html>")); throw new Exception("aurait dû échouer"); }
            catch (InvalidDataException e) { True(e.Message.Contains("draw.io"), e.Message); }
            try { DrawioReader.Read(S("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")); throw new Exception("aurait dû échouer"); }
            catch (InvalidDataException e) { True(e.Message.Contains("SVG modifiable"), e.Message); }
        });

        Test("reconnaissance ArchiMate : formes par couche, couleur changée signalée, liens par leur tracé", () =>
        {
            DrawioCell Shape(string style) => new() { Vertex = true, Style = DrawioReader.ParseStyle(style) };
            DrawioCell Line(string style) => new() { Edge = true, Style = DrawioReader.ParseStyle(style) };
            Equal("ApplicationComponent", DrawioConcepts.Element(Shape(App))!.Concept);
            Equal("BusinessProcess", DrawioConcepts.Element(Shape("shape=mxgraph.archimate3.application;appType=proc;fillColor=#ffff99;"))!.Concept);
            Equal("TechnologyService", DrawioConcepts.Element(Shape("shape=mxgraph.archimate3.application;appType=serv;fillColor=#AFFFAF;"))!.Concept);
            var guessed = DrawioConcepts.Element(Shape("shape=mxgraph.archimate3.application;appType=proc;fillColor=#123456;"))!;
            Equal("ApplicationProcess", guessed.Concept); Equal(DrawioConcepts.Guessed, guessed.How);
            Equal("DataObject", DrawioConcepts.Element(Shape("shape=mxgraph.archimate3.businessObject;fillColor=#99ffff;"))!.Concept);
            Equal("Equipment", DrawioConcepts.Element(Shape("shape=mxgraph.archimate3.tech;techType=equipment;"))!.Concept);
            Equal("Stakeholder", DrawioConcepts.Element(Shape("shape=mxgraph.archimate3.application;appType=role;fillColor=#CCCCFF;"))!.Concept);
            Equal<DrawioConcept?>(null, DrawioConcepts.Element(Shape("rounded=1;whiteSpace=wrap;")));
            Equal("Flow", DrawioConcepts.Relation(Line(FlowLine))!.Concept);
            Equal("Triggering", DrawioConcepts.Relation(Line("endArrow=block;endFill=1;"))!.Concept);
            Equal("Realization", DrawioConcepts.Relation(Line("endArrow=block;endFill=0;dashed=1;"))!.Concept);
            Equal("Serving", DrawioConcepts.Relation(Line("endArrow=open;endFill=1;"))!.Concept);
            Equal("Composition", DrawioConcepts.Relation(Line("startArrow=diamondThin;startFill=1;endArrow=none;"))!.Concept);
            Equal("Aggregation", DrawioConcepts.Relation(Line("startArrow=diamondThin;startFill=0;endArrow=none;"))!.Concept);
            Equal<DrawioConcept?>(null, DrawioConcepts.Relation(Line("html=1;")), "flèche ordinaire");
        });

        Test("atelier interactif : une cible disparue invalide le lot avant création", () =>
        {
            var repo = Imported(out _);
            var before = Canonical(repo);
            var decisions = new Dictionary<string, DrawioDecision>
            {
                ["p1/a"] = new() { Action = DrawioItem.Link, TargetId = "disparu" },
                ["p1/b"] = new() { Action = DrawioItem.Create, TypeKey = "application" }
            };
            var result = DrawioImporter.Apply(S(File(("p1", "Vue", Page()))), "si.drawio", repo, "test", decisions, explicitOnly: true);
            True(result.Anomalies.Any(a => a.Code == "decision-obsolete"), "cible à revoir");
            Equal(before, Canonical(repo));
        });

        Test("atelier interactif : une proposition sans décision ne crée rien", () =>
        {
            var repo = Imported(out _);
            var before = repo.Objects.Count;
            DrawioImporter.Apply(S(File(("p1", "Vue", Page()))), "si.drawio", repo, "test", null, explicitOnly: true);
            Equal(before, repo.Objects.Count);
        });

        Test("analyse : rapproche par nom, propose de créer, garde le reste en dessin, sans rien écrire", () =>
        {
            var repo = Imported(out _);
            var before = Canonical(repo);
            var a = DrawioImporter.Analyse(S(File(("p1", "Vue SI", Page()))), "si.drawio", repo);
            Equal(before, Canonical(repo), "l'analyse n'écrit rien");
            var itsm = Item(a, "p1/a");
            Equal(DrawioItem.Link, itsm.Proposal, "ITSM-SUITE"); Equal("id-itsm", itsm.TargetId);
            var portal = Item(a, "p1/b");
            Equal(DrawioItem.Create, portal.Proposal, "Portail client"); Equal("Portail client", portal.Label); Equal("application", portal.TypeKey);
            Equal(DrawioItem.Drawing, Item(a, "p1/c").Proposal, "rectangle sans objet");
            Equal(DrawioItem.Link, Item(a, "p1/z1").Proposal, "forme ordinaire au nom d'un objet");
            Equal(DrawioItem.Create, Item(a, "p1/e1").Proposal, "flux ArchiMate vers un objet à créer");
            Equal(DrawioItem.Drawing, Item(a, "p1/e2").Proposal, "flèche ordinaire");
            Equal(DrawioItem.Link, Item(a, "p1/e3").Proposal, "flux existant ITSM-SUITE -> REPORTING-SERVICE");
            Equal("id-r3", Item(a, "p1/e3").TargetId);
            True(a.Anomalies.Any(x => x.Code == "lien-flottant"), "lien sans cible signalé");
        });

        Test("analyse : deux objets du même nom ne sont jamais choisis au hasard", () =>
        {
            var repo = Imported(out _);
            repo.Objects["id-twin"] = new ArchObject { Id = "id-twin", TypeKey = "application", Name = "ITSM SUITE" };
            var a = DrawioImporter.Analyse(S(File(("p1", "Vue", Page()))), "si.drawio", repo);
            var itsm = Item(a, "p1/a");
            Equal(DrawioItem.Drawing, itsm.Proposal); Equal(2, itsm.Candidates.Count, "candidats");
        });

        Test("analyse : un identifiant ou un type porté par la forme l'emporte sur le nom", () =>
        {
            var repo = Imported(out _);
            var extra = """
                <object id="d" label="Nom différent" ae.id="id-report"><mxCell style="rounded=1;" vertex="1" parent="1"><mxGeometry x="0" y="400" width="80" height="40" as="geometry"/></mxCell></object>
                <object id="f" label="Serveur batch" archimate.type="Node" vlan.id="12"><mxCell style="rounded=1;" vertex="1" parent="1"><mxGeometry x="200" y="400" width="80" height="40" as="geometry"/></mxCell></object>
                """;
            var a = DrawioImporter.Analyse(S(File(("p1", "Vue", Page(extra)))), "si.drawio", repo);
            Equal("arrondi", Item(a, "p1/f").Shape);
            Equal("12", Item(a, "p1/f").Properties!["vlan.id"]);
            Equal("id-report", Item(a, "p1/d").TargetId);
            Equal(DrawioConcepts.ByData, Item(a, "p1/f").ConceptHow);
            Equal(DrawioItem.Create, Item(a, "p1/f").Proposal);
        });

        Test("import : objets proposés à la validation, relation créée, une vue par page rangée dans son dossier", () =>
        {
            var repo = Imported(out _);
            var report = DrawioImporter.Apply(S(File(("p1", "Vue SI", Page()), ("p2", "Détail", Page()))), "si.drawio", repo, "claire", null);
            Equal(0, report.Anomalies.Count(x => x.Severity == "erreur"), "erreurs");
            var portal = repo.Objects.Values.Single(o => o.Name == "Portail client");
            Equal("Proposé", portal.ValidationStatus); Equal("drawio", portal.Source); Equal("claire", portal.ProposedBy);
            Equal("ApplicationComponent", portal.ArchimateType);
            Equal(1, repo.Objects.Values.Count(o => o.Name == "Portail client"), "un seul objet malgré deux pages");
            var flow = repo.Relationships.Values.Single(r => r.SourceId == "id-itsm" && r.TargetId == portal.Id);
            Equal("tickets", flow.Name);
            var views = repo.Diagrams.Values.Where(d => d.Source == "drawio").ToList();
            Equal(2, views.Count, "vues");
            var view = views.Single(v => v.Name == "Vue SI");
            var nodes = view.AllNodes().ToList();
            Equal("id-itsm", nodes.Single(n => n.Id.EndsWith("-a")).ElementId);
            Equal("Label", nodes.Single(n => n.Id.EndsWith("-c")).Kind);
            Equal("Note libre", nodes.Single(n => n.Id.EndsWith("-c")).Label);
            var zone = nodes.Single(n => n.Id.EndsWith("-z"));
            Equal("Container", zone.Kind); Equal(1, zone.Children.Count, "enfant dans sa zone");
            var e2 = view.Connections.Single(c => c.Id.EndsWith("-e2"));
            Equal("Line", e2.Kind); Equal<string?>(null, e2.RelationshipId);
            Equal("id-r3", view.Connections.Single(c => c.Id.EndsWith("-e3")).RelationshipId);
            Equal(1, view.Connections.Single(c => c.Id.EndsWith("-e1")).Bendpoints.Count, "point de passage");
            var folder = repo.Folders.Single(f => f.Source == "drawio");
            Equal(DrawioImporter.FolderLabel, folder.Label);
            Equal(2, folder.Children.Single(f => f.Label == "si.drawio").Entries.Count, "vues rangées");
            True(repo.Journal.Any(j => j.Action == "Import draw.io"), "journal");
        });

        Test("import rejoué : aucun doublon, aucune modification, et le lien survit à un renommage", () =>
        {
            var repo = Imported(out _);
            DrawioImporter.Apply(S(File(("p1", "Vue SI", Page()))), "si.drawio", repo, "claire", null);
            var before = Canonical(repo);
            var again = DrawioImporter.Apply(S(File(("p1", "Vue SI", Page()))), "si.drawio", repo, "claire", null);
            Equal(0, again.For("Objets").Added, "objets ajoutés"); Equal(0, again.For("Relations").Added, "relations ajoutées");
            Equal(1, again.For("Vues").Unchanged, "vue inchangée");
            Equal(before, Canonical(repo), "rien ne change");
            // Renommé dans l'outil, l'objet reste lié à sa forme grâce au lien gardé.
            repo.Objects.Values.Single(o => o.Name == "Portail client").Name = "Portail des abonnés";
            var a = DrawioImporter.Analyse(S(File(("p1", "Vue SI", Page()))), "si.drawio", repo);
            Equal(DrawioItem.Link, Item(a, "p1/b").Proposal);
        });

        Test("import : les choix de l'utilisateur l'emportent sur les propositions", () =>
        {
            var repo = Imported(out _);
            var decisions = new Dictionary<string, DrawioDecision>
            {
                ["p1/b"] = new() { Action = DrawioItem.Link, TargetId = "id-legacy" },
                ["p1/c"] = new() { Action = DrawioItem.Create, TypeKey = "noeud" },
                ["p1/z1"] = new() { Action = DrawioItem.Drawing },
            };
            var report = DrawioImporter.Apply(S(File(("p1", "Vue", Page()))), "si.drawio", repo, "claire", decisions);
            Equal(0, report.Anomalies.Count(x => x.Severity == "erreur"), "erreurs");
            True(!repo.Objects.Values.Any(o => o.Name == "Portail client"), "rien créé pour b, lié à l'existant");
            Equal("noeud", repo.Objects.Values.Single(o => o.Name == "Note libre").TypeKey);
            var view = repo.Diagrams.Values.Single(d => d.Source == "drawio");
            Equal("id-legacy", view.AllNodes().Single(n => n.Id.EndsWith("-b")).ElementId);
            Equal<string?>(null, view.AllNodes().Single(n => n.Id.EndsWith("-z1")).ElementId);
        });

        Test("EV-05 R2 : une forme ordinaire sans candidat se lie à la main à n'importe quel objet, et le lien revient au réimport du même fichier", () =>
        {
            var repo = Imported(out _);
            var first = DrawioImporter.Analyse(S(File(("p1", "Vue", Page()))), "si.drawio", repo);
            Equal(0, Item(first, "p1/c").Candidates.Count, "« Note libre » n'a aucun candidat");
            var report = DrawioImporter.Apply(S(File(("p1", "Vue", Page()))), "si.drawio", repo, "claire",
                new Dictionary<string, DrawioDecision> { ["p1/c"] = new() { Action = DrawioItem.Link, TargetId = "id-legacy" } });
            Equal(0, report.Anomalies.Count(x => x.Severity == "erreur"), "erreurs");
            var again = DrawioImporter.Analyse(S(File(("p1", "Vue", Page()))), "si.drawio", repo);
            var c = Item(again, "p1/c");
            Equal(DrawioItem.Link, c.Proposal, "proposé en lien au réimport"); Equal("id-legacy", c.TargetId, "vers l'objet choisi à la main");
            True(c.Candidates.Any(x => x.Id == "id-legacy"), "et présent dans la liste « Avec »");
        });

        Test("EV-05 R2 relations : relier une forme à la main recalcule ses flèches, par la même analyse que l'import", () =>
        {
            var repo = Imported(out _);
            var file = File(("p1", "Vue", Page()));
            var before = DrawioImporter.Analyse(S(file), "si.drawio", repo);
            Equal(DrawioItem.Create, Item(before, "p1/e1").Proposal, "sans choix : flux à créer vers « Portail client » à créer");
            var choices = new Dictionary<string, DrawioDecision> { ["p1/b"] = new() { Action = DrawioItem.Link, TargetId = "id-report" } };
            var canonical = Canonical(repo);
            var after = DrawioImporter.Analyse(S(file), "si.drawio", repo, choices);
            Equal(canonical, Canonical(repo), "l'analyse rejouée n'écrit rien");
            var e1 = Item(after, "p1/e1");
            Equal(DrawioItem.Link, e1.Proposal, "la flèche trouve la relation existante"); Equal("id-r3", e1.TargetId);
            True(e1.Candidates.Any(x => x.Id == "id-r3"), "dans la liste « Avec »");
            Equal(DrawioItem.Link, Item(after, "p1/b").Proposal, "la forme compte comme liée");
            // Garder la forme comme dessin rend la flèche au dessin.
            var drawn = DrawioImporter.Analyse(S(file), "si.drawio", repo, new Dictionary<string, DrawioDecision> { ["p1/b"] = new() { Action = DrawioItem.Drawing } });
            Equal(DrawioItem.Drawing, Item(drawn, "p1/e1").Proposal, "extrémité gardée comme dessin");
            // Un objet introuvable ou archivé ne compte pas : la proposition de l'analyse reste.
            repo.Objects["id-legacy"].Archived = true;
            var stale = DrawioImporter.Analyse(S(file), "si.drawio", repo, new Dictionary<string, DrawioDecision> { ["p1/b"] = new() { Action = DrawioItem.Link, TargetId = "id-legacy" } });
            Equal(DrawioItem.Create, Item(stale, "p1/b").Proposal, "objet archivé : la proposition reste"); Equal(DrawioItem.Create, Item(stale, "p1/e1").Proposal);
        });

        Test("EV-05 R2 relations : l'import applique ce que l'analyse rejouée a proposé, sans relation en double", () =>
        {
            var repo = Imported(out _);
            var relations = repo.Relationships.Count;
            var report = DrawioImporter.Apply(S(File(("p1", "Vue", Page()))), "si.drawio", repo, "claire",
                new Dictionary<string, DrawioDecision> { ["p1/b"] = new() { Action = DrawioItem.Link, TargetId = "id-report" } });
            Equal(0, report.For("Relations").Added, "aucune relation créée"); Equal(relations, repo.Relationships.Count);
            var view = repo.Diagrams.Values.Single(d => d.Source == "drawio");
            Equal("id-r3", view.Connections.Single(c => c.Id.EndsWith("-e1")).RelationshipId, "la flèche est la relation existante");
        });

        Test("EV-05 R2, défaut 5 : un lien proposé vers la seule relation existante l'a dans sa liste « Avec »", () =>
        {
            var repo = Imported(out _);
            var e3 = Item(DrawioImporter.Analyse(S(File(("p1", "Vue", Page()))), "si.drawio", repo), "p1/e3");
            Equal(DrawioItem.Link, e3.Proposal, "proposé en lien"); Equal("id-r3", e3.TargetId);
            Equal("id-r3", string.Join(",", e3.Candidates.Select(x => x.Id)), "la relation proposée est le candidat");
        });

        Test("EV-05 R2 : une forme qui désigne aussi un autre objet garde, dans la vue, une note sous la forme, et le compte rendu le dit", () =>
        {
            var repo = Imported(out _);
            var report = DrawioImporter.Apply(S(File(("p1", "Vue", Page()))), "si.drawio", repo, "claire", new Dictionary<string, DrawioDecision>
            {
                ["p1/c"] = new() { Action = DrawioItem.Link, TargetId = "id-legacy", AlsoOther = true },
                ["p1/b"] = new() { Action = DrawioItem.Link, TargetId = "id-itsm" },
            });
            var view = repo.Diagrams.Values.Single(d => d.Source == "drawio");
            var notes = view.AllNodes().Where(n => n.Label == DrawioImporter.HalfLinkedNote("Note libre")).ToList();
            Equal(1, notes.Count, "une note, pour la seule forme marquée");
            var shape = view.AllNodes().Single(n => n.Id.EndsWith("-c"));
            True(notes[0].Kind == "Label" && notes[0].Y > shape.Y + shape.H - 1 && notes[0].X == shape.X, "sous la forme");
            True(report.Notes.Any(n => n.StartsWith("1 forme(s) ne désignent qu'à moitié")), string.Join(" | ", report.Notes));
            Equal("dessiné : « Note libre » · désigne aussi un autre objet, non relié", notes[0].Label, "la note cite le mot du collègue (Z3)");
        });

        Test("EV-05 R1 : une seule mesure de proximité, celle du plan de création (condition de Colbert), ouverte dans les deux sens", () =>
        {
            // Même paire, même verdict : ce que le plan juge proche, l'analyse du dessin le propose.
            foreach (var (old, typed) in new[] { ("Gestion des dossiers", "Gestion des dossiers DICT"), ("PORTAIL-LEGACY", "PORTAIL-LEGAC"), ("Facturation", "Facturaton") })
            {
                True(CreationPlan.Near(old, typed), $"plan : « {old} » / « {typed} »");
                True(CreationPlan.Closeness(old, typed, NearMode.Proposal) >= CreationPlan.ProposalThreshold, $"dessin : « {old} » / « {typed} »");
            }
            // Le paramètre de Haussman : un dessin abrège. Le renommage reste strict, la proposition s'ouvre.
            True(!CreationPlan.Near("CRM Usagers", "CRM"), "plan : un nom raccourci ne renomme pas");
            Equal(1.0, CreationPlan.Closeness("CRM Usagers", "CRM", NearMode.Proposal), "dessin : « CRM » pour « CRM Usagers »");
            Equal(1.0, CreationPlan.Closeness("ONDINE", "ONDINE v2", NearMode.Proposal), "dessin : « ONDINE v2 »");
            Equal(0.0, CreationPlan.Closeness("Mon Espace Eau", "Portail", NearMode.Proposal), "un synonyme n'est pas un nom proche");
            True(CreationPlan.Closeness("Historique", "À confirmer : reprise de l'historique sur 3 ans ?", NearMode.Proposal) < CreationPlan.ProposalThreshold, "une question n'est pas un nom");
            Equal(0.0, CreationPlan.Closeness("Historique", "reprise de tout l'historique des contrats sur trois ans", NearMode.Proposal), "plus de cinq mots : une phrase");
            // Dans l'analyse : la forme « PORTAIL-LEGAC » reçoit PORTAIL-LEGACY en proposition, sans lien.
            var repo = Imported(out _);
            var a = DrawioImporter.Analyse(S(File(("p1", "Vue", Page("""<mxCell id="n" value="PORTAIL-LEGAC" style="rounded=0;" vertex="1" parent="1"><mxGeometry x="0" y="400" width="80" height="40" as="geometry"/></mxCell>""")))), "si.drawio", repo);
            var n = Item(a, "p1/n");
            Equal(DrawioItem.Drawing, n.Proposal, "proposé, pas lié");
            Equal("PORTAIL-LEGACY", n.Suggestions.FirstOrDefault()?.Name, "proposition");
            Equal("nom proche", n.Reason);
        });

        Test("EV-05 R4 : un autre nom retenu reconnaît la forme d'office, et le dit", () =>
        {
            var repo = Imported(out _);
            repo.Objects["id-legacy"].Set(CreationPlan.AliasProperty, "Ancien portail;Note libre");
            var a = DrawioImporter.Analyse(S(File(("p1", "Vue", Page()))), "si.drawio", repo);
            var c = Item(a, "p1/c");
            Equal(DrawioItem.Link, c.Proposal); Equal("id-legacy", c.TargetId); Equal("autre nom retenu", c.Reason); Equal("Note libre", c.Alias);
        });

        Test("EV-05 R4 : « Retenir comme autre nom » écrit ae.alias, le journal dit d'où il vient, le dessin suivant est rapproché seul", () =>
        {
            var repo = Imported(out _);
            // Comme Hydréane : la définition vient d'Archi, son libellé est la clé ; le journal dit quand même « Autres noms ».
            repo.Metamodel.PropertyDefinitions.Add(new PropertyDefinition { Key = CreationPlan.AliasProperty, Label = CreationPlan.AliasProperty, Source = "archi" });
            var report = DrawioImporter.Apply(S(File(("p1", "Vue", Page()))), "facturation-cible.drawio", repo, "claire", new Dictionary<string, DrawioDecision>
            {
                ["p1/c"] = new() { Action = DrawioItem.Link, TargetId = "id-legacy", KeepAlias = true },
                ["p1/a"] = new() { Action = DrawioItem.Link, TargetId = repo.ActiveObjects.Single(o => o.Name == "ITSM-SUITE").Id, KeepAlias = true },
            });
            Equal("Note libre", repo.Objects["id-legacy"].Get(CreationPlan.AliasProperty), "autre nom retenu");
            True(repo.ActiveObjects.Single(o => o.Name == "ITSM-SUITE").Get(CreationPlan.AliasProperty) is null, "le nom lui-même n'est pas un autre nom");
            var log = repo.Journal.Where(j => j.Action == "Autre nom ajouté depuis un dessin").ToList();
            Equal(1, log.Count, "une entrée au journal");
            Equal("« Note libre » : autre nom de PORTAIL-LEGACY, ajouté depuis le dessin « facturation-cible.drawio »", log[0].Detail);
            True(log[0].Changes?.Any(ch => ch.After?.Contains("Note libre") == true && ch.Field == "Autres noms") == true,
                "le changement est au journal, sous « Autres noms » : " + string.Join(" | ", log[0].Changes?.Select(ch => ch.Field) ?? []));
            True(report.Notes.Any(x => x.StartsWith("1 autre(s) nom(s) retenu(s) : « Note libre »")), string.Join(" | ", report.Notes));
            // Un autre dessin, un autre fichier : la forme « Note libre » est reconnue sans intervention (R4 de la feature).
            var next = DrawioImporter.Analyse(S(File(("q1", "Autre", Page()))), "autre-dessin.drawio", repo);
            Equal("id-legacy", Item(next, "q1/c").TargetId, "rapproché seul");
            Equal("autre nom retenu", Item(next, "q1/c").Reason);
            // Retenir deux fois ne duplique pas.
            True(!CreationPlan.AddAlias(repo.Objects["id-legacy"], "note  LIBRE", repo.Metamodel), "déjà retenu, casse et espaces ignorés");
            True(CreationPlan.RemoveAlias(repo.Objects["id-legacy"], "Note libre", repo.Metamodel), "retiré");
            True(repo.Objects["id-legacy"].Get(CreationPlan.AliasProperty) is null, "plus d'autre nom : la propriété disparaît");
        });

        Test("EV-05 Z3 : la vue montre le nom de l'objet, le mot du collègue va en infobulle et ne part pas vers Archi", () =>
        {
            var repo = Imported(out _);
            DrawioImporter.Apply(S(File(("p1", "Vue", Page()))), "si.drawio", repo, "claire",
                new Dictionary<string, DrawioDecision> { ["p1/c"] = new() { Action = DrawioItem.Link, TargetId = "id-legacy" } });
            var view = repo.Diagrams.Values.Single(d => d.Source == "drawio");
            var node = view.AllNodes().Single(n => n.Id.EndsWith("-c"));
            Equal("id-legacy", node.ElementId); Equal("Note libre", node.Label, "le mot dessiné est gardé sur la forme");
            var dto = System.Text.Json.JsonSerializer.Serialize(AeTool.Api.Dto.Diagram(repo, view, false));
            True(dto.Contains("\"Name\":\"PORTAIL-LEGACY\"") || dto.Contains("\"name\":\"PORTAIL-LEGACY\""), "le nom de l'objet est affiché");
            True(dto.Contains("\"Drawn\":\"Note libre\"") || dto.Contains("\"drawn\":\"Note libre\""), "le mot dessiné, pour l'infobulle");
            True(!dto.Contains("\"Drawn\":\"ITSM-SUITE\""), "pas d'infobulle quand le mot est le nom");
            var xml = ArchimateExchange.Export(repo, new[] { view.Id }).ToString();
            True(!xml.Contains("Note libre"), "le mot du collègue ne part pas vers Archi");
        });

        Test("une page retirée du fichier archive sa vue ; un import Archi garde les schémas draw.io", () =>
        {
            var repo = Imported(out _);
            DrawioImporter.Apply(S(File(("p1", "A", Page()), ("p2", "B", Page()))), "si.drawio", repo, "claire", null);
            var report = DrawioImporter.Apply(S(File(("p1", "A", Page()))), "si.drawio", repo, "claire", null);
            Equal(1, report.For("Vues").Archived, "vue archivée");
            ArchimateExchange.Import(Fixtures.Stream(Fixtures.Model()), repo);
            True(repo.Folders.Any(f => f.Source == "drawio"), "dossier draw.io gardé");
            True(repo.Diagrams.Values.Any(d => d.Source == "drawio" && !d.Archived), "vue draw.io gardée");
        });

        Test("S4 draw.io : copie de mise en page sans propriétés internes, retour avec références", () =>
        {
            var repo = Imported(out _);
            DrawioImporter.Apply(S(File(("p1", "Vue SI", Page()))), "si.drawio", repo, "claire", null);
            var view = repo.Diagrams.Values.Single(d => d.Source == "drawio");
            repo.Objects["id-itsm"].Properties.Add(new() { Key = "interne", Value = "Prive-propriete" });
            repo.Folders[0].Documentation = "Prive-dossier";
            repo.Objects["id-srv"].Name = "Prive-serveur";
            var (version, bytes) = DrawioLayoutXml.Export(repo, view, "Prive-reference");
            var xml = Encoding.UTF8.GetString(bytes);
            True(!xml.Contains("Prive-"), "absence des témoins internes");
            var page = DrawioLayoutXml.Read(xml);
            Equal(version.ToString("N"), page.Id);
            var node = view.AllNodes().Single(n => n.ElementId == "id-itsm");
            var cell = page.Cells.Single(c => c.Id == node.Id);
            Equal("id-itsm", cell.Data["aeRef"]);
            Equal("ITSM-SUITE", cell.Label);
            True(view.Connections.Count > 0, "au moins un lien à contrôler");
            foreach (var link in view.Connections)
            {
                var edge = page.Cells.Single(c => c.Id == link.Id);
                Equal(link.SourceNodeId, edge.Source);
                Equal(link.TargetNodeId, edge.Target);
            }
        });

        Test("export Archi : l'export complet laisse les schémas draw.io, l'export d'une vue choisie les emporte", () =>
        {
            var repo = Imported(out _);
            DrawioImporter.Apply(S(File(("p1", "Vue SI", Page()))), "si.drawio", repo, "claire", null);
            var full = ArchimateExchange.Export(repo).ToString();
            True(!full.Contains("drawio-"), "pas de vue draw.io dans l'export complet");
            True(!full.Contains(DrawioImporter.FolderLabel), "pas de dossier draw.io");
            var id = repo.Diagrams.Values.Single(d => d.Source == "drawio").Id;
            var one = ArchimateExchange.Export(repo, new[] { id }).ToString();
            True(one.Contains(id), "vue choisie exportée");
            var back = new Repository();
            var r = ArchimateExchange.Import(Fixtures.Stream(one), back);
            Equal(0, r.Anomalies.Count(x => x.Severity == "erreur"), "la vue exportée se réimporte");
        });

        Test("BPMN en formes ordinaires : passerelle et événements en dessin, couloir en rôle, tâche nommée proposée ou liée", () =>
        {
            var repo = Imported(out _);
            var tr = new Transcoder(repo.Metamodel);
            var processType = tr.ElementType("BusinessProcess", Array.Empty<ArchiProperty>()).TypeKey;
            var roleType = tr.ElementType("BusinessRole", Array.Empty<ArchiProperty>()).TypeKey;
            repo.Objects["id-proc"] = new ArchObject { Id = "id-proc", TypeKey = processType, Name = "Acheter produit" };
            repo.Objects["id-role"] = new ArchObject { Id = "id-role", TypeKey = roleType, Name = "Demandeur" };
            var a = DrawioImporter.Analyse(S(File(("p1", "Achat", Bpmn))), "achat.drawio", repo);
            Equal(DrawioItem.Drawing, Item(a, "p1/pool").Proposal, "pool au nom par défaut");
            Equal(DrawioItem.Link, Item(a, "p1/l1").Proposal, "couloir lié au rôle existant"); Equal("id-role", Item(a, "p1/l1").TargetId);
            Equal(DrawioItem.Create, Item(a, "p1/l2").Proposal, "couloir nommé sans rôle : création proposée");
            Equal(DrawioItem.Drawing, Item(a, "p1/l3").Proposal, "couloir au nom par défaut");
            Equal(DrawioItem.Drawing, Item(a, "p1/start").Proposal, "événement sans nom");
            Equal("Demandeur", Item(a, "p1/t1").Container);
            Equal(DrawioItem.Create, Item(a, "p1/t1").Proposal, "tâche sans processus du même nom");
            Equal(DrawioItem.Link, Item(a, "p1/t2").Proposal, "tâche au nom d'un processus"); Equal("id-proc", Item(a, "p1/t2").TargetId);
            var gw = Item(a, "p1/gw");
            Equal(DrawioItem.Drawing, gw.Proposal, "passerelle"); True(gw.Reason.Contains("jonction"), gw.Reason);
            var assign = Item(a, "p1/l1>t2");
            Equal(DrawioItem.Create, assign.Proposal, "affectation déduite du couloir"); Equal("Assignment", assign.Concept);
            Equal(DrawioItem.Drawing, Item(a, "p1/s1").Proposal, "flux vers une tâche gardée en dessin");
            var report = DrawioImporter.Apply(S(File(("p1", "Achat", Bpmn))), "achat.drawio", repo, "claire", null);
            Equal(0, report.Anomalies.Count(x => x.Severity == "erreur"), "erreurs");
            Equal(2, report.For("Objets").Added, "rôle et tâche créés");
            True(repo.ActiveRelationships.Any(r => r.SourceId == "id-role" && r.TargetId == "id-proc"), "affectation créée");
            True(!repo.Objects.Values.Any(o => o.Name == "Valide ?"), "aucune passerelle au référentiel");
        });

        Test("BPMN : les branches, accès et messages restent distincts au réimport", () =>
        {
            foreach (var (symbol, nature) in new[] { ("exclusiveGw", "exclusive"), ("parallelGw", "parallèle"), ("inclusiveGw", "inclusive") })
            {
                var repo = Imported(out _);
                var model = Bpmn.Replace("value=\"Pool\"", "value=\"Commande locale\"")
                    .Replace("rhombus;", $"rhombus;symbol={symbol};")
                    .Replace("id=\"s2\"", "id=\"s2\" value=\"Oui\"")
                    .Replace("</root>", """
                      <mxCell id="second" value="Valide ?" vertex="1" parent="l1" style="rhombus;symbol=inclusiveGw;"/>
                      <mxCell id="no" value="Non" source="gw" target="t2" edge="1" parent="pool"/>
                      <mxCell id="data" value="Dossier achat" vertex="1" parent="l1" style="shape=mxgraph.bpmn.dataObject;"/>
                      <mxCell id="read" source="data" target="t1" edge="1" parent="pool" style="dashed=1;"/>
                      <mxCell id="write" source="t1" target="data" edge="1" parent="pool"/>
                      <mxCell id="other" value="Fournisseur externe" vertex="1" parent="1" style="swimlane;childLayout=stackLayout;"/>
                      <mxCell id="msg" source="t1" target="other" edge="1" parent="1" style="dashed=1;startArrow=oval;"/>
                      <mxCell id="bad" source="t1" target="other" edge="1" parent="1"/>
                      </root>
                      """);
                var xml = File(("p1", "Commande", model));
                var a = DrawioImporter.Analyse(S(xml), "test.drawio", repo);
                Equal(nature, Item(a, "p1/gw").Gateway);
                Equal("Message", Item(a, "p1/msg").BpmnKind);
                Equal(DrawioItem.Drawing, Item(a, "p1/bad").Proposal);
                Equal("Composition", Item(a, "p1/pool>t1").Concept);
                DrawioImporter.Apply(S(xml), "test.drawio", repo, "claire", null);
                True(repo.ActiveObjects.Any(o => o.Properties.Any(p => p.Key == ShippedProperties.GatewayNature && p.Value == nature)), "nature conservée");
                foreach (var label in new[] { "Oui", "Non" })
                    True(repo.ActiveRelationships.Any(r => r.Properties.Any(p => p.Key == ShippedProperties.Condition && p.Value == label)), label);
                foreach (var mode in new[] { "read", "write" })
                    True(repo.ActiveRelationships.Any(r => r.AccessType == mode), mode);
                var again = DrawioImporter.Analyse(S(xml), "test.drawio", repo);
                True(Item(again, "p1/gw").TargetId != Item(again, "p1/second").TargetId, "deux passerelles homonymes");
                foreach (var id in new[] { "s2", "no", "msg", "read", "write", "pool>t1" })
                    Equal(DrawioItem.Link, Item(again, "p1/" + id).Proposal, id);
            }
        });

        Test("un simple conteneur draw.io n'est pas un couloir BPMN : son contenu garde le rapprochement ordinaire", () =>
        {
            var repo = Imported(out _);
            var a = DrawioImporter.Analyse(S(File(("p1", "Vue", Page()))), "si.drawio", repo);
            Equal<string?>(null, Item(a, "p1/z").Concept, "zone"); Equal(DrawioItem.Link, Item(a, "p1/z1").Proposal);
        });

        Test("habilitations : un contributeur importe un dessin, le reste des imports reste à l'administrateur", () =>
        {
            Equal(AeTool.Api.Auth.Roles.Contributor, AccessRules.MinimumRole("POST", "/api/import/drawio"));
            Equal(AeTool.Api.Auth.Roles.Contributor, AccessRules.MinimumRole("POST", "/api/import/drawio/analyse"));
            Equal(AeTool.Api.Auth.Roles.Administrator, AccessRules.MinimumRole("POST", "/api/import/archimate"));
        });
    }
}
