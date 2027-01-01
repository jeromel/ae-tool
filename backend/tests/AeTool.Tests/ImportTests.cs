using System.Text.Json;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class ImportTests
{
    public static void Run()
    {
        Console.WriteLine("Import Archi (format d'échange ArchiMate)");

        Test("importe objets, relations, propriétés, dossiers et vues", () =>
        {
            var repo = Imported(out var report);
            Equal(8, repo.Objects.Count, "objets"); Equal(6, repo.Relationships.Count, "relations"); Equal(3, repo.Diagrams.Count, "vues");
            Equal(0, report.Anomalies.Count, "anomalies");
            Equal("2", repo.Objects["id-cap"].Get("pos.order"));
            Equal("application", repo.Objects["id-itsm"].TypeKey, "type du métamodèle :");
            Equal("ApplicationComponent", repo.Objects["id-itsm"].ArchimateType, "concept d'origine :");
            Equal("Suite ITSM cible.", repo.Objects["id-itsm"].Documentation);
            True(repo.Metamodel.Property("lifecycle.state") is not null, "la définition de propriété doit être créée");
        });
        Test("un objet présent dans plusieurs vues n'est créé qu'une fois", () =>
        {
            var repo = Imported(out _);
            Equal(2, repo.Diagrams.Values.Count(d => d.AllNodes().Any(n => n.ElementId == "id-itsm")));
            Equal(1, repo.Objects.Values.Count(o => o.Name == "ITSM-SUITE"));
        });
        Test("positions, imbrication, styles, points de passage et libellés sont conservés", () =>
        {
            var repo = Imported(out _);
            var pos = repo.Diagrams["id-v-pos"];
            Equal(1, pos.Nodes[0].Children.Count); Equal(400, pos.Nodes[0].W); Equal("#f5deaa", pos.Nodes[0].Style!.Fill!.Hex);
            Equal("Label", pos.Nodes[1].Kind); Equal("Légende", pos.Nodes[1].Label);
            var c = repo.Diagrams["id-v-cible"].Connections[0];
            Equal("id-r3", c.RelationshipId); Equal(200, c.Bendpoints[0].X); Equal("2", c.Style!.LineWidth);
            Equal("Application Cooperation", repo.Diagrams["id-v-cible"].Viewpoint);
        });
        Test("une relation vers une autre relation est valide et ne casse pas l'analyse", () =>
        {
            var repo = Imported(out var report);
            Equal("id-r3", repo.Relationships["id-r5"].TargetId);
            True(report.Anomalies.All(a => a.Code != "reference-cassee"), "aucune référence cassée attendue");
            Equal(0, new Analyzer(repo).Outgoing("id-ticket").Count());
        });
        Test("rejouer le même import ne crée aucun doublon et ne modifie rien", () =>
        {
            var repo = Imported(out _);
            var before = Canonical(repo);
            var second = ArchimateExchange.Import(Fixtures.Stream(Fixtures.Model()), repo);
            Equal(before, Canonical(repo));
            Equal(8, second.Counts["Objets"].Unchanged); Equal(0, second.Counts["Objets"].Added + second.Counts["Objets"].Updated);
            Equal(6, second.Counts["Relations"].Unchanged); Equal(3, second.Counts["Vues"].Unchanged);
        });
        Test("S4 : le retour BI conserve le projet ITSM, ses liens, ses impacts et son classement", () =>
        {
            var repo = Imported(out _);
            var folders = JsonSerializer.Serialize(repo.Folders);
            var impacts = JsonSerializer.Serialize(repo.Impacts);
            var xml = ArchimateExchange.Export(repo, ["id-v-bi"]);
            var ns = xml.Root!.Name.Namespace;
            xml.Descendants(ns + "view").Single().Element(ns + "name")!.Value = "BI corrigée";
            var replacement = new System.Xml.Linq.XElement(ns + "organizations",
                new System.Xml.Linq.XElement(ns + "item", new System.Xml.Linq.XElement(ns + "label", "Extrait")));
            foreach (var withFolders in new[] { false, true })
            {
                if (withFolders) xml.Root.Add(replacement);
                ArchimateExchange.Import(Fixtures.Stream(xml.ToString()), repo);
                Equal("BI corrigée", repo.Diagrams["id-v-bi"].Name);
                True(!repo.Diagrams["id-v-cible"].Archived && !repo.Objects["id-itsm"].Archived
                    && !repo.Relationships["id-r1"].Archived, "éléments hors extrait actifs");
                Equal(folders, JsonSerializer.Serialize(repo.Folders));
                Equal(impacts, JsonSerializer.Serialize(repo.Impacts));
            }
            xml.Root.SetAttributeValue("identifier", "autre-modele");
            var before = JsonSerializer.Serialize(repo);
            var rejection = ArchimateExchange.Import(Fixtures.Stream(xml.ToString()), repo, replaceFolders: true);
            True(rejection.Anomalies.Any(a => a.Severity == "erreur"), "classement étranger refusé");
            Equal(before, JsonSerializer.Serialize(repo), "refus sans mutation");
            var full = ArchimateExchange.Export(repo);
            full.Root!.Element(ns + "organizations")!.ReplaceWith(replacement);
            ArchimateExchange.Import(Fixtures.Stream(full.ToString()), repo, replaceFolders: true);
            Equal("Extrait", repo.Folders.Single().Label);
        });
        Test("réimport : modification détectée, absents conservés (017)", () =>
        {
            var repo = Imported(out _);
            var report = ArchimateExchange.Import(Fixtures.Stream(Fixtures.Model(appName: "ITSM-SUITE v2", withLegacy: false)), repo);
            Equal("ITSM-SUITE v2", repo.Objects["id-itsm"].Name);
            Equal(1, report.Counts["Objets"].Updated); Equal(0, report.Counts["Objets"].Archived);
            True(!repo.Objects["id-legacy"].Archived, "objet absent conservé");
            True(!repo.Relationships["id-r6"].Archived, "relation absente conservée");
        });
        Test("réimport : les données saisies dans l'outil sont conservées", () =>
        {
            var repo = Imported(out _);
            repo.Metamodel.EnsureProperty("urba:ID", source: "urba");
            repo.Objects["id-itsm"].Set("urba:ID", "APP-001");
            repo.Objects["id-itsm"].VisualOverride = new Visual { Fill = "#ff0000" };
            ArchimateExchange.Import(Fixtures.Stream(Fixtures.Model(appName: "ITSM bis")), repo);
            Equal("APP-001", repo.Objects["id-itsm"].Get("urba:ID")); Equal("#ff0000", repo.Objects["id-itsm"].VisualOverride!.Fill);
        });
        // Décision 014 : un objet revenu d'Archi devient un objet d'Archi ; Archi gagne, et le compte rendu le montre.
        Test("décision 014 : un objet créé ici qui revient d'Archi bascule ; nom verrouillé, valeur effacée signalée, conservé si absent (017)", () =>
        {
            var repo = Imported(out _);
            var created = new ArchObject { Id = "id-new", Name = "Nouvelle appli", TypeKey = "application", Source = "saisie" };
            repo.Objects[created.Id] = created;
            Equal("archi", repo.Metamodel.Property("pos.order")?.Source, "pos.order est déclarée par Archi");
            True(Mastery.MasterOfProperty(repo.Metamodel, created, "pos.order") is null, "pos.order se saisit sur l'objet créé ici");
            created.Set("pos.order", "3");
            var back = Fixtures.Model().Replace("</elements>",
                "<element identifier=\"id-new\" xsi:type=\"ApplicationComponent\"><name xml:lang=\"fr\">Nouvelle appli</name></element></elements>");
            var report = ArchimateExchange.Import(Fixtures.Stream(back), repo);
            Equal("archi", created.Source, "source après le retour");
            Equal(1, Mastery.Violations(repo.Metamodel, created, "Autre nom", null, null).Count, "nom verrouillé ici");
            var line = report.Overwrites.SingleOrDefault(o => o.ObjectId == "id-new" && o.Property == "pos.order");
            True(line is { Before: "3", After: null }, "valeur saisie effacée au premier retour : une ligne");
            True(report.Notes.Any(n => n.Contains("revenu") && n.Contains("Nouvelle appli")), "le retour est annoncé");
            ArchimateExchange.Import(Fixtures.Stream(Fixtures.Model()), repo);
            True(!created.Archived, "absent du fichier suivant, conservé");
        });
        Test("décision 014 : une valeur saisie ici qu'Archi porte est écrasée avec une ligne au compte rendu ; Archi qui change sa donnée n'en a pas", () =>
        {
            var repo = Imported(out _);
            repo.Metamodel.EnsureProperty("org.owner", source: "saisie");
            repo.Objects["id-itsm"].Set("org.owner", "DSI");
            var xml = Fixtures.Model()
                .Replace("</propertyDefinitions>", "<propertyDefinition identifier=\"propid-9\" type=\"string\"><name>org.owner</name></propertyDefinition></propertyDefinitions>")
                .Replace("<value xml:lang=\"fr\">Active</value></property>",
                    "<value xml:lang=\"fr\">Retirée</value></property><property propertyDefinitionRef=\"propid-9\"><value xml:lang=\"fr\">Métier</value></property>");
            var report = ArchimateExchange.Import(Fixtures.Stream(xml), repo);
            Equal("Métier", repo.Objects["id-itsm"].Get("org.owner"), "Archi gagne");
            Equal("Retirée", repo.Objects["id-itsm"].Get("lifecycle.state"), "propriété d'Archi mise à jour");
            Equal(1, report.Overwrites.Count, "une seule ligne : " + string.Join(" | ", report.Overwrites.Select(o => $"{o.Property} {o.Before}→{o.After}")));
            True(report.Overwrites[0] is { Property: "org.owner", Before: "DSI", After: "Métier" }, "objet, propriété, avant, après");
            Equal(0, ArchimateExchange.Import(Fixtures.Stream(xml), repo).Overwrites.Count, "réimport identique : rien à signaler");
        });
        Test("décision 015 : une relation créée ici qui revient d'Archi bascule sans être comptée modifiée, puis reste active si absente (017)", () =>
        {
            var repo = Imported(out _);
            repo.Relationships["r-saisie"] = new Relationship { Id = "r-saisie", TypeKey = repo.Relationships["id-r3"].TypeKey, SourceId = "id-report", TargetId = "id-itsm", Source = "saisie" };
            var report = ArchimateExchange.Import(Fixtures.Stream(ArchimateExchange.Export(repo).ToString()), repo);
            Equal("archi", repo.Relationships["r-saisie"].Source, "source après le retour");
            Equal(0, report.Counts["Relations"].Updated, "la bascule seule n'est pas une modification");
            ArchimateExchange.Import(Fixtures.Stream(Fixtures.Model()), repo);
            True(!repo.Relationships["r-saisie"].Archived, "absente du fichier suivant, conservée");
        });
        Test("décision 015 : objet renommé ici avant son premier retour, une ligne « Nom » ; aux retours suivants, plus de ligne", () =>
        {
            var repo = Imported(out _);
            repo.Objects["id-new"] = new ArchObject { Id = "id-new", Name = "Nom saisi ici", Documentation = "Saisie", TypeKey = "application", Source = "saisie" };
            string File(string name, string doc) => Fixtures.Model().Replace("</elements>",
                $"<element identifier=\"id-new\" xsi:type=\"ApplicationComponent\"><name xml:lang=\"fr\">{name}</name><documentation xml:lang=\"fr\">{doc}</documentation></element></elements>");
            var first = ArchimateExchange.Import(Fixtures.Stream(File("Nom d'Archi", "Saisie")), repo);
            var line = first.Overwrites.SingleOrDefault(o => o.ObjectId == "id-new" && o.Property == ArchimateExchange.FieldName);
            True(line is { Label: "Nom", Before: "Nom saisi ici", After: "Nom d'Archi" }, "ligne « Nom » au premier retour");
            True(first.Overwrites.All(o => o.Property != ArchimateExchange.FieldDocumentation), "description inchangée : pas de ligne");
            var next = ArchimateExchange.Import(Fixtures.Stream(File("Renommé dans Archi", "Autre")), repo);
            Equal(0, next.Overwrites.Count(o => o.ObjectId == "id-new"), "objet d'Archi : Archi change sa propre donnée");
        });
        Test("références cassées, types inconnus et doublons sont signalés, jamais corrigés en silence", () =>
        {
            var extra = """
                <relationship identifier="id-bad" source="id-itsm" target="id-fantome" xsi:type="Serving" />
                <relationship identifier="id-r1" source="id-itsm" target="id-cap" xsi:type="Serving" />
                """;
            var xml = Fixtures.Model(extra: extra).Replace("xsi:type=\"Node\"", "xsi:type=\"TypeMaison\"")
                .Replace("elementRef=\"id-ticket\"", "elementRef=\"id-absent\"");
            var repo = Imported(out var report, xml);
            True(report.Anomalies.Any(a => a.Code == "reference-cassee" && a.Ref == "id-bad"), "référence cassée non signalée");
            True(report.Anomalies.Any(a => a.Code == "identifiant-duplique" && a.Ref == "id-r1"), "doublon non signalé");
            True(report.Anomalies.Any(a => a.Code == "concept-non-transcode"), "concept sans règle non signalé");
            Equal("autre", repo.Objects["id-srv"].TypeKey, "le concept sans règle tombe dans le type non classé :");
            Equal("TypeMaison", repo.Objects["id-srv"].ArchimateType, "le concept d'origine est conservé :");
            True(report.Anomalies.Any(a => a.Code == "occurrence-orpheline"), "occurrence orpheline non signalée");
            Equal("id-fantome", repo.Relationships["id-bad"].TargetId, "la relation cassée est conservée telle quelle :");
            Equal("realisation", repo.Relationships["id-r1"].TypeKey, "la première occurrence fait foi :");
        });
        Test("relation non conforme au métamodèle : signalée", () =>
        {
            var repo = new Repository();
            repo.Metamodel.RelType("realisation")!.AllowedPairs.Add("application>service-applicatif");
            var report = ArchimateExchange.Import(Fixtures.Stream(Fixtures.Model()), repo);
            Equal(2, report.Anomalies.Count(a => a.Code == "relation-non-conforme"));
        });
        Test("fichier illisible : erreur explicite, référentiel intact", () =>
        {
            var repo = new Repository();
            var report = ArchimateExchange.Import(Fixtures.Stream("<model><pas-ferme>"), repo);
            Equal("xml-invalide", report.Anomalies[0].Code); Equal(0, repo.Objects.Count);
        });

        Test("un fichier portant une déclaration DOCTYPE est refusé : aucune entité n'est développée", () =>
        {
            var repo = new Repository();
            var model = Fixtures.Model();
            var afterDeclaration = model.IndexOf("?>", StringComparison.Ordinal) + 2;
            var hostile = model[..afterDeclaration] + "<!DOCTYPE model [<!ENTITY e \"injecté\">]>" + model[afterDeclaration..];
            var report = ArchimateExchange.Import(Fixtures.Stream(hostile), repo);
            Equal("xml-invalide", report.Anomalies[0].Code, "refus signalé");
            True(report.Anomalies[0].Message.Contains("DTD"), "c'est bien la déclaration qui est refusée : " + report.Anomalies[0].Message);
            Equal(0, repo.Objects.Count, "rien n'est importé");
        });
    }
}
