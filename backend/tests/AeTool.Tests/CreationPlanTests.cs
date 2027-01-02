using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Lot 3, tranche 1a : le moteur du plan de création (note EV-14 de Colbert, note de chiffrage du lot 3).</summary>
public static class CreationPlanTests
{
    private static List<StepColumn> Leaves(Repository repo, string processId) =>
        new StepGrid(repo).Process(processId)!.Columns.SelectMany(c => c.Kind == "phase" ? c.Steps : new List<StepColumn> { c }).ToList();

    /// <summary>Le formulaire prérempli d'une étape, comme l'interface le construit (step-form.ts, `prefill`).</summary>
    internal static PlanStepInput Prefill(StepColumn c)
    {
        var data = c.Layers[StepGrid.Data];
        return new PlanStepInput
        {
            StepId = c.Id, Name = c.Name, Tasks = c.Tasks.ToList(),
            Roles = c.Layers[StepGrid.Who].Select(i => i.Name).Distinct().ToList(),
            Tools = c.Layers[StepGrid.Applications].Select(i => i.ViaKind == "service" ? i.Via! : i.Name).Distinct().ToList(),
            Reads = data.Where(d => d.Via is "lu" or "lu et écrit").Select(d => d.Name).Distinct().ToList(),
            Writes = data.Where(d => d.Via is "écrit" or "lu et écrit").Select(d => d.Name).Distinct().ToList(),
            Automatic = c.Automatic, AutomaticLabel = c.AutomaticLabel,
        };
    }

    private static HashSet<string> Known(StepColumn c, string field) => (field switch
    {
        "role" => c.Layers[StepGrid.Who].Select(i => i.Id),
        "outil" => c.Layers[StepGrid.Applications].Select(i => i.ViaKind == "service" ? i.ViaId! : i.Id),
        _ => c.Layers[StepGrid.Data].Select(i => i.Id),
    }).ToHashSet();

    private static Relationship Link(Repository repo, string typeKey, string source, string target)
    {
        var r = new Relationship { Id = "id-" + Guid.NewGuid().ToString("N"), TypeKey = typeKey, SourceId = source, TargetId = target };
        repo.Relationships[r.Id] = r;
        return r;
    }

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
            // R4 : la vue dit ce qui est « Proposé » (l'étape et les objets de ses cases).
            True(leaves[1].Proposed && leaves[1].Layers[StepGrid.Who].Single().Proposed && leaves[1].Layers[StepGrid.Data].All(d => d.Proposed), "Proposé visible dans la vue");
            var created = repo.Objects.Values.ToList();
            True(created.All(o => o.TypeOrigin == TypeOrigins.Manual && o.ValidationStatus == Validation.Proposed), "créés fixés et proposés");
            True(new StepGrid(repo).Process(r1.ProcessId!)!.Places.Count >= 0, "la vue se calcule");
            True(repo.Journal.Count(j => j.Action == "Objet créé (création rapide)") == created.Count, "une entrée au journal par objet");
        });

        Test("plan, tranche 1b : lire une liste collée ; « # Phase » ouvre une phase, puces et numéros ignorés, problèmes dits", () =>
        {
            var l = CreationPlan.ReadList("# Réception\r\n- Recevoir la demande\n2) Contrôler les pièces\n\n#  Instruction \n• Instruire\n* Décider\n");
            Equal("Réception:Recevoir la demande|Contrôler les pièces / Instruction:Instruire|Décider",
                string.Join(" / ", l.Phases.Select(p => $"{p.Phase}:{string.Join("|", p.Steps.Select(s => s.Name))}")), "phases et étapes");
            Equal(0, l.Problems.Count, "sans problème");
            var flat = CreationPlan.ReadList("1. A\n2. B");
            True(flat.Phases.Count == 1 && flat.Phases[0].Phase is null && flat.StepCount == 2, "sans phase : une liste d'étapes");
            Equal(1, CreationPlan.ReadList("A\n# P\nB").Problems.Count, "étape avant la première phase");
            Equal(1, CreationPlan.ReadList("# P\nA\n# Q").Problems.Count, "phase sans étape");
            Equal(1, CreationPlan.ReadList("# P\nA\n# p\nB").Problems.Count, "phase en double");
            Equal(1, CreationPlan.ReadList("  \n").Problems.Count, "liste vide");
        });

        Test("M9 : un processus de ce nom existe déjà ; on ne le crée pas une deuxième fois, même écrit autrement", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            True(plan.Apply(new PlanInput { NewProcessName = "Instruire un permis" }).Applied, "créé une fois");
            var before = repo.Objects.Count;
            var again = plan.Apply(new PlanInput { NewProcessName = "  instruire un PERMIS " });
            True(!again.Applied, "pas une deuxième fois");
            Equal("« Instruire un permis » existe déjà : ouvrez ses couloirs pour y ajouter des étapes.", again.Problems.Single(), "message, avec le vrai nom");
            Equal(before, repo.Objects.Count, "rien d'écrit");
            var (pasted, _) = plan.PasteList(new PlanInput { NewProcessName = "Instruire un permis" }, "Recevoir", apply: true);
            Equal(again.Problems.Single(), pasted.Problems.Single(), "même message au collage");
        });

        Test("garde de Haussman : une étape partagée (deux parents, venue d'Archi) dit dans quels processus de tête elle sert ; une étape seule n'en dit qu'un", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            var p = plan.PasteList(new PlanInput { NewProcessName = "P" }, "# Réception\nA\nB", apply: true).Plan.ProcessId!;
            var q = plan.Apply(new PlanInput { NewProcessName = "Q", Step = new PlanStepInput { Name = "E" } }).ProcessId!;
            var a = repo.Objects.Values.Single(o => o.Name == "A").Id;
            var composition = repo.ActiveRelationships.First(r => r.TargetId == a && repo.Metamodel.RelType(r.TypeKey)!.Roles.Contains(Roles.Decomposition));
            repo.Relationships["comp-q"] = new Relationship { Id = "comp-q", TypeKey = composition.TypeKey, SourceId = q, TargetId = a };
            var steps = Leaves(repo, p);
            Equal("P,Q", string.Join(",", steps.Single(s => s.Id == a).InProcesses.Select(i => i.Name)), "A : par sa phase dans P, et directement dans Q");
            Equal("P", string.Join(",", steps.Single(s => s.Name == "B").InProcesses.Select(i => i.Name)), "B ne sert qu'à P");
        });

        Test("M9, seconde partie : une étape collée est toujours neuve ; une étape de ce nom ou de cet autre nom ailleurs est dite, jamais celle du processus même", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            static string J(List<string> names) => string.Join(",", names);
            var p1 = plan.PasteList(new PlanInput { NewProcessName = "Instruire un permis" }, "# Réception\nRecevoir la demande\nContrôler", apply: true).Plan.ProcessId!;
            var control = repo.Objects.Values.Single(o => o.Name == "Contrôler");
            control.Set(CreationPlan.AliasProperty, "Vérifier les pièces");
            Equal("Instruire un permis", J(plan.Homonyms("recevoir LA demande", null)), "par le nom, au collage d'un processus nouveau");
            Equal("Instruire un permis", J(plan.Homonyms("Vérifier les pièces", null)), "par un autre nom");
            Equal("", J(plan.Homonyms("Recevoir la demande", p1)), "dans le processus même : rien");
            Equal("", J(plan.Homonyms("Instruire un permis", null)), "un processus de tête n'est pas une étape");
            Equal("", J(plan.Homonyms("Décider", null)), "inconnue : rien");
            var before = repo.Objects.Count;
            var p2 = plan.PasteList(new PlanInput { NewProcessName = "Instruire un certificat" }, "Recevoir la demande", apply: true).Plan.ProcessId!;
            Equal(before + 2, repo.Objects.Count, "étape neuve : le processus et son étape sont créés");
            Equal("Instruire un certificat", J(plan.Homonyms("Recevoir la demande", p1)), "vu depuis le premier");
        });

        Test("M9 : le nom d'un nouveau processus ne se confond pas avec une étape ou une phase ; la complétion ne propose que des processus de tête", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            True(plan.PasteList(new PlanInput { NewProcessName = "Instruire un permis" }, "# Réception\nRecevoir la demande", apply: true).Plan.Applied, "créé");
            var sim = plan.Simulate(new PlanInput { NewProcessName = "Recevoir la demande" });
            Equal("nouveau", sim.Lines.Single(l => l.Field == "processus").State, "étape homonyme : nouveau processus");
            Equal(0, sim.Problems.Count, "aucun problème");
            Equal(0, plan.Simulate(new PlanInput { NewProcessName = "Réception" }).Problems.Count, "phase homonyme : aucun problème");
            Equal("Instruire un permis", string.Join(",", plan.Suggest("processus", "e").Select(c => c.Name)), "complétion : le processus seul");
        });

        Test("plan, tranche 1b : coller une liste crée le processus, ses phases et ses étapes dans l'ordre, en une fois ; la simulation n'écrit rien", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            var input = new PlanInput { NewProcessName = "Instruire un permis", Capability = "Urbanisme" };
            const string text = "# Réception\nRecevoir la demande\nContrôler les pièces\n# Instruction\nInstruire\nDécider";
            var (sim, list) = plan.PasteList(input, text, apply: false);
            True(!sim.Applied && sim.Problems.Count == 0 && list.StepCount == 4, "simulé");
            Equal(0, repo.Objects.Count, "rien d'écrit");
            var (done, _) = plan.PasteList(input, text, apply: true);
            True(done.Applied && done.ProcessId is not null, "appliqué");
            var grid = new StepGrid(repo).Process(done.ProcessId!)!;
            Equal("Réception:Recevoir la demande,Contrôler les pièces / Instruction:Instruire,Décider",
                string.Join(" / ", grid.Columns.Select(c => $"{c.Name}:{string.Join(",", c.Steps.Select(s => s.Name))}")), "phases et étapes dans l'ordre");
            True(grid.Columns.All(c => c.Proposed && c.Steps.All(s => s.Proposed)), "tout est « Proposé »");
            var (again, _) = plan.PasteList(input, text, apply: true);
            True(!again.Applied && again.Problems.Any(p => p.Contains("existe déjà")), "un processus existant ne se recolle pas");
            var before = repo.Objects.Count;
            var (bad, _) = plan.PasteList(new PlanInput { NewProcessName = "Autre" }, "A\n# P", apply: true);
            True(!bad.Applied && repo.Objects.Count == before, "une liste à problème n'écrit rien");
            var (flat, _) = plan.PasteList(new PlanInput { NewProcessName = "Sans phase" }, "- Un\n- Deux\n- Trois", apply: true);
            Equal("Un,Deux,Trois", string.Join(",", Leaves(repo, flat.ProcessId!).Select(c => c.Name)), "sans phase, dans l'ordre");
        });

        Test("plan : « Nouveau processus » sans étape, puis la première étape : elle n'est pas enchaînée au processus lui-même", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo);
            var p = plan.Apply(new PlanInput { NewProcessName = "Traiter une réclamation", Capability = "Relation usager" });
            True(p.Applied && p.StepId is null, "processus seul créé");
            Equal(1, repo.ActiveRelationships.Count(), "réalise la capacité, rien d'autre");
            Equal(false, plan.Simulate(new PlanInput { ProcessId = p.ProcessId, Step = new PlanStepInput { StepId = p.ProcessId, Name = "X" } }).Problems.Count == 0,
                "le processus n'est pas une de ses étapes");
            var a = plan.Apply(new PlanInput { ProcessId = p.ProcessId, Step = new PlanStepInput { Name = "Recevoir", AfterStepId = "debut" } });
            var b = plan.Apply(new PlanInput { ProcessId = p.ProcessId, Step = new PlanStepInput { Name = "Répondre" } });
            True(a.Applied && b.Applied, "deux étapes");
            True(!repo.ActiveRelationships.Any(r => r.SourceId == p.ProcessId && repo.Metamodel.RelType(r.TypeKey)?.Roles.Contains(Roles.Sequence) == true),
                "aucun enchaînement depuis le processus");
            Equal("Recevoir,Répondre", string.Join(",", Leaves(repo, p.ProcessId!).Select(c => c.Name)), "dans l'ordre");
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

        Test("plan, A2 action 6 : le suivi des usages (ObjectUsages) compte les étapes feuilles et leurs processus de tête, rien d'autre", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            var p = plan.Apply(new PlanInput { NewProcessName = "P", Step = new PlanStepInput { Name = "A", Tool = "GESTDEM" } }).ProcessId!;
            plan.Apply(new PlanInput { ProcessId = p, Step = new PlanStepInput { Name = "B", Tool = "GESTDEM" } });
            var q = plan.Apply(new PlanInput { NewProcessName = "Q", Step = new PlanStepInput { Name = "C", Tools = new() { "GESTDEM", "GED" } } }).ProcessId!;
            var app = repo.ActiveObjects.Single(o => o.Name == "GESTDEM");
            var ged = repo.ActiveObjects.Single(o => o.Name == "GED");
            var usages = new ObjectUsages(repo);
            var a = Leaves(repo, p).Single(c => c.Name == "A").Id;
            var c = Leaves(repo, q).Single(c => c.Name == "C").Id;
            var (steps, processes) = usages.Uses(app.Id);
            Equal(3, steps.Count, "trois étapes feuilles emploient l'outil");
            Equal("P,Q", string.Join(",", processes), "leurs processus de tête, dans l'ordre");
            Equal("sert à 3 étapes dans 2 processus : P, Q", usages.UsesText(app.Id, null), "le texte, sans exception");
            Equal(2, usages.Uses(app.Id, a).Steps.Count, "sauf l'étape exclue");
            Equal("sert aussi à 2 autres étapes dans 2 processus : P, Q", usages.UsesText(app.Id, a), "le texte, avec exception");
            Equal("sert à 1 étape dans 1 processus : Q", usages.UsesText(ged.Id, null), "au singulier");
            Equal("ne sert à aucune autre étape", usages.UsesText(ged.Id, c), "la seule étape est exclue");
            Equal("ne sert à aucune étape", usages.UsesText("id-inconnu", null), "un objet sans emploi, sans erreur");
            // Un processus de tête qui emploie l'objet n'est pas une étape : il a des enfants.
            var serving = repo.ActiveRelationships.First(r => r.SourceId == app.Id || r.TargetId == app.Id).TypeKey;
            repo.Relationships["lien-tete"] = new Relationship { Id = "lien-tete", TypeKey = serving, SourceId = app.Id, TargetId = p };
            Equal(3, usages.Uses(app.Id).Steps.Count, "le processus de tête n'est pas compté comme étape");
            // Une relation de décomposition ne compte pas comme un emploi.
            var decomposition = repo.ActiveRelationships.First(r => repo.Metamodel.RelType(r.TypeKey)!.Roles.Contains(Roles.Decomposition)).TypeKey;
            repo.Relationships["lien-comp"] = new Relationship { Id = "lien-comp", TypeKey = decomposition, SourceId = app.Id, TargetId = c };
            Equal(3, usages.Uses(app.Id).Steps.Count, "une décomposition n'est pas un emploi");
            // Une étape archivée ne compte plus.
            repo.Objects[c].Archived = true;
            Equal(2, usages.Uses(app.Id).Steps.Count, "l'étape archivée sort du suivi");
            Equal("sert à 2 étapes dans 1 processus : P", usages.UsesText(app.Id, null), "il ne reste que P");
        });

        Test("plan, A2 action 6 : renommage partout et retrait d'étape partagée conservent leurs effets ; tout refus laisse objets, relations, journal et métamodèle intacts", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            var p = plan.Apply(new PlanInput { NewProcessName = "P", Step = new PlanStepInput { Name = "A", Tool = "GESTDEM" } }).ProcessId!;
            plan.Apply(new PlanInput { ProcessId = p, Step = new PlanStepInput { Name = "B", Tool = "GESTDEM" } });
            plan.Apply(new PlanInput { ProcessId = p, Step = new PlanStepInput { Name = "E" } });
            var q = plan.Apply(new PlanInput { NewProcessName = "Q", Step = new PlanStepInput { Name = "C", Tool = "GESTDEM" } }).ProcessId!;
            plan.Apply(new PlanInput { ProcessId = q, Step = new PlanStepInput { Name = "D", Tool = "GED" } });
            var app = repo.ActiveObjects.Single(o => o.Name == "GESTDEM");
            var a = Leaves(repo, p).Single(c => c.Name == "A").Id;
            var b = Leaves(repo, p).Single(c => c.Name == "B").Id;
            var c = Leaves(repo, q).Single(x => x.Name == "C").Id;
            // L'étape A sert aussi à Q : elle est partagée. Une rupture porte le passage A → B.
            var composition = repo.ActiveRelationships.First(r => r.TargetId == a && repo.Metamodel.RelType(r.TypeKey)!.Roles.Contains(Roles.Decomposition));
            repo.Relationships["comp-q"] = new Relationship { Id = "comp-q", TypeKey = composition.TypeKey, SourceId = q, TargetId = a };
            var inLink = repo.ActiveRelationships.Single(r => r.SourceId == a && r.TargetId == b && repo.Metamodel.RelType(r.TypeKey)!.Roles.Contains(Roles.Sequence));
            inLink.Properties.Add(new PropertyValue { Key = StepGrid.RuptureProperty, Value = "Bascule" });

            string Snapshot() =>
                string.Join("\n", repo.Objects.Values.OrderBy(o => o.Id).Select(o => $"{o.Id}|{o.Name}|{o.Archived}|{o.UpdatedAt}|{o.UpdatedBy}|{o.ValidationStatus}|{string.Join(",", o.Properties.Select(x => x.Key + "=" + x.Value))}"))
                + "#" + string.Join("\n", repo.Relationships.Values.OrderBy(r => r.Id).Select(r => $"{r.Id}|{r.SourceId}|{r.TargetId}|{r.Archived}|{r.AccessType}|{r.Name}|{string.Join(",", r.Properties.Select(x => x.Key + "=" + x.Value))}"))
                + "#" + string.Join("\n", repo.Journal.Select(j => $"{j.Action}|{j.TargetId}|{j.Detail}"))
                + "#" + string.Join(",", repo.Metamodel.PropertyDefinitions.Select(d => d.Key).OrderBy(k => k, StringComparer.Ordinal));

            // (a) Conservation des usages : l'aperçu du « renommer partout » dit les mêmes étapes et processus que le suivi extrait.
            var usages = new ObjectUsages(repo);
            var (steps, processes) = usages.Uses(app.Id);
            var preview = plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "GESTDEM 2" }, apply: false);
            Equal(steps.Count, preview.Steps, "l'aperçu compte les mêmes étapes que ObjectUsages");
            Equal(string.Join(",", processes), string.Join(",", preview.Processes), "et les mêmes processus de tête");
            Equal("P,Q", string.Join(",", preview.Processes), "P et Q, dans l'ordre");
            Equal(false, preview.Applied, "la simulation n'écrit rien");

            // (b) Refus sans mutation : chaque refus laisse le référentiel, le journal et le métamodèle intacts.
            var before = Snapshot();
            Equal("Objet introuvable.", plan.RenameEverywhere(new RenameInput { ObjectId = "id-inconnu", Name = "X" }, true).Problems.Single(), "objet inconnu refusé");
            Equal(before, Snapshot(), "objet inconnu : rien n'a muté");
            Equal("Tapez le nouveau nom.", plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = " " }, true).Problems.Single(), "nom vide refusé");
            Equal("C'est déjà son nom.", plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "GESTDEM" }, true).Problems.Single(), "nom inchangé refusé");
            Equal("Un autre outil s'appelle déjà « ged » : choisissez un autre nom.", plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "ged" }, true).Problems.Single(), "homonyme refusé");
            Equal(before, Snapshot(), "aucun renommage refusé n'a muté quoi que ce soit");
            Equal("Processus introuvable.", plan.Remove(new RemovalInput { ProcessId = "id-inconnu", StepId = a }, true).Problems.Single(), "processus inconnu refusé");
            Equal("Étape introuvable dans ce processus.", plan.Remove(new RemovalInput { ProcessId = p, StepId = c }, true).Problems.Single(), "étape hors du processus refusée");
            var asked = plan.Remove(new RemovalInput { ProcessId = p, StepId = b }, apply: false);
            True(asked.Question is not null && asked.Options.Count == 2, "la rupture de B pose une question, sans réponse d'avance");
            Equal(false, plan.Remove(new RemovalInput { ProcessId = p, StepId = b }, apply: true).Applied, "sans réponse, le retrait est refusé");
            Equal(before, Snapshot(), "aucun retrait refusé n'a muté quoi que ce soit");

            // (c) Les effets appliqués sont conservés : renommage partout, puis retrait de l'étape partagée.
            True(plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "GESTDEM 2" }, true).Applied, "renommé partout");
            Equal("GESTDEM 2", app.Name, "nouveau nom");
            Equal("GESTDEM", app.Get(CreationPlan.AliasProperty), "l'ancien nom devient un autre nom");
            Equal(steps.Count, usages.Uses(app.Id).Steps.Count, "le renommage ne perd aucun usage");
            True(repo.Journal.Any(j => j.Action == "Objet renommé (vue en couloirs)" && j.TargetId == app.Id), "le journal dit le renommage");
            var sim = plan.Remove(new RemovalInput { ProcessId = p, StepId = a }, apply: false);
            True(sim.Shared, "l'étape partagée est détectée");
            True(sim.Effects.Any(e => e.StartsWith("l'étape sert aussi à « Q »")), "dit avant, avec le processus où elle reste");
            True(plan.Remove(new RemovalInput { ProcessId = p, StepId = a }, apply: true).Applied, "retirée de P");
            Equal(false, repo.Objects[a].Archived, "l'étape partagée n'est pas archivée");
            Equal(true, repo.Relationships.Values.Single(r => r.SourceId == p && r.TargetId == a).Archived, "seul son lien avec P est archivé");
            Equal(false, repo.Relationships["comp-q"].Archived, "son lien avec Q reste actif");
            True(Leaves(repo, q).Any(x => x.Id == a), "elle reste une étape de Q");
            True(repo.Journal.Any(j => j.Action == "Étape retirée du processus (vue en couloirs)" && j.TargetId == a), "le journal dit le retrait partagé");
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

        Test("plan, R1 : le mot d'une case reconnaît l'objet (« Gestionnaire » sur le DICT) et la nouvelle case le redit ; les homonymes disent où ils servent", () =>
        {
            var repo = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
            var dict = repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux");
            var plan = new CreationPlan(repo);
            var roles = repo.ActiveObjects.Count(o => repo.Metamodel.IsA(o.TypeKey, Roles.Who));
            var input = new PlanInput { ProcessId = dict.Id, Step = new PlanStepInput { Name = "Pré-qualifier", Phase = "Réception & intégration", Roles = { "gestionnaire" }, RuptureGoes = "avant",
                AfterStepId = Leaves(repo, dict.Id)[3].Id } };
            var line = plan.Simulate(input).Lines.Single(l => l.Field == "role");
            Equal(PlanStates.Recognized, line.State, "reconnu par le mot de la case");
            Equal("Gestionnaire des déclarations", repo.Objects[line.ObjectId!].Name, "l'objet sous le mot");
            Equal("mot", line.By, "reconnu par le mot");
            var r = plan.Apply(input);
            True(r.Applied, "appliqué");
            Equal(roles, repo.ActiveObjects.Count(o => repo.Metamodel.IsA(o.TypeKey, Roles.Who)), "aucun rôle en double");
            var leaf = Leaves(repo, dict.Id).Single(c => c.Id == r.StepId);
            Equal("gestionnaire", leaf.Layers[StepGrid.Who].Single().Label, "la case redit le mot tapé");
            // Deux objets sous le même mot : « à choisir », chacun dit où il sert.
            var other = new ArchObject { Id = "id-autre", TypeKey = repo.Objects[line.ObjectId!].TypeKey, Name = "Gestionnaire paie" };
            repo.Objects[other.Id] = other;
            var paie = repo.ActiveObjects.First(o => repo.Metamodel.IsA(o.TypeKey, Roles.Process) && o.Id != dict.Id);
            repo.Relationships["id-rel-autre"] = new Relationship { Id = "id-rel-autre", TypeKey = repo.Relationships.Values.First(x => x.SourceId == line.ObjectId).TypeKey,
                SourceId = other.Id, TargetId = paie.Id, Name = "Gestionnaire" };
            var amb = new CreationPlan(repo).Simulate(input).Lines.Single(l => l.Field == "role");
            Equal(PlanStates.Choose, amb.State, "deux objets sous le mot : à choisir");
            True(amb.Candidates.All(c => c.Where is { Length: > 0 }), "chacun dit où il sert");
            True(amb.Candidates.Single(c => c.Id == other.Id).Where!.Contains(paie.Name), $"l'autre sert à {paie.Name} : {amb.Candidates.Single(c => c.Id == other.Id).Where}");
        });

        Test("plan : sur les processus d'Hydréane, enregistrer le formulaire prérempli d'une étape sans rien changer ne change rien", () =>
        {
            var repo = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
            var plan = new CreationPlan(repo);
            string Snapshot() => string.Join("\n", repo.Relationships.Values.OrderBy(r => r.Id).Select(r => $"{r.Id}|{r.SourceId}|{r.TargetId}|{r.AccessType}|{r.Archived}"))
                + "#" + repo.Objects.Count + "#" + string.Join("\n", repo.Objects.Values.OrderBy(o => o.Id).Select(o => o.Id + o.Name + string.Join(",", o.Properties.Select(p => p.Key + "=" + p.Value))));
            var processes = repo.ActiveObjects.Where(o => repo.Metamodel.IsA(o.TypeKey, Roles.Process)).Select(o => o.Id).ToList();
            var steps = 0;
            foreach (var pid in processes)
            {
                var detail = new StepGrid(repo).Process(pid);
                if (detail is null || !detail.HasSteps) continue;
                foreach (var leaf in Leaves(repo, pid))
                {
                    var before = Snapshot();
                    var input = new PlanInput { ProcessId = pid, Step = Prefill(leaf) };
                    // Comme le formulaire : un homonyme se résout par l'objet déjà relié.
                    foreach (var l in plan.Simulate(input).Lines.Where(l => l.State == PlanStates.Choose && l.Field != "rupture"))
                        input.Choices[l.Key] = l.Candidates.First(c => Known(leaf, l.Field).Contains(c.Id)).Id;
                    var r = plan.Apply(input);
                    True(r.Applied, $"{leaf.Name} : appliqué ({string.Join(" ; ", r.Problems)})");
                    Equal(before, Snapshot(), $"{leaf.Name} : rien n'a changé");
                    steps++;
                }
            }
            True(steps >= 13, $"au moins les 13 étapes du DICT ({steps})");
        });

        Test("plan, E3 : retirer une étape du DICT dont le passage d'entrée porte une rupture ; dit avant, rupture jamais déplacée en silence, acteurs et outils gardés", () =>
        {
            var repo = new Repository();
            using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
            var dict = repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux");
            var before = Leaves(repo, dict.Id);
            var j = Enumerable.Range(1, before.Count - 2).First(k => before[k - 1].Next?.Rupture is not null && before[k].Next?.Rupture is null);
            var step = before[j];
            var shared = step.Layers[StepGrid.Who].Select(i => i.Id).Concat(step.Layers[StepGrid.Applications].Select(i => i.Id)).ToList();
            True(shared.Count > 0, "l'étape a des acteurs ou des outils");
            var plan = new CreationPlan(repo, "banc");
            var input = new RemovalInput { ProcessId = dict.Id, StepId = step.Id };
            var sim = plan.Remove(input, apply: false);
            Equal(false, sim.Applied, "la simulation n'écrit rien");
            Equal(j + 1, sim.Number, "numéro de l'étape");
            True(sim.Question?.Contains($"n°{before[j - 1].Next!.Number} « {before[j - 1].Next!.Rupture} »") == true, $"la question nomme la rupture : {sim.Question}");
            Equal("garder,retirer", string.Join(",", sim.Options.Select(o => o.Value)), "deux réponses, aucune d'avance");
            Equal("Retirer aussi la rupture", sim.Options[1].Label, "T3 (Camille)");
            Equal($"Son titre « {before[j - 1].Next!.Rupture} » ne change pas : vous pourrez le modifier dans le texte des ruptures.", sim.Options[0].Hint, "ligne grise (Camille)");
            True(sim.Effects.Any(e => e.Contains("au référentiel : seuls leurs liens avec l'étape sont archivés")), "acteurs et outils : dit avant");
            Equal(false, plan.Remove(input, apply: true).Applied, "sans réponse, rien n'est écrit");
            Equal(before.Count, Leaves(repo, dict.Id).Count, "le DICT est intact");
            input.Rupture = "garder";
            True(plan.Remove(input, apply: true).Applied, "appliqué");
            var after = Leaves(repo, dict.Id);
            Equal(before.Count - 1, after.Count, "une étape de moins");
            Equal(string.Join(",", before.Where((c, k) => k != j).Select(c => c.Name)), string.Join(",", after.Select(c => c.Name)), $"ordre (retirée : {step.Name}, j={j})");
            Equal(before[j + 1].Id, after[j].Id, "la suivante prend sa place");
            Equal(after[j].Id, after[j - 1].Next?.To, "l'enchaînement est recousu");
            Equal(before[j - 1].Next!.Rupture, after[j - 1].Next?.Rupture, "la rupture est sur le nouvel enchaînement");
            True(repo.Objects[step.Id].Archived, "l'étape est archivée, pas effacée");
            True(shared.All(id => !repo.Objects[id].Archived), "acteurs et outils restent au référentiel");
            True(repo.Relationships.Values.Where(r => r.SourceId == step.Id || r.TargetId == step.Id).All(r => r.Archived), "tous ses liens sont archivés");
            True(repo.Journal.Any(e => e.Action == "Étape retirée (vue en couloirs)" && e.TargetId == step.Id), "le journal le dit");
        });

        Test("plan, E3 : enchaînement recousu, donnée orpheline dite, deux ruptures (l'une gardée), première étape, étape partagée gardée ailleurs", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            var p = plan.Apply(new PlanInput { NewProcessName = "P", Step = new PlanStepInput { Name = "A", Writes = { "Demande" } } }).ProcessId!;
            plan.Apply(new PlanInput { ProcessId = p, Step = new PlanStepInput { Name = "B", Roles = { "Agent" }, Reads = { "Demande" }, Writes = { "Brouillon", "Avis" } } });
            plan.Apply(new PlanInput { ProcessId = p, Step = new PlanStepInput { Name = "C", Reads = { "Avis" } } });
            plan.Apply(new PlanInput { ProcessId = p, Step = new PlanStepInput { Name = "D" } });
            string Names() => string.Join(",", Leaves(repo, p).Select(c => c.Name));
            string Id(string name) => Leaves(repo, p).Single(c => c.Name == name).Id;
            Relationship Seq(string a, string b) => repo.ActiveRelationships.Single(r => r.SourceId == Id(a) && r.TargetId == Id(b) && repo.Metamodel.RelType(r.TypeKey)!.Roles.Contains(Roles.Sequence));
            void Cut(Relationship r, string title) => r.Properties.Add(new PropertyValue { Key = StepGrid.RuptureProperty, Value = title });

            // Sans rupture : recousu sans question ; la donnée que seule B écrivait est dite, les autres non.
            var b = Id("B");
            var sim = plan.Remove(new RemovalInput { ProcessId = p, StepId = b }, apply: false);
            Equal(null, sim.Question, "pas de question");
            True(sim.Effects.Contains("l'enchaînement 1 → 3 sera créé, pour que le processus reste continu"), "recousu, dit avant");
            True(sim.Effects.Contains("« Brouillon » n'est plus lu ni écrit par aucune étape de ce processus ; la donnée reste au référentiel"), "donnée orpheline");
            True(!sim.Effects.Any(e => e.StartsWith("« Avis » n'est plus") || e.StartsWith("« Demande » n'est plus")), "les données encore employées ne le sont pas");
            True(plan.Remove(new RemovalInput { ProcessId = p, StepId = b }, apply: true).Applied, "appliqué");
            Equal("A,C,D", Names(), "B retirée");
            True(repo.ActiveObjects.Any(o => o.Name == "Brouillon") && repo.ActiveObjects.Any(o => o.Name == "Agent"), "objets partagés gardés");
            Seq("A", "C");

            // Deux ruptures sur les passages de C : le nouvel enchaînement n'en porte qu'une ; la gardée garde sa relation.
            Cut(Seq("A", "C"), "Avant C");
            var outC = Seq("C", "D");
            Cut(outC, "Après C");
            sim = plan.Remove(new RemovalInput { ProcessId = p, StepId = Id("C") }, apply: false);
            Equal("entree,sortie,retirer", string.Join(",", sim.Options.Select(o => o.Value)), "trois réponses");
            True(sim.Question!.Contains("n°1 « Avant C »") && sim.Question.Contains("n°2 « Après C »"), sim.Question);
            Equal(false, plan.Remove(new RemovalInput { ProcessId = p, StepId = Id("C"), Rupture = "garder" }, apply: true).Applied, "une réponse hors de la question est refusée");
            True(plan.Remove(new RemovalInput { ProcessId = p, StepId = Id("C"), Rupture = "sortie" }, apply: true).Applied, "appliqué");
            Equal("A,D", Names(), "C retirée");
            Equal(outC.Id, Seq("A", "D").Id, "la relation de la rupture gardée est celle qui mène à D");
            Equal("Après C", Leaves(repo, p)[0].Next?.Rupture, "la rupture gardée");

            // Première étape : rien à recoudre ; sa rupture est retirée, et c'est dit, sans question.
            sim = plan.Remove(new RemovalInput { ProcessId = p, StepId = Id("A") }, apply: false);
            Equal(null, sim.Question, "pas de question : aucun enchaînement pour la recevoir");
            True(sim.Effects.Any(e => e.StartsWith("la rupture n°1 « Après C » est retirée")), "dit avant");
            True(!sim.Effects.Any(e => e.StartsWith("l'enchaînement")), "rien de créé");
            True(plan.Remove(new RemovalInput { ProcessId = p, StepId = Id("A") }, apply: true).Applied, "appliqué");
            Equal("D", Names(), "A retirée");
            Equal(null, Leaves(repo, p)[0].Next, "aucun passage");

            // Étape partagée : elle sert aussi à Q ; retirée de P, elle reste dans Q avec ses liens.
            var q = plan.Apply(new PlanInput { NewProcessName = "Q", Step = new PlanStepInput { Name = "E" } }).ProcessId!;
            plan.Apply(new PlanInput { ProcessId = p, Step = new PlanStepInput { Name = "F", Roles = { "Agent" } } });
            var f = Id("F");
            var composition = repo.ActiveRelationships.First(r => r.TargetId == f && repo.Metamodel.RelType(r.TypeKey)!.Roles.Contains(Roles.Decomposition));
            repo.Relationships["comp-q"] = new Relationship { Id = "comp-q", TypeKey = composition.TypeKey, SourceId = q, TargetId = f };
            sim = plan.Remove(new RemovalInput { ProcessId = p, StepId = f }, apply: false);
            True(sim.Shared && sim.Effects.Any(e => e.StartsWith("l'étape sert aussi à « Q »")), "dit avant");
            True(plan.Remove(new RemovalInput { ProcessId = p, StepId = f }, apply: true).Applied, "appliqué");
            Equal("D", Names(), "F retirée de P");
            Equal(false, repo.Objects[f].Archived, "F n'est pas archivée");
            True(Leaves(repo, q).Any(c => c.Id == f && c.Layers[StepGrid.Who].Any(w => w.Name == "Agent")), "F reste dans Q, avec son acteur");

            Equal("Étape introuvable dans ce processus.", plan.Remove(new RemovalInput { ProcessId = p, StepId = f }, apply: false).Problems.Single(), "hors du processus");

            // Revue de Colbert : un enchaînement direct existant reçoit la rupture gardée en remplaçant ses propriétés rupture*, sans double.
            plan.Apply(new PlanInput { ProcessId = p, Step = new PlanStepInput { Name = "G" } });
            plan.Apply(new PlanInput { ProcessId = p, Step = new PlanStepInput { Name = "H" } });
            var direct = Link(repo, Seq("D", "G").TypeKey, Id("D"), Id("H"));
            direct.Properties.Add(new PropertyValue { Key = StepGrid.RuptureReasonProperty, Value = "ancienne raison" });
            direct.Properties.Add(new PropertyValue { Key = StepGrid.RuptureProperty + ".vers", Value = "ancienne cible" });
            var kept = Seq("D", "G");
            Cut(kept, "Avant G");
            kept.Properties.Add(new PropertyValue { Key = StepGrid.RuptureReasonProperty, Value = "raison gardée" });
            True(plan.Remove(new RemovalInput { ProcessId = p, StepId = Id("G"), Rupture = "garder" }, apply: true).Applied, "G retirée");
            Equal("Avant G|raison gardée", string.Join("|", direct.Properties.Select(x => x.Value)), "remplacée, une seule raison ; la rupture.vers que la gardée ne porte pas est partie");
        });

        Test("plan, E4 : nom proche ; une lettre sous 8 caractères, deux au-delà, ou l'ancien nom suivi de mots ; casse ignorée", () =>
        {
            True(CreationPlan.Near("Gestion des dossiers", "Gestion des dossiers DICT"), "mots ajoutés");
            True(CreationPlan.Near("Gestionnaire", "Gestionaire"), "une lettre de moins");
            True(CreationPlan.Near("Gestion des dossiers", "gestion des dosiers"), "casse et une lettre");
            True(CreationPlan.Near("Avis", "Avs"), "une lettre sous 8");
            True(!CreationPlan.Near("Alarme", "Salarié"), "deux lettres sous 8 : pas proche");
            True(!CreationPlan.Near("Gestion des dossiers", "Gestion des courriers"), "trois lettres et plus : pas proche");
            True(!CreationPlan.Near("Avis", "avis"), "même nom : reconnu, pas proche");
            True(!CreationPlan.Near("Dossier DICT", "Dossier"), "mots retirés : pas proche (un nom plus court est un autre objet)");
        });

        Test("plan, E4 : sur le DICT, un outil tapé proche de l'actuel pose la question ; « remplacer » crée une application pour cette étape, « renommer » renomme partout", () =>
        {
            Repository Fresh()
            {
                var r = new Repository();
                using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, r);
                return r;
            }
            var repo = Fresh();
            var dict = repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux");
            var plan = new CreationPlan(repo, "banc");
            // A2 action 6 : le suivi des usages est porté par ObjectUsages, responsabilité extraite de CreationPlan.
            (List<string> Steps, List<string> Processes) Uses(string id, string? except = null) => new ObjectUsages(repo).Uses(id, except);
            // Une étape dont l'outil sert aussi à d'autres étapes.
            var leaf = Leaves(repo, dict.Id).First(c => Prefill(c).Tools.Count == 1 && Leaves(repo, dict.Id).Count(o => Prefill(o).Tools.SequenceEqual(Prefill(c).Tools)) > 2);
            var tool = Prefill(leaf).Tools[0];
            var toolId = Known(leaf, "outil").Single();
            var others = Uses(toolId, leaf.Id);
            var typed = tool + " DICT";
            PlanInput Input(Repository r, StepColumn c) { var s = Prefill(c); s.Tools = new() { typed }; return new PlanInput { ProcessId = dict.Id, Step = s }; }
            var input = Input(repo, leaf);
            var sim = plan.Simulate(input);
            var q = sim.Lines.Single(l => l.Field == "renommage");
            Equal(PlanStates.Choose, q.State, "la question, sans réponse d'avance");
            Equal(typed, q.Typed, "la valeur tapée");
            Equal(toolId, q.Candidates.Single().Id, "l'outil actuel");
            True(q.Candidates.Single().Where!.StartsWith($"sert aussi à {others.Steps.Count} autres étapes dans {others.Processes.Count} processus"), q.Candidates.Single().Where!);
            Equal(false, plan.Apply(input).Applied, "sans réponse, rien n'est écrit");

            // Remplacer pour cette étape : une application nouvelle ; l'ancienne reste pour les autres étapes.
            input.Choices[q.Key] = PlanStates.Replace;
            True(plan.Apply(input).Applied, "remplacé");
            var after = Leaves(repo, dict.Id).Single(c => c.Id == leaf.Id);
            Equal(typed, Prefill(after).Tools.Single(), "cette étape a l'outil nouveau");
            Equal(tool, repo.Objects[toolId].Name, "l'ancien garde son nom");
            Equal(others.Steps.Count, Uses(toolId).Steps.Count, "et ses autres étapes");

            // Renommer partout, sur un référentiel neuf : même objet, nouveau nom, ancien nom en autre nom, partout.
            repo = Fresh();
            plan = new CreationPlan(repo, "banc");
            leaf = Leaves(repo, dict.Id).Single(c => c.Id == leaf.Id);
            input = Input(repo, leaf);
            input.Choices[plan.Simulate(input).Lines.Single(l => l.Field == "renommage").Key] = toolId;
            var objects = repo.Objects.Count;
            True(plan.Apply(input).Applied, "renommé");
            Equal(objects, repo.Objects.Count, "aucun objet créé");
            Equal(typed, repo.Objects[toolId].Name, "renommé");
            True(repo.Objects[toolId].Get(CreationPlan.AliasProperty)!.Split(';').Contains(tool), "l'ancien nom devient un autre nom");
            Equal(others.Steps.Count + 1, Uses(toolId).Steps.Count, "toutes ses étapes le gardent");
            True(repo.Journal.Any(j => j.Action == "Objet renommé (vue en couloirs)" && j.TargetId == toolId), "journal");
            // L'ancien nom reconnaît l'objet renommé (autre nom).
            var back = Prefill(Leaves(repo, dict.Id).Single(c => c.Id == leaf.Id));
            back.Tools = new() { tool };
            Equal("autre-nom", plan.Simulate(new PlanInput { ProcessId = dict.Id, Step = back }).Lines.Single(l => l.Field == "outil").By, "reconnu par son autre nom");
        });

        Test("plan, E4 : renommer partout depuis le menu ; étapes et processus dits avant ; nom vide, inchangé ou homonyme refusé", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            var p = plan.Apply(new PlanInput { NewProcessName = "P", Step = new PlanStepInput { Name = "A", Tool = "GESTDEM" } }).ProcessId!;
            plan.Apply(new PlanInput { ProcessId = p, Step = new PlanStepInput { Name = "B", Tool = "GESTDEM" } });
            var q = plan.Apply(new PlanInput { NewProcessName = "Q", Step = new PlanStepInput { Name = "C", Tool = "GESTDEM" } }).ProcessId!;
            plan.Apply(new PlanInput { ProcessId = q, Step = new PlanStepInput { Name = "D", Tool = "GED" } });
            var app = repo.ActiveObjects.Single(o => o.Name == "GESTDEM");
            var sim = plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "GESTDEM 2" }, apply: false);
            Equal("3 étapes ; P, Q", $"{sim.Steps} étapes ; {string.Join(", ", sim.Processes)}", "dit avant");
            Equal("GESTDEM", app.Name, "la simulation n'écrit rien");
            Equal("Tapez le nouveau nom.", plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = " " }, false).Problems.Single(), "vide");
            Equal("C'est déjà son nom.", plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "GESTDEM" }, false).Problems.Single(), "inchangé");
            Equal("Un autre outil s'appelle déjà « ged » : choisissez un autre nom.", plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "ged" }, true).Problems.Single(), "homonyme refusé, dit avec le mot de la ligne");
            True(plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "GESTDEM 2" }, true).Applied, "renommé");
            Equal("GESTDEM 2", app.Name, "nouveau nom");
            Equal("GESTDEM", app.Get(CreationPlan.AliasProperty), "ancien nom en autre nom");
            True(plan.RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "GESTDEM" }, true).Applied, "retour à l'ancien nom");
            Equal("GESTDEM 2", app.Get(CreationPlan.AliasProperty), "l'autre nom ne double pas le nom");
        });

        Test("plan, M6 : renommer ou modifier dans la vue un objet validé le renvoie à « Proposé » si l'auteur n'est pas valideur, comme la fiche", () =>
        {
            var repo = new Repository();
            var seed = new CreationPlan(repo, "banc");
            var p = seed.Apply(new PlanInput { NewProcessName = "P", Step = new PlanStepInput { Name = "A", Tool = "GESTDEM" } });
            var app = repo.ActiveObjects.Single(o => o.Name == "GESTDEM");
            var step = repo.Objects[p.StepId!];
            void Validate(ArchObject o) { o.ValidationStatus = Validation.Validated; (o.ValidatedBy, o.ValidatedAt) = ("valideur", DateTime.UtcNow); }

            Validate(app);
            True(new CreationPlan(repo, "valideur", validator: true).RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "GESTDEM 2" }, true).Applied, "renommé par un valideur");
            Equal(Validation.Validated, app.ValidationStatus, "valideur : reste validé");

            True(new CreationPlan(repo, "contrib").RenameEverywhere(new RenameInput { ObjectId = app.Id, Name = "GESTDEM 3" }, true).Applied, "renommé par un contributeur");
            Equal(Validation.Proposed, app.ValidationStatus, "contributeur : repasse à « Proposé »");
            Equal("contrib", app.ProposedBy, "proposé par l'auteur");
            Equal<string?>(null, app.ValidatedBy, "validé par effacé");
            True(repo.Journal.Last(j => j.TargetId == app.Id).Detail!.EndsWith("repassé à l'état proposé"), "le journal le dit");

            // Une étape validée modifiée dans la vue suit la même règle.
            Validate(step);
            var input = new PlanInput { ProcessId = p.ProcessId, Step = new PlanStepInput { StepId = step.Id, Name = "A bis", Tools = new() { "GESTDEM 3" } } };
            True(new CreationPlan(repo, "contrib").Apply(input).Applied, "étape modifiée");
            Equal(Validation.Proposed, step.ValidationStatus, "étape : repasse à « Proposé »");
        });

        Test("plan, E5 : coller trois étapes entre la pré-analyse et le contrôle du DICT ; la rupture du passage attend sa réponse, puis suit la dernière ou reste devant la première", () =>
        {
            Repository Fresh()
            {
                var r = new Repository();
                using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, r);
                return r;
            }
            const string list = "- Pré-qualifier le dossier\n\n2. Compléter l'emprise\nRelancer le demandeur\n";
            foreach (var goes in new[] { "apres", "avant" })
            {
                var repo = Fresh();
                var dict = repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux");
                var plan = new CreationPlan(repo, "banc");
                var before = Leaves(repo, dict.Id);
                var at = new PlanStepInput { Phase = "Réception & intégration", AfterStepId = before[3].Id };
                var input = new PlanInput { ProcessId = dict.Id, Step = at };
                var (sim, read) = plan.InsertList(input, list, apply: false);
                Equal(3, read.StepCount, "trois étapes lues, puces et numéros ôtés");
                Equal("rupture", sim.Lines.Single(l => l.State == PlanStates.Choose).Field, "la rupture du passage est à placer");
                Equal(false, plan.InsertList(input, list, apply: true).Plan.Applied, "sans réponse, rien n'est écrit");
                Equal(13, Leaves(repo, dict.Id).Count, "toujours 13 étapes");

                at.RuptureGoes = goes;
                True(plan.InsertList(input, list, apply: true).Plan.Applied, $"collé ({goes})");
                var after = Leaves(repo, dict.Id);
                Equal(16, after.Count, "16 étapes");
                Equal("Pré-analyse automatique|Pré-qualifier le dossier|Compléter l'emprise|Relancer le demandeur|Contrôle administratif",
                    string.Join("|", after.Skip(3).Take(5).Select(c => c.Name)), "à leur place, dans l'ordre collé");
                Equal(7, new StepGrid(repo).Process(dict.Id)!.Columns[0].Steps.Count, "dans la phase 1");
                for (var i = 3; i < 7; i++) Equal(after[i + 1].Id, after[i].Next?.To, $"enchaîné {i + 1} → {i + 2}");
                var cut = Enumerable.Range(3, 4).Where(i => after[i].Next?.Rupture is not null).ToList();
                Equal(goes == "apres" ? 6 : 3, cut.Single(), "une seule rupture, à sa place");
                Equal("Intégration → dossier", after[cut.Single()].Next!.Rupture, "son titre ne change pas");
            }
        });

        Test("plan, E5 : une liste à phases, vide, ou hors processus est refusée, et rien n'est écrit", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            var p = plan.Apply(new PlanInput { NewProcessName = "P", Step = new PlanStepInput { Name = "A" } }).ProcessId!;
            var count = repo.Objects.Count;
            var at = new PlanStepInput { AfterStepId = "debut" };
            True(plan.InsertList(new PlanInput { ProcessId = p, Step = at }, "# Phase\nB", true).Plan.Problems.Single().StartsWith("Ici, collez seulement des étapes"), "phase refusée");
            Equal("La liste n'a pas d'étape.", plan.InsertList(new PlanInput { ProcessId = p, Step = at }, " \n- \n", true).Plan.Problems.Single(), "liste vide");
            True(!plan.InsertList(new PlanInput { ProcessId = "inconnu", Step = at }, "B", true).Plan.Applied, "processus inconnu");
            Equal(count, repo.Objects.Count, "rien n'est écrit");
            True(plan.InsertList(new PlanInput { ProcessId = p, Step = at }, "B\nC", true).Plan.Applied, "en tête");
            Equal("B|C|A", string.Join("|", Leaves(repo, p).Select(c => c.Name)), "B et C devant A");
        });

        Test("plan, M10 : une ligne en retrait est une tâche de l'étape au-dessus ; tabulation, deux espaces, puces et numéros absorbés ; puces de Word en texte brut", () =>
        {
            // L'exemple de Camille (§14.1).
            var l = CreationPlan.ReadList("# Réception\nRecevoir la demande\n    Vérifier la complétude du dossier\n    Horodater la demande\n- Contrôler les pièces\n    - Contrôle de présence des pièces\n# Instruction\n1. Instruire le dossier\n");
            string Show(CreationPlan.PastedList x) => string.Join(" / ", x.Phases.Select(p => $"{p.Phase}:" + string.Join("|", p.Steps.Select(s => s.Name + (s.Tasks.Count > 0 ? "[" + string.Join(";", s.Tasks) + "]" : "")))));
            Equal("Réception:Recevoir la demande[Vérifier la complétude du dossier;Horodater la demande]|Contrôler les pièces[Contrôle de présence des pièces] / Instruction:Instruire le dossier", Show(l), "étapes et tâches");
            Equal("3 étapes, 3 tâches", $"{l.StepCount} étapes, {l.TaskCount} tâches", "comptes");
            Equal(0, l.Problems.Count, "sans problème");
            // Tabulation, espaces insécables, « a. », « ◦ », « • » ; une seule espace n'est pas un retrait.
            Equal("A[t1;t2;t3;t4]|B", Show(CreationPlan.ReadList("A\n\tt1\n\u00a0\u00a0a. t2\n  ◦ t3\n\t• t4\n B")).TrimStart(':'), "retraits et puces");
            // Word, texte brut : « · » puis tabulation au niveau 1, « o » au niveau 2, « § » au niveau 3.
            Equal("Recevoir[Vérifier;Horodater;Archiver]|Instruire", Show(CreationPlan.ReadList("·\tRecevoir\no\tVérifier\no\tHorodater\n§\tArchiver\n·\tInstruire")).TrimStart(':'), "puces de Word");
            Equal("o organiser la tournée", CreationPlan.ReadList("o organiser la tournée\nB").Phases[0].Steps[0].Name, "« o » suivi d'une seule espace : un mot, pas une puce, rien n'est ôté");
            // Une tâche sans étape au-dessus : la ligne et le remède.
            Equal("Ligne 2, « Vérifier la complétude » est en retrait, mais aucune étape ne la précède. Ôtez le retrait, ou ajoutez l'étape au-dessus.",
                CreationPlan.ReadList("# Réception\n    Vérifier la complétude\nRecevoir").Problems.Single(), "tâche orpheline");
        });

        Test("plan, M10 : les tâches collées vont dans les tâches de l'étape, au collage d'un processus nouveau comme dans la vue", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            var (made, _) = plan.PasteList(new PlanInput { NewProcessName = "P" }, "Recevoir\n\tVérifier\n\tHorodater\nInstruire", apply: true);
            True(made.Applied, "créé");
            Equal("Recevoir:Vérifier,Horodater|Instruire:", string.Join("|", Leaves(repo, made.ProcessId!).Select(c => $"{c.Name}:{string.Join(",", c.Tasks ?? new())}")), "tâches de l'étape");
            var at = new PlanStepInput { AfterStepId = Leaves(repo, made.ProcessId!)[0].Id };
            True(plan.InsertList(new PlanInput { ProcessId = made.ProcessId, Step = at }, "Contrôler\n  - Contrôle de présence des pièces\nQualifier", true).Plan.Applied, "collé dans la vue");
            Equal("Recevoir|Contrôler:Contrôle de présence des pièces|Qualifier|Instruire", string.Join("|", Leaves(repo, made.ProcessId!).Select(c => c.Name + ((c.Tasks?.Count ?? 0) > 0 && c.Name == "Contrôler" ? ":" + string.Join(",", c.Tasks!) : ""))), "à sa place, avec sa tâche");
        });

        Test("plan, W3 : dans un processus encore vide, une liste à phases se colle comme à la création ; dans un processus qui a des étapes, refusée", () =>
        {
            var repo = new Repository();
            var plan = new CreationPlan(repo, "banc");
            var p = plan.Apply(new PlanInput { NewProcessName = "Vide" }).ProcessId!;
            var (r, _) = plan.InsertList(new PlanInput { ProcessId = p, Step = new PlanStepInput() }, "# Réception\nRecevoir\n\tHorodater\n# Instruction\nInstruire\nDécider", apply: true);
            True(r.Applied, string.Join(" ; ", r.Problems));
            var grid = new StepGrid(repo).Process(p)!;
            Equal("Réception:Recevoir / Instruction:Instruire,Décider", string.Join(" / ", grid.Columns.Select(c => $"{c.Name}:{string.Join(",", c.Steps.Select(s => s.Name))}")), "phases et étapes");
            True(plan.InsertList(new PlanInput { ProcessId = p, Step = new PlanStepInput { AfterStepId = "debut", Phase = "Réception" } }, "# Autre\nX", true).Plan.Problems.Single().Contains("processus encore vide"), "refusé quand il a des étapes");
        });

        Test("API plan, revue E5 de Colbert : une étape refusée au milieu d'un collage rend 422 et dit laquelle", () =>
        {
            var result = AeTool.Api.Endpoints.PlanEndpoints.Refusable(() => throw new CreationPlan.PasteRefusedException("« Décider » refusé : Nommez l'étape. Rien n'a été collé."));
            Equal(422, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)result).StatusCode, "422");
            True(System.Text.Json.JsonSerializer.Serialize(((Microsoft.AspNetCore.Http.IValueHttpResult)result).Value, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Contains("« Décider » refusé"), "le message dit laquelle");
            Equal(200, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)AeTool.Api.Endpoints.PlanEndpoints.Refusable(() => Microsoft.AspNetCore.Http.Results.Ok())).StatusCode, "sinon, la réponse passe");
        });

        Test("plan, W2 : au « + » entre la phase 1 et la phase 2 du DICT, l'étape va dans la phase choisie, à cette place", () =>
        {
            foreach (var (phase, index) in new[] { ("Réception & intégration", 0), ("Traitement & planification", 1) })
            {
                var repo = new Repository();
                using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
                var dict = repo.ActiveObjects.Single(o => o.Name == "Traitement d'une déclaration de travaux");
                var at = new PlanStepInput { Phase = phase, AfterStepId = Leaves(repo, dict.Id)[3].Id, RuptureGoes = "avant" };
                True(new CreationPlan(repo, "banc").InsertList(new PlanInput { ProcessId = dict.Id, Step = at }, "Pré-qualifier\nQualifier", true).Plan.Applied, phase);
                var cols = new StepGrid(repo).Process(dict.Id)!.Columns;
                Equal("Pré-analyse automatique|Pré-qualifier|Qualifier|Contrôle administratif", string.Join("|", Leaves(repo, dict.Id).Skip(3).Take(4).Select(c => c.Name)), $"{phase} : à sa place");
                True(cols[index].Steps.Any(c => c.Name == "Pré-qualifier") && cols[index].Steps.Any(c => c.Name == "Qualifier"), $"dans la phase « {phase} »");
                Equal(index == 0 ? "Pré-analyse automatique" : "Pré-qualifier", index == 0 ? cols[0].Steps[3].Name : cols[1].Steps[0].Name, index == 0 ? "phase 1 : à la suite" : "phase 2 : en tête");
            }
        });
    }
}
