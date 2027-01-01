using AeTool.Application.Projects;
using AeTool.Application.Sources;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>031a : le modèle de la vue projet. Rôles déduits, jalons, relation vers relation, périmètre, points d'attention.</summary>
public static class ProjectPageTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    public static void Run()
    {
        Console.WriteLine("Vue projet (031a)");
        Test("A2 : les impacts et la notation se qualifient sans HTTP, sans mutation après refus", () =>
        {
            var repo = Imported(out _, Fixtures.Model(withLegacy: true));
            repo.Objects["id-proj"] = new ArchObject { Id = "id-proj", TypeKey = "projet", Name = "Migration" };
            var before = repo.Journal.Count;
            var count = repo.Impacts.Count;
            var rejected = PlanningCommands.Qualify(repo, "id-proj", "id-srv", "inconnue", null, "alice");
            True(rejected.Error != null && rejected.Value is null, "nature refusée");
            Equal(count, repo.Impacts.Count, "aucun impact créé");
            var invalid = new Assessment { Cm = 5 };
            True(PlanningCommands.Rate(repo, "id-srv", invalid, "alice").Error != null, "criticité refusée");
            invalid.Cm = 3;
            invalid.Evidences = [new Evidence { Value = "0,5" }, new Evidence { Value = "2" }];
            True(PlanningCommands.Rate(repo, "id-srv", invalid, "alice").Error != null, "preuve refusée");
            Equal("0,5", invalid.Evidences[0].Value, "aucune normalisation partielle");
            Equal(before, repo.Journal.Count, "aucun journal après refus");
            var result = PlanningCommands.Qualify(repo, "id-proj", "id-srv", "Évolution", "Migration", "alice");
            Equal("Évolution", result.Value!.Nature, "qualification");
            Equal(before + 1, repo.Journal.Count, "une seule trace");
            PlanningCommands.Qualify(repo, "id-proj", "id-srv", "Évolution", "Migration", "alice");
            Equal(before + 1, repo.Journal.Count, "aucune trace en double");
            invalid.Evidences.RemoveAt(1);
            True(PlanningCommands.Rate(repo, "id-srv", invalid, "alice").Value != null, "notation acceptée");
            Equal("0.5", invalid.Evidences[0].Value, "décimale normalisée");
        });
        Test("Vision projet : liens visibles dans les deux sens, sans doublons ni objets archivés", () =>
        {
            var repo = new Repository();
            repo.Objects["P"] = new ArchObject { Id = "P", TypeKey = "projet" };
            repo.Objects["G"] = new ArchObject { Id = "G", TypeKey = "objectif", Name = "Délai" };
            repo.Objects["S"] = new ArchObject { Id = "S", TypeKey = "partie-prenante" };
            repo.Objects["X"] = new ArchObject { Id = "X", TypeKey = "objectif", Archived = true };
            foreach (var id in new[] { "G", "X", "hors-vue" })
                repo.Relationships[id] = new Relationship { Id = id, SourceId = "P", TargetId = id };
            repo.Relationships["retour"] = new Relationship { Id = "retour", SourceId = "G", TargetId = "P" };
            repo.Relationships["entrant"] = new Relationship { Id = "entrant", SourceId = "S", TargetId = "P" };
            var links = AeTool.Application.Projects.ProjectVision.Read(repo, "P");
            Equal(2, links.Count, "visibles");
            Equal("Goal", links.Single(x => x.Id == "G").Concept, "objectif");
            repo.Relationships["entrant"].Archived = true;
            Equal(1, AeTool.Application.Projects.ProjectVision.Read(repo, "P").Count, "lien archivé");
        });

        Test("CSV-2 : décision et journal sans HTTP ni disque", () =>
        {
            var repo = new Repository();
            var profile = SourceProfile.FileTemplate();
            profile.Key = "cmdb";
            profile.Connection["secret"] = "secret-fictif";
            var revision = Guid.NewGuid();
            var obj = new ArchObject { Id = "A", Name = "Cellule fictive" };
            repo.Objects[obj.Id] = obj;
            var selection = new ExportRequest(["A"], null, "selection", ["@name"]);
            var token = CmdbExport.Prepare(repo, profile, selection, revision).Token;
            var request = selection with { Token = token };
            DownloadCmdbCsv.Result Run(ExportRequest input) =>
                DownloadCmdbCsv.Execute(repo, profile, revision, input, "alice");

            True(Run(selection) is DownloadCmdbCsv.Expired, "sans jeton");
            True(DownloadCmdbCsv.Execute(repo, profile, Guid.NewGuid(), request, "alice") is DownloadCmdbCsv.Expired, "profil remplacé");
            obj.Name = "Autre cellule";
            True(Run(request) is DownloadCmdbCsv.Expired, "cellule modifiée");
            obj.Name = "Cellule fictive";
            repo.Objects["P"] = new ArchObject { Id = "P", TypeKey = "projet", Name = "Projet vide" };
            var empty = new ExportRequest([], "P", "current", ["@name"]);
            True(Run(empty) is DownloadCmdbCsv.Expired, "péremption prioritaire");
            True(Run(empty with { Token = CmdbExport.Prepare(repo, profile, empty, revision).Token })
                is DownloadCmdbCsv.Empty, "projet vide");
            Equal(0, repo.Journal.Count, "aucun succès après refus");

            var file = (DownloadCmdbCsv.Accepted)Run(request);
            Equal($"\uFEFF\"Nom\"{Environment.NewLine}\"Cellule fictive\"{Environment.NewLine}",
                System.Text.Encoding.UTF8.GetString(file.Bytes), "CSV limité à la colonne choisie, avec BOM");
            var entry = repo.Journal.Single();
            Equal("alice", entry.User);
            Equal("Export CSV CMDB", entry.Action);
            True(entry.Detail != null && entry.Detail.Contains(token) && !entry.Detail.Contains(obj.Name)
                && !entry.Detail.Contains("secret-fictif"), "trace limitée aux métadonnées");
        });

        Test("S4 CSV : contrôler la ligne 21 même hors aperçu, sans bloquer les autres colonnes", () =>
        {
            var repo = new Repository();
            var profile = SourceProfile.FileTemplate();
            profile.Mapping.Fields = [new() { SourceField = "usage", PropertyKey = "usage" }];
            for (var i = 1; i <= 21; i++)
            {
                var id = $"id-{i:D2}";
                repo.Objects[id] = new ArchObject { Id = id, Name = id };
            }
            repo.Objects["id-21"].Properties = [new() { Key = "usage", Value = "A" }, new() { Key = "usage", Value = "B" }];
            var request = new ExportRequest(repo.Objects.Keys.ToArray(), null, "selection", ["property:usage"]);
            try { CmdbExport.Prepare(repo, profile, request); throw new Exception("valeur choisie silencieusement"); }
            catch (ArgumentException e) { True(e.Message.Contains("plusieurs valeurs"), e.Message); }
            var batch = CmdbExport.Prepare(repo, profile, request with { Columns = ["@name"] });
            Equal(21, batch.Rows.Count);
            True(batch.Rows.All(row => row.Length == 1 && row[0].StartsWith("id-")), "seul le nom");
        });

        var dir = ExampleDatasetTests.Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable)"); return; }

        Test("Export CMDB Hydréane : écarts cumulés à J2, hors relations, sans modifier l’existant", () =>
        {
            var repo = Itsm(dir);
            var profile = SourceProfile.FileTemplate();
            var delta = CmdbExport.Prepare(repo, profile, new ExportRequest([], Project, "delta", ["@change", "@name"], S3, J2));
            Equal(2, delta.Rows.Count, "deux objets");
            True(delta.Rows.Any(r => r[0] == ProjectionMarks.Added && r[1] == "VPN site à site"), "ajout de J1");
            True(delta.Rows.Any(r => r[0] == ProjectionMarks.Modified), "modification");
            var current = CmdbExport.Prepare(repo, profile, new ExportRequest([], Project, "current", ["@name"]));
            var target = CmdbExport.Prepare(repo, profile, new ExportRequest([], Project, "target", ["@name"], S3, J2));
            True(current.Rows.All(r => r[0] != "VPN site à site") && target.Rows.Any(r => r[0] == "VPN site à site"), "VPN uniquement en cible");
        });

        Test("rôles déduits : S2 retenu provisoire jusqu'à J2 (la première étape de S3), S3 retenu cible, S1 écarté sans rôle", () =>
        {
            var repo = Itsm(dir);
            var s2 = ScenarioRoles.Of(repo, repo.Scenarios[S2])!;
            Equal(ScenarioRole.Provisional, s2.Kind, "S2");
            Equal(S3, s2.UntilScenarioId, "S2 jusqu'à S3");
            Equal(J2, s2.UntilStepId, "jusqu'à J2");
            Equal(ScenarioRole.Target, ScenarioRoles.Of(repo, repo.Scenarios[S3])!.Kind, "S3");
            Equal(null, ScenarioRoles.Of(repo, repo.Scenarios[S1]), "S1 écarté");
            var page = ProjectPage.Build(repo, Project, Today)!;
            True(page.Project.Retained.StartsWith("Retenu : S2 · ") && page.Project.Retained.Contains("jusqu'à « J2 · ") && page.Project.Retained.Contains("puis S3 · "), page.Project.Retained);
            True(page.Scenarios.Single(x => x.Id == S1).Motif!.Contains("refusé par la sécurité"), "le motif de S1");
        });

        Test("arbitrage du 12/12 : la cible se dit « cible déduite, à confirmer », dans l'en-tête et le verdict", () =>
        {
            var page = ProjectPage.Build(Itsm(dir), Project, Today)!;
            True(page.Project.Retained.Contains($"S3 · ") && page.Project.Retained.EndsWith($"({ProjectPage.DeducedTarget})"), page.Project.Retained);
            Equal("retenu, cible déduite, à confirmer", page.Scenarios.Single(x => x.Id == S3).Verdict, "S3");
            Equal("retenu provisoire", page.Scenarios.Single(x => x.Id == S2).Verdict, "S2");
            Equal("écarté", page.Scenarios.Single(x => x.Id == S1).Verdict, "S1");
        });

        Test("jalon `After` : J2 prend la date de la fin de la migration ; une date avant un jalon antérieur est signalée, sans recalage", () =>
        {
            var repo = Itsm(dir);
            var j2 = repo.Scenarios[S3].Steps.Single();
            var (date, label) = Milestones.DateOf(repo, j2);
            Equal(new DateOnly(2027, 9, 30), date, "date lue sur l'autre projet");
            True(label!.Contains("« Fin de la migration »") && label.Contains("2025-Migration de la messagerie"), label);
            Equal(0, Milestones.DateIssues(repo, repo.Scenarios[S3]).Count, "J2 après J1 : rien");
            repo.Scenarios["scn-migration-messagerie"].Steps[0].Date = new DateOnly(2027, 1, 15);
            var issues = Milestones.DateIssues(repo, repo.Scenarios[S3]);
            True(issues.Count == 1 && issues[0].Code == "jalon-avant-anterieur" && issues[0].StepId == J2, string.Join(" ; ", issues.Select(i => i.Message)));
            Equal(new DateOnly(2027, 1, 15), Milestones.DateOf(repo, j2).Date, "la date n'est pas recalée");
            Equal(new DateOnly(2027, 3, 1), repo.Scenarios[S2].Steps[0].Date, "ni celle de J1");
        });

        Test("relation vers relation : le passage d'un flux ajouté par le VPN se résout dans l'ordre ; dans le mauvais ordre, il est signalé", () =>
        {
            var repo = Itsm(dir);
            var p = Projection.Build(repo, S2, J1);
            var vpn = p.Repo.Relationships["chg-itsm-s2-collab-vpn"];
            True(!vpn.Archived && vpn.SourceId == "chg-itsm-s2-collab" && vpn.TargetId == "env-itsm-vpn", "association flux → VPN");
            True(!p.Repo.Relationships["chg-itsm-s2-collab"].Archived, "le flux qu'elle vise");
            Equal(0, p.Issues.Count, string.Join(" ; ", p.Issues.Select(i => i.Message)));
            // Le passage avant le flux : l'extrémité n'existe pas encore à ce point de l'étape.
            var changes = repo.Scenarios[S2].Steps[0].Changes;
            var link = changes.Single(c => c.Id == "chg-itsm-s2-collab-vpn");
            changes.Remove(link); changes.Insert(0, link);
            var q = Projection.Build(repo, S2, J1);
            True(q.Issues.Any(i => i.ChangeId == "chg-itsm-s2-collab-vpn" && i.Code == "extremite-absente"), "ordre inversé : " + string.Join(" ; ", q.Issues.Select(i => i.Code)));
            True(!q.Repo.Relationships.ContainsKey("chg-itsm-s2-collab-vpn"), "rien n'est créé");
        });

        Test("relation vers relation : la cible retirée à un jalon ultérieur emporte son passage par le VPN", () =>
        {
            var repo = Itsm(dir);
            var p = Projection.Build(repo, S3, J2);
            True(p.Repo.Relationships["chg-itsm-s2-envoi"].Archived, "l'envoi par le relais est retiré à J2");
            True(p.Repo.Relationships["chg-itsm-s2-envoi-vpn"].Archived, "son passage par le VPN aussi");
            Equal(ProjectionMarks.Removed, p.Marks["chg-itsm-s2-envoi-vpn"], "marqué retiré");
            True(!p.Repo.Relationships["chg-itsm-s2-collab-vpn"].Archived, "les autres passages restent");
        });

        Test("copie d'un scénario : une extrémité qui cite un changement suit son nouvel identifiant", () =>
        {
            var repo = Itsm(dir);
            var n = 0;
            var copy = Projection.CloneScenario(repo.Scenarios[S2], prefix => $"{prefix}-copie-{++n}");
            var changes = copy.Steps.SelectMany(x => x.Changes).ToList();
            var flow = changes.Single(c => c.Relation?.Name == "export des collaborateurs et des entités RH");
            var link = changes.Single(c => c.Relation?.SourceId == flow.Id);
            True(link.Relation!.TargetId.StartsWith("env-copie-"), "le VPN copié : " + link.Relation.TargetId);
            repo.Scenarios[copy.Id] = copy;
            Equal(0, Projection.Build(repo, copy.Id, copy.Steps[0].Id).Issues.Count, "la copie se projette sans erreur");
        });

        Test("points d'attention de PRJ-ITSM : la table du §4 de la 031", () =>
        {
            var repo = Itsm(dir);
            var points = Attention.Of(repo, ProjectScope.Build(repo, Project), Today);
            List<string> At(string step, string code) => points.Where(p => p.StepId == step && p.Code == code).Select(p => p.Message).ToList();
            True(At(J1, "A1").SequenceEqual(new[] { "VPN site à site : 4 flux le traversent." }), "A1 J1 : " + string.Join(" | ", At(J1, "A1")));
            True(At(J2, "A1").SequenceEqual(new[] { "VPN site à site : 3 flux le traversent." }), "A1 J2 : " + string.Join(" | ", At(J2, "A1")));
            True(At(J1, "A2").Count == 1 && At(J1, "A2")[0].StartsWith("Supervision informatique → Centre de services IT"), "A2 J1 : " + string.Join(" | ", At(J1, "A2")));
            True(At(J2, "A2").Count == 2 && At(J2, "A2").Any(m => m.StartsWith("Centre de services IT → Messagerie collaborative") && m.Contains("traverse internet")), "A2 J2 : " + string.Join(" | ", At(J2, "A2")));
            Equal(0, points.Count(p => p.Code is "A3" or "A5"), "ni A3 ni A5");
            foreach (var step in new[] { J1, J2 })
            {
                var a4 = At(step, "A4");
                True(a4.Count == 2 && a4.Any(m => m.Contains("export des collaborateurs et des entités RH")) && a4.Any(m => m.StartsWith("Annuaire central → Centre de services IT")), "A4 : " + string.Join(" | ", a4));
            }
            Equal(0, points.Count(p => p.Code == "E1"), "E1 : les données des flux ont leur maître (catalogue) : " + string.Join(" | ", points.Where(p => p.Code == "E1").Select(p => p.Message)));
            True(points.Where(p => p.Code == "E2").All(p => !p.Message.StartsWith("Centre de services IT") && !p.Message.StartsWith("Messagerie collaborative")), "E2 : pas d'application SaaS");
            // 0.23.1 (S3) : la Messagerie collaborative, exposée sans accès privé, est une voisine : pas d'écart.
            Equal(0, points.Count(p => p.Code == "E3"), "E3 : " + string.Join(" | ", points.Where(p => p.Code == "E3").Select(p => p.Message)));
        });

        Test("0.23.1 (S3) : les écarts aux principes ne visent que le touché ; une voisine exposée n'en a pas, la même touchée en a un", () =>
        {
            var repo = Itsm(dir);
            var scope = ProjectScope.Build(repo, Project);
            Equal(0, Attention.Of(repo, scope, Today).Count(p => p.Code is "E2" or "E3"), "voisins sans écart");
            // Le projet modifie la Messagerie collaborative à J1 : elle devient touchée, et son exposition se dit.
            var j1 = repo.Scenarios[S2].Steps.Single(x => x.Id == J1);
            j1.Changes.Add(new TrajectoryChange { Id = "chg-test-msg", Op = ChangeOps.Modify, ElementId = Messagerie,
                Set = new() { new PropertyValue { Key = "vendor.name", Value = "Autre" } } });
            True(Attention.Of(repo, ProjectScope.Build(repo, Project), Today).Any(p => p.Code == "E3" && p.StepId == J1 && p.Message.StartsWith("Messagerie collaborative")), "touchée : E3");
        });

        Test("A2 ne se tait pas sur l'inconnu : une origine vide donne « traversée inconnue », avec le nom de l'application", () =>
        {
            var repo = Itsm(dir);
            var supervision = repo.Objects["id-5a222f5bd47555e8948b13301f127df3"];
            supervision.Properties.RemoveAll(x => x.Key == StepGrid.OriginProperty);
            Equal(null, Zones.Of(supervision), "aucune zone, jamais « notre SI » par défaut");
            var a2 = Attention.Of(repo, ProjectScope.Build(repo, Project), Today).Where(p => p.StepId == J1 && p.Code == "A2").Select(p => p.Message).ToList();
            True(a2.Count == 1 && a2[0].Contains(Attention.UnknownCrossing) && a2[0].Contains("(Supervision informatique)"), string.Join(" | ", a2));
        });

        Test("A2 et P4 lisent la même zone : chaque flux entre deux applications, sans chemin, signalé si et seulement si ses zones diffèrent", () =>
        {
            var repo = Itsm(dir);
            var page = ProjectPage.Build(repo, Project, Today)!;
            foreach (var state in page.States)
            {
                var items = state.Items.ToDictionary(i => i.Id);
                var paths = state.Items.Where(i => i.Kind == "relation" && items.TryGetValue(i.TargetId!, out var t) && t.TypeKey == "chemin").Select(i => i.SourceId).ToHashSet();
                foreach (var f in state.Items.Where(i => i.Kind == "relation" && i.TypeKey == "flux" && i.Mark != ProjectionMarks.Removed))
                {
                    if (!items.TryGetValue(f.SourceId!, out var a) || !items.TryGetValue(f.TargetId!, out var b) || a.Zone is null or Zones.Unknown || b.Zone is null or Zones.Unknown || paths.Contains(f.Id)) continue;
                    var flagged = page.Attention.Any(p => p.StepId == state.StepId && p.Code == "A2" && p.Ids.Contains(f.Id));
                    var differ = a.Zone != b.Zone;
                    Equal(differ, flagged, $"{state.StepName} : {a.Name} ({a.Zone}) → {b.Name} ({b.Zone})");
                }
            }
        });

        Test("projeté puis filtré : les règles voient le SI entier du jalon (le maître d'une donnée hors du périmètre compte)", () =>
        {
            var repo = Itsm(dir);
            var scope = ProjectScope.Build(repo, Project);
            True(!scope.Contains("id-ea805bee6f0752548f7b19d190375e8c"), "l'accès PAIE RH → Dossiers salariés est hors du périmètre");
            Equal(0, Attention.Of(repo, scope, Today).Count(p => p.Code == "E1"), "son maître compte pourtant : aucun E1");
        });

        Test("périmètre : touchés, voisins immédiats ; les objets de S1 nommés seulement ; rien de l'autre projet", () =>
        {
            var repo = Itsm(dir);
            var scope = ProjectScope.Build(repo, Project);
            foreach (var id in new[] { "id-b20d5caa5f315ca7962cf6ca7722eca0", "env-itsm-vpn", "id-af9084bc6db25b159f56666484ecc655", "id-5a222f5bd47555e8948b13301f127df3",
                                       "id-hyd-relais-messagerie", "id-eb7e1f6acceb5852959076b1a5dab6f2", "id-50a89d678ee25e6fb962712f349d44ca", "chg-itsm-s2-collab-vpn" })
                True(scope.Contains(id), "dans le périmètre : " + id);
            True(!scope.Contains("env-itsm-smtps-mutualise") && scope.RejectedOnly.Contains("env-itsm-smtps-mutualise"), "S1 : nommé, hors du périmètre");
            True(!scope.Contains("id-308de47046b7585b86c0d7f9b057c7db"), "le projet de la migration n'y entre pas");
            var talents = repo.Objects.Values.Single(o => o.Name == "Talents").Id;
            True(!scope.Contains(talents), "un voisin de voisin n'y est pas");
            var page = ProjectPage.Build(repo, Project, Today)!;
            True(page.Scenarios.Single(x => x.Id == S1).TouchedNames.Contains("SMTPS mutualisé de l'éditeur"), "P2 nomme l'objet de S1");
            True(page.Changes.All(c => c.ScenarioName != repo.Scenarios[S1].Name), "P5 : scénarios retenus seulement");
            Equal(6 + 2, page.Changes.Count, "P5 (0.23.1, une ligne par flux) : 6 lignes à J1, 2 à J2");
        });

        Test("import des trajectoires : un second chargement remplace les scénarios du projet, sans les doubler", () =>
        {
            var repo = Itsm(dir);
            ImportReport report;
            using (var s = File.OpenRead(Path.Combine(dir, "trajectoires-prj-itsm.json"))) report = TrajectoryImporter.Import(s, repo, "test");
            Equal(3, repo.Scenarios.Values.Count(x => x.ProjectId == Project), "trois scénarios, pas six");
            Equal(4, report.Counts[TrajectoryImporter.Category].Updated, "quatre remplacés");
            Equal(0, report.Counts[TrajectoryImporter.Category].Added, "aucun ajouté");
            // Le même fichier, réécrit avec d'autres identifiants : c'est le projet qui est remplacé, pas l'identifiant.
            var json = File.ReadAllText(Path.Combine(dir, "trajectoires-prj-itsm.json")).Replace("scn-itsm-", "scn-v2-itsm-").Replace("scn-migration-", "scn-v2-migration-");
            report = TrajectoryImporter.Import(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)), repo, "test");
            Equal(3, repo.Scenarios.Values.Count(x => x.ProjectId == Project), "toujours trois, sous leurs nouveaux identifiants");
            True(repo.Scenarios.Keys.All(k => !k.StartsWith("scn-itsm-")), "les anciens sont partis");
            Equal(4, report.Counts[TrajectoryImporter.Category].Archived, "quatre retirés");
        });

        Test("import des trajectoires : une variante proposée ou décidée ne se charge pas si elle part d'un brouillon", () =>
        {
            var repo = Itsm(dir);
            var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "trajectoires-prj-itsm.json")))!;
            node["Scenarios"]!["scn-itsm-s2"]!["Status"] = ScenarioStatus.Draft;
            var report = TrajectoryImporter.Import(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(node.ToJsonString())), repo, "test");
            True(repo.Scenarios.ContainsKey("scn-itsm-s2") && !repo.Scenarios.ContainsKey("scn-itsm-s3"), "S3 part de S2");
            True(System.Text.Json.JsonSerializer.Serialize(report).Contains("depart-brouillon"), "refus dit au rapport");
        });

        Test("import des trajectoires : un identifiant inconnu est signalé, son scénario n'est pas chargé, aucun objet n'est créé", () =>
        {
            var repo = Itsm(dir);
            var objects = repo.Objects.Count;
            var json = File.ReadAllText(Path.Combine(dir, "trajectoires-prj-itsm.json")).Replace("id-hyd-relais-messagerie", "id-inconnu-relais");
            var report = TrajectoryImporter.Import(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)), repo, "test");
            True(report.Anomalies.Any(a => a.Code == "identifiant-inconnu" && a.Message.Contains("id-inconnu-relais")), string.Join(" ; ", report.Anomalies.Select(a => a.Message)));
            Equal(objects, repo.Objects.Count, "aucun objet créé");
            True(report.Anomalies.Any(a => a.Code == "depart-absent" && a.Ref == S3), "S3 part de S2 : pas chargé non plus");
        });

        Test("aller-retour Archi : le passage d'un flux par le VPN revient avec le même identifiant et la même cible, sans « à décider »", () =>
        {
            var repo = Itsm(dir);
            // J1 livré : les objets et relations de l'étape entrent dans l'existant, sous leurs identifiants.
            var delivered = Projection.Build(repo, S2, J1).Repo;
            foreach (var o in delivered.Objects.Values) o.Source = o.Source == "scénario" ? "outil" : o.Source;
            var xml = ArchimateExchange.Export(delivered);
            var back = new Repository();
            using var ms = new MemoryStream();
            xml.Save(ms); ms.Position = 0;
            var report = ArchimateExchange.Import(ms, back);
            var r = back.Relationships["chg-itsm-s2-collab-vpn"];
            Equal("chg-itsm-s2-collab", r.SourceId, "même source (une relation)");
            Equal("env-itsm-vpn", r.TargetId, "même cible");
            Equal("chemin", back.Objects["env-itsm-vpn"].TypeKey, "le VPN reste un chemin");
            True(report.Anomalies.All(a => a.Code is not ("reference-cassee" or "a-decider" or "relation-non-conforme") || !(a.Ref ?? "").StartsWith("chg-itsm")),
                string.Join(" ; ", report.Anomalies.Where(a => (a.Ref ?? "").Contains("itsm")).Select(a => a.Code + " " + a.Message)));
        });

        Test("031b, fuite : dans une vue, une propriété que le point de vue retire ne s'écrit pas dans P5 ; au « tout », si", () =>
        {
            var repo = Itsm(dir);
            string Csit(ProjectPage.Page page) => page.Changes.First(c => c.ChangeId == "chg-itsm-s2-csit").Element;
            var all = Csit(ProjectPage.Build(repo, Project, Today)!);
            True(all.Contains("CT-2027-014") && all.Contains("Novadesk"), "au « tout » : " + all);
            True(!all.Contains("vendor.name ="), "la clé passe par son libellé : " + all);
            var vp = Viewpoints.Find(Viewpoints.Project)!;
            var view = vp.Filter(null) with { RemovedProperties = new HashSet<string> { "contrat" } };
            var page = ProjectPage.Build(repo, Project, Today, view)!;
            var shown = Csit(page);
            True(!shown.Contains("CT-2027-014") && shown.Contains("Novadesk"), "dans la vue : " + shown);
            True(!System.Text.Json.JsonSerializer.Serialize(page).Contains("CT-2027-014"), "nulle part dans la réponse");
            var none = Csit(ProjectPage.Build(repo, Project, Today, view with { RemovedProperties = new HashSet<string> { "contrat", "vendor.name" } })!);
            True(none.EndsWith($"({ProjectPage.HiddenProperties})") && !none.Contains("Novadesk"), "aucune clé gardée : " + none);
        });

        Test("031b, P4 : le flux existant associé au VPN est « modifié » (~), calculé côté serveur", () =>
        {
            var repo = Itsm(dir);
            var page = ProjectPage.Build(repo, Project, Today)!;
            var annuaire = "id-901bdd5690385a4fb43dde0af9f8ef87";
            Equal(ProjectionMarks.Modified, page.States[0].Items.Single(i => i.Id == annuaire).Mark, "J1 : Annuaire central → Centre de services IT");
            // 0.23.1 : la marque dit ce que le jalon change ; à J2, le flux est « (J1) ».
            var j2 = page.States[1].Items.Single(i => i.Id == annuaire);
            True(j2.Mark is null && j2.Since!.StartsWith("J1"), $"J2 : {j2.Mark} / {j2.Since}");
            Equal(null, page.States[0].Items.Single(i => i.Id == "id-f07071c599f857f29bc31e57f43cebdc").Mark, "le flux de Supervision ne passe par rien : inchangé");
        });

        Test("0.23.1 : marques par jalon au serveur ; « (J1) » ensuite ; un objet modifié à J1 puis à J2 porte « ~ » aux deux", () =>
        {
            var repo = Itsm(dir);
            var page = ProjectPage.Build(repo, Project, Today)!;
            Equal(ProjectionMarks.Added, page.States[0].Items.Single(i => i.Name == "VPN site à site").Mark, "J1 : + VPN");
            var vpn = page.States[1].Items.Single(i => i.Name == "VPN site à site");
            True(vpn.Mark is null && vpn.Since!.StartsWith("J1"), "J2 : VPN (J1)");
            var csit = page.States[1].Items.Single(i => i.Id == Csit);
            True(csit.Mark is null && csit.Since!.StartsWith("J1"), "J2 : Centre de services IT (J1)");
            Equal(0, page.States[1].ChangesByLayer[ProjectPage.BandInfrastructure], "J2 : rien en infrastructure");
            Equal(2, page.States[1].ChangesByLayer[ProjectPage.BandApplications], "J2 : un envoi ajouté, un retiré");
            // Modifié de nouveau à J2.
            repo.Scenarios[S3].Steps.Single(x => x.Id == J2).Changes.Add(new TrajectoryChange { Id = "chg-test-csit", Op = ChangeOps.Modify, ElementId = Csit,
                Set = new() { new PropertyValue { Key = "contract.id", Value = "CT-2027-099" } } });
            Equal(ProjectionMarks.Modified, ProjectPage.Build(repo, Project, Today)!.States[1].Items.Single(i => i.Id == Csit).Mark, "J2 : ~ de nouveau");
        });

        Test("0.23.1 (R1, R2, S2) : P5, une ligne par flux avec son chemin et ses données ; le ~ dit ses libellés ; « commun » sans compter S1", () =>
        {
            var page = ProjectPage.Build(Itsm(dir), Project, Today)!;
            string Dump() => string.Join(" | ", page.Changes.Select(c => $"{c.StepName[..2]} {c.Sign} {c.Element} [{c.What}]{(c.Common ? " commun" : "")}"));
            True(page.Changes.All(c => !c.Element.StartsWith("passe par") && !c.Element.StartsWith("Est associé")), "aucune ligne d'association : " + Dump());
            var export = page.Changes.Single(c => c.Element.StartsWith("export des collaborateurs"));
            True(export.Element.Contains(", par VPN site à site") && export.Element.Contains("· données : Dossiers salariés"), Dump());
            var annuaire = page.Changes.Single(c => c.Element.StartsWith("synchronise les comptes"));
            True(annuaire.Sign == "~" && annuaire.Element.Contains(", par VPN site à site"), "le flux existant : ~ " + Dump());
            var csit = page.Changes.Single(c => c.ElementId == Csit);
            Equal("éditeur et contrat", csit.What, Dump());
            // Comptent S2 et S3 (retenus), pas S1 (écarté) : le VPN, que S1 ne porte pas, est commun.
            True(csit.Common && page.Changes.Single(c => c.Element == "VPN site à site").Common, "commun : " + Dump());
            True(page.Changes.Where(c => c.StepId == J2).All(c => !c.Common), "J2 n'est que dans S3 : " + Dump());
        });

        Test("0.23.1 : P4 dessine chaque jalon avec ses seuls voisins ; la Messagerie collaborative est absente à J1, voisine à J2", () =>
        {
            var page = ProjectPage.Build(Itsm(dir), Project, Today)!;
            True(page.States[0].Items.All(i => i.Id != Messagerie), "J1 : pas de Messagerie collaborative");
            True(page.States[1].Items.Any(i => i.Id == Messagerie), "J2 : elle reçoit l'envoi");
            // L'envoi retiré à J2 se dessine, avec ses deux extrémités.
            var removed = page.States[1].Items.Single(i => i.Mark == ProjectionMarks.Removed && i.Kind == "relation" && i.TypeKey == "flux");
            True(page.States[1].Items.Any(i => i.Id == removed.TargetId) && page.States[1].Items.Any(i => i.Id == removed.SourceId), "J2 : le relais est là pour l'envoi retiré");
        });

        Test("0.23.1 (S1) : une zone par hébergeur ; un SaaS sans éditeur a sa propre zone", () =>
        {
            var repo = Itsm(dir);
            var page = ProjectPage.Build(repo, Project, Today)!;
            var csit = page.States[1].Items.Single(i => i.Id == Csit).Zone;
            var msg = page.States[1].Items.Single(i => i.Id == Messagerie).Zone;
            Equal(Zones.VendorPrefix + "Novadesk", csit, "Centre de services IT, au SI projeté");
            Equal(Zones.NoVendorPrefix + "Messagerie collaborative", msg, "Messagerie collaborative, sans éditeur");
            var a = new ArchObject { Name = "A" }; a.Set(StepGrid.OriginProperty, "SaaS");
            var b = new ArchObject { Name = "B" }; b.Set(StepGrid.OriginProperty, "SaaS");
            True(Zones.Of(a) != Zones.Of(b), "deux SaaS sans éditeur ne se fondent jamais");
        });

        Test("031b, A2 : un flux entre deux applications sans origine donne « traversée inconnue », avec les deux noms", () =>
        {
            var repo = Itsm(dir);
            foreach (var id in new[] { "id-5a222f5bd47555e8948b13301f127df3", "id-b20d5caa5f315ca7962cf6ca7722eca0" })
                repo.Objects[id].Properties.RemoveAll(x => x.Key == StepGrid.OriginProperty);
            var a2 = Attention.Of(repo, ProjectScope.Build(repo, Project), Today).Where(p => p.StepId == J1 && p.Code == "A2" && p.Message.StartsWith("Supervision")).Select(p => p.Message).ToList();
            True(a2.Count == 1 && a2[0].Contains(Attention.UnknownCrossing) && a2[0].Contains("(Supervision informatique, Centre de services IT)"), string.Join(" | ", a2));
        });

        Api(dir);
        Sheet(dir);
    }

    private static void Sheet(string dir)
    {
        Test("031b : chaque objet a sa bande ; les changements se comptent par bande ; un changement d'objet existant donne son identifiant", () =>
        {
            var page = ProjectPage.Build(Itsm(dir), Project, Today)!;
            var j1 = page.States.First(x => x.StepId == J1);
            Equal(ProjectPage.BandApplications, j1.Items.Single(i => i.Id == Csit).Band, "Centre de services IT");
            Equal(ProjectPage.BandInfrastructure, j1.Items.Single(i => i.Name == "VPN site à site").Band, "le VPN");
            True(j1.ChangesByLayer.Keys.ToHashSet().SetEquals(new[] { ProjectPage.BandBusiness, ProjectPage.BandApplications, ProjectPage.BandInfrastructure }), string.Join(",", j1.ChangesByLayer.Keys));
            Equal(1, j1.ChangesByLayer[ProjectPage.BandInfrastructure], "le VPN, seul changement d'infrastructure");
            True(j1.ChangesByLayer[ProjectPage.BandApplications] > 0, "applications");
            True(page.Changes.Any(c => c.ElementId == Csit), "la modification du Centre de services IT mène à sa fiche");
            True(page.Changes.Where(c => c.Action == ChangeOps.Add).All(c => c.ElementId is null), "un ajout n'a pas de fiche");
            True(page.FlowTypes!.Contains("flux"), "les types de flux");
        });

        Test("031b : l'export Projet × PRJ-ITSM emporte la page du projet et s'ouvre dessus", () =>
        {
            var web = Path.Combine(Path.GetTempPath(), "ae-web-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(web, "statique"));
            File.WriteAllText(Path.Combine(web, "statique", "app.js"), "/* interface */");
            File.WriteAllText(Path.Combine(web, "statique", "styles.css"), "");
            using var rig = new WorkflowApiTests.Rig(path => new AeTool.Api.Storage.JsonFileStore(path).Save(Itsm(dir)), "--webroot=" + web);
            var r = rig.Admin.Post("/api/apercu/export", new { pointDeVue = "projet", projet = Project });
            Equal(System.Net.HttpStatusCode.OK, r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            True(r.Content.Headers.ContentDisposition?.FileName?.Contains("outil-de-gestion-des-services-it") == true, "nom : " + r.Content.Headers.ContentDisposition?.FileName);
            using var zip = new System.IO.Compression.ZipArchive(r.Content.ReadAsStream());
            string Read(string n) { using var st = new StreamReader(zip.GetEntry(n)!.Open()); return st.ReadToEnd(); }
            var key = $"data/existant/projects~2F{Project}~2Fpage.js";
            True(zip.GetEntry(key) is not null, "contient " + key + " ; " + string.Join(", ", zip.Entries.Select(e => e.FullName).Where(n => n.Contains("projects"))));
            True(Read(key).Contains("VPN site à site"), "la page porte le VPN");
            True(Read("index.html").Contains($"#/projets/{Project}/page"), "s'ouvre sur la page");
            True(Read("data/existant/auth~2Fsession.js").Contains("\"readScope\":\"tout\""), "la vue Projet garde l'infrastructure : le lecteur du dossier aussi (case Infrastructure)");
        });
    }

    private const string Csit = "id-b20d5caa5f315ca7962cf6ca7722eca0", Messagerie = "id-eb7e1f6acceb5852959076b1a5dab6f2";

    private const string S1 = "scn-itsm-s1", S2 = "scn-itsm-s2", S3 = "scn-itsm-s3", J1 = "etp-itsm-s2-j1", J2 = "etp-itsm-s3-j2";

    private static void Api(string dir)
    {
        Test("API : la page au « tout » ; 400 sur un état projeté ; dans une vue, ouverte au projet seulement, avec l'infrastructure", () =>
        {
            using var rig = new WorkflowApiTests.Rig(path => new AeTool.Api.Storage.JsonFileStore(path).Save(Itsm(dir)));
            var page = rig.Admin.GetJson($"/api/projects/{Project}/page");
            True(page.GetProperty("attention").GetArrayLength() > 0, "points d'attention");
            True(page.GetRawText().Contains("VPN site à site"), "le VPN");
            Equal(System.Net.HttpStatusCode.BadRequest, rig.Admin.Get($"/api/projects/{Project}/page?etat={S2}:{J1}").StatusCode, "état projeté : 400");
            // Projet au « tout » d'abord : la vue sur le projet ne doit pas reprendre son cache (la clé porte le projet).
            Equal(System.Net.HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "projet" }).StatusCode, "aperçu Projet × tout");
            True(rig.Admin.GetJson("/api/spaces/applications").GetRawText().Contains("ONDINE"), "au « tout », tout");
            Equal(System.Net.HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "projet", projet = Project }).StatusCode, "aperçu Projet × PRJ-ITSM");
            Equal(System.Net.HttpStatusCode.OK, rig.Admin.Get($"/api/projects/{Project}/page").StatusCode, "dans sa vue");
            var apercu = rig.Admin.GetJson("/api/auth/session").GetProperty("apercu");
            Equal(Project, apercu.GetProperty("projet").GetString(), "la session de l'aperçu porte le projet (export du bandeau)");
            Equal("2027-Outil de gestion des services IT en SaaS", apercu.GetProperty("projetNom").GetString(), "et son nom (bandeau)");
            Equal(System.Net.HttpStatusCode.Forbidden, rig.Admin.Get("/api/projects/id-1e234036189855199b23efe756fbb337/page").StatusCode, "un autre projet : fermé");
            var apps = rig.Admin.GetJson("/api/spaces/applications");
            True(apps.GetRawText().Contains("Centre de services IT") && !apps.GetRawText().Contains("ONDINE"), "la vue Projet × PRJ-ITSM ne montre que son périmètre");
            Equal(System.Net.HttpStatusCode.OK, rig.Admin.Post("/api/apercu", new { pointDeVue = "metier" }).StatusCode, "aperçu Métier");
            Equal(System.Net.HttpStatusCode.Forbidden, rig.Admin.Get($"/api/projects/{Project}/page").StatusCode, "sans infrastructure : fermé");
            Equal(System.Net.HttpStatusCode.BadRequest, rig.Admin.Post("/api/apercu", new { pointDeVue = "projet", projet = "id-inconnu" }).StatusCode, "projet inconnu");
            rig.Admin.Send(System.Net.Http.HttpMethod.Delete, "/api/apercu", null);
        });
    }

    public const string Project = "id-hyd-prj-itsm";

    public static Repository Itsm(string dir)
    {
        var repo = new Repository();
        using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
        using (var s = File.OpenRead(Path.Combine(dir, "hydreane-catalogue-donnees-flux.xlsx"))) CatalogueImporter.Apply(s, "catalogue.xlsx", repo, "test", null);
        using (var s = File.OpenRead(Path.Combine(dir, "trajectoires-prj-itsm.json")))
        {
            var report = TrajectoryImporter.Import(s, repo, "test");
            True(report.Anomalies.Count == 0, string.Join(" ; ", report.Anomalies.Select(a => a.Message)));
        }
        return repo;
    }
}
