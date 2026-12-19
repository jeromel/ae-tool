using System.Text.Json;
using System.Xml.Linq;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class TranscodingTests
{
    private static string Xml(string elements, string relationships = "", string definitions = "") => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <model xmlns="http://www.opengroup.org/xsd/archimate/3.0/" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" identifier="id-t">
          <name xml:lang="fr">Essai</name>
          <elements>{elements}</elements>
          <relationships>{relationships}</relationships>
          <propertyDefinitions>{definitions}</propertyDefinitions>
        </model>
        """;

    private static Repository WithMetamodel(Metamodel m) => new() { Metamodel = JsonSerializer.Deserialize<Metamodel>(JsonSerializer.Serialize(m))! };

    private static Repository Import(Repository repo, string xml, out ImportReport report)
    {
        report = ArchimateExchange.Import(Fixtures.Stream(xml), repo);
        return repo;
    }

    private static string ConceptOf(XDocument doc, string id) =>
        doc.Descendants().First(e => e.Name.LocalName == "element" && (string?)e.Attribute("identifier") == id)
            .Attributes().First(a => a.Name.LocalName == "type").Value;

    /// <summary>Métamodèle d'essai : un type « quartier » pour les regroupements dont « Niveau POS » vaut « Quartier ».</summary>
    private static Metamodel WithQuartier()
    {
        var m = Metamodel.Default();
        m.ObjectTypes.Add(new ObjectType { Key = "quartier", Label = "Quartier", LayerKey = "fonctionnelle" });
        m.Transcoding.Elements.Add(new ElementRule { TypeKey = "quartier", ArchimateType = "Grouping", WhenProperty = "Niveau POS", WhenValue = "Quartier", Principal = true });
        return m;
    }

    private const string Groupings = """
        <element identifier="g1" xsi:type="Grouping"><name xml:lang="fr">Pilotage</name>
          <properties><property propertyDefinitionRef="p1"><value xml:lang="fr"> quartier </value></property></properties></element>
        <element identifier="g2" xsi:type="Grouping"><name xml:lang="fr">Divers</name></element>
        """;
    private const string NiveauPos = """<propertyDefinition identifier="p1" type="string"><name>Niveau POS</name></propertyDefinition>""";

    public static void Run()
    {
        Console.WriteLine("Transcodification métamodèle <-> ArchiMate");

        Test("import : un concept devient le type du métamodèle et garde son concept d'origine", () =>
        {
            var repo = Imported(out _);
            Equal("application", repo.Objects["id-itsm"].TypeKey, "type");
            Equal("ApplicationComponent", repo.Objects["id-itsm"].ArchimateType, "concept d'origine");
            Equal("realisation", repo.Relationships["id-r1"].TypeKey, "type de relation");
            Equal("Realization", repo.Relationships["id-r1"].ArchimateType, "concept de relation d'origine");
            Equal("flux", repo.Relationships["id-r3"].TypeKey, "flux");
        });
        Test("règle conditionnelle : discriminant vérifié à l'import, concept d'origine écrit à l'export, aller-retour identique", () =>
        {
            var repo = Import(WithMetamodel(WithQuartier()), Xml(Groupings, definitions: NiveauPos), out var report);
            Equal(0, report.Anomalies.Count, "anomalies");
            Equal("quartier", repo.Objects["g1"].TypeKey, "regroupement discriminé");
            Equal("zone", repo.Objects["g2"].TypeKey, "autre regroupement");
            Equal("quartier", repo.Objects["g1"].Get("Niveau POS")?.Trim(), "le discriminant reste une propriété normale");
            var exported = ArchimateExchange.Export(repo);
            Equal("Grouping", ConceptOf(exported, "g1"), "concept du quartier");
            Equal("Grouping", ConceptOf(exported, "g2"), "concept de la zone");
            var copy = Import(WithMetamodel(WithQuartier()), exported.ToString(), out var again);
            Equal(0, again.Anomalies.Count, "anomalies au réimport");
            Equal(Canonical(repo), Canonical(copy));
        });
        Test("règle conditionnelle : un objet créé dans l'outil écrit son discriminant à l'export", () =>
        {
            var repo = WithMetamodel(WithQuartier());
            repo.Objects["q"] = new ArchObject { Id = "q", TypeKey = "quartier", Name = "Exploitation" };
            var xml = ArchimateExchange.Export(repo).ToString();
            var copy = Import(WithMetamodel(WithQuartier()), xml, out _);
            Equal("quartier", copy.Objects["q"].TypeKey, "type retrouvé par le discriminant");
            Equal("Quartier", copy.Objects["q"].Get("Niveau POS"), "valeur du discriminant");
        });
        Test("type sans règle : exporté en repli avec le marqueur, retrouvé au réimport, marqueur jamais stocké", () =>
        {
            var m = Metamodel.Default();
            m.ObjectTypes.Add(new ObjectType { Key = "zone-ot", Label = "Zone OT", LayerKey = "technique" });
            m.RelationshipTypes.Add(new RelationshipType { Key = "supervise", Label = "Supervise" });
            var repo = WithMetamodel(m);
            repo.Objects["z1"] = new ArchObject { Id = "z1", TypeKey = "zone-ot", Name = "Zone 3" };
            repo.Objects["z2"] = new ArchObject { Id = "z2", TypeKey = "zone-ot", Name = "Zone 4" };
            repo.Relationships["rz"] = new Relationship { Id = "rz", TypeKey = "supervise", SourceId = "z1", TargetId = "z2" };
            var xml = ArchimateExchange.Export(repo).ToString();
            True(xml.Contains("<name>ae.type</name>"), "le marqueur doit être écrit sous son nouveau nom");
            True(!xml.Contains("<name>ae:type</name>"), "l'ancien nom n'est jamais écrit");
            Equal("Grouping", ConceptOf(XDocument.Parse(xml), "z1"), "concept de repli");
            var copy = Import(WithMetamodel(m), xml, out var report);
            Equal(0, report.Anomalies.Count, "anomalies");
            Equal("zone-ot", copy.Objects["z1"].TypeKey, "type d'objet retrouvé");
            Equal("supervise", copy.Relationships["rz"].TypeKey, "type de relation retrouvé");
            True(copy.Objects["z1"].Properties.Count == 0, "le marqueur ne doit pas être une propriété de l'objet");
            True(copy.Metamodel.Property("ae.type") is null, "le marqueur ne doit pas devenir une définition");
        });
        MarkerTests();
        Test("plusieurs concepts pour un type : concept d'origine conservé, règle principale pour un objet créé dans l'outil", () =>
        {
            var m = Metamodel.Default();
            var rule = m.Transcoding.Elements.Single(r => r.ArchimateType == "ApplicationCollaboration");
            rule.TypeKey = "application";
            rule.Principal = false;
            var repo = Import(WithMetamodel(m), Xml("""
                <element identifier="a1" xsi:type="ApplicationComponent"><name>A</name></element>
                <element identifier="a2" xsi:type="ApplicationCollaboration"><name>B</name></element>
                """), out _);
            Equal("application", repo.Objects["a2"].TypeKey, "collaboration classée comme application");
            repo.Objects["a3"] = new ArchObject { Id = "a3", TypeKey = "application", Name = "C" };
            var exported = ArchimateExchange.Export(repo);
            Equal("ApplicationComponent", ConceptOf(exported, "a1"), "concept d'origine a1");
            Equal("ApplicationCollaboration", ConceptOf(exported, "a2"), "concept d'origine a2");
            Equal("ApplicationComponent", ConceptOf(exported, "a3"), "règle principale pour un objet de l'outil");
        });
        Test("règle de relation contrainte : une réalisation d'application vers une capacité devient « soutient »", () =>
        {
            var m = Metamodel.Default();
            m.RelationshipTypes.Add(new RelationshipType { Key = "soutient", Label = "Soutient" });
            m.Transcoding.Relations.Add(new RelationRule { TypeKey = "soutient", ArchimateType = "Realization", SourceTypeKey = "application", TargetTypeKey = "capacite", Principal = false });
            var repo = Import(WithMetamodel(m), Fixtures.Model(extra: """<relationship identifier="id-r7" source="id-srv" target="id-itsm" xsi:type="Realization" />"""), out _);
            Equal("soutient", repo.Relationships["id-r1"].TypeKey, "application vers capacité");
            Equal("realisation", repo.Relationships["id-r7"].TypeKey, "autres extrémités : règle simple");
            var exported = ArchimateExchange.Export(repo).ToString();
            var copy = Import(WithMetamodel(m), exported, out _);
            Equal(Canonical(repo), Canonical(copy));
            True(exported.Contains("identifier=\"id-r1\" source=\"id-itsm\" target=\"id-cap\" xsi:type=\"Realization\""), "concept de la relation contrainte");
        });
        Test("concept sans règle : type « autre », anomalie signalée, concept d'origine conservé à l'export", () =>
        {
            var m = Metamodel.Default();
            m.Transcoding.Elements.RemoveAll(r => r.ArchimateType == "Node");
            var repo = Import(WithMetamodel(m), Fixtures.Model(), out var report);
            var anomaly = report.Anomalies.Single(a => a.Code == "concept-non-transcode");
            Equal("avertissement", anomaly.Severity, "gravité");
            Equal("autre", repo.Objects["id-srv"].TypeKey, "type non classé");
            Equal("Node", ConceptOf(ArchimateExchange.Export(repo), "id-srv"), "concept d'origine réexporté");
        });
        Test("réapplication : à blanc elle compte sans rien changer, appliquée elle retype et journalise", () =>
        {
            var repo = Imported(out _);
            repo.Metamodel.Transcoding.Elements.Single(r => r.ArchimateType == "ApplicationComponent" && r.WhenProperty == null).TypeKey = "logiciel-systeme";
            var dry = new Transcoder(repo.Metamodel).Reclassify(repo, dryRun: true);
            Equal(3, dry.Changes, "changements à blanc");
            var move = dry.Moves.Single(x => x.Kind == "objet");
            Equal(("application", "logiciel-systeme", 3), (move.From, move.To, move.Count), "ventilation");
            Equal("application", repo.Objects["id-itsm"].TypeKey, "rien ne doit changer à blanc");
            var journal = repo.Journal.Count;
            Equal(3, new Transcoder(repo.Metamodel).Reclassify(repo, dryRun: false, "essai").Changes, "changements appliqués");
            Equal("logiciel-systeme", repo.Objects["id-itsm"].TypeKey, "objet retypé");
            Equal(journal + 1, repo.Journal.Count, "entrée de journal");
            Equal(0, new Transcoder(repo.Metamodel).Reclassify(repo, dryRun: true).Changes, "second passage");
        });
        Test("réapplication : un type sans règle venu de l'outil n'est pas touché ; un concept devenu transcodable sort de « autre »", () =>
        {
            var m = Metamodel.Default();
            m.Transcoding.Elements.RemoveAll(r => r.ArchimateType == "Node");
            var repo = Import(WithMetamodel(m), Fixtures.Model(), out _);
            repo.Metamodel.ObjectTypes.Add(new ObjectType { Key = "libre", Label = "Libre" });
            repo.Objects["l"] = new ArchObject { Id = "l", TypeKey = "libre", Name = "L", ArchimateType = "Grouping" };
            repo.Metamodel.Transcoding.Elements.Add(new ElementRule { TypeKey = "noeud", ArchimateType = "Node", Principal = true });
            var result = new Transcoder(repo.Metamodel).Reclassify(repo, dryRun: false);
            Equal(1, result.Changes, "changements");
            Equal("noeud", repo.Objects["id-srv"].TypeKey, "concept devenu transcodable");
            Equal("libre", repo.Objects["l"].TypeKey, "type de l'outil préservé");
        });
        Test("propriété : le nom Archi est respecté à l'import et à l'export", () =>
        {
            var m = Metamodel.Default();
            m.PropertyDefinitions.Add(new PropertyDefinition { Key = "etat", Label = "État", ArchiName = "lifecycle.state" });
            var repo = Import(WithMetamodel(m), Fixtures.Model(), out _);
            Equal("Active", repo.Objects["id-itsm"].Get("etat"), "valeur sous la clé de l'outil");
            True(repo.Objects["id-itsm"].Get("lifecycle.state") is null, "pas de doublon sous le nom Archi");
            True(repo.Metamodel.Property("lifecycle.state") is null, "pas de définition créée pour le nom Archi");
            var xml = ArchimateExchange.Export(repo).ToString();
            True(xml.Contains("<name>lifecycle.state</name>") && !xml.Contains("<name>etat</name>"), "nom Archi à l'export");
            Equal(Canonical(repo), Canonical(Import(WithMetamodel(m), xml, out _)));
        });
        Test("propriété : le type de donnée devient le type de la définition Archi, et inversement", () =>
        {
            var m = Metamodel.Default();
            m.PropertyDefinitions.Add(new PropertyDefinition { Key = "cout", DataType = PropertyTypes.Number });
            m.PropertyDefinitions.Add(new PropertyDefinition { Key = "niveau", DataType = PropertyTypes.List, AllowedValues = { "A" } });
            var repo = WithMetamodel(m);
            repo.Objects["o"] = new ArchObject { Id = "o", TypeKey = "application", Name = "O", Properties = { new() { Key = "cout", Value = "3" }, new() { Key = "niveau", Value = "A" } } };
            var definitions = ArchimateExchange.Export(repo).Descendants().Where(e => e.Name.LocalName == "propertyDefinition")
                .ToDictionary(e => e.Elements().Single().Value, e => (string?)e.Attribute("type"));
            Equal(("number", "string"), (definitions["cout"]!, definitions["niveau"]!), "types écrits");
            var fresh = Import(new Repository(), Xml("""<element identifier="x" xsi:type="Node"><name>X</name></element>""",
                definitions: """<propertyDefinition identifier="p" type="date"><name>echeance</name></propertyDefinition>"""), out _);
            Equal(PropertyTypes.Date, fresh.Metamodel.Property("echeance")!.DataType, "date");
        });
        Test("réimport : un objet retypé dans l'outil garde son type ; un concept modifié dans Archi retype l'objet", () =>
        {
            var repo = Imported(out _);
            repo.Objects["id-itsm"].TypeKey = "logiciel-systeme";
            var report = ArchimateExchange.Import(Fixtures.Stream(Fixtures.Model()), repo);
            Equal("logiciel-systeme", repo.Objects["id-itsm"].TypeKey, "retypage survivant");
            Equal(0, report.Counts["Objets"].Updated + report.Counts["Objets"].Added, "rien à mettre à jour");
            var changed = Fixtures.Model().Replace("identifier=\"id-itsm\" xsi:type=\"ApplicationComponent\"", "identifier=\"id-itsm\" xsi:type=\"Node\"");
            ArchimateExchange.Import(Fixtures.Stream(changed), repo);
            Equal("noeud", repo.Objects["id-itsm"].TypeKey, "concept changé dans Archi");
            Equal("Node", repo.Objects["id-itsm"].ArchimateType, "nouveau concept d'origine");
        });
        Test("réimport : un objet sans concept d'origine reçoit son type de la matrice", () =>
        {
            var repo = Imported(out _);
            repo.Objects["id-itsm"].ArchimateType = null;
            repo.Objects["id-itsm"].TypeKey = "logiciel-systeme";
            ArchimateExchange.Import(Fixtures.Stream(Fixtures.Model()), repo);
            Equal("application", repo.Objects["id-itsm"].TypeKey, "type recalculé");
            Equal("ApplicationComponent", repo.Objects["id-itsm"].ArchimateType, "concept renseigné");
        });
        Test("contrôles : règle vers un type inconnu, concept hors liste, doublon, type sans règle, concept sans règle", () =>
        {
            var m = Metamodel.Default();
            m.ObjectTypes.Add(new ObjectType { Key = "libre", Label = "Libre" });
            m.Transcoding.Elements.Add(new ElementRule { TypeKey = "fantome", ArchimateType = "Node" });
            m.Transcoding.Elements.Add(new ElementRule { TypeKey = "noeud", ArchimateType = "Inventé" });
            m.Transcoding.Elements.Add(new ElementRule { TypeKey = "equipement", ArchimateType = "Capability" });
            m.Transcoding.Elements.RemoveAll(r => r.ArchimateType == "Resource");
            var repo = WithMetamodel(m);
            repo.Objects["r"] = new ArchObject { Id = "r", TypeKey = "autre", Name = "R", ArchimateType = "Resource" };
            repo.Objects["c"] = new ArchObject { Id = "c", TypeKey = "capacite", Name = "C", ArchimateType = "Capability" };
            var report = new Transcoder(repo.Metamodel).Check(repo);
            bool Has(string severity, string code, string? key = null) => report.Findings.Any(f => f.Severity == severity && f.Code == code && (key is null || f.Key == key));
            True(Has("erreur", "regle-type-inconnu", "fantome"), "type inconnu");
            True(Has("erreur", "concept-hors-standard", "Inventé"), "concept hors liste");
            True(Has("avertissement", "regle-doublon", "Capability"), "doublon");
            True(Has("information", "type-sans-regle", "libre"), "type sans règle");
            True(Has("avertissement", "concept-sans-regle", "Resource"), "concept sans règle");
            Equal(1, report.Rules.Single(r => r.Kind == "element" && r.TypeKey == "capacite").Count, "objets concernés par la règle des capacités");
        });
    }

    // ADR 017, point 8 : marqueur « ae.type », ancien nom « ae:type » encore lu, rien ne se perd en silence.
    private static string Marked(string id, string concept, params (string Def, string Value)[] props) =>
        $"""<element identifier="{id}" xsi:type="{concept}"><name xml:lang="fr">{id}</name>""" + MarkerProps(props) + "</element>";

    private static string MarkedRel(string id, string concept, string source, string target, params (string Def, string Value)[] props) =>
        $"""<relationship identifier="{id}" xsi:type="{concept}" source="{source}" target="{target}">""" + MarkerProps(props) + "</relationship>";

    private static string MarkerProps((string Def, string Value)[] props) => props.Length == 0 ? "" :
        "<properties>" + string.Concat(props.Select(p => $"""<property propertyDefinitionRef="{p.Def}"><value xml:lang="fr">{p.Value}</value></property>""")) + "</properties>";

    private const string MarkerDefs = """
        <propertyDefinition identifier="pn" type="string"><name>ae.type</name></propertyDefinition>
        <propertyDefinition identifier="po" type="string"><name>ae:type</name></propertyDefinition>
        """;

    private static Metamodel WithZone()
    {
        var m = Metamodel.Default();
        m.ObjectTypes.Add(new ObjectType { Key = "zone-ot", Label = "Zone OT", LayerKey = "technique" });
        return m;
    }

    private static void MarkerTests()
    {
        Test("marqueur ae.type : passe avant le concept, pour les éléments et les relations ; jamais propriété ni définition", () =>
        {
            var repo = Import(WithMetamodel(WithZone()), Xml(
                Marked("n1", "Node", ("pn", "zone-ot")) + Marked("a1", "ApplicationComponent"),
                MarkedRel("r1", "Serving", "n1", "a1", ("pn", "realisation")), MarkerDefs), out var report);
            Equal("zone-ot", repo.Objects["n1"].TypeKey, "élément classé par le marqueur");
            Equal("realisation", repo.Relationships["r1"].TypeKey, "relation classée par le marqueur");
            Equal(0, repo.Objects["n1"].Properties.Count, "le marqueur n'est pas une propriété");
            Equal(0, repo.Relationships["r1"].Properties.Count, "le marqueur n'est pas une propriété de relation");
            True(repo.Metamodel.Property("ae.type") is null && repo.Metamodel.Property("ae:type") is null, "aucune définition pour le marqueur");
            Equal(0, report.Anomalies.Count, "anomalies");
        });
        Test("ancien nom ae:type : encore lu, jamais gardé, réécrit en ae.type à l'export", () =>
        {
            var repo = Import(WithMetamodel(WithZone()), Xml(
                Marked("n1", "Node", ("po", "zone-ot")) + Marked("a1", "ApplicationComponent"),
                MarkedRel("r1", "Serving", "n1", "a1", ("po", "realisation")), MarkerDefs), out var report);
            Equal("zone-ot", repo.Objects["n1"].TypeKey, "élément classé par l'ancien nom");
            Equal("realisation", repo.Relationships["r1"].TypeKey, "relation classée par l'ancien nom");
            Equal(0, repo.Objects["n1"].Properties.Count, "l'ancien nom n'est pas une propriété");
            Equal(0, report.Anomalies.Count, "anomalies");
            var xml = ArchimateExchange.Export(repo).ToString();
            True(xml.Contains("<name>ae.type</name>") && !xml.Contains("<name>ae:type</name>"), "l'export n'écrit que ae.type");
            var copy = Import(WithMetamodel(WithZone()), xml, out _);
            Equal("zone-ot", copy.Objects["n1"].TypeKey, "type retrouvé après réécriture");
        });
        Test("deux noms, deux valeurs : le marqueur configuré l'emporte, l'import le signale", () =>
        {
            var repo = Import(WithMetamodel(WithZone()), Xml(
                Marked("n1", "Node", ("pn", "zone-ot"), ("po", "noeud")), "", MarkerDefs), out var report);
            Equal("zone-ot", repo.Objects["n1"].TypeKey, "le configuré l'emporte");
            var line = report.Anomalies.SingleOrDefault(a => a.Code == "marqueur-contredit");
            True(line is not null && line.Ref == "n1" && line.Message.Contains("ae:type = noeud"), "ligne qui nomme l'ancien nom et sa valeur");
            Equal(0, repo.Objects["n1"].Properties.Count, "aucun des deux n'est gardé");
        });
        Test("clé inconnue : pas de type inventé, les règles s'appliquent, la ligne d'import nomme la clé", () =>
        {
            var repo = Import(WithMetamodel(WithZone()), Xml(
                Marked("n1", "Node", ("pn", "cle-inconnue")) + Marked("a1", "ApplicationComponent"),
                MarkedRel("r1", "Serving", "n1", "a1", ("po", "rel-inconnue")), MarkerDefs), out var report);
            Equal("noeud", repo.Objects["n1"].TypeKey, "règle du concept");
            Equal("service", repo.Relationships["r1"].TypeKey, "règle du concept de relation");
            var lines = report.Anomalies.Where(a => a.Code == "marqueur-inconnu").ToList();
            Equal(2, lines.Count, "une ligne par clé ignorée");
            True(lines.Any(a => a.Ref == "n1" && a.Message.Contains("« cle-inconnue »")), "clé d'élément nommée");
            True(lines.Any(a => a.Ref == "r1" && a.Message.Contains("« rel-inconnue »")), "clé de relation nommée");
            True(repo.Metamodel.Type("cle-inconnue") is null, "aucun type inventé");
            var again = ArchimateExchange.Import(Fixtures.Stream(Xml(Marked("n1", "Node", ("pn", "cle-inconnue")), "", MarkerDefs)), repo);
            True(again.Anomalies.Any(a => a.Code == "marqueur-inconnu" && a.Ref == "n1"), "la clé est encore nommée au réimport");
        });
        Test("référentiel enregistré avec ae:type : passe à ae.type au chargement ; un marqueur choisi n'est pas touché", () =>
        {
            Repository Load(string marker)
            {
                var r = new Repository();
                r.Metamodel.Transcoding.TypeMarkerProperty = marker;
                return RepositoryUpgrader.Read(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(r)), out _);
            }
            Equal("ae.type", Load("ae:type").Metamodel.Transcoding.TypeMarkerProperty, "ancien défaut migré");
            Equal("mon.marqueur", Load("mon.marqueur").Metamodel.Transcoding.TypeMarkerProperty, "choix de l'administrateur gardé");
            Equal("ae.type", new Repository().Metamodel.Transcoding.TypeMarkerProperty, "nouveau défaut");
        });
        Test("marqueur posé après coup : un marqueur connu et différent reclasse, avec une ligne ; son absence ne défait rien", () =>
        {
            var repo = Import(WithMetamodel(WithZone()), Xml(Marked("n1", "Node") + Marked("a1", "ApplicationComponent"),
                MarkedRel("r1", "Serving", "n1", "a1"), MarkerDefs), out _);
            Equal("noeud", repo.Objects["n1"].TypeKey, "premier import par les règles");
            Import(repo, Xml(Marked("n1", "Node", ("pn", "zone-ot")) + Marked("a1", "ApplicationComponent"),
                MarkedRel("r1", "Serving", "n1", "a1", ("pn", "realisation")), MarkerDefs), out var report);
            Equal("zone-ot", repo.Objects["n1"].TypeKey, "objet reclassé par le marqueur");
            Equal("realisation", repo.Relationships["r1"].TypeKey, "relation reclassée par le marqueur");
            var lines = report.Anomalies.Where(a => a.Code == "reclasse-par-marqueur").ToList();
            True(lines.Any(a => a.Ref == "n1" && a.Message.Contains("de « Serveur » en « Zone OT »")), "ligne « reclassé de X en Y » pour l'objet : " + string.Join(" | ", lines.Select(l => l.Message)));
            True(lines.Any(a => a.Ref == "r1"), "ligne pour la relation");
            Import(repo, Xml(Marked("n1", "Node") + Marked("a1", "ApplicationComponent"), MarkedRel("r1", "Serving", "n1", "a1"), MarkerDefs), out var again);
            Equal("zone-ot", repo.Objects["n1"].TypeKey, "sans marqueur, le type reste");
            Equal("realisation", repo.Relationships["r1"].TypeKey, "sans marqueur, le type de relation reste");
            True(!again.Anomalies.Any(a => a.Code == "reclasse-par-marqueur"), "rien n'est annoncé sans marqueur");
            Import(repo, Xml(Marked("n1", "Node", ("pn", "zone-ot")) + Marked("a1", "ApplicationComponent"), "", MarkerDefs), out var same);
            True(!same.Anomalies.Any(a => a.Code == "reclasse-par-marqueur"), "même type : rien n'est annoncé");
        });
        Test("export : concept d'origine gardé, marqueur seulement s'il le faut ; tout export se réimporte au même type", () =>
        {
            var repo = Import(WithMetamodel(WithZone()), Xml(
                Marked("n1", "Node", ("pn", "zone-ot")) + Marked("n2", "Node") + Marked("a1", "ApplicationComponent"),
                MarkedRel("r1", "Serving", "n1", "a1", ("pn", "realisation")) + MarkedRel("r2", "Serving", "n2", "a1"), MarkerDefs), out _);
            repo.Objects["n2"].TypeKey = "application"; // retypé à la main dans l'outil
            var doc = XDocument.Parse(ArchimateExchange.Export(repo).ToString());
            Equal("Node", ConceptOf(doc, "n1"), "élément marqué : concept d'origine");
            Equal("Node", ConceptOf(doc, "n2"), "élément retypé à la main : concept d'origine");
            var r1 = doc.Descendants().First(e => e.Name.LocalName == "relationship" && (string?)e.Attribute("identifier") == "r1");
            Equal("Serving", r1.Attributes().First(a => a.Name.LocalName == "type").Value, "relation marquée : concept d'origine");
            True(r1.ToString().Contains("realisation"), "la relation porte le marqueur");
            var r2 = doc.Descendants().First(e => e.Name.LocalName == "relationship" && (string?)e.Attribute("identifier") == "r2");
            True(!r2.ToString().Contains("propertyDefinitionRef"), "relation donnée par les règles : pas de marqueur");
            var a1 = doc.Descendants().First(e => e.Name.LocalName == "element" && (string?)e.Attribute("identifier") == "a1");
            True(!a1.ToString().Contains("propertyDefinitionRef"), "élément donné par les règles : pas de marqueur");
            var copy = Import(WithMetamodel(WithZone()), doc.ToString(), out _);
            foreach (var o in repo.Objects.Values) Equal(o.TypeKey, copy.Objects[o.Id].TypeKey, $"type de {o.Id} au réimport");
            foreach (var r in repo.Relationships.Values) Equal(r.TypeKey, copy.Relationships[r.Id].TypeKey, $"type de {r.Id} au réimport");
        });
        Test("invariant sur Hydréane enrichi : tout export se réimporte au même type, éléments et relations", () =>
        {
            var dir = ExampleDatasetTests.Locate();
            if (dir is null) return;
            var repo = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel-urbanisation.xlsx"))) UrbaImporter.Import(s, repo);
            var xml = ArchimateExchange.Export(repo).ToString();
            var copy = new Repository { Metamodel = JsonSerializer.Deserialize<Metamodel>(JsonSerializer.Serialize(repo.Metamodel))! };
            ArchimateExchange.Import(Fixtures.Stream(xml), copy);
            var objects = repo.ActiveObjects.Where(o => copy.Objects.ContainsKey(o.Id) && copy.Objects[o.Id].TypeKey != o.TypeKey).Select(o => $"{o.Name} {o.TypeKey}→{copy.Objects[o.Id].TypeKey}").ToList();
            var relations = repo.ActiveRelationships.Where(r => copy.Relationships.ContainsKey(r.Id) && copy.Relationships[r.Id].TypeKey != r.TypeKey).Select(r => $"{r.Id} {r.TypeKey}→{copy.Relationships[r.Id].TypeKey}").ToList();
            Equal("", string.Join(" ; ", objects.Take(5)), "objets retypés au réimport");
            Equal("", string.Join(" ; ", relations.Take(5)), "relations retypées au réimport");
            Equal(repo.ActiveObjects.Count(), copy.ActiveObjects.Count(), "objets");
        });
        Test("origine du type : l'import pose marqueur ou règle ; réappliquer la matrice ne défait jamais un type fixé", () =>
        {
            var repo = Import(WithMetamodel(WithZone()), Xml(
                Marked("n1", "Node", ("pn", "zone-ot")) + Marked("n2", "Node") + Marked("n3", "Node") + Marked("a1", "ApplicationComponent"),
                MarkedRel("r1", "Serving", "n1", "a1", ("pn", "realisation")) + MarkedRel("r2", "Serving", "n2", "a1"), MarkerDefs), out _);
            Equal(TypeOrigins.Marker, repo.Objects["n1"].TypeOrigin, "classé par le marqueur");
            Equal(TypeOrigins.Marker, repo.Relationships["r1"].TypeOrigin, "relation classée par le marqueur");
            Equal(null, repo.Objects["n2"].TypeOrigin, "classé par la matrice : rien d'écrit");
            Equal(null, repo.Relationships["r2"].TypeOrigin, "relation classée par la matrice");
            repo.Objects["n3"].TypeKey = "application"; repo.Objects["n3"].TypeOrigin = TypeOrigins.Manual; // choisi sur la fiche
            var t = new Transcoder(repo.Metamodel);
            var sim = t.Reclassify(repo, dryRun: true);
            Equal(0, sim.Changes, "rien à changer : les types fixés sont laissés");
            Equal("objet n1 zone-ot→noeud marqueur|objet n3 application→noeud saisie|relation r1 realisation→service marqueur",
                string.Join("|", sim.Kept.OrderBy(k => k.Kind).ThenBy(k => k.Id).Select(k => $"{k.Kind} {k.Id} {k.From}→{k.To} {k.Origin}")), "laissés, nommés à part");
            t.Reclassify(repo, dryRun: false);
            Equal("zone-ot", repo.Objects["n1"].TypeKey, "le marqueur tient");
            Equal("application", repo.Objects["n3"].TypeKey, "la saisie tient");
            Equal("realisation", repo.Relationships["r1"].TypeKey, "le marqueur de relation tient");
            // « Rendre à la matrice » : l'origine repasse à la règle, la réapplication suivante recalcule.
            repo.Objects["n1"].TypeOrigin = null;
            var after = t.Reclassify(repo, dryRun: false);
            Equal(1, after.Changes, "rendu à la matrice : recalculé");
            Equal("noeud", repo.Objects["n1"].TypeKey, "type de la matrice");
            Equal(2, after.Kept.Count, "les deux autres restent laissés");
        });
        Test("origine du type : réimport sans marqueur garde l'origine ; ancien JSON sans le champ = règle ; l'origine seule ne compte pas « modifié »", () =>
        {
            var xml = Xml(Marked("n1", "Node", ("pn", "zone-ot")) + Marked("a1", "ApplicationComponent"), MarkedRel("r1", "Serving", "n1", "a1", ("pn", "realisation")), MarkerDefs);
            var repo = Import(WithMetamodel(WithZone()), xml, out _);
            Import(repo, xml, out var again);
            Equal(0, again.For("Objets").Updated + again.For("Relations").Updated, "réimport identique : rien de modifié");
            Equal(2, again.For("Objets").Unchanged, "les deux objets comptés inchangés");
            Equal(1, again.For("Relations").Unchanged, "la relation comptée inchangée");
            Import(repo, Xml(Marked("n1", "Node") + Marked("a1", "ApplicationComponent"), MarkedRel("r1", "Serving", "n1", "a1"), MarkerDefs), out _);
            Equal(TypeOrigins.Marker, repo.Objects["n1"].TypeOrigin, "sans marqueur, l'origine reste");
            Equal(TypeOrigins.Marker, repo.Relationships["r1"].TypeOrigin, "idem pour la relation");
            var json = JsonSerializer.Serialize(new Repository { Objects = { ["x"] = new ArchObject { Id = "x", TypeKey = "noeud", Name = "X" } } }).Replace("\"TypeOrigin\":null,", "");
            True(!json.Contains("TypeOrigin"), "JSON sans le champ");
            Equal(null, RepositoryUpgrader.Read(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)), out _).Objects["x"].TypeOrigin, "ancien JSON : règle");
        });
        Test("contrôle : le marqueur ne peut pas porter le nom d'une propriété définie", () =>
        {
            var m = Metamodel.Default();
            m.PropertyDefinitions.Add(new PropertyDefinition { Key = "ae.type", Label = "Type AE" });
            True(Transcoder.Errors(m, m.Transcoding).Any(f => f.Code == "marqueur-propriete" && f.Message.Contains("supprimez la propriété « ae.type » ou renommez le marqueur")), "nom de propriété refusé, avec la sortie");
            m.PropertyDefinitions.RemoveAll(p => p.Key == "ae.type");
            m.PropertyDefinitions.Add(new PropertyDefinition { Key = "autre", Label = "Autre", ArchiName = "ae.type" });
            True(Transcoder.Errors(m, m.Transcoding).Any(f => f.Code == "marqueur-propriete"), "nom Archi d'une propriété refusé");
            True(!Transcoder.Errors(Metamodel.Default(), Metamodel.Default().Transcoding).Any(f => f.Code == "marqueur-propriete"), "défaut sans conflit");
        });
    }
}
