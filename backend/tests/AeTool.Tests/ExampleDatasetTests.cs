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

        Test("jeu Hydréane : import du modèle Archi sans anomalie ni concept non transcodé", () =>
        {
            using var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"));
            archi = ArchimateExchange.Import(s, repo);
            // Seul signalement attendu : « Partage Exploitation », nœud nommé « Partage… » sans sous-type, laissé exprès.
            Equal("partage-sans-sous-type", string.Join(",", archi.Anomalies.Select(a => a.Code)), "anomalies");
            Equal(443, repo.ActiveObjects.Count(), "objets"); // + « Emprise des réseaux concernés » (répétition DICT, 29/11)
            Equal(972, repo.ActiveRelationships.Count(), "relations"); // +8 réalisations (H1, H2), +2 accès à l'emprise (29/11)
            Equal(58, repo.ActiveDiagrams.Count(), "vues");
            Equal(0, repo.Objects.Values.Count(o => o.TypeKey == "autre"), "objets non classés");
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
            Equal("Programmer le renouvellement des réseaux via ATLAS SIG ; Répondre à une déclaration de travaux › Localiser les réseaux concernés via ATLAS SIG",
                string.Join(" ; ", g.TouchedOffChainSteps(vm).Select(Read)), "DICT : l'étape Localiser s'arrête, via ATLAS SIG");
            Equal(2, g.TouchedOffChain(vm).Count, "2 processus hors chaîne touchés");
            var dictExpress = repo.ActiveObjects.Single(o => o.Name == "DICT Express").Id;
            Equal("Recevoir la déclaration,Rédiger la réponse,Envoyer la réponse",
                string.Join(",", g.TouchedOffChainSteps(dictExpress).Where(t => t.StepName is not null).Select(t => t.StepName)), "une application : ses étapes, sans chemin");
        });
        Test("jeu Hydréane, EV-06 : processus DICT en quatre étapes, qui, données avec le sens, applications (C7)", () =>
        {
            var dict = new StepGrid(repo).ProcessViews.Single(p => p.Name == "Répondre à une déclaration de travaux");
            True(dict.Ordered, "ordre par déclenchement");
            Equal("Recevoir la déclaration,Localiser les réseaux concernés,Rédiger la réponse,Envoyer la réponse", string.Join(",", dict.Columns.Select(c => c.Name)), "4 étapes");
            var rediger = dict.Columns.Single(c => c.Name == "Rédiger la réponse");
            Equal("Chef de projet travaux", string.Join(",", rediger.Layers[StepGrid.Who].Select(w => w.Name)), "qui");
            Equal("Emprise des réseaux concernés (lu),Réponse à la déclaration de travaux (écrit),Tronçon de canalisation (lu)", string.Join(",", rediger.Layers[StepGrid.Data].Select(d => $"{d.Name} ({d.Via})").Order(StringComparer.Ordinal)), "C7 : réponse écrite à l'étape Rédiger, emprise lue (répétition DICT)");
            var localiserData = dict.Columns.Single(c => c.Name == "Localiser les réseaux concernés").Layers[StepGrid.Data];
            True(localiserData.Any(d => d.Name == "Emprise des réseaux concernés" && d.Via == "écrit"), "répétition DICT : l'étape 2 écrit l'emprise");
            Equal("DICT Express", string.Join(",", rediger.Layers[StepGrid.Applications].Select(a => a.Name)), "application");
            var localiser = dict.Columns.Single(c => c.Name == "Localiser les réseaux concernés").Layers[StepGrid.Applications];
            Equal("ATLAS SIG", string.Join(",", localiser.Select(a => a.Name)), "ATLAS SIG, directement (le service mène à la même application)");
            // Note de Haussman du 28/11, §4 bis : DICT Express a un hébergement, chez son éditeur (logiciel en service).
            var hosting = new HostedApplications(repo);
            var editeur = repo.ActiveObjects.Single(o => o.Name == "Hébergement éditeur DICT Express").Id;
            True(hosting.IsHost(editeur), "l'hébergement de l'éditeur est un serveur");
            Equal("DICT Express", string.Join(",", hosting.Of(editeur).Select(id => repo.Objects[id].Name)), "il héberge DICT Express");
        });
        Test("jeu Hydréane, EV-06 : un processus sur son écran, ses étapes ou une colonne, et où il se place (revue §4.5)", () =>
        {
            var g = new StepGrid(repo);
            string Id(string name) => repo.ActiveObjects.Single(o => o.Name == name).Id;
            string Places(ProcessDetail p) => string.Join(" ; ", p.Places.Select(x => $"{x.ParentName} › {x.ColumnName}" + (x.Via is null ? "" : $" via {x.Via}")));
            var dict = g.Process(Id("Répondre à une déclaration de travaux"))!;
            True(dict.HasSteps && dict.Columns.Count == 4, "DICT : ses 4 étapes");
            Equal("", Places(dict), "DICT ne fait partie d'aucune chaîne");
            True(dict.OffChain is not null, "DICT : hors chaîne");
            var step = g.Process(Id("Rédiger la réponse"))!;
            Equal("Répondre à une déclaration de travaux › Rédiger la réponse", Places(step), "une étape de processus dit son processus");
            var fuite = g.Process(Id("Intervenir sur une fuite"))!;
            True(!fuite.HasSteps && fuite.Columns.Count == 1 && fuite.Columns[0].Id == fuite.Id, "sans étapes : une seule colonne, le processus");
            // CH10, voie (a) : « Intervenir sur une fuite » réalise « Réparer les fuites », qui ne sert que l'étape Intervenir.
            Equal("De l'incident à la remise en service › Intervenir", Places(fuite), "CH10 : une seule place");
            True(g.Process(Id("ONDINE")) is null, "une application n'est pas un processus");
        });
        Test("jeu Hydréane, EV-06 : en tête d'un processus, le service rendu, la capacité et son domaine, l'événement déclencheur (E7, E11, C15)", () =>
        {
            var g = new StepGrid(repo);
            string Id(string name) => repo.ActiveObjects.Single(o => o.Name == name).Id;
            string Read(List<StepItem> l) => string.Join(" ; ", l.Select(i => i.Name + (i.Via is null ? "" : $" ({i.Via})")));
            var dict = g.Process(Id("Répondre à une déclaration de travaux"))!;
            Equal("Réponse aux déclarations de travaux", Read(dict.Services), "rend le service (réalisation)");
            Equal("Répondre aux déclarations de travaux (Gérer le patrimoine et les travaux)", Read(dict.Capabilities), "C15 : la capacité et son domaine");
            Equal("Réception d'une déclaration de travaux (Recevoir la déclaration)", Read(dict.Triggers), "E11 : l'événement déclenche la première étape");
            var fuite = g.Process(Id("Intervenir sur une fuite"))!;
            Equal("Réparer les fuites (Distribuer l'eau)", Read(fuite.Capabilities), "CH10 : réalise Réparer les fuites");
        });
        Test("jeu Hydréane, EV-06 point 3 : ligne Serveurs du DICT, serveurs modélisés et hébergement chez l'éditeur (C16)", () =>
        {
            var dict = new StepGrid(repo).Process(repo.ActiveObjects.Single(o => o.Name == "Répondre à une déclaration de travaux").Id)!;
            string Read(StepColumn c) => string.Join(", ", c.Layers[StepGrid.Servers].Select(i => i.ViaKind == StepGrid.HostingUnknown ? $"inconnu ({i.Via})" : $"{i.Name} ({i.Via})"));
            Equal("Recevoir la déclaration : hébergé chez l'éditeur (DICT Express) | Localiser les réseaux concernés : VM-SIG-01 (ATLAS SIG) | Rédiger la réponse : hébergé chez l'éditeur (DICT Express) | Envoyer la réponse : hébergé chez l'éditeur (DICT Express)",
                string.Join(" | ", dict.Columns.Select(c => c.Name + " : " + Read(c))), "C16");
            var editeur = dict.Columns[0].Layers[StepGrid.Servers].Single();
            Equal("Hébergement éditeur DICT Express", repo.Objects[editeur.Id].Name, "le lien mène au nœud d'hébergement modélisé");
            var renouv = new StepGrid(repo).Process(repo.ActiveObjects.Single(o => o.Name == "Programmer le renouvellement des réseaux").Id)!;
            Equal("VM-SIG-01 (ATLAS SIG), hébergé chez l'éditeur (PATRIMO), inconnu (MODHYD)", Read(renouv.Columns.Single()), "serveur, SaaS sans nœud, hébergement inconnu");
            Equal("", renouv.Columns.Single().Layers[StepGrid.Servers][1].Id, "SaaS sans nœud modélisé : rien à ouvrir");
        });
        Test("jeu Hydréane, EV-06 : l'impact hors chaîne voit ce que montre l'écran du processus, service applicatif compris (I1, I2)", () =>
        {
            var g = new StepGrid(repo);
            var missing = new List<string>();
            foreach (var p in g.OffChain)
            {
                var detail = g.Process(p.Id)!;
                foreach (var col in detail.Columns)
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
            // Dans Hydréane, Localiser est servi par ATLAS SIG directement et par « Consultation de la cartographie » : le
            // service redouble le lien direct. On retire le lien direct, dans une copie : il ne reste que le service.
            var xml = File.ReadAllText(Path.Combine(dir, "hydreane-referentiel.xml"));
            var direct = xml.Split('\n').Single(l => l.Contains("identifier=\"id-hyd-r-dict-sert-localiser-a2c81e\""));
            var copy = new Repository();
            using (var s2 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml.Replace(direct + "\n", "")))) ArchimateExchange.Import(s2, copy);
            var g = new StepGrid(copy);
            var localiser = g.ProcessViews.Single(v => v.Name == "Répondre à une déclaration de travaux").Columns.Single(c => c.Name == "Localiser les réseaux concernés");
            Equal("ATLAS SIG via le service", string.Join(", ", localiser.Layers[StepGrid.Applications].Select(a => $"{a.Name} via le {a.ViaKind}")), "l'écran : ATLAS SIG par le service seulement");
            var vm = copy.ActiveObjects.Single(o => o.Name == "VM-SIG-01").Id;
            True(g.TouchedOffChainSteps(vm).Any(t => t.StepName == "Localiser les réseaux concernés"), "I2 : l'impact de VM-SIG-01 touche Localiser");
            True(g.TouchedOffChainSteps(copy.ActiveObjects.Single(o => o.Name == "ATLAS SIG").Id).Any(t => t.StepName == "Localiser les réseaux concernés"), "I2 : l'impact d'ATLAS SIG aussi");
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
            True(g.OffChain.All(p => !p.Name.StartsWith("Recevoir") && !p.Name.StartsWith("Rédiger")), "une étape de processus n'est pas hors chaîne");
        });
        Test("jeu Hydréane, EV-06 : lecteur « métier », pas de couche serveurs ni d'impact de serveur (C9)", () =>
        {
            var g = new StepGrid(ReadScope.Project(repo));
            True(!g.ServersAvailable, "couche serveurs absente");
            True(g.Chains.SelectMany(c => c.Columns).All(c => !c.Layers.ContainsKey(StepGrid.Servers)), "aucune cellule serveurs");
            var dict = g.Process(repo.ActiveObjects.Single(o => o.Name == "Répondre à une déclaration de travaux").Id)!;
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
        RunTrajectory(repo);
        CatalogueTests.RunOnExample(dir);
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
