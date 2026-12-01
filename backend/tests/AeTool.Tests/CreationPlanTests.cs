using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Lot 3, tranche 1a : le moteur du plan de création (note EV-14 de Colbert, note de chiffrage du lot 3).</summary>
public static class CreationPlanTests
{
    private static List<StepColumn> Leaves(Repository repo, string processId) =>
        new StepGrid(repo).Process(processId)!.Columns.SelectMany(c => c.Kind == "phase" ? c.Steps : new List<StepColumn> { c }).ToList();

    public static void Run()
    {
        Test("plan : sur un référentiel vide, créer un processus puis deux étapes ; reconnaissance à la seconde", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            var first = new PlanInput
            {
                NewProcessName = "Traiter une demande", Capability = "Gérer les demandes",
                Step = new PlanStepInput { Name = "Recevoir la demande", Roles = { "Agent d'accueil" }, Tool = "GESTDEM", Writes = { "Demande" }, Tasks = { "Enregistrer", "Accuser réception" } },
            };
            var sim = plan.Simulate(first);
            Equal(false, sim.Applied, "la simulation n'écrit rien");
            Equal(0, repo.Objects.Count, "rien d'écrit");
            Equal("5 nouveaux, 0 reconnu", $"{sim.New} nouveaux, {sim.Recognized} reconnu", "bilan");
            var r1 = plan.Apply(first);
            True(r1.Applied && r1.ProcessId is not null && r1.StepId is not null, "appliqué");
            var second = new PlanInput
            {
                ProcessId = r1.ProcessId,
                Step = new PlanStepInput { Name = "Instruire la demande", Roles = { "agent d'accueil" }, Tool = "GESTDEM", Reads = { "Demande" }, Writes = { "Avis" } },
            };
            var sim2 = plan.Simulate(second);
            Equal("1 nouveau, 3 reconnus", $"{sim2.New} nouveau, {sim2.Recognized} reconnus", "le rôle, l'outil et la donnée sont reconnus (casse comprise)");
            plan.Apply(second);
            var leaves = Leaves(repo, r1.ProcessId!);
            Equal("Recevoir la demande,Instruire la demande", string.Join(",", leaves.Select(c => c.Name)), "dans l'ordre, enchaînées");
            Equal("Agent d'accueil", string.Join(",", leaves[1].Layers[StepGrid.Who].Select(i => i.Name)), "acteur");
            Equal("GESTDEM", string.Join(",", leaves[1].Layers[StepGrid.Applications].Select(i => i.Name)), "outil");
            Equal("Avis,Demande", string.Join(",", leaves[1].Layers[StepGrid.Data].Select(i => i.Name).OrderBy(x => x)), "données lue et écrite");
            Equal("Enregistrer|Accuser réception", string.Join("|", leaves[0].Tasks), "tâches");
            var created = repo.Objects.Values.ToList();
            True(created.All(o => o.TypeOrigin == TypeOrigins.Manual && o.ValidationStatus == Validation.Proposed), "créés fixés et proposés");
            True(new StepGrid(repo).Process(r1.ProcessId!)!.Places.Count >= 0, "la vue se calcule");
            True(repo.Journal.Count(j => j.Action == "Objet créé (création rapide)") == created.Count, "une entrée au journal par objet");
        });

        Test("plan : « Système (exécution automatique) » tapé en acteur pose la propriété ; « Système » seul n'est jamais converti", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo);
            var r = plan.Apply(new PlanInput { NewProcessName = "P", Step = new PlanStepInput { Name = "Calculer", Roles = { "système (exécution automatique)" } } });
            var s = repo.Objects[r.StepId!];
            Equal("oui", s.Get(StepGrid.AutomaticProperty), "automatique");
            Equal(0, repo.Objects.Values.Count(o => repo.Metamodel.IsA(o.TypeKey, Roles.Who)), "aucun acteur créé");
            True(Leaves(repo, r.ProcessId!)[0].Automatic, "la vue la lit automatique");
            var r2 = plan.Simulate(new PlanInput { ProcessId = r.ProcessId, Step = new PlanStepInput { Name = "Vérifier", Roles = { "Système" } } });
            Equal(PlanStates.New, r2.Lines.Single(l => l.Field == "role").State, "« Système » seul : un acteur nouveau, pas automatique");
        });

        Test("plan : deux candidats donnent « à choisir », jamais le premier ; le choix débloque ; les autres noms reconnaissent", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo);
            var r = plan.Apply(new PlanInput { NewProcessName = "P", Step = new PlanStepInput { Name = "A", Roles = { "Gestionnaire" } } });
            var role = repo.Objects.Values.Single(o => o.Name == "Gestionnaire");
            var twin = new ArchObject { Id = "twin", TypeKey = role.TypeKey, Name = "Gestionnaire" };
            repo.Objects[twin.Id] = twin;
            var input = new PlanInput { ProcessId = r.ProcessId, Step = new PlanStepInput { Name = "B", Roles = { "Gestionnaire" } } };
            var sim = plan.Simulate(input);
            Equal(1, sim.ToChoose, "à choisir");
            Equal(2, sim.Lines.Single(l => l.Field == "role").Candidates.Count, "les deux candidats");
            Equal(false, plan.Apply(input).Applied, "rien n'est écrit tant qu'une ligne est à choisir");
            Equal(1, Leaves(repo, r.ProcessId!).Count, "toujours une étape");
            input.Choices[sim.Lines.Single(l => l.Field == "role").Key] = "twin";
            Equal(true, plan.Apply(input).Applied, "le choix débloque");
            Equal("twin", Leaves(repo, r.ProcessId!)[1].Layers[StepGrid.Who].Single().Id, "le candidat choisi");
            role.Set(CreationPlan.AliasProperty, "Gestionnaire de dossiers ; GD");
            var alias = plan.Simulate(new PlanInput { ProcessId = r.ProcessId, Step = new PlanStepInput { Name = "C", Roles = { "gd" } } });
            Equal(role.Id, alias.Lines.Single(l => l.Field == "role").ObjectId, "reconnu par un autre nom");
        });

        Test("plan : modifier une étape garde les relations ; lu et écrit = un seul accès ; retirer « lu » le ramène à Write", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo);
            var r = plan.Apply(new PlanInput { NewProcessName = "P", Step = new PlanStepInput { Name = "A", Roles = { "Agent" }, Tool = "OUTIL", Reads = { "Dossier" }, Writes = { "Dossier" } } });
            var access = repo.ActiveRelationships.Single(x => x.AccessType is not null);
            Equal("ReadWrite", access.AccessType, "lu et écrit : un seul accès");
            Equal(1, repo.Objects.Values.Count(o => o.Name == "Dossier"), "une seule donnée créée");
            var edit = new PlanInput { ProcessId = r.ProcessId, Step = new PlanStepInput { StepId = r.StepId, Name = "A bis", Roles = { "Agent" }, Tool = "OUTIL", Writes = { "Dossier" }, Tasks = { "Une tâche" } } };
            Equal(true, plan.Apply(edit).Applied, "modifiée");
            Equal("Write", access.AccessType, "même relation, ramenée à Write");
            Equal(false, access.Archived, "gardée");
            Equal("A bis", repo.Objects[r.StepId!].Name, "renommée");
            var noTool = new PlanInput { ProcessId = r.ProcessId, Step = new PlanStepInput { StepId = r.StepId, Name = "A bis", Writes = { "Dossier" } } };
            plan.Apply(noTool);
            var leaf = Leaves(repo, r.ProcessId!)[0];
            Equal(0, leaf.Layers[StepGrid.Who].Count + leaf.Layers[StepGrid.Applications].Count, "acteur et outil retirés (relations archivées)");
            Equal(1, leaf.Layers[StepGrid.Data].Count, "la donnée reste");
        });

        var dir = ExampleDatasetTests.Locate();
        if (dir is null) return;
        Test("plan : insérer une étape dans le DICT, sur le passage de la rupture n°2 ; la rupture ne bouge jamais en silence", () =>
        {
            var repo = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
            var dict = repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux");
            var before = Leaves(repo, dict.Id);
            var pre = before[3]; // 4, Pré-analyse automatique ; le passage 4 → 5 porte la rupture n°2
            var plan = new CreationPlan(repo);
            var input = new PlanInput
            {
                ProcessId = dict.Id,
                Step = new PlanStepInput { Name = "Pré-qualifier le dossier", AfterStepId = pre.Id, Roles = { "Gestionnaire des déclarations" },
                    Tool = "Gestion des dossiers", Reads = { "Dossier intégré" }, Writes = { "Dossier pré-qualifié" } },
            };
            var sim = plan.Simulate(input);
            True(sim.Problems.Any(p => p.Contains("phases")), "le DICT a des phases : il faut la choisir");
            input.Step.Phase = "réception & intégration";
            sim = plan.Simulate(input);
            Equal(0, sim.Problems.Count, "plus de problème");
            Equal("rupture", sim.Lines.Single(l => l.State == PlanStates.Choose).Field, "la rupture est à placer");
            Equal("Gestionnaire des déclarations|Gestion des dossiers|Dossier intégré|réception & intégration",
                string.Join("|", sim.Lines.Where(l => l.State == PlanStates.Recognized).Select(l => l.Typed).OrderBy(x => x == "réception & intégration")), "reconnus, service compris");
            input.Step.RuptureGoes = "avant";
            var r = plan.Apply(input);
            True(r.Applied, "appliqué");
            var after = Leaves(repo, dict.Id);
            Equal(14, after.Count, "14 étapes");
            Equal("Pré-qualifier le dossier", after[4].Name, "en 5e position");
            Equal("Intégration → dossier", after[3].Next?.Rupture, "la rupture reste entre la pré-analyse et la nouvelle étape");
            Equal(after[4].Id, after[3].Next?.To, "elle mène à la nouvelle étape");
            Equal(null, after[4].Next?.Rupture, "le passage suivant est simple");
            Equal(after[5].Id, after[4].Next?.To, "puis le contrôle administratif");
            Equal("Réception & intégration", new StepGrid(repo).Process(dict.Id)!.Columns[0].Name, "dans la phase 1");
            Equal(5, new StepGrid(repo).Process(dict.Id)!.Columns[0].Steps.Count, "la phase 1 a 5 étapes");
        });
    }
}
