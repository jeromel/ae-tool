using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Jeu de démonstration versionné (exemples/hydreane) : il doit rester importable sans anomalie et cohérent avec le classeur.</summary>
public static class ExampleDatasetTests
{
    public static void Run()
    {
        var dir = Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable, contrôles ignorés)"); return; }
        var repo = new Repository();
        ImportReport archi = new(), urba = new();

        Test("Réconciliation BPMN : une condition remplacée exige un retrait explicite, à jour et autorisé", () =>
        {
            const string file = "qualification.drawio";
            var v1 = File.ReadAllText(Path.Combine(dir, file));
            var v2 = v1.Replace("value=\"Oui\"", "value=\"Accord client\"");
            static MemoryStream Read(string xml) => new(System.Text.Encoding.UTF8.GetBytes(xml));
            foreach (var mode in new[] { "conserver", "archiver", "archi", "obsolète", "partagé" })
            {
                var model = new Repository();
                DrawioImporter.Apply(Read(v1), file, model, "test", null);
                var count = model.ActiveObjects.Count();
                var a = DrawioImporter.Analyse(Read(v2), file, model);
                var choice = a.Withdrawals.Single();
                Equal("modifié", a.Items.Single(i => i.Label == "Accord client").Change);
                True(choice.Label.Contains("Oui"), "ancienne condition");
                var old = model.Relationships[choice.RelationId];
                if (mode == "archi") old.Source = ArchimateExchange.SourceTag;
                if (mode == "obsolète") old.Documentation = "Modifié entre-temps";
                if (mode == "partagé") model.Diagrams["autre"] = new Diagram { Id = "autre", Connections = [new DiagramConnection { RelationshipId = old.Id }] };
                var latest = DrawioImporter.Analyse(Read(v2), file, model).Withdrawals.Single();
                if (mode == "archi") Equal("À retirer dans Archi", latest.Blocked);
                if (mode == "partagé") True(latest.Blocked != null, "autre vue");
                var report = DrawioImporter.Apply(Read(v2), file, model, "test", null,
                    withdraw: mode == "conserver" ? [] : [mode == "obsolète" ? choice.Token : latest.Token]);
                Equal(mode == "archiver", old.Archived, mode);
                Equal(count, model.ActiveObjects.Count(), "aucun objet retiré");
                var rejected = mode is "archi" or "obsolète" or "partagé";
                Equal(rejected, report.Anomalies.Any(x => x.Code == "retrait-obsolete"), mode);
                Equal(!rejected, model.ActiveRelationships.Any(r => r.Name == "Accord client"), "aucune écriture en cas de refus");
                if (!rejected) Equal(0, DrawioImporter.Analyse(Read(v2), file, model).Withdrawals.Count, "rejeu");
            }
        });

        Test("Réconciliation BPMN : étape supprimée du dessin, seuls les liens sélectionnés sont archivés", () =>
        {
            const string file = "qualification.drawio";
            var model = new Repository();
            using var stream = File.OpenRead(Path.Combine(dir, file));
            DrawioImporter.Apply(stream, file, model, "test", null);
            var xml = System.Xml.Linq.XDocument.Load(Path.Combine(dir, file));
            foreach (var node in xml.Descendants("mxCell").Where(n => new[] { "id", "source", "target" }.Any(k => (string?)n.Attribute(k) == "fix")).ToList()) node.Remove();
            MemoryStream Read() => new(System.Text.Encoding.UTF8.GetBytes(xml.ToString()));
            var a = DrawioImporter.Analyse(Read(), file, model);
            Equal(4, a.Withdrawals.Count, "deux passages, une composition et une affectation");
            var link = a.Withdrawals.Single(w => model.Relationships[w.RelationId].ArchimateType == "Composition");
            var report = DrawioImporter.Apply(Read(), file, model, "test", null, withdraw: [link.Token]);
            Equal(1, report.For("Relations").Archived);
            True(model.ActiveObjects.Any(o => o.Name == "Corriger la facture"), "étape conservée");
        });

        Test("Hydréane BPMN : deux issues, retour à la vérification et sortie accessible", () =>
        {
            var model = new Repository();
            using var stream = File.OpenRead(Path.Combine(dir, "qualification.drawio"));
            DrawioImporter.Apply(stream, "qualification.drawio", model, "test", null);
            var id = model.ActiveObjects.Single(o => o.Name == "Facturer les consommations").Id;
            var process = new StepGrid(model).Process(id)!;
            True(process.Ordered, "la correction revient à une décision qui mène à une fin");
            Equal(6, process.Columns.Count, "événements et jonction compris");
            var gate = process.Columns.Single(c => c.Gateway == "exclusive");
            Equal("Non,Oui", string.Join(",", gate.Passages.Select(p => p.Condition).Order()), "issues");
            Equal(2, process.Columns.Count(c => c.Rank == gate.Rank + 1), "même rang après le choix");
            var back = process.Columns.SelectMany(c => c.Passages).Single(p => p.IsReturn);
            Equal("Vérifier la facture", back.TargetName);
            True(process.Columns.All(c => c.Next == null && c.Branched), "aucun faux passage linéaire");
            model.Relationships[back.RelationId].Archived = true;
            True(new StepGrid(model).Process(id)!.Ordered, "deux fins possibles");
            model.Relationships[gate.Passages.First().RelationId].Archived = true;
            True(!new StepGrid(model).Process(id)!.Ordered, "étape isolée");
        });

        Test("jeu Hydréane : import du modèle Archi sans anomalie ni concept non transcodé", () =>
        {
            using var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"));
            archi = ArchimateExchange.Import(s, repo);
            // Seul signalement attendu : « Partage Exploitation », nœud nommé « Partage… » sans sous-type, laissé exprès.
            Equal("partage-sans-sous-type", string.Join(",", archi.Anomalies.Select(a => a.Code)), "anomalies");
            // EV-13 : DICT approfondi selon IMG_1814 (+35 éléments : 5 phases, 9 étapes, 8 services, 10 données, 3 acteurs).
            // P7, lots 1 à 4 : +89 étapes, +28 services, +7 objets métier ; les 19 processus de tête ont leur vue pleine.
            // + HYDROVISION assainissement et son service (règle de Colbert : deux instances qui tombent séparément).
            // 031 : le projet PRJ-ITSM et le relais de messagerie interne (+2), le rattachement du projet et l'envoi du relais (+2).
            // ITSM : sept fiches liées au projet et une vue de quatre applications.
            Equal(632, repo.ActiveObjects.Count(), "objets");
            Equal(1531, repo.ActiveRelationships.Count(), "relations");
            Equal(59, repo.ActiveDiagrams.Count(), "vues");
            Equal(0, repo.Objects.Values.Count(o => o.TypeKey == "autre"), "objets non classés");
        });
        Test("jeu Hydréane : les deux flux et le port déclaré du service", () =>
        {
            var reader = new SpaceReader(repo, new Analyzer(repo));
            var rows = reader.Flows(includeServers: true);
            var symbols = new LineageReader(repo).Read("id-base-fineo", false).Symbols!;
            Equal("bdd", symbols["id-base-fineo"].Icon, "base identifiée par le sous-type");
            Equal("application", symbols["id-bb67328581d75a34b04840953308a3d1"].Icon, "application émettrice");
            Equal("TCP 1433", rows.Single(r => r.Id == "id-flux-base-fineo").ListeningPorts, "service SQL");
            Equal("Serveurs", rows.Single(r => r.Id == "id-flux-serveurs-fin").Kind, "flux de machines explicite");
            True(reader.Flows().All(r => r.Id != "id-flux-serveurs-fin"), "le flux technique ne double pas le catalogue");
        });
        Test("jeu Hydréane : le projet ITSM donne accès aux contrôles et aux applications à vérifier", () =>
        {
            const string project = "id-hyd-prj-itsm";
            var vision = AeTool.Application.Projects.ProjectVision.Read(repo, project);
            Equal(3, vision.Count(v => v.Concept == "Deliverable"), "fiches de préparation");
            True(vision.Any(v => v.Concept == "Requirement" && v.Name.Contains("RSSI")), "exigence du RSSI");
            var impacts = new Analyzer(repo).ImpactsOf(project).ToList();
            Equal(4, impacts.Count, "applications à tester");
            True(impacts.All(i => i.Nature == ImpactNature.ToQualify), "aucune validation supposée");
        });
        Test("jeu Hydréane, EV-06 : chaînes par étapes, ordre, colonne « Toute la chaîne », chaîne sans étapes (C1, C2)", () =>
        {
            var g = new StepGrid(repo);
            var facture = g.Chains.Single(c => c.Name == "Du raccordement à la facture");
            True(facture.HasSteps && facture.Ordered, "étapes ordonnées");
            Equal("Souscrire,Relever,Facturer,Encaisser", string.Join(",", facture.Columns.Select(c => c.Name)), "C1 : ordre du modèle");
            Equal("Accueillir et informer les usagers", string.Join(",", facture.Whole!.Capabilities.Select(c => c.Name)), "C1 : sert toute la chaîne");
            var eaux = g.Chains.Single(c => c.Name == "De l'eau usée au milieu naturel");
            True(!eaux.HasSteps && !eaux.Ordered && eaux.Whole is null, "C2 : étapes non renseignées, aucun ordre");
            True(eaux.Columns.All(c => c.Kind == "capacite"), "C2 : colonnes = capacités");
            var incident = g.Chains.Single(c => c.Name == "De l'incident à la remise en service");
            // CH10, voie (a) (note de Haussman du 28/11) : la capacité est découpée, chaque moitié sert son étape.
            string Steps(string cap) => string.Join(",", incident.Columns.Where(c => c.Capabilities.Any(x => x.Name == cap)).Select(c => c.Name));
            Equal("Détecter", Steps("Détecter les fuites"), "CH10 : détecter sous Détecter");
            Equal("Intervenir", Steps("Réparer les fuites"), "CH10 : réparer sous Intervenir");
            var detecter = incident.Columns.Single(c => c.Name == "Détecter");
            True(detecter.Layers[StepGrid.Processes].All(p => p.Name != "Intervenir sur une fuite"), "CH10 : plus d'intervention sous Détecter");
        });
        Test("jeu Hydréane, EV-06 : couches applications et processus, descente dans les sous-capacités (C3, C4)", () =>
        {
            var facture = new StepGrid(repo).Chains.Single(c => c.Name == "Du raccordement à la facture");
            string Apps(string step) => string.Join(",", facture.Columns.Single(c => c.Name == step).Layers[StepGrid.Applications].Select(a => a.Name));
            True(Apps("Souscrire").Split(',').Contains("ONDINE") && Apps("Facturer").Split(',').Contains("ONDINE"), "C3 : ONDINE sous Souscrire et Facturer");
            True(Apps("Relever").Split(',').Contains("CAPTA"), "C3 : CAPTA sous Relever");
            True(Apps("Encaisser").Split(',').Contains("RECOUVR"), "C3 : RECOUVR sous Encaisser");
            var relever = facture.Columns.Single(c => c.Name == "Relever").Layers[StepGrid.Processes].Single(p => p.Name == "Relever les compteurs");
            Equal(("Relever les compteurs", "capacite"), (relever.Via!, relever.ViaKind!), "C4 : par la sous-capacité homonyme");
        });
        Test("jeu Hydréane, EV-06 : étapes touchées par un serveur et par un projet, avec le chemin (C5, C6)", () =>
        {
            var g = new StepGrid(repo);
            var facture = g.Chains.Single(c => c.Name == "Du raccordement à la facture");
            string Read(List<TouchedStep> t) => string.Join(" ; ", t.Where(x => x.ChainId == facture.Id)
                .Select(x => facture.Columns.Single(c => c.Id == x.ColumnId).Name + " via " + string.Join(",", x.Via.Select(v => v.Name))));
            var vm = repo.ActiveObjects.Single(o => o.Name == "VM-FACT-01").Id;
            Equal(StepGrid.Servers, g.ImpactLayer(vm), "un serveur se lit dans la couche serveurs");
            Equal("Souscrire via ONDINE ; Facturer via Ancienne facturation (consultation),ONDINE ; Encaisser via RECOUVR", Read(g.Touched(vm)), "C5");
            Equal(1, g.Touched(vm).Select(t => t.ChainId).Distinct().Count(), "une seule chaîne touchée");
            var projet = repo.ActiveObjects.Single(o => o.Name == "2027-Facturation en SaaS").Id;
            Equal("Souscrire via Gérer les contrats d'abonnement ; Facturer via Facturer les consommations ; Encaisser via Encaisser et recouvrer", Read(g.Touched(projet)), "C6");
            Equal(0, g.Touched(repo.ActiveObjects.First(o => o.Name == "Facture").Id).Count, "une donnée n'a pas d'impact par étape dans cette livraison");
        });
        Test("jeu Hydréane, EV-06 : un serveur qui ne touche aucune chaîne touche des processus hors chaîne, étape et chemin (E9)", () =>
        {
            var g = new StepGrid(repo);
            var vm = repo.ActiveObjects.Single(o => o.Name == "VM-SIG-01").Id;
            Equal(0, g.Touched(vm).Count, "aucune étape de chaîne");
            string Read(TouchedProcess t) => g.OffChain.Single(p => p.Id == t.ProcessId).Name + (t.StepName is null ? "" : " › " + t.StepName)
                + " via " + string.Join(",", t.Via.Select(v => v.Name));
            // EV-13 : une phase n'est pas une étape, l'impact descend à l'étape (Localiser est devenue « Pré-analyse automatique »).
            // P7 lot 2 : le renouvellement a ses étapes ; l'impact descend à celle qui s'arrête (Recenser les tronçons à risque).
            Equal("Programmer le renouvellement des réseaux › Recenser les tronçons à risque via ATLAS SIG ; Traitement d'une déclaration de travaux › Pré-analyse automatique via ATLAS SIG",
                string.Join(" ; ", g.TouchedOffChainSteps(vm).Select(Read)), "DICT : l'étape de pré-analyse s'arrête, via ATLAS SIG");
            Equal(2, g.TouchedOffChain(vm).Count, "2 processus hors chaîne touchés");
            var dictExpress = repo.ActiveObjects.Single(o => o.Name == "DICT Express").Id;
            Equal("Contrôle administratif,Affectation au secteur,Enrichissement technique,Validation finale",
                string.Join(",", g.TouchedOffChainSteps(dictExpress).Where(t => t.StepName is not null).Select(t => t.StepName)), "une application : ses étapes, sans chemin");
        });
        Test("jeu Hydréane, EV-13 : DICT en 5 phases et 13 étapes, ordre des phases tiré des étapes, qui, données avec le sens, outils (C7)", () =>
        {
            var g = new StepGrid(repo);
            var dict = g.ProcessViews.Single(p => p.Name == "Traitement d'une déclaration de travaux");
            True(dict.Ordered && dict.HasPhases && dict.Top, "ordre complet, phases, processus de tête");
            Equal("Réception & intégration,Traitement & planification,Validation & envoi,Intervention terrain,Clôture & archivage",
                string.Join(",", dict.Columns.Select(c => c.Name)), "5 phases, dans l'ordre de leur première étape (risque 3)");
            Equal("4,4,2,2,1", string.Join(",", dict.Columns.Select(c => c.Steps.Count)), "13 étapes");
            True(dict.Columns.All(c => c.Kind == "phase"), "une colonne de phase");
            var steps = dict.Columns.SelectMany(c => c.Steps).ToList();
            Equal("Réception de la déclaration,Collecte des documents,Intégration du dossier,Pré-analyse automatique", string.Join(",", dict.Columns[0].Steps.Select(s => s.Name)), "phase 1");
            var valider = steps.Single(c => c.Name == "Validation finale");
            Equal("Coordinateur réseau", string.Join(",", valider.Layers[StepGrid.Who].Select(w => w.Name)), "qui");
            Equal("Dossier enrichi (lu),Dossier validé (écrit)", string.Join(",", valider.Layers[StepGrid.Data].Select(d => $"{d.Name} ({d.Via})").Order(StringComparer.Ordinal)), "C7 : la donnée lue de l'étape d'avant, la donnée produite");
            Equal("DICT Express via Gestion des dossiers", string.Join(",", valider.Layers[StepGrid.Applications].Select(a => $"{a.Name} via {a.Via}")), "l'outil par sa fonction (service applicatif)");
            Equal("Agent réseau,Entreprise de travaux", string.Join(",", steps.Last().Layers[StepGrid.Who].Select(w => w.Name)), "« Agent + Tiers »");
            Equal("", string.Join(",", steps[1].Layers[StepGrid.Who].Select(w => w.Name)), "traitement automatique : aucun acteur, vide (P4)");
            var pre = steps.Single(c => c.Name == "Pré-analyse automatique");
            Equal("ATLAS SIG via Consultation de la cartographie", string.Join(",", pre.Layers[StepGrid.Applications].Select(a => $"{a.Name} via {a.Via}")), "ATLAS SIG par le service");
            True(pre.Layers[StepGrid.Data].Any(d => d.Name == "Emprise des réseaux concernés" && d.Via == "écrit"), "répétition DICT : la pré-analyse écrit l'emprise");
            // Note de Haussman du 28/11, §4 bis : DICT Express a un hébergement, chez son éditeur (logiciel en service).
            var hosting = new HostedApplications(repo);
            var editeur = repo.ActiveObjects.Single(o => o.Name == "Hébergement éditeur DICT Express").Id;
            True(hosting.IsHost(editeur), "l'hébergement de l'éditeur est un serveur");
            Equal("DICT Express", string.Join(",", hosting.Of(editeur).Select(id => repo.Objects[id].Name)), "il héberge DICT Express");
        });
        Test("jeu Hydréane, EV-13 : une phase agrège ses étapes, entre et sort sans l'interne (risques 1 et 2 de Colbert)", () =>
        {
            var dict = new StepGrid(repo).ProcessViews.Single(p => p.Name == "Traitement d'une déclaration de travaux");
            string Data(StepColumn c) => string.Join(",", c.Layers[StepGrid.Data].Select(d => $"{d.Name} ({d.Via})"));
            Equal("Emprise des réseaux concernés (écrit),Tronçon de canalisation (lu)", Data(dict.Columns[0]), "phase 1 : l'emprise sort, le tronçon entre ; déclaration, pièces et dossier intégré restent internes");
            Equal("Dossier enrichi (écrit),Emprise des réseaux concernés (lu)", Data(dict.Columns[1]), "phase 2 : l'emprise entre, le dossier enrichi sort");
            Equal("Guichet unique", string.Join(",", dict.Columns[0].Layers[StepGrid.Who].Select(w => w.Name)), "qui de la phase 1 : la réunion");
            Equal("Agent réseau,Gestionnaire des déclarations", string.Join(",", dict.Columns[1].Layers[StepGrid.Who].Select(w => w.Name)), "qui de la phase 2, sans doublon");
            Equal("ATLAS SIG,Bus d'intégration,Messagerie collaborative,Plateforme d'échanges de fichiers",
                string.Join(",", dict.Columns[0].Layers[StepGrid.Applications].Select(a => a.Name)), "outils de la phase 1");
        });
        Test("jeu Hydréane, EV-13 : tâches des étapes, 5 ruptures déclarées sur les enchaînements, numérotées dans l'ordre", () =>
        {
            var g = new StepGrid(repo);
            var steps = g.ProcessViews.Single(p => p.Name == "Traitement d'une déclaration de travaux").Columns.SelectMany(c => c.Steps).ToList();
            Equal(13, steps.Count, "13 étapes");
            Equal(39, steps.Sum(s => s.Tasks.Count), "3 tâches par étape");
            Equal("Localisation de l'emprise|Calcul de proximité réseau|Détection des zones sensibles", string.Join("|", steps[3].Tasks), "tâches de la pré-analyse, une par ligne");
            Equal(12, steps.Count(s => s.Next is not null), "12 passages");
            True(steps.Last().Next is null, "la dernière étape n'a pas de suite");
            Equal("1 Collecte → intégration (2>3) ; 2 Intégration → dossier (4>5) ; 3 Dossier → agenda (8>9) ; 4 Dossier → terrain (10>11) ; 5 Terrain → clôture (12>13)",
                string.Join(" ; ", steps.Select((s, i) => (s, i)).Where(x => x.s.Next?.Rupture is not null)
                    .Select(x => $"{x.s.Next!.Number} {x.s.Next.Rupture} ({x.i + 1}>{x.i + 2})")), "P1 : les 5 ruptures de l'image");
            True(steps.All(s => s.Next?.Rupture is null || !string.IsNullOrEmpty(s.Next.Reason)), "P3 : chaque rupture dit sa raison");
            Equal(steps[1].Id, steps[0].Next!.To, "le passage mène à l'étape suivante");
        });
        Test("jeu Hydréane, EV-13 R1 : étape automatique distincte d'un acteur non renseigné ; phase mixte ; contrôles (décision de Colbert)", () =>
        {
            var g = new StepGrid(repo);
            var dictId = repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux").Id;
            var dict = g.Process(dictId)!;
            var steps = dict.Columns.SelectMany(c => c.Steps).ToList();
            Equal("2,3,10", string.Join(",", steps.Select((c, i) => (c, i)).Where(x => x.c.Automatic).Select(x => x.i + 1)), "étapes automatiques de l'image");
            True(!steps[3].Automatic && steps[3].Layers[StepGrid.Who].Count == 0, "étape 4 : ni acteur ni automatique, case vide comme l'image (PO, 01/12)");
            True(steps.Where(c => c.Automatic).All(c => c.Layers[StepGrid.Who].Count == 0), "« Système (exécution automatique) » n'est jamais compté comme un acteur");
            // Mot par étape (Colbert, 01/12) : celui de l'image ; la phase prend le mot commun de ses étapes automatiques.
            Equal("Traitements automatiques|Traitements automatiques|Système (exécution automatique)",
                string.Join("|", steps.Where(c => c.Automatic).Select(c => c.AutomaticLabel)), "mots des étapes 2, 3 et 10");
            Equal("Traitements automatiques|Système (exécution automatique)",
                string.Join("|", dict.Columns.Where(c => c.Automatic).Select(c => c.AutomaticLabel)), "mots des phases 1 et 3");
            var controle = repo.ActiveObjects.Single(o => o.Name == "Contrôle administratif");
            controle.Set(StepGrid.AutomaticLabelProperty, "Robot");
            try
            {
                var w = new StepGrid(repo).Process(dictId)!;
                True(w.Warnings.Any(x => x.Contains("« Contrôle administratif » porte le mot « Robot » sans être déclarée automatique")), "contrôle : mot sans automatique");
                True(!w.Columns.SelectMany(c => c.Steps).Single(c => c.Name == "Contrôle administratif").Automatic, "le mot seul ne rend pas automatique");
            }
            finally { controle.Properties.RemoveAll(x => x.Key == StepGrid.AutomaticLabelProperty); }
            Equal("True,False,True,False,False", string.Join(",", dict.Columns.Select(c => c.Automatic)), "phase : automatique si une de ses étapes l'est (1 et 3 mixtes)");
            Equal("« Pré-analyse automatique » n'a pas d'acteur : la case reste vide. Liez un acteur, ou déclarez l'étape automatique.",
                string.Join(" | ", dict.Warnings), "Hydréane : un seul contrôle, l'étape 4 sans acteur ; jamais l'étape 10");
            var phase1 = g.Process(repo.ActiveObjects.Single(o => o.Name == "Réception & intégration").Id)!;
            True(!phase1.Warnings.Any(w => w.StartsWith("Rupture")), "une phase ouverte seule : la rupture vers la phase suivante n'est pas un défaut");

            // Copie : une étape automatique reçoit un acteur ; une rupture est posée sur un enchaînement qui saute une étape.
            var xml = File.ReadAllText(Path.Combine(dir, "hydreane-referentiel.xml"));
            var extra = "    <relationship identifier=\"id-test-qui-auto\" source=\"id-7f3047f189ba5da691771fb8130b37c4\" target=\"id-hyd-dict-collecter\" xsi:type=\"Assignment\" />\n"
                + "    <relationship identifier=\"id-test-saut\" source=\"id-hyd-dict-controler\" target=\"id-hyd-dict-contacter\" xsi:type=\"Triggering\">\n"
                + "      <properties>\n        <property propertyDefinitionRef=\"propid-26\">\n          <value xml:lang=\"fr\">Contrôle → contact</value>\n        </property>\n      </properties>\n    </relationship>\n";
            var copy = new Repository();
            using (var s2 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml.Replace("  </relationships>", extra + "  </relationships>")))) ArchimateExchange.Import(s2, copy);
            var cd = new StepGrid(copy).Process(dictId)!;
            var collecte = cd.Columns.SelectMany(c => c.Steps).Single(c => c.Name == "Collecte des documents");
            True(!collecte.Automatic && collecte.Layers[StepGrid.Who].Single().Name == "Agent réseau", "marquée et affectée : l'acteur est affiché");
            Equal(2, cd.Warnings.Count, "les deux contrôles sur les acteurs");
            True(cd.Warnings[0].Contains("Collecte des documents") && cd.Warnings[0].Contains("automatique"), "contrôle : automatique avec un acteur");
            True(cd.Warnings[1].Contains("Pré-analyse automatique") && cd.Warnings[1].Contains("pas d'acteur"), "contrôle : étape sans acteur");
            True(cd.Columns.SelectMany(c => c.Steps).SelectMany(c => c.Passages)
                .Any(p => p.Rupture == "Contrôle → contact" && p.TargetId == "id-hyd-dict-contacter"), "rupture visible sur la branche directe");

        });
        Test("jeu Hydréane, EV-13 fidélité : les mots de l'image sont les noms des relations ; pictogrammes ; outil mobile ; contrôle", () =>
        {
            var g = new StepGrid(repo);
            var dict = g.Process(repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux").Id)!;
            var steps = dict.Columns.SelectMany(c => c.Steps).ToList();
            string Who(int i) => string.Join(" + ", steps[i].Layers[StepGrid.Who].Select(w => w.Label ?? w.Name));
            Equal("Gestionnaire|Agent de ligne|Coordinateur ligne|Agent + Tiers", $"{Who(4)}|{Who(5)}|{Who(8)}|{Who(12)}", "acteurs : les mots de l'image");
            Equal("Agent réseau", steps[5].Layers[StepGrid.Who].Single().Name, "l'objet garde son nom");
            Equal("Service cartographique", steps[3].Layers[StepGrid.Applications].Single().Label, "outil : le mot de l'image");
            string Wrote(int i) => string.Join(",", steps[i].Layers[StepGrid.Data].Where(d => d.Via == "écrit").Select(d => d.Label ?? d.Name));
            Equal("Déclaration reçue|Emprise et contexte|Réponse envoyée|Compte rendu|Dossier qualifié", $"{Wrote(0)}|{Wrote(3)}|{Wrote(9)}|{Wrote(11)}|{Wrote(4)}", "données : les mots de l'image");
            Equal("courrier,document,engrenage,carte,controle,personne,telephone,liste,coche,envoi,outils,mobile,signature", string.Join(",", steps.Select(c => c.Icon)), "un pictogramme par étape");
            Equal("outils,mobile", string.Join(",", steps.Where(c => c.Layers[StepGrid.Applications].Any(a => a.Family == StepGrid.FamilyMobile)).Select(c => c.Icon)), "l'outil mobile, aux étapes 11 et 12");
            True(steps.SelectMany(c => c.Layers[StepGrid.Applications]).All(a => a.Family is StepGrid.FamilyOffice or StepGrid.FamilyMobile), "bureau par défaut");
            Equal(14, dict.Relabels.Count, "contrôle : 14 cases (9 acteurs, 1 outil, 4 données) disent un autre mot que le nom de l'objet");
            True(dict.Relabels.Contains("Affectation au secteur : « Agent de ligne » pour Agent réseau"), "le contrôle dit l'étape, le mot et l'objet");
        });
        Test("jeu Hydréane, P7 : les 18 processus de tête hors DICT ont leur vue pleine, ruptures avec leurs outils et leur nature", () =>
        {
            var g = new StepGrid(repo);
            string Id(string name) => repo.ActiveObjects.Single(o => o.Name == name && repo.Metamodel.IsA(o.TypeKey, Roles.Process)).Id;
            var expected = new Dictionary<string, (int Steps, string Ruptures)>
            {
                ["Souscrire un abonnement"] = (5, "2>3 Cartographie → contrat"),
                ["Relever les compteurs"] = (5, "3>4 Terrain → contrôle"),
                ["Facturer les consommations"] = (6, "1>2 Calcul → contrôle"),
                ["Recouvrer les impayés"] = (5, "2>3 Relances → échéancier ; 4>5 Encaissement → contentieux"),
                // Lot 2 (incident et exploitation).
                ["Intervenir sur une fuite"] = (6, "1>2 Alarme → sectorisation ; 3>4 Astreinte → ordre de travail"),
                ["Organiser l'astreinte"] = (4, "1>2 Planning → astreinte ; 3>4 Appel → heures"),
                ["Planifier la maintenance préventive"] = (5, "4>5 Terrain → historique"),
                ["Programmer le renouvellement des réseaux"] = (5, "1>2 Cartographie → modèle ; 4>5 Comité → opérations"),
                // Lot 3 (eau).
                ["Produire et traiter l'eau"] = (6, "4>5 Prévision → pompage"),
                ["Surveiller la qualité de l'eau"] = (5, "2>3 Terrain → laboratoire"),
                ["Gérer une non-conformité sanitaire"] = (5, "1>2 Laboratoire → astreinte ; 3>4 Qualité → clientèle"),
                ["Déclarer l'autosurveillance"] = (4, "1>2 Mesures → bilans"),
                ["Traiter les eaux usées"] = (4, "3>4 Boues → registre"),
                // Lot 4 (support).
                ["Passer un marché"] = (5, "2>3 Portail → analyse"),
                ["Payer les fournisseurs"] = (5, "1>2 Portail → commande ; 3>4 Comptabilité → trésorerie"),
                ["Établir la paie"] = (5, "1>2 Temps → paie"),
                ["Délivrer les habilitations"] = (4, "3>4 Habilitation → badge"),
                ["Traiter une réclamation"] = (5, "1>2 Appel → dossier ; 3>4 Service technique → réponse"),
            };
            // P7 : les 19 processus de tête ont des étapes, le DICT compris.
            Equal(19, g.ProcessViews.Count(v => v.Top), "19 processus de tête, tous découpés");
            Equal(19, expected.Count + 1, "chaque processus de tête est vérifié ici (le DICT par ses propres tests)");
            foreach (var (name, (count, ruptures)) in expected)
            {
                var d = g.Process(Id(name))!;
                True(d.HasSteps && d.Ordered, $"{name} : étapes ordonnées");
                Equal(count, d.Columns.Count, $"{name} : étapes");
                Equal(ruptures, string.Join(" ; ", d.Columns.Select((c, i) => (c, i)).Where(x => x.c.Next?.Rupture is not null)
                    .Select(x => $"{x.i + 1}>{x.i + 2} {x.c.Next!.Rupture}")), $"{name} : ruptures");
                // P7 : aucune case « — » : un acteur ou « automatique », un outil, une donnée produite, des tâches, un pictogramme.
                foreach (var c in d.Columns)
                {
                    True(c.Layers[StepGrid.Who].Count > 0 || c.Automatic, $"{name} › {c.Name} : acteur ou automatique");
                    True(c.Layers[StepGrid.Applications].Count > 0, $"{name} › {c.Name} : outil");
                    True(c.Layers[StepGrid.Data].Any(x => x.Via is "écrit" or "lu et écrit"), $"{name} › {c.Name} : donnée produite");
                    True(c.Tasks.Count >= 3 && c.Icon is not null, $"{name} › {c.Name} : tâches et pictogramme");
                }
                Equal("", string.Join(" | ", d.Warnings), $"{name} : aucun contrôle");
                True(d.Columns.Where(c => c.Next?.Rupture is not null).All(c => c.Next!.Nature is "ressaisie" or "changement d'outil" or "changement de main" or "contournement"),
                    $"{name} : chaque rupture a une nature de la liste");
            }
            var recouvrer = g.Process(Id("Recouvrer les impayés"))!;
            var rel = repo.Relationships[recouvrer.Columns[1].Next!.RelationId];
            string? P(string k) => rel.Properties.FirstOrDefault(p => p.Key == k)?.Value;
            Equal("Gestion des contrats → Suivi des encaissements", $"{P("rupture.de")} → {P("rupture.vers")}",
                "rupture 2 → 3 : le flux manquant va d'ONDINE vers RECOUVR (correction de Haussman)");
            Equal("contournement", g.Process(Id("Facturer les consommations"))!.Columns[0].Next!.Nature, "Facturer 1 → 2 : contournement par un tableur (Haussman)");
            Equal("ressaisie", g.Process(Id("Intervenir sur une fuite"))!.Columns[0].Next!.Nature, "Intervenir 1 → 2 : l'information passe, à la main (règle de Haussman)");
            Equal("changement de main", g.Process(Id("Gérer une non-conformité sanitaire"))!.Columns[2].Next!.Nature, "non-conformité 3 → 4 : entre personnes, hors outil");
            var reclamation = repo.Relationships[g.Process(Id("Traiter une réclamation"))!.Columns[2].Next!.RelationId];
            string? R(string k) => reclamation.Properties.FirstOrDefault(p => p.Key == k)?.Value;
            Equal("Messagerie et portail → Suivi des demandes, changement de main", $"{R("rupture.de")} → {R("rupture.vers")}, {R("rupture.nature")}", "réclamation 3 → 4 (correction de Haussman)");
            var dictSteps = g.Process(Id("Traitement d'une déclaration de travaux"))!.Columns.SelectMany(c => c.Steps).ToList();
            Equal("changement d'outil,ressaisie,changement d'outil,changement d'outil,ressaisie",
                string.Join(",", dictSteps.Where(c => c.Next?.Rupture is not null).Select(c => c.Next!.Nature)), "les 5 ruptures du DICT ont leur nature");
            Equal("Paiement en ligne", recouvrer.Columns[3].Layers[StepGrid.Applications].Single().Label, "Recouvrer, étape 4 : le mot de la case");
            True(g.Process(Id("Relever les compteurs"))!.Columns[2].Tasks[0] == "Compteurs non communicants seulement", "Relever : les étapes 2 et 3 s'excluent");
            Equal("Terminal de relève", string.Join(",", g.Process(Id("Relever les compteurs"))!.Columns.SelectMany(c => c.Layers[StepGrid.Applications])
                .Where(a => a.Family == StepGrid.FamilyMobile).Select(a => a.Via)), "l'outil mobile de la relève");
        });
        Test("jeu Hydréane : HYDROVISION en deux instances ; les eaux usées tournent sur les automates de la station (Colbert, 62727bf)", () =>
        {
            var g = new StepGrid(repo);
            var eu = g.Process(repo.ActiveObjects.Single(o => o.Name == "Traiter les eaux usées").Id)!;
            Equal("HYDROVISION assainissement", string.Join(",", eu.Columns[1].Layers[StepGrid.Applications].Select(a => a.Name)), "Épurer : l'instance de l'assainissement");
            Equal("Automates de la station de Valrive", string.Join(",", eu.Columns[1].Layers[StepGrid.Servers].Select(h => h.Name)), "Épurer ne tourne plus sur les automates des usines d'eau potable");
            var prod = g.Process(repo.ActiveObjects.Single(o => o.Name == "Produire et traiter l'eau").Id)!;
            True(prod.Columns[1].Layers[StepGrid.Servers].All(h => h.Name != "Automates de la station de Valrive"), "l'eau potable ne tourne plus sur la station");
            True(!repo.ActiveObjects.Single(o => o.Name == "HYDROVISION").Documentation!.Contains("épuration"), "HYDROVISION : l'eau potable seule");
            // Gardes de Colbert (09463ee) et demande de Haussman : autres noms (décision 010), pas d'identifiant d'urbanisation ni de code
            // catalogue copiés sur l'assainissement, sinon le classeur rattacherait sa ligne au premier objet trouvé.
            var potable = repo.ActiveObjects.Single(o => o.Name == "HYDROVISION");
            var ass = repo.ActiveObjects.Single(o => o.Name == "HYDROVISION assainissement");
            Equal("HYDROVISION eau potable|HYDROVISION", $"{potable.Get("ae.alias")}|{ass.Get("ae.alias")}", "autres noms des deux instances");
            True(potable.Documentation!.StartsWith("Instance eau potable"), "la description dit l'instance");
            True(ass.Get("urbanisation.id") is null && ass.Get(CatalogueModel.Code) is null, "l'assainissement ne porte ni l'identifiant d'urbanisation ni le code catalogue");
        });
        Test("jeu Hydréane, EV-13 : carte de phase, le mot de la relation s'il est le seul de la phase, sinon le nom (Colbert, 62727bf)", () =>
        {
            var dict = new StepGrid(repo).Process(repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux").Id)!;
            string Out(StepColumn c) => string.Join(",", c.Layers[StepGrid.Data].Where(d => d.Via == "écrit").Select(d => d.Label ?? d.Name));
            Equal("Emprise et contexte|Dossier enrichi|Réponse envoyée", $"{Out(dict.Columns[0])}|{Out(dict.Columns[1])}|{Out(dict.Columns[2])}", "ce qui sort d'une phase : le mot de l'étape qui l'écrit");
            Equal("Agent de ligne,Gestionnaire", string.Join(",", dict.Columns[1].Layers[StepGrid.Who].Select(w => w.Label ?? w.Name)), "qui : le mot, unique dans la phase");
            Equal("Agent,Tiers", string.Join(",", dict.Columns[4].Layers[StepGrid.Who].Select(w => w.Label ?? w.Name)), "phase 5 : « Agent », seul mot d'Agent réseau dans la phase");
        });
        Test("jeu Hydréane, EV-13 : seuls les processus de tête sont listés ; une phase s'ouvre depuis son processus (risque 5)", () =>
        {
            var g = new StepGrid(repo);
            Equal(5, g.ProcessViews.Count(v => !v.Top), "les 5 phases du DICT ont leur vue, hors liste");
            Equal(1, g.ProcessViews.Count(v => v.Top && v.Name == "Traitement d'une déclaration de travaux"), "le DICT est de tête");
            True(g.ProcessViews.Where(v => !v.Top).All(v => v.Columns.All(c => c.Steps.Count == 0)), "une phase montre ses étapes");
            var phase = g.Process(repo.ActiveObjects.Single(o => o.Name == "Validation & envoi").Id)!;
            Equal("Validation finale,Envoi de la réponse", string.Join(",", phase.Columns.Select(c => c.Name)), "la phase : ses étapes");
            Equal("Traitement d'une déclaration de travaux › Validation & envoi", string.Join(" ; ", phase.Places.Select(x => $"{x.ParentName} › {x.ColumnName}")), "la phase dit son processus");
        });
        Test("jeu Hydréane, EV-06 : un processus sur son écran, ses étapes ou une colonne, et où il se place (revue §4.5)", () =>
        {
            var g = new StepGrid(repo);
            string Id(string name) => repo.ActiveObjects.Single(o => o.Name == name).Id;
            string Places(ProcessDetail p) => string.Join(" ; ", p.Places.Select(x => $"{x.ParentName} › {x.ColumnName}" + (x.Via is null ? "" : $" via {x.Via}")));
            var dict = g.Process(Id("Traitement d'une déclaration de travaux"))!;
            True(dict.HasSteps && dict.Columns.Count == 5, "DICT : ses 5 phases");
            Equal("", Places(dict), "DICT ne fait partie d'aucune chaîne");
            True(dict.OffChain is not null, "DICT : hors chaîne");
            var step = g.Process(Id("Validation finale"))!;
            Equal("Validation & envoi › Validation finale", Places(step), "une étape de processus dit sa phase");
            // P7 : tous les processus d'Hydréane ont des étapes ; le cas « sans étapes » se vérifie sur un processus fabriqué ici.
            var xml = File.ReadAllText(Path.Combine(dir, "hydreane-referentiel.xml"));
            var essai = new Repository();
            using (var s2 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml.Replace("  </elements>",
                "    <element identifier=\"id-test-sans-etapes\" xsi:type=\"BusinessProcess\">\n      <name xml:lang=\"fr\">Processus d'essai</name>\n    </element>\n  </elements>")))) ArchimateExchange.Import(s2, essai);
            var seul = new StepGrid(essai).Process("id-test-sans-etapes")!;
            True(!seul.HasSteps && seul.Columns.Count == 1 && seul.Columns[0].Id == seul.Id, "sans étapes : une seule colonne, le processus");
            var fuite = g.Process(Id("Intervenir sur une fuite"))!;
            True(fuite.HasSteps && fuite.Columns.Count == 6, "Intervenir sur une fuite : ses 6 étapes (P7 lot 2)");
            // CH10, voie (a) : « Intervenir sur une fuite » réalise « Réparer les fuites », qui ne sert que l'étape Intervenir.
            Equal("De l'incident à la remise en service › Intervenir", Places(fuite), "CH10 : une seule place");
            True(g.Process(Id("ONDINE")) is null, "une application n'est pas un processus");
        });
        Test("jeu Hydréane, EV-06 : en tête d'un processus, le service rendu, la capacité et son domaine, l'événement déclencheur (E7, E11, C15)", () =>
        {
            var g = new StepGrid(repo);
            string Id(string name) => repo.ActiveObjects.Single(o => o.Name == name).Id;
            string Read(List<StepItem> l) => string.Join(" ; ", l.Select(i => i.Name + (i.Via is null ? "" : $" ({i.Via})")));
            var dict = g.Process(Id("Traitement d'une déclaration de travaux"))!;
            Equal("Réponse aux déclarations de travaux", Read(dict.Services), "rend le service (réalisation)");
            Equal("Répondre aux déclarations de travaux (Gérer le patrimoine et les travaux)", Read(dict.Capabilities), "C15 : la capacité et son domaine");
            Equal("Réception d'une déclaration de travaux (Réception de la déclaration)", Read(dict.Triggers), "E11 : l'événement déclenche la première étape");
            var fuite = g.Process(Id("Intervenir sur une fuite"))!;
            Equal("Réparer les fuites (Distribuer l'eau)", Read(fuite.Capabilities), "CH10 : réalise Réparer les fuites");
        });
        Test("jeu Hydréane, EV-06 point 3 : ligne Serveurs du DICT, serveurs modélisés et hébergement chez l'éditeur (C16)", () =>
        {
            var dict = new StepGrid(repo).Process(repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux").Id)!;
            string Read(StepColumn c) => string.Join(", ", c.Layers[StepGrid.Servers].Select(i => i.ViaKind == StepGrid.HostingUnknown ? $"inconnu ({i.Via})" : $"{i.Name} ({i.Via})"));
            // EV-13 : les cartes sont les phases ; la ligne Serveurs d'une phase réunit celle de ses étapes.
            Equal("Validation & envoi : VM-GED-01 (Courrier & parapheur), hébergé chez l'éditeur (DICT Express)",
                "Validation & envoi : " + Read(dict.Columns[2]), "C16 : la phase 3");
            var editeur = dict.Columns[2].Layers[StepGrid.Servers].Single(i => i.ViaKind == StepGrid.HostedByVendor);
            Equal("Hébergement éditeur DICT Express", repo.Objects[editeur.Id].Name, "le lien mène au nœud d'hébergement modélisé");
            Equal("VM-SIG-01 (ATLAS SIG)", string.Join(",", dict.Columns[0].Layers[StepGrid.Servers].Where(i => i.Via == "ATLAS SIG").Select(i => $"{i.Name} ({i.Via})")), "C16 : ATLAS SIG sur VM-SIG-01, phase 1");
            var renouv = new StepGrid(repo).Process(repo.ActiveObjects.Single(o => o.Name == "Programmer le renouvellement des réseaux").Id)!;
            // P7 lot 2 : le renouvellement a ses étapes ; les trois cas se lisent sur ses étapes 1 à 3.
            Equal("VM-SIG-01 (ATLAS SIG) | inconnu (MODHYD) | hébergé chez l'éditeur (PATRIMO)", string.Join(" | ", renouv.Columns.Take(3).Select(Read)), "serveur, hébergement inconnu, SaaS sans nœud");
            Equal("", renouv.Columns[2].Layers[StepGrid.Servers].Single().Id, "SaaS sans nœud modélisé : rien à ouvrir");
        });
        Test("jeu Hydréane, EV-06 : l'impact hors chaîne voit ce que montre l'écran du processus, service applicatif compris (I1, I2)", () =>
        {
            var g = new StepGrid(repo);
            var missing = new List<string>();
            foreach (var p in g.OffChain)
            {
                var detail = g.Process(p.Id)!;
                // EV-13 : l'impact descend aux étapes d'une phase, comme l'écran de la phase les montre.
                foreach (var col in detail.Columns.SelectMany(c => c.Steps.Count > 0 ? c.Steps : new List<StepColumn> { c }))
                {
                    var step = detail.HasSteps ? col.Id : null;
                    bool Seen(string objectId) => g.TouchedOffChainSteps(objectId).Any(t => t.ProcessId == p.Id && t.StepId == step);
                    foreach (var a in col.Layers[StepGrid.Applications].Where(a => !Seen(a.Id))) missing.Add($"{p.Name} › {col.Name} : {a.Name}");
                    foreach (var h in col.Layers[StepGrid.Servers].Where(h => h.Id != "" && h.ViaKind != StepGrid.HostedByVendor && !Seen(h.Id))) missing.Add($"{p.Name} › {col.Name} : {h.Name}");
                }
            }
            Equal("", string.Join(" ; ", missing), "I1 : rien de ce que l'écran montre ne manque à l'impact");
        });
        Test("jeu Hydréane, EV-06 : une étape servie seulement par un service applicatif est touchée par le serveur de l'application (I2)", () =>
        {
            // EV-13 : la pré-analyse (ancienne Localiser) n'est plus servie que par « Consultation de la cartographie ».
            var g = new StepGrid(repo);
            var pre = g.ProcessViews.Single(v => v.Name == "Traitement d'une déclaration de travaux").Columns.SelectMany(c => c.Steps).Single(c => c.Name == "Pré-analyse automatique");
            Equal("ATLAS SIG via le service", string.Join(", ", pre.Layers[StepGrid.Applications].Select(a => $"{a.Name} via le {a.ViaKind}")), "l'écran : ATLAS SIG par le service seulement");
            var vm = repo.ActiveObjects.Single(o => o.Name == "VM-SIG-01").Id;
            True(g.TouchedOffChainSteps(vm).Any(t => t.StepName == "Pré-analyse automatique"), "I2 : l'impact de VM-SIG-01 touche la pré-analyse");
            True(g.TouchedOffChainSteps(repo.ActiveObjects.Single(o => o.Name == "ATLAS SIG").Id).Any(t => t.StepName == "Pré-analyse automatique"), "I2 : l'impact d'ATLAS SIG aussi");
        });
        Test("jeu Hydréane, EV-06 : une chaîne sans étapes range ses colonnes dans l'ordre alphabétique français (E6)", () =>
        {
            var chain = new StepGrid(repo).Chains.Single(c => !c.HasSteps && c.Columns.Any(col => col.Name.StartsWith("Épurer")));
            var names = chain.Columns.Select(c => c.Name).ToList();
            True(names.FindIndex(n => n.StartsWith("Épurer")) < names.FindIndex(n => n.StartsWith("Valoriser")), "Épurer avant Valoriser : " + string.Join(", ", names));
            True(Text.Order.Compare("Épurer", "Exploiter") < 0 && Text.Order.Compare("Exploiter", "Valoriser") < 0, "É se range avec E");
        });
        Test("jeu Hydréane, EV-06 : 7 processus hors chaîne, avec leur capacité de premier niveau (C8)", () =>
        {
            var g = new StepGrid(repo);
            Equal(7, g.OffChain.Count, "hors chaîne, après descente");
            Equal(4, g.OffChain.Count(p => p.TopCapability == "Gérer les ressources"), "support");
            Equal(3, g.OffChain.Count(p => p.TopCapability == "Gérer le patrimoine et les travaux"), "patrimoine");
            True(g.NatureKnown, "capacite.nature posée sur les capacités de premier niveau (note de Haussman du 28/11, §2)");
            Equal(4, g.OffChain.Count(p => p.Nature == "support"), "C8 : 4 processus de support");
            Equal(3, g.OffChain.Count(p => p.Nature == "cœur" && p.TopCapability == "Gérer le patrimoine et les travaux"), "C8 : 3 trous de patrimoine, pas du support");
            // Livraison 2 du lot 3 : le nom d'un processus à étapes ouvre la vue en couloirs.
            True(g.OffChain.Single(p => p.Name == "Planifier la maintenance préventive").HasSteps, "la maintenance préventive a des étapes");
            True(g.OffChain.Single(p => p.Name == "Traitement d'une déclaration de travaux").HasSteps, "le DICT aussi");
            True(g.OffChain.All(p => p.HasSteps == (g.Process(p.Id)!.HasSteps)), "HasSteps dit la même chose que la vue du processus");
            True(g.OffChain.All(p => !p.Name.StartsWith("Recevoir") && !p.Name.StartsWith("Rédiger")), "une étape de processus n'est pas hors chaîne");
        });
        Test("jeu Hydréane, EV-06 : lecteur « métier », pas de couche serveurs ni d'impact de serveur (C9)", () =>
        {
            var g = new StepGrid(ReadScope.Project(repo));
            True(!g.ServersAvailable, "couche serveurs absente");
            True(g.Chains.SelectMany(c => c.Columns).All(c => !c.Layers.ContainsKey(StepGrid.Servers)), "aucune cellule serveurs");
            var dict = g.Process(repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux").Id)!;
            True(dict.Columns.All(c => !c.Layers.ContainsKey(StepGrid.Servers)), "C17 : pas de ligne Serveurs sur le processus");
        });
        Test("jeu Hydréane : rejeu du modèle sans écart", () =>
        {
            using var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"));
            var again = ArchimateExchange.Import(s, repo);
            Equal(0, again.Counts.Values.Sum(c => c.Added + c.Updated + c.Archived), "écarts au rejeu");
        });
        Test("jeu Hydréane : l'analyse d'impact dit par où l'on atteint chaque objet, tous les chemins d'un même niveau (maquette impact)", () =>
        {
            var an = new Analyzer(repo);
            bool IsApp(string typeKey) => repo.Metamodel.IsA(typeKey, AeTool.Core.Roles.Application);
            var capacities = repo.ActiveObjects.Where(o => repo.Metamodel.IsA(o.TypeKey, AeTool.Core.Roles.Capability)).ToList();
            var shared = capacities.Select(c => (c, reached: an.Impact(c.Id, 2, "amont")))
                .Select(x => (x.c, x.reached, item: x.reached.FirstOrDefault(r => r.Depth == 2 && r.Layer == "technique" && r.From.Count >= 2)))
                .FirstOrDefault(x => x.item is not null);
            True(shared.item is not null, "une infrastructure partagée par deux applications d'une même capacité");
            var apps = shared.reached.Where(r => r.Depth == 1).ToDictionary(r => r.Id);
            True(shared.item!.From.All(f => apps.ContainsKey(f) && IsApp(apps[f].TypeKey)), $"{shared.item.Name} atteint par {string.Join(", ", shared.item.From)}");
            True(shared.reached.Where(r => r.Depth == 1).All(r => r.From.SequenceEqual(new[] { shared.c.Id })), "au premier niveau, on vient de l'objet analysé");
            Equal(shared.reached.Count, shared.reached.Select(r => r.Id).Distinct().Count(), "chaque objet une seule fois");
        });
        Test("jeu Hydréane : le classeur enrichit les 38 applications du modèle", () =>
        {
            using var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel-urbanisation.xlsx"));
            urba = UrbaImporter.Import(s, repo);
            Equal(0, urba.Anomalies.Count, "anomalies du classeur");
            Equal(0, urba.For("Applications").Added, "applications créées par le classeur");
            Equal(38, repo.Assessments.Count, "évaluations");
            Equal(1080, urba.For("Preuves").Added, "preuves");
        });
        Test("jeu Hydréane, assainissement (note de Haussman du 29/11) : après le classeur, une seule capacité sans application, la chaîne des eaux usées outillée (H1 à H3)", () =>
        {
            var map = new SpaceReader(repo, new Analyzer(repo)).CapabilityMap();
            IEnumerable<CapabilityNode> All(IEnumerable<CapabilityNode> l) => l.SelectMany(n => All(n.Children).Prepend(n));
            bool Covered(CapabilityNode n) => n.Applications.Count > 0 || n.Children.Any(Covered);
            // H1 (note de Haussman du 29/11, complétée le même jour) : « Valoriser les boues » est le seul trou, voulu.
            Equal("Valoriser les boues", string.Join(",", All(map).Where(n => !Covered(n)).Select(n => n.Name)), "H1 : le seul trou voulu");
            string Apps(string cap) => string.Join(",", All(map).Single(n => n.Name == cap).Applications.Select(a => a.Name));
            Equal("MAINTEO", Apps("Réparer les fuites"), "H1 : la GMAO répare les fuites");
            Equal("FINEO,PATRIMO", Apps("Définir la stratégie et les investissements"), "H1 : plan d'investissement et budget");
            Equal("Historique process,MARCHÉS+", Apps("Gérer les réactifs de traitement"), "H1 : consommation et commandes");
            Equal("HYDROVISION", Apps("Exploiter les captages et forages"), "H1 : supervision des pompages");
            var eaux = new StepGrid(repo).Chains.Single(c => c.Name == "De l'eau usée au milieu naturel");
            var apps = eaux.Columns.SelectMany(c => c.Layers[StepGrid.Applications]).Select(a => a.Name).Distinct().ToList();
            True(apps.Count >= 2 && apps.Contains("MAINTEO") && apps.Contains("Historique process"), "H2 : " + string.Join(", ", apps));
        });
        Test("N10 (29/11) : libellés et valeurs en français, une seule ligne d'identifiant quand Archi et le classeur s'accordent", () =>
        {
            Equal("Propriétaire métier", PropertyLabels.LabelOf("org.owner"), "org.owner");
            Equal("Support", PropertyLabels.LabelOf("org.support"), "org.support");
            Equal("Cycle de vie", PropertyLabels.LabelOf("lifecycle.state"), "lifecycle.state");
            Equal("Progiciel acheté", PropertyLabels.ValueLabel("asset.origin", "PurchasedSoftware"), "progiciel");
            Equal("SaaS, chez l'éditeur", PropertyLabels.ValueLabel("asset.origin", "SaaS"), "SaaS");
            Equal("Développé en interne", PropertyLabels.ValueLabel("asset.origin", "DevelopedInHouse"), "interne");
            Equal("Autre chose", PropertyLabels.ValueLabel("asset.origin", "Autre chose"), "valeur inconnue telle quelle");
            Equal("En service", PropertyLabels.ValueLabel("lifecycle.state", "Active"), "Active");
            Equal("Prévue", PropertyLabels.ValueLabel("lifecycle.state", "Planned"), "Planned");
            Equal("Prévue", PropertyLabels.ValueLabel("lifecycle.state", "Plan"), "Plan");
            Equal("En retrait", PropertyLabels.ValueLabel("lifecycle.state", "PhaseOut"), "PhaseOut");
            Equal("Retirée", PropertyLabels.ValueLabel("lifecycle.state", "Retired"), "Retired");
            Equal("Retirée", PropertyLabels.ValueLabel("lifecycle.state", "EndOfLife"), "EndOfLife");
            var atlas = repo.ActiveObjects.Single(o => o.Name == "ATLAS SIG");
            Equal("PurchasedSoftware", atlas.Get("asset.origin"), "valeur stockée inchangée");
            True(repo.ActiveObjects.Count(o => o.Name == "ATLAS SIG") == 1, "le classeur rapproche ATLAS SIG, pas de second objet");
            Equal(atlas.Get("urbanisation.id"), atlas.Get("urba:ID"), "même identifiant des deux sources");
            List<(string Key, string Label, string? Value)> Lines(params (string, string, string?)[] l) =>
                PropertyLabels.MergeSources(l.ToList(), x => x.Item1, x => x.Item3, (x, label) => (x.Item1, label, x.Item3));
            Equal("Identifiant d'urbanisation=APP-008", string.Join(" | ", Lines(("urbanisation.id", "Identifiant d'urbanisation", "APP-008"), ("urba:ID", "Identifiant urbanisation", "APP-008")).Select(x => x.Label + "=" + x.Value)), "égales : une ligne");
            Equal("Sur site", PropertyLabels.ValueLabel("urba:Hébergement", "On-premise"), "hébergement sur site");
            Equal("Chez l'éditeur", PropertyLabels.ValueLabel("urba:Hébergement", "SaaS"), "hébergement SaaS");
            Equal("Cloud", PropertyLabels.ValueLabel("urba:Hébergement", "Cloud"), "hébergement cloud");
            Equal("Propriétaire métier=DPT", string.Join(" | ", Lines(("org.owner", "Propriétaire métier", "DPT"), ("urba:Responsable métier", "Responsable métier", "DPT")).Select(x => x.Label + "=" + x.Value)), "propriétaire : une ligne");
            List<(string Key, string Label, string? Value)> Own(string owner, params (string, string, string?)[] l) =>
                PropertyLabels.MergeOwner(l.ToList(), owner, x => x.Item1, x => x.Item3, (x, label) => (x.Item1, label, x.Item3));
            Equal("Support=DSI/ETU", string.Join(" | ", Own("DSI/ETU", ("org.support", "Support", "DSI/ETU"), ("urba:Responsable applicatif", "Responsable applicatif", "DSI/ETU")).Select(x => x.Label + "=" + x.Value)), "colonne relue dans le champ : disparaît ; Support gardé");
            Equal("Responsable applicatif (classeur)=DSI/GEO", string.Join(" | ", Own("DSI/ETU", ("urba:Responsable applicatif", "Responsable applicatif", "DSI/GEO")).Select(x => x.Label + "=" + x.Value)), "écart : marqué (classeur)");
            Equal("Identifiant d'urbanisation (Archi)=APP-008 | Identifiant d'urbanisation (classeur)=APP-009",
                string.Join(" | ", Lines(("urbanisation.id", "Identifiant d'urbanisation", "APP-008"), ("urba:ID", "Identifiant urbanisation", "APP-009")).Select(x => x.Label + "=" + x.Value)), "différentes : deux lignes, avec leur source");
        });
        Test("jeu Hydréane : la notation de l'outil retrouve celle du classeur", () =>
        {
            var an = new Analyzer(repo);
            var results = repo.Assessments.Values.Select(a => (o: repo.Objects[a.ObjectId], r: ScoringEngine.Evaluate(repo.Metamodel.Scoring, a, an.IsRetired(repo.Objects[a.ObjectId])))).ToList();
            var ondine = results.Single(x => x.o.Get(UrbaImporter.IdKey) == "APP-001").r;
            Equal("1/2/2/2", string.Join("/", new[] { "C1", "C2", "C3", "C4" }.Select(c => ondine.Notes[c])), "notes d'ONDINE");
            Equal("À instruire", ondine.ComputedDecision, "décision d'ONDINE");
            Equal("Haute", ondine.Priority, "priorité d'ONDINE");
            Equal(9, results.Count(x => x.r.ComputedDecision == "À instruire"), "décisions À instruire");
            Equal(5, results.Count(x => x.r.Priority == "Haute"), "priorités hautes");
        });
        RunDrawing(repo, dir);
        RunDrawingVersions(dir);
        RunTrajectory(repo);
        CatalogueTests.RunOnExample(dir);
    }

    /// <summary>
    /// EV-05 R3 : un dessin renvoyé sous un autre nom (v2), et un autre dessin parti du même gabarit (dessin 3). Référentiel à
    /// part pour chaque cas : les imports l'écrivent.
    /// </summary>
    public static void RunDrawingVersions(string dir)
    {
        Repository Fresh()
        {
            var local = new Repository();
            using var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"));
            ArchimateExchange.Import(s, local);
            return local;
        }
        DrawioAnalysis Analyse(Repository r, string f, string? asName = null, Dictionary<string, bool>? same = null)
        { using var s = File.OpenRead(Path.Combine(dir, f)); return DrawioImporter.Analyse(s, asName ?? f, r, null, same); }
        ImportReport Apply(Repository r, string f, Dictionary<string, DrawioDecision>? d = null, Dictionary<string, bool>? same = null)
        { using var s = File.OpenRead(Path.Combine(dir, f)); return DrawioImporter.Apply(s, f, r, "test", d, same); }
        string Obj(Repository r, string name) => r.ActiveObjects.Single(o => o.Name == name).Id;
        // v1 importée avec « Portail » relié à la main (désigne aussi un autre objet, case cochée sans « + ») et « Bus + ETL ».
        Repository V1()
        {
            var r = Fresh();
            var a = Analyse(r, "facturation-cible.drawio");
            string Key(string label) => a.Items.Single(i => i.Kind == "objet" && i.Label == label).Key;
            Apply(r, "facturation-cible.drawio", new()
            {
                [Key("Portail")] = new DrawioDecision { Action = DrawioItem.Link, TargetId = Obj(r, "Mon Espace Eau"), AlsoOther = true },
                [Key("Bus + ETL")] = new DrawioDecision { Action = DrawioItem.Link, TargetId = Obj(r, "Bus d'intégration"), AlsoOther = true },
            });
            return r;
        }
        DrawioItem Shape(DrawioAnalysis a, string label) => a.Items.Single(i => i.Kind == "objet" && i.Label == label);

        Test("EV-05 R3 a : référentiel d'avant R3 (clés par fichier) mis à niveau, la v2 sous un autre nom retrouve ses liens et sa vue", () =>
        {
            var r = V1();
            var page = r.ActiveDiagrams.Single(d => d.Source == DrawioImporter.SourceTag).Properties.Single(p => p.Key == DrawioMemory.PageIdProperty).Value;
            var view = r.ActiveDiagrams.Single(d => d.Source == DrawioImporter.SourceTag).Id;
            // Retour au format 6 : clé « drawio:<fichier>:<page> », vue « drawio-<fichier>-<page> », sans propriétés R3.
            var oldView = "drawio-facturation-cible-" + Text.Slug(page);
            var json = System.Text.Json.JsonSerializer.Serialize(r)
                .Replace($"\"drawio:{page}\"", $"\"drawio:facturation-cible:{page}\"").Replace(view, oldView);
            var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            node["SchemaVersion"] = 6;
            foreach (var d in node["Diagrams"]!.AsObject())
                if (d.Value!["Properties"] is System.Text.Json.Nodes.JsonArray props)
                    foreach (var p in props.Where(p => ((string?)p!["Key"])!.StartsWith("drawio.") && (string?)p!["Key"] is not ("drawio.file" or "drawio.page")).ToList()) props.Remove(p);
            True(!node.ToJsonString().Contains(DrawioMemory.PageIdProperty) && node.ToJsonString().Contains("drawio:facturation-cible:"), "format 6 reconstitué");
            Repository up;
            using (var m = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString()))) up = RepositoryUpgrader.Read(m, out _);
            Equal(Repository.CurrentSchemaVersion, up.SchemaVersion, "version");
            Equal("Mon Espace Eau", up.ActiveObjects.Single(o => o.ExternalRefs.ContainsKey("drawio:" + page) && o.ExternalRefs["drawio:" + page] == "kQ7vR2xN9pLm4sT8wYb1-4").Name, "clé par page");

            var v2 = Analyse(up, "facturation-cible-v2.drawio");
            var portail = Shape(v2, "Mon Espace Eau (portail)");
            Equal(DrawioItem.Link + " " + Obj(up, "Mon Espace Eau"), portail.Proposal + " " + portail.TargetId, "la v2 retrouve le lien fait à la main dans la v1");
            var q = v2.Versions.Single();
            Equal($"{oldView} oui facturation-cible.drawio", $"{q.ViewId} {(q.Suggested ? "oui" : "non")} {q.PreviousFile}", "« même dessin ? », oui prérempli");
            var views = up.ActiveDiagrams.Count();
            var report = Apply(up, "facturation-cible-v2.drawio");
            Equal(views, up.ActiveDiagrams.Count(), "aucune vue ajoutée");
            Equal("facturation-cible-v2.drawio", DrawioMemory.Get(up.Diagrams[oldView], DrawioImporter.FileProperty), "la vue existante est mise à jour, son identifiant gardé");
            var files = up.Folders.Single(f => f.Source == DrawioImporter.SourceTag).Children;
            Equal("facturation-cible-v2.drawio", string.Join(", ", files.Where(f => f.Entries.Contains(oldView)).Select(f => f.Label)), "rangée une seule fois, sous le nouveau fichier");
            True(files.All(f => f.Label != "facturation-cible.drawio"), "le dossier de l'ancien fichier, vide, a disparu");
            True(report.Notes.Any(n => n.StartsWith("Vue « Facturation cible » mise à jour : version du ") && n.EndsWith("(facturation-cible.drawio) remplacée par facturation-cible-v2.drawio.")), "compte rendu : " + string.Join(" | ", report.Notes));
        });

        Test("EV-05 R3 b : la v2 comparée à la vue précédente, seuls le nouveau et le modifié sont redemandés ; les retirées sont dites", () =>
        {
            var r = V1();
            var v2 = Analyse(r, "facturation-cible-v2.drawio");
            var q = v2.Versions.Single();
            Equal("18/21", $"{q.Kept}/{q.Total}", "éléments repris (Portail renommé, Suivi relances et sa flèche retirés)");
            var changes = v2.Items.Where(i => i.Kind == "objet" && i.Label.Length > 0).GroupBy(i => i.Change ?? "?").ToDictionary(g => g.Key, g => string.Join(", ", g.Select(i => i.Label).Order()));
            Equal("Mon Espace Eau (portail)", changes["modifié"], "modifié");
            Equal("Portail", Shape(v2, "Mon Espace Eau (portail)").Previous, "libellé précédent, montré à l'écran");
            Equal("Archivage, Coffre-fort abonnés", changes["nouveau"], "nouveau");
            True(!changes["inchangé"].Contains("Portail") && changes["inchangé"].Contains("Capta"), "le reste n'est pas redemandé : " + changes["inchangé"]);
            Equal("nouveau", v2.Items.Single(i => i.Kind == "relation" && i.Label == "factures PDF").Change, "flèche ajoutée");
            var gone = v2.Removed.Single();
            Equal("Suivi relances (Excel) + 1", $"{string.Join(", ", gone.Shapes)} + {gone.Links}", "retirées");
            var report = Apply(r, "facturation-cible-v2.drawio");
            True(report.Notes.Contains("Retirées de la vue « Facturation cible » : Suivi relances (Excel) et 1 flèche. Les objets du référentiel ne sont pas touchés."), string.Join(" | ", report.Notes));
            True(r.ActiveObjects.Any(o => o.Name == "RECOUVR"), "aucun objet retiré");
        });

        Test("EV-05 R3 : « désigne aussi un autre objet », cochée à la v1 sur une forme sans « + », est relue au réimport", () =>
        {
            var r = V1();
            var again = Analyse(r, "facturation-cible.drawio");
            True(Shape(again, "Portail").AlsoOther, "Portail : case relue depuis la note de la vue");
            True(Shape(again, "Bus + ETL").AlsoOther, "Bus + ETL");
            True(!Shape(again, "Capta").AlsoOther, "Capta : jamais cochée");
            Equal(0, again.Versions.Count, "même fichier : pas de question");
            Apply(r, "facturation-cible.drawio");
            True(r.ActiveDiagrams.Single(d => d.Source == DrawioImporter.SourceTag).AllNodes().Count(n => n.Id.EndsWith("-autre")) == 2, "les deux notes restent dans la vue, sans rien cocher de nouveau");
        });

        Test("EV-05 R3 : le dessin 3 (même gabarit, autre contenu) est préréglé « autre dessin » et garde ses liens à part", () =>
        {
            var r = V1();
            var d3 = Analyse(r, "releve-cible.drawio");
            var q = d3.Versions.Single();
            Equal("4/21 non", $"{q.Kept}/{q.Total} {(q.Suggested ? "oui" : "non")}", "par identifiant et libellé (note de Haussman §4)");
            Equal(DrawioItem.Drawing, Shape(d3, "Portail").Proposal, "« non » : le lien fait dans la v1 n'est pas repris");
            Equal(DrawioItem.Link, Shape(Analyse(r, "releve-cible.drawio", same: new() { [q.PageId] = true }), "Portail").Proposal, "« oui » forcé : il l'est");
            var report = Apply(r, "releve-cible.drawio");
            var views = r.ActiveDiagrams.Where(d => d.Source == DrawioImporter.SourceTag).Select(d => d.Name).Order().ToList();
            Equal("Facturation cible, Relève cible", string.Join(", ", views), "deux vues : la v1 n'est pas écrasée");
            True(report.Notes.Contains("Nouvelle vue « Relève cible » créée : ce dessin est distinct de « Facturation cible » (facturation-cible.drawio)."), string.Join(" | ", report.Notes));
            // Chaque copie a sa mémoire : la v1 réimportée ne voit pas les choix du dessin 3, et inversement.
            Equal(0, Analyse(r, "releve-cible.drawio").Versions.Count, "dessin 3 réimporté : sa vue, pas de question");
            Equal(0, Analyse(r, "facturation-cible.drawio").Versions.Count, "v1 réimportée : sa vue");
            Equal(DrawioItem.Link, Shape(Analyse(r, "facturation-cible.drawio"), "Portail").Proposal, "v1 : son lien");
            Equal(DrawioItem.Drawing, Shape(Analyse(r, "releve-cible.drawio"), "Portail").Proposal, "dessin 3 : rien hérité");
        });
    }

    /// <summary>Le dessin draw.io du jeu se rattache au référentiel Hydréane : les chiffres annoncés dans le README d'exemple.</summary>
    public static void RunDrawing(Repository repo, string dir)
    {
        Test("jeu Hydréane : dessins de collègue pour EV-05, lisibles, v2 copie de la v1, dessin 2 distinct", () =>
        {
            // Contenu : note-dessins-collegues-hydreane-haussman. On vérifie la structure, pas le rapprochement (EV-05 à venir).
            DrawioAnalysis Read(string f) { using var s = File.OpenRead(Path.Combine(dir, f)); return DrawioImporter.Analyse(s, f, repo); }
            var v1 = Read("facturation-cible.drawio");
            var v2 = Read("facturation-cible-v2.drawio");
            var infra = Read("infra-facturation-2027.drawio");
            foreach (var (a, name) in new[] { (v1, "v1"), (v2, "v2"), (infra, "infra") }) Equal(0, a.Anomalies.Count, "anomalies " + name);
            Equal("12/9", $"{v1.Pages.Single().Shapes}/{v1.Pages.Single().Links}", "formes et flèches de la v1");
            Equal("13/9", $"{v2.Pages.Single().Shapes}/{v2.Pages.Single().Links}", "v2 : deux formes ajoutées, une retirée ; une flèche ajoutée, une retirée");
            Equal("5/3", $"{infra.Pages.Single().Shapes}/{infra.Pages.Single().Links}", "dessin 2");
            Equal(v1.Pages.Single().Id, v2.Pages.Single().Id, "v2 copiée de la v1 : même identifiant de page");
            True(infra.Pages.Single().Id != v1.Pages.Single().Id, "dessin 2 : autre identifiant de page");
            foreach (var f in new[] { "facturation-cible.drawio", "facturation-cible-v2.drawio", "infra-facturation-2027.drawio" })
                True(!File.ReadAllText(Path.Combine(dir, f)).Contains("ae.id"), "aucun ae.id dans " + f);
        });
        Test("EV-05 R1 : le dessin de collègue reçoit les propositions attendues par Haussman (F1 à F12), sans lien d'office", () =>
        {
            // note-dessins-collegues-hydreane-haussman, table des formes : vide = aucune proposition attendue.
            var expected = new Dictionary<string, string>
            {
                ["Ondine (à décommissionner)"] = "ONDINE", ["Facturation SaaS"] = "", ["CRM"] = "CRM Usagers", ["Bus + ETL"] = "Bus d'intégration",
                ["Oracle factu"] = "", ["Paiement CB"] = "Paiement en ligne", ["Recouvrement"] = "RECOUVR", ["Compta"] = "",
                ["Suivi relances (Excel)"] = "", ["À confirmer : reprise de l'historique sur 3 ans ?"] = "",
            };
            DrawioAnalysis a;
            using (var s = File.OpenRead(Path.Combine(dir, "facturation-cible.drawio"))) a = DrawioImporter.Analyse(s, "facturation-cible.drawio", repo);
            var shapes = a.Items.Where(i => i.Kind == "objet" && i.Label.Length > 0).ToList();
            var got = shapes.ToDictionary(i => i.Label, i => i.Suggestions.FirstOrDefault()?.Name ?? "");
            foreach (var (label, name) in expected) Equal(name, got[label], "proposition pour « " + label + " »");
            Equal("CAPTA", repo.Objects[shapes.Single(i => i.Label == "Capta").TargetId!].Name, "Capta : même nom, lié d'office");
            True(shapes.Where(i => i.Suggestions.Count > 0).All(i => i.Proposal == DrawioItem.Drawing && i.Reason == "nom proche"), "une proposition n'est pas un lien");
            // « Portail » : un synonyme, pas un nom proche ; une mauvaise proposition est admise (table, F4), elle n'est jamais liée.
            Equal(DrawioItem.Drawing, shapes.Single(i => i.Label == "Portail").Proposal, "Portail reste à relier à la main");
        });
        Test("jeu Hydréane : le dessin draw.io se rattache au référentiel comme annoncé", () =>
        {
            var path = Path.Combine(dir, "hydreane-facturation-saas.drawio");
            DrawioAnalysis a;
            using (var s = File.OpenRead(path)) a = DrawioImporter.Analyse(s, "hydreane-facturation-saas.drawio", repo);
            Equal(12, a.Items.Count(i => i.Proposal == DrawioItem.Link), "rattachés");
            Equal(5, a.Items.Count(i => i.Proposal == DrawioItem.Create), "à créer");
            Equal(3, a.Items.Count(i => i.Proposal == DrawioItem.Drawing), "dessin");
            ImportReport r;
            using (var s = File.OpenRead(path)) r = DrawioImporter.Apply(s, "hydreane-facturation-saas.drawio", repo, "test", null);
            Equal(0, r.Anomalies.Count, "anomalies");
            Equal(2, r.Views?.Count ?? 0, "vues");
        });
    }

    /// <summary>Critère d'acceptation de l'incrément 1 d'EV-03 : la facturation en SaaS, en deux étapes, sur Hydréane.</summary>
    public static void RunTrajectory(Repository repo)
    {
        Test("jeu Hydréane : à l'étape 2 du scénario SaaS, ONDINE est retirée, le SaaS l'a remplacée et ses flux suivent", () =>
        {
            var app = repo.ActiveObjects.Where(o => repo.Metamodel.IsA(o.TypeKey, AeTool.Core.Roles.Application)).ToDictionary(o => o.Name, o => o.Id);
            var flow = repo.Metamodel.RelationshipTypes.First(t => t.Roles.Contains(AeTool.Core.Roles.Flow)).Key;
            bool IsFlow(Relationship r) => repo.Metamodel.RelIsA(r.TypeKey, AeTool.Core.Roles.Flow);
            var ondineFlows = repo.ActiveRelationships.Count(r => IsFlow(r) && (r.SourceId == app["ONDINE"] || r.TargetId == app["ONDINE"]));
            var before = System.Text.Json.JsonSerializer.Serialize(repo.Objects);
            var s = new Scenario { Id = "scn-saas", ProjectId = "p", Name = "Facturation en SaaS" };
            s.Envisioned["env-saas"] = new ArchObject { Id = "env-saas", Name = "Offre de facturation en ligne", TypeKey = repo.Objects[app["ONDINE"]].TypeKey };
            s.Steps.Add(new TrajectoryStep { Id = "e1", Name = "Mise en service", Order = 1, Changes =
            {
                new TrajectoryChange { Id = "c1", Op = ChangeOps.Add, ElementId = "env-saas" },
                new TrajectoryChange { Id = "c2", Op = ChangeOps.Add, Target = "relation", Relation = new PlannedRelation { TypeKey = flow, SourceId = app["CAPTA"], TargetId = "env-saas", Name = "envoie les index relevés" } },
            } });
            s.Steps.Add(new TrajectoryStep { Id = "e2", Name = "Décommissionnement", Order = 2, Changes =
            {
                new TrajectoryChange { Id = "c3", Op = ChangeOps.Replace, ElementId = app["ONDINE"], ReplacementId = "env-saas" },
            } });
            repo.Scenarios[s.Id] = s;
            try
            {
                var p = Projection.Build(repo, "scn-saas", "e2");
                var space = new SpaceReader(p.Repo, new Analyzer(p.Repo));
                var names = space.Applications().Select(a => a.Name).ToHashSet();
                True(!names.Contains("ONDINE") && names.Contains("Offre de facturation en ligne"), "applications à l'étape 2");
                var saasFlows = p.Repo.ActiveRelationships.Count(r => IsFlow(r) && (r.SourceId == "env-saas" || r.TargetId == "env-saas"));
                Equal(ondineFlows, saasFlows, "les flux d'ONDINE passent au SaaS (CAPTA déjà relié à l'étape 1)");
                Equal(0, p.Issues.Count, "anomalies");
                Equal(before, System.Text.Json.JsonSerializer.Serialize(repo.Objects), "existant intact");
                var step1 = new SpaceReader(Projection.Build(repo, "scn-saas", "e1").Repo, new Analyzer(repo)).Applications().Select(a => a.Name).ToHashSet();
                True(step1.Contains("ONDINE") && step1.Contains("Offre de facturation en ligne"), "à l'étape 1, les deux coexistent");
            }
            finally { repo.Scenarios.Remove(s.Id); }
        });

        Test("jeu Hydréane : une vue de flux porte le code de chaque flux et seules ses données transportées", () =>
        {
            // Référentiel à part : le catalogue modifie le modèle, les contrôles précédents portent sur le modèle seul.
            var dir = Locate()!;
            var local = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, local);
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-catalogue-donnees-flux.xlsx"))) CatalogueImporter.Apply(s, "catalogue.xlsx", local, "test", null);
            var view = local.ActiveDiagrams.Single(d => d.Name.StartsWith("Flux - Finances"));
            var json = System.Text.Json.JsonSerializer.SerializeToElement(AeTool.Api.Dto.Diagram(local, view, true));
            var flows = json.GetProperty("Connections").EnumerateArray().Where(c => c.GetProperty("Flow").GetBoolean()).ToList();
            var fa015 = flows.Single(c => c.GetProperty("Code").GetString() == "FA-015");
            var carried = fa015.GetProperty("Carried").EnumerateArray().Select(x => x.GetString()).ToList();
            True(carried.Contains("Dossiers salariés"), "donnée transportée : " + string.Join(", ", carried));
            True(!carried.Any(x => x!.Contains("Bus") || x.Contains("Export RH")), "ni bus ni flux technique : " + string.Join(", ", carried));
        });

        // Décision 015 : une relation revenue d'Archi devient une relation d'Archi, flux du catalogue compris.
        Test("jeu Hydréane : après un aller-retour par Archi, rien n'est signalé, les flux du catalogue passent à Archi en gardant code et caractéristiques", () =>
        {
            var dir = Locate()!;
            var local = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, local);
            var catalogue = Path.Combine(dir, "hydreane-catalogue-donnees-flux.xlsx");
            using (var s = File.OpenRead(catalogue)) CatalogueImporter.Apply(s, "catalogue.xlsx", local, "test", null);
            var ids = local.ActiveRelationships.Where(r => r.Source == CatalogueImporter.SourceTag).Select(r => r.Id).ToList();
            True(ids.Count > 0, "relations du catalogue avant l'aller-retour");
            string? Code(string i) => local.Relationships[i].Properties.FirstOrDefault(p => p.Key == CatalogueModel.Code)?.Value;
            var codes = ids.ToDictionary(i => i, Code);
            var trip = ArchimateExchange.Import(Fixtures.Stream(ArchimateExchange.Export(local).ToString()), local);
            Equal(0, trip.Counts.Values.Sum(c => c.Added + c.Updated + c.Archived), "écarts signalés au premier aller-retour");
            True(ids.All(i => local.Relationships[i].Source == "archi" && !local.Relationships[i].Archived), "flux du catalogue passés à Archi");
            True(ids.All(i => Code(i) == codes[i]) && codes.Values.Any(c => c is not null), "codes du catalogue gardés");
            True(trip.Notes.Any(n => n.Contains("relation(s) créée(s) dans l'outil revenue(s) d'Archi")), "la bascule est annoncée");
            // Réimport du catalogue : il retrouve ses flux par extrémités et par type, sans doublon.
            var flows = local.ActiveRelationships.Count();
            using (var s = File.OpenRead(catalogue)) CatalogueImporter.Apply(s, "catalogue.xlsx", local, "test", null);
            Equal(flows, local.ActiveRelationships.Count(), "aucun doublon au réimport du catalogue");
            // Risque résiduel accepté (015) : un modèle maître qui ne les porte plus les archive, comme toute relation d'Archi supprimée.
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, local);
            True(ids.All(i => local.Relationships[i].Archived), "absents du modèle maître : archivés");
        });
    }

    internal static string? Locate()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "exemples", "hydreane");
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }
}
