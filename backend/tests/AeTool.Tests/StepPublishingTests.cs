using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AeTool.Api;
using AeTool.Api.Auth;
using AeTool.Api.Storage;
using AeTool.Application.Trajectories;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;
using Client = AeTool.Tests.WorkflowApiTests.Client;
using CoreRoles = AeTool.Core.Roles;

namespace AeTool.Tests;

/// <summary>042 : constater le réalisé d'une étape et le publier dans l'existant.</summary>
public static class StepPublishingTests
{
    private const string S2 = "scn-itsm-s2", J1 = "etp-itsm-s2-j1", S3 = "scn-itsm-s3", J2 = "etp-itsm-s3-j2", Csit = "id-b20d5caa5f315ca7962cf6ca7722eca0";
    private const string Secret = "Constat confidentiel du terrain";
    private static readonly DateTime Now = new(2027, 5, 3, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Day = new(2027, 5, 1);

    public static void Run()
    {
        Console.WriteLine("Constat et publication d'une étape (042)");
        var dir = ExampleDatasetTests.Locate()!;

        Test("044 : attribution du plan, décision et publication indépendantes sur deux étapes", () =>
        {
            foreach (var (author, voter, publisher) in new[] {
                ("a", "b", "c"), ("a", "b", "b"), ("a", "a", "b"), ("a", "b", "a"), ("a", "a", "a") })
            {
                var repo = Small();
                var scenario = repo.Scenarios["s"];
                scenario.Status = ScenarioStatus.Proposed;
                True(ScenarioEdits.Apply(repo, "s", author, "préparation", (_, _) => null) is null, "préparation locale");
                var verdict = new VerdictInput(ScenarioStatus.Retained, "Décision motivée", true, ScenarioVerdict.Token(repo, "s"));
                True(ScenarioVerdict.Apply(repo, "s", verdict, voter, Now) is null, "décision");
                Equal(author == voter, repo.Journal.Last().Detail!.Contains("plan et la décision"));
                foreach (var step in new[] { "e1", "e2" })
                {
                    var input = Input(repo, "s", step);
                    var plan = StepPublishing.Plan(repo, "s", step, input, publisher, Now);
                    var check = PublicationCheck.Confirm(repo, "s", step, input with { Token = plan.Token }, publisher, Now);
                    True(check.Approved != null, "publication possible");
                    check.Approved!.Write(repo);
                    var detail = repo.Journal.Last().Detail!;
                    Equal(author == publisher, detail.Contains("plan et la publication"));
                    Equal(voter == publisher, detail.Contains("décision et la publication"));
                }
                True(Projection.CloneScenario(scenario, key => Guid.NewGuid().ToString()).Participants is null, "copie neutre");
            }
            var legacy = Small().Scenarios["s"];
            legacy.UpdatedBy = legacy.CreatedBy;
            True(!ScenarioVerdict.SamePerson(legacy, legacy.CreatedBy), "pas de déduction sur un historique");
        });

        Test("044 : la date de réalisation bascule à minuit à Paris, jamais à J+1", () =>
        {
            foreach (var utc in new[] { new DateTime(2027, 5, 3, 22, 0, 0, DateTimeKind.Utc),
                                       new DateTime(2027, 1, 3, 23, 0, 0, DateTimeKind.Utc) })
            {
                var repo = Small();
                var input = Input(repo, "s", "e1") with { On = DateOnly.FromDateTime(utc).AddDays(1) };
                True(Preview(repo, "s", "e1", input, utc.AddSeconds(-1)).Problems.Any(p => p.Message.Contains("avenir")), "veille");
                Equal(0, Preview(repo, "s", "e1", input, utc).Problems.Count);
                var check = PublicationCheck.Confirm(repo, "s", "e1", input, "vera", utc);
                True(check.Approved is null && check.Refusal?.Kind == ScenarioFailure.Conflict, "sans jeton");
            }
        });

        Test("Hydréane J1 : écarts d'objet et de flux publiés, demandes à Archi, plan et existant d'avant intacts jusqu'à l'écriture", () =>
        {
            var repo = ProjectPageTests.Itsm(dir);
            var before = State(repo);
            var journal = repo.Journal.Count;
            var input = Input(repo, S2, J1, new()
            {
                ["chg-itsm-s2-vpn"] = Differs("Nom retenu par l'exploitant", ("@name", "VPN Novadesk\u200B")),
                ["chg-itsm-s2-collab"] = Differs("Le fournisseur impose HTTPS", ("connect.protocol", "HTTPS"), ("flow.destination-port", "443")),
            });
            var plan = Preview(repo, S2, J1, input);
            Equal("", string.Join(" | ", plan.Problems.Select(p => p.Message)));
            Equal(before, State(repo), "l'aperçu n'écrit rien");
            Equal(journal, repo.Journal.Count);
            Equal(10, plan.Effects.Count(e => e.Action == "créé"), "un objet et neuf liens");
            Equal(2, plan.Requests.Count(r => r.Master == "Archi" && r.ElementId == Csit), "éditeur et contrat sont tenus par Archi");

            plan.Write(repo);
            var vpn = repo.Objects["env-itsm-vpn"];
            True(vpn is { Name: "VPN Novadesk", Source: "saisie", ValidationStatus: "Validé", ValidatedBy: "vera" } && vpn.ExternalRefs.Count == 0, "objet constaté, validé");
            var flow = repo.Relationships["chg-itsm-s2-collab"];
            True(flow.Properties.Any(p => p is { Key: "connect.protocol", Value: "HTTPS" }) && flow.Properties.Any(p => p is { Key: "flow.destination-port", Value: "443" }), "flux constaté");
            Equal(null, repo.Objects[Csit].Get("vendor.name"), "Archi reste maître");
            var step = repo.Scenarios[S2].Steps[0];
            Equal(StepStatus.Delivered, step.Status);
            Equal("SFTP", step.Changes.Single(c => c.Id == "chg-itsm-s2-collab").Relation!.Properties[0].Value, "le plan reste lisible");
            Equal("VPN site à site", repo.Scenarios[S2].Envisioned["env-itsm-vpn"].Name);
            var entries = repo.Journal.Skip(journal).ToList();
            True(entries.Any(e => e.TargetId == "env-itsm-vpn" && e.Changes!.Any(c => c.Field == "Nom" && c.After == "VPN Novadesk")), "fiche : avant et après");
            True(entries.Where(e => e.TargetKind != "scenario").All(e => !JsonSerializer.Serialize(e.Changes).Contains("impose")), "le motif ne va pas sur les fiches");
            True(entries.Single(e => e.TargetKind == "scenario").Changes!.Any(c => c.After == "Le fournisseur impose HTTPS"), "motif au scénario");
            True(StepPublishing.Closed(repo, S2, J1) is { Kind: ScenarioFailure.Conflict }, "une seule publication");
        });

        Test("Étape suivante : la correction en attente chez Archi reste projetée, puis disparaît une fois portée ; J2 retire le flux local", () =>
        {
            var repo = ProjectPageTests.Itsm(dir);
            True(StepPublishing.Closed(repo, S3, J2)!.Message!.Contains("vient avant"), "J1 d'abord");
            Publish(repo, S2, J1);
            var p = Projection.Build(repo, S3, J2);
            Equal(0, p.Issues.Count, string.Join(" | ", p.Issues.Select(i => i.Message)));
            Equal("Novadesk", p.Repo.Objects[Csit].Get("vendor.name"), "encore attendu");
            True(ProjectPage.Build(repo, ProjectPageTests.Project, new DateOnly(2027, 1, 1)) is not null, "page du projet");
            repo.Objects[Csit].Set("vendor.name", "Novadesk");
            True(repo.Scenarios[S2].Steps[0].Publication!.Requests.Single(r => r.Key == "vendor.name").Done(repo), "portée");
            var plan = Publish(repo, S3, J2);
            True(plan.Warnings.Count == 1, "dépendance d'un autre projet signalée");
            True(repo.Relationships["chg-itsm-s2-envoi"].Archived && !repo.Relationships["chg-itsm-s3-envoi"].Archived, "flux remplacé");
            True(repo.Relationships["chg-itsm-s2-envoi-vpn"].Archived, "le passage par le VPN suit");
        });

        Test("Retours d'Archi, copie et fichier de trajectoires : ni double, ni perte, ni constat apporté de l'extérieur", () =>
        {
            var repo = ProjectPageTests.Itsm(dir);
            Publish(repo, S2, J1);
            var (objects, relations) = (repo.ActiveObjects.Count(), repo.ActiveRelationships.Count());
            using (var ms = new MemoryStream())
            {
                ArchimateExchange.Export(repo).Save(ms); ms.Position = 0;
                ArchimateExchange.Import(ms, repo);
            }
            Equal((objects, relations), (repo.ActiveObjects.Count(), repo.ActiveRelationships.Count()), "aller-retour Archi");
            True(repo.Objects["env-itsm-vpn"] is { Source: "archi", Archived: false }, "même identité");

            string file = Path.Combine(dir, "trajectoires-prj-itsm.json");
            using (var s = File.OpenRead(file)) TrajectoryImporter.Import(s, repo, "admin");
            Equal(StepStatus.Delivered, repo.Scenarios[S2].Steps[0].Status, "le fichier ne défait pas la publication");
            True(repo.Scenarios.ContainsKey(S3), "la variante se recharge");
            var forged = JsonNode.Parse(File.ReadAllText(file))!;
            var fresh = ProjectPageTests.Itsm(dir);
            forged["Scenarios"]![S3]!["Steps"]![0]!["Status"] = "Livrée";
            forged["Scenarios"]![S2]!["Steps"]![0]!["Publication"] = new JsonObject { ["By"] = "faux", ["Aliases"] = new JsonObject { ["env-itsm-vpn"] = Csit } };
            var report = TrajectoryImporter.Import(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(forged.ToJsonString())), fresh, "admin");
            True(report.Anomalies.Any(a => a.Code == "publication-dans-fichier" && a.Ref == S3), "étape livrée refusée");
            Equal(null, fresh.Scenarios[S2].Steps[0].Publication, "constat ignoré");

            var n = 0;
            var copy = Projection.CloneScenario(repo.Scenarios[S2], p => $"{p}-copie-{++n}");
            True(copy.Envisioned.Count == 0 && copy.Steps.All(x => x.Publication is null && x.Status == StepStatus.Planned && x.Changes.Count == 0), "la copie part de l'existant");
        });

        Test("Non réalisé : un reste se replanifie par une copie ; un lien sans son extrémité est refusé ; tout non réalisé annule l'étape", () =>
        {
            var repo = ProjectPageTests.Itsm(dir);
            var plan = Preview(repo, S2, J1, Input(repo, S2, J1, new() { ["chg-itsm-s2-vpn"] = NotDone("Reporté") }));
            Equal(4, plan.Problems.Count(p => p.Message.Contains("absent ou non réalisé")), string.Join("|", plan.Problems.Select(p => p.Message)));
            var skipped = repo.Scenarios[S2].Steps[0].Changes.Where(c => c.Id.EndsWith("vpn")).ToDictionary(c => c.Id, _ => NotDone("Reporté"));
            Publish(repo, S2, J1, skipped);
            True(!repo.Objects.ContainsKey("env-itsm-vpn"), "rien d'inventé");
            var n = 0;
            var copy = Projection.CloneScenario(repo.Scenarios[S2], p => $"{p}-copie-{++n}");
            Equal(5, copy.Steps.Single().Changes.Count, "seulement le reste");
            Equal("chg-itsm-s2-collab", copy.Steps[0].Changes.Select(c => c.Relation?.SourceId).First(x => x == "chg-itsm-s2-collab"), "renvoie au flux publié");
            var other = ProjectPageTests.Itsm(dir);
            var state = other.Relationships.Count + other.Objects.Count;
            var none = Publish(other, S2, J1, other.Scenarios[S2].Steps[0].Changes.ToDictionary(c => c.Id, _ => NotDone("Projet arrêté")));
            True(none.Cancelled && none.Effects.Count == 0 && other.Scenarios[S2].Steps[0].Status == StepStatus.Cancelled, "annulée");
            Equal(state, other.Relationships.Count + other.Objects.Count);
        });

        Test("Déjà découvert : la question est posée ; « c'est elle » garde la fiche, et l'étape suivante la suit", () =>
        {
            var repo = Small();
            repo.Objects["cmdb"] = new ArchObject { Id = "cmdb", Name = "srv neuf", TypeKey = Server(repo), Source = "saisie", ValidationStatus = Validation.Validated, ExternalRefs = { ["cmdb"] = "42" } };
            var input = Input(repo, "s", "e1");
            var asked = Preview(repo, "s", "e1", input);
            Equal("cmdb", asked.Identities.Single().Cards.Single().Id);
            True(asked.Problems.Any(p => p.Message.Contains("même objet")), "bloquée sans réponse");
            True(Preview(repo, "s", "e1", input with { Identities = new() { ["env"] = "ancien" } }).Problems.Count > 0, "hors liste");
            True(Preview(repo, "s", "e1", input with { Identities = new() { ["env"] = "" } }).Effects.Any(e => e.Id == "env" && e.Action == "créé"), "distincte");
            Publish(repo, "s", "e1", null, new() { ["env"] = "cmdb" });
            True(!repo.Objects.ContainsKey("env") && repo.Objects["cmdb"].Get("adresse-ip") == "10.0.0.2" && repo.Objects["cmdb"].ExternalRefs["cmdb"] == "42", "la fiche reçoit les valeurs");
            Equal("cmdb", repo.Relationships["local"].TargetId, "les liens la visent");
            var next = Projection.Build(repo, "s", "e2");
            Equal(0, next.Issues.Count);
            Equal("Suivant", next.Repo.Objects["cmdb"].Name, "l'étape suivante modifie la même fiche");
            var profile = new SourceProfile { Key = "cmdb", Mapping = new() { NameField = "nom" } };
            Equal(1, AeTool.Application.Sources.CmdbExport.Prepare(repo, profile, new([], "proj", "current", ["@name"])).Rows.Count(r => r.Contains(repo.Objects["cmdb"].Name)), "l'export du projet la contient");
            var kept = repo.Scenarios["s"].Steps[0].Publication;
            OpinionBasis.Capture(repo, "proj", "s");
            True(kept is not null && ReferenceEquals(kept, repo.Scenarios["s"].Steps[0].Publication), "la lecture de l'avis ne touche pas au constat");
        });

        Test("Tout comme prévu, sans demande : l'existant publié est exactement l'état projeté", () =>
        {
            // Les identifiants suivent le plan ; seuls le statut de validation et la source diffèrent, par construction.
            static string Shape(Repository r) => JsonSerializer.Serialize(new
            {
                Objects = r.ActiveObjects.OrderBy(o => o.Id, StringComparer.Ordinal).Select(o => new { o.Id, o.Name, o.TypeKey, Values = o.Properties.Where(p => p.Key != CatalogueModel.Code).OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value) }),
                Links = r.ActiveRelationships.OrderBy(x => x.Id, StringComparer.Ordinal).Select(x => new { x.Id, x.TypeKey, x.SourceId, x.TargetId, x.Name, Values = x.Properties.Where(p => p.Key != CatalogueModel.Code).OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value) }),
            });
            var repo = Small();
            foreach (var step in new[] { "e1", "e2" })
            {
                var projected = Shape(Projection.Build(repo, "s", step).Repo);
                Equal(0, Publish(repo, "s", step).Requests.Count);
                Equal(projected, Shape(repo), step);
            }
        });

        Test("Tout import de fichier est suivi, draw.io compris : la correction revient à l'outil qui a remplacé la valeur", () =>
        {
            foreach (var (reason, tool) in new[] { (BackupReasons.ArchiImport, "Archi"), (BackupReasons.DrawioImport, "draw.io"), (BackupReasons.UrbaImport, "Fichier d'urbanisation"), (AeTool.Api.Endpoints.CatalogueEndpoints.BackupReason, "Catalogue des flux") })
            {
                var folder = Path.Combine(Path.GetTempPath(), "ae-042-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                try
                {
                    var seed = Small();
                    var request = new MasterRequest { ElementId = "app2", Label = "Portail", Master = "Archi", Key = "note", Field = "Note", Wanted = "Neuf", Here = true };
                    seed.Objects["app2"].Set("note", "Neuf");
                    seed.Scenarios["s"].Steps[0].Publication = new() { Requests = [request] };
                    var store = new JsonFileStore(Path.Combine(folder, "referentiel.json")); store.Save(seed);
                    var ws = new Workspace(store, TimeProvider.System);
                    MasterRequest Now() => ws.Read((r, _) => r.Scenarios["s"].Steps[0].Publication!.Requests.Single());
                    True(ws.Read((r, _) => Now().Done(r)), "écrite ici");
                    ws.Import(r => { r.Objects["app2"].Set("note", "Ancien"); return new ImportReport(); }, reason);
                    True(!ws.Read((r, _) => Now().Done(r)) && Now().Master == tool, reason);
                }
                finally { Directory.Delete(folder, true); }
            }
        });

        Test("Remplacement : lien saisi déplacé, lien d'Archi doublé sur le remplaçant, retrait du serveur demandé à Archi", () =>
        {
            var repo = Small();
            repo.Objects["ancien"].Source = "archi";
            repo.Relationships["archi"] = new Relationship { Id = "archi", TypeKey = "flux", SourceId = "app", TargetId = "ancien", Name = "sauvegarde", Source = "archi" };
            var plan = Publish(repo, "s", "e1");
            True(repo.Relationships["local"] is { TargetId: "env", Archived: false }, "déplacé, même identité");
            True(repo.Relationships["archi"] is { TargetId: "ancien", Archived: false } && repo.ActiveRelationships.Any(r => r is { Source: "saisie", TargetId: "env", Name: "sauvegarde" }), "nouveau lien ici");
            True(!repo.Objects["ancien"].Archived && plan.Requests.Any(r => r.ElementId == "ancien" && r.Key is null), "retrait en attente");
            True(Projection.Build(repo, "s", "e2").Repo.Objects["ancien"].Archived, "mais projeté");
            var local = Small();
            Publish(local, "s", "e1");
            True(local.Objects["ancien"].Archived, "un objet saisi s'archive");
        });

        Test("Une valeur observée par la CMDB devient une demande, sauf si l'outil fait autorité ; un flux du catalogue garde ses champs", () =>
        {
            Repository Observed(string? authority)
            {
                var repo = Small();
                repo.Scenarios["s"].Steps[0].Changes.Add(new() { Id = "ip", Op = ChangeOps.Modify, ElementId = "app2", Set = [new() { Key = "adresse-ip", Value = "10.0.0.9" }] });
                repo.FieldOrigins["app2"] = new() { ["adresse-ip"] = new() { Authority = authority, Values = { ["cmdb"] = new("cmdb", "CMDB", "7", "ip", "10.0.0.8", null, "v", Now, true) } } };
                return repo;
            }
            Equal("CMDB", Publish(Observed(null), "s", "e1").Requests.Single(r => r.ElementId == "app2").Master);
            var free = Observed(FieldOrigin.Local);
            Publish(free, "s", "e1");
            Equal("10.0.0.9", free.Objects["app2"].Get("adresse-ip"));

            var cat = Small();
            cat.Relationships["local"].Source = "catalogue";
            var step = cat.Scenarios["s"].Steps[0];
            step.Changes.Clear();
            step.Changes.Add(new() { Id = "m", Op = ChangeOps.Modify, Target = "relation", ElementId = "local", Set = [new() { Key = "connect.protocol", Value = "HTTPS" }, new() { Key = CatalogueModel.FlowMode, Value = "Lot" }] });
            var plan = Publish(cat, "s", "e1");
            Equal("HTTPS", cat.Relationships["local"].Properties.Single(p => p.Key == "connect.protocol").Value);
            Equal(CatalogueModel.FlowMode, plan.Requests.Single().Key);
        });

        Test("Étape vide, lien cité avant son objet, nom effacé, objet non réalisé puis cité : aucune impasse, rien en silence", () =>
        {
            var repo = Small();
            foreach (var x in repo.Scenarios["s"].Steps) x.Order++;
            repo.Scenarios["s"].Steps.Insert(0, new TrajectoryStep { Id = "e0", Name = "Vide", Order = 1 });
            Equal(null, StepPublishing.Closed(repo, "s", "e1")?.Message, "une étape vide ne bloque pas");

            Repository Early()
            {
                var r = Small();
                var step = r.Scenarios["s"].Steps[0];
                step.Changes.Clear();
                step.Changes.Add(new() { Id = "sur-lien", Op = ChangeOps.Add, Target = "relation", Relation = new() { TypeKey = "association", SourceId = "neuf-lien", TargetId = "app2" } });
                step.Changes.Add(new() { Id = "neuf-lien", Op = ChangeOps.Add, Target = "relation", Relation = new() { TypeKey = "flux", SourceId = "app", TargetId = "env", Name = "appels" } });
                step.Changes.Add(new() { Id = "ajout", Op = ChangeOps.Add, ElementId = "env" });
                return r;
            }
            var early = Early();
            Publish(early, "s", "e1", new() { ["ajout"] = Differs("Autre nom", ("@name", "SRV-REEL")) });
            True(early.Objects["env"].Name == "SRV-REEL" && early.Relationships["neuf-lien"].TargetId == "env" && early.Relationships["sur-lien"].SourceId == "neuf-lien", "l'ordre du plan ne compte pas");
            var asked = Early();
            asked.Objects["cmdb"] = new ArchObject { Id = "cmdb", Name = "SRV-NEUF", TypeKey = Server(asked), Source = "saisie" };
            var question = Preview(asked, "s", "e1", Input(asked, "s", "e1"));
            Equal(1, question.Identities.Count, "une seule question");
            Publish(asked, "s", "e1", null, new() { ["env"] = "cmdb" });
            Equal("cmdb", asked.Relationships["neuf-lien"].TargetId);

            var blank = Preview(Early(), "s", "e1", Input(Early(), "s", "e1", new() { ["ajout"] = Differs("Sans nom", ("@name", " ")) }));
            True(blank.Problems.Any(p => p.Message.Contains("ne s'efface pas")), "nom effacé refusé");

            var later = Early();
            later.Scenarios["s"].Steps[0].Changes.RemoveAll(c => c.Id != "ajout");
            later.Scenarios["s"].Steps[1].Changes = [new() { Id = "tard", Op = ChangeOps.Add, Target = "relation", Relation = new() { TypeKey = "flux", SourceId = "app", TargetId = "env" } }];
            Publish(later, "s", "e1", new() { ["ajout"] = NotDone("Reporté") });
            True(Preview(later, "s", "e2", Input(later, "s", "e2")).Notes.Any(n => n.Contains("non réalisé") && n.Contains("Bascule")), "l'entrée tardive est annoncée");
        });

        Test("Ce qu'un import remplacerait reste suivi : champs du catalogue demandés, champs d'Archi écrits puis réclamés s'ils reviennent", () =>
        {
            var repo = Small();
            repo.Objects["app"].Source = "archi";
            repo.Objects["app"].Set(CatalogueModel.Code, "APP-001");
            repo.Metamodel.EnsureProperty(CatalogueModel.BusinessOwner, "Propriétaire métier", "saisie");
            repo.Metamodel.EnsureProperty("adresse-interface", "Adresse", "saisie");
            repo.Scenarios["s"].Steps[0].Changes = [new() { Id = "m", Op = ChangeOps.Modify, ElementId = "app", Set = [new() { Key = CatalogueModel.BusinessOwner, Value = "Direction A" }, new() { Key = "adresse-interface", Value = "https://neuf.example" }] }];
            var plan = Publish(repo, "s", "e1");
            var owner = plan.Requests.Single(r => r.Key == CatalogueModel.BusinessOwner);
            True(owner is { Master: "Catalogue des flux", Here: false } && !owner.Done(repo) && repo.Objects["app"].Get(CatalogueModel.BusinessOwner) is null, "demandé au catalogue");
            var url = plan.Requests.Single(r => r.Key == "adresse-interface");
            True(url.Here && url.Done(repo), "écrit ici");
            void Import(string? value) { using var _ = MasterRequest.Importing(repo); repo.Objects["app"].Set("adresse-interface", value); }
            Import(null);
            True(!url.Done(repo), "remplacé par un import : à porter");
            Equal("https://neuf.example", Projection.Build(repo, "s", "e2").Repo.Objects["app"].Get("adresse-interface"), "toujours projeté");
            repo.Objects["app"].Set("adresse-interface", "https://saisie.example");
            True(url.Done(repo), "une saisie plus récente l'emporte");
            repo.Objects["app"].Set("adresse-interface", null);
            True(!url.Done(repo), "revenir à ce que l'import a mis rouvre la demande");
            Import("https://neuf.example");
            True(url.Done(repo), "portée");
            Import("https://ancien.example");
            Import("https://autre.example");
            True(!url.Done(repo), "un second import faux ne la clôt pas");
            Import("https://neuf.example");
            repo.Scenarios["s"].Steps[1].Changes = [new() { Id = "m2", Op = ChangeOps.Modify, ElementId = "app", Set = [new() { Key = CatalogueModel.BusinessOwner, Value = "Direction B" }, new() { Key = "adresse-interface", Value = "https://apres.example" }] }];
            var second = Publish(repo, "s", "e2");
            True(url.Done(repo) && owner.Done(repo), "l'étape suivante remplace les demandes d'avant");
            Equal("Direction B", second.Requests.Single(r => r.Key == CatalogueModel.BusinessOwner && !r.Done(repo)).Wanted);
            var after = second.Requests.Single(r => r.Key == "adresse-interface");
            Import("https://neuf.example");
            True(!after.Done(repo) && url.Done(repo), "la valeur d'avant revient : la dernière demande la réclame");
            Import("https://apres.example");
            repo.Scenarios["s"].Steps.Add(new() { Id = "e3", Name = "Redite", Order = 3, Changes = [new() { Id = "m3", Op = ChangeOps.Modify, ElementId = "app", Set = [new() { Key = "adresse-interface", Value = "https://apres.example" }] }] });
            var third = Publish(repo, "s", "e3").Requests.Single(r => r.Key == "adresse-interface");
            Import(null);
            True(!third.Done(repo) && after.Done(repo), "redire la même valeur garde un suivi");
            var copy = Projection.CloneScenario(repo.Scenarios["s"], p => p + "-copie");
            True(copy.Steps.All(x => x.Publication is null), "sans demande dans la copie");
        });

        Test("Vrai réimport d'Archi après deux publications du même champ : la valeur d'origine revient et reste à porter", () =>
        {
            var repo = ProjectPageTests.Itsm(dir);
            var card = repo.ActiveObjects.First(o => o.Source == "archi" && o.Properties.Any(p => p.Value is { Length: > 0 } && Mastery.MasterOfProperty(repo.Metamodel, o, p.Key) is null && !CatalogueModel.IsOwned(p.Key)));
            var field = card.Properties.First(p => p.Value is { Length: > 0 } && Mastery.MasterOfProperty(repo.Metamodel, card, p.Key) is null && !CatalogueModel.IsOwned(p.Key));
            repo.Metamodel.PropertyDefinitions.Single(d => d.Key == field.Key).DataType = PropertyTypes.Text;
            using var xml = new MemoryStream();
            ArchimateExchange.Export(repo).Save(xml);
            repo.Scenarios["deux"] = new Scenario { Id = "deux", ProjectId = ProjectPageTests.Project, Name = "Deux temps", Status = ScenarioStatus.Retained, Steps = [
                new() { Id = "a", Name = "A", Order = 1, Changes = [new() { Id = "ca", Op = ChangeOps.Modify, ElementId = card.Id, Set = [new() { Key = field.Key, Value = "un" }] }] },
                new() { Id = "b", Name = "B", Order = 2, Changes = [new() { Id = "cb", Op = ChangeOps.Modify, ElementId = card.Id, Set = [new() { Key = field.Key, Value = "deux" }] }] }] };
            Publish(repo, "deux", "a");
            var last = Publish(repo, "deux", "b").Requests.Single();
            Equal("deux", repo.Objects[card.Id].Get(field.Key));
            xml.Position = 0;
            using (MasterRequest.Importing(repo)) ArchimateExchange.Import(xml, repo);
            True(repo.Objects[card.Id].Get(field.Key) != "deux" && !last.Done(repo), "réclamée");
            Equal(1, repo.Scenarios["deux"].Steps.SelectMany(s => s.Publication!.Requests).Count(r => !r.Done(repo)), "une seule fois");
        });

        Test("Serveur saisi ici qui porte un lien d'Archi : le lien se retire dans Archi, la fiche ici ensuite", () =>
        {
            var repo = Small();
            repo.Relationships["archi"] = new Relationship { Id = "archi", TypeKey = "flux", SourceId = "app2", TargetId = "ancien", Source = "archi" };
            var plan = Publish(repo, "s", "e1");
            var link = plan.Requests.Single(r => r.ElementId == "archi");
            var card = plan.Requests.Single(r => r.ElementId == "ancien");
            True(link.Master == "Archi" && card.Master.StartsWith("AE Tool"), "chacun son maître");
            var next = Projection.Build(repo, "s", "e2");
            True(next.Issues.Count == 0 && next.Repo.Objects["ancien"].Archived, "projeté sans anomalie");
            repo.Relationships["archi"].Archived = true;
            repo.Objects["ancien"].Archived = true;
            True(link.Done(repo) && card.Done(repo), "portés");
        });

        Test("Plan ou constat hostile : identifiant pris, propriété réservée, lien, valeur, ligne absente, en double ou inconnue", () =>
        {
            void Refused(string why, Action<Repository> spoil, Func<PublishInput, PublishInput>? change = null, string expected = "")
            {
                var repo = Small();
                spoil(repo);
                var before = State(repo);
                var input = Input(repo, "s", "e1");
                var plan = Preview(repo, "s", "e1", change?.Invoke(input) ?? input);
                True(plan.Problems.Any(p => p.Message.Contains(expected, StringComparison.OrdinalIgnoreCase)), why + " : " + string.Join("|", plan.Problems.Select(p => p.Message)));
                Throws<InvalidOperationException>(() => plan.Write(repo), why);
                Equal(before, State(repo), why);
            }
            Scenario S(Repository r) => r.Scenarios["s"];
            Refused("fiche existante", r => r.Objects["env"] = new ArchObject { Id = "env", Name = "Autre", TypeKey = Server(r), Archived = true }, null, "sert déjà");
            Refused("lien existant", r => { S(r).Steps[0].Changes.Add(new() { Id = "local", Op = ChangeOps.Add, Target = "relation", Relation = new() { TypeKey = "flux", SourceId = "app", TargetId = "app2" } }); }, null, "sert déjà");
            Refused("réservée", r => S(r).Envisioned["env"].Properties.Add(new() { Key = ShippedProperties.Reserved.First(), Value = "x" }), null, "calculée");
            Refused("script", r => S(r).Envisioned["env"].Properties.Add(new() { Key = r.Metamodel.PropertyDefinitions.First(d => d.DataType == PropertyTypes.Link).Key, Value = "javascript:alert(1)" }));
            Refused("trop long", r => S(r).Envisioned["env"].Properties.Add(new() { Key = "note", Value = new string('x', 2001) }), null, "dépasse");
            Refused("ligne absente", _ => { }, i => i with { Lines = [] }, "a été réalisé");
            Refused("en double", _ => { }, i => i with { Lines = [.. i.Lines!, i.Lines![0]] }, "deux fois");
            Refused("inconnue", _ => { }, i => i with { Lines = [.. i.Lines!, new("autre", "conforme", null, null)] }, "aucun changement");
            Refused("sans motif", _ => { }, i => i with { Lines = [new("r", "non réalisé", null, " ")] }, "motif");
            Refused("IP", _ => { }, i => i with { Lines = [new("r", "différent", [new("adresse-ip", "10.1")], "Autre réseau")] }, "Adresse IP");
            Refused("champ fermé", _ => { }, i => i with { Lines = [new("r", "différent", [new("validatedBy", "moi")], "Autre")] }, "corrigeable");
            Refused("avenir", _ => { }, i => i with { On = new DateOnly(2030, 1, 1) }, "avenir");
            Refused("flux non prévu vers un inconnu", _ => { }, i => i with { Flows = [new("flux", "app", "nulle-part", null, "Vu en place")] }, "existant");
            Refused("flux non prévu sans note", _ => { }, i => i with { Flows = [new("flux", "app2", "app", null, null)] }, "pourquoi");
        });

        Test("Flux constaté sans être prévu : publié et marqué ; un double est refusé", () =>
        {
            var repo = Small();
            var input = Input(repo, "s", "e1") with { Flows = [new("flux", "app2", "app", [new("@name", "Supervision"), new("connect.protocol", "HTTPS")], "Ajouté par l'exploitant")] };
            input = input with { Token = Preview(repo, "s", "e1", input).Token };
            Preview(repo, "s", "e1", input).Write(repo);
            var id = repo.Scenarios["s"].Steps[0].Publication!.Unplanned.Keys.Single();
            True(repo.Relationships[id] is { Name: "Supervision", Source: "saisie" }, "dans l'existant");
        });

        Test("Droits et parcours : décision attestée, jeton périmé, publication, annulation, rejeu ; rien n'atteint un lecteur ni un export", () =>
        {
            foreach (var path in new[] { "/api/scenarios/s/verdict", "/api/scenarios/s/etapes/e1/publication", "/api/scenarios/s/etapes/e1/publication/apercu" })
                foreach (var method in new[] { "GET", "HEAD", "POST" })
                    foreach (var form in new[] { path, path.ToUpperInvariant(), path + "/" })
                        Equal(Api.Auth.Roles.Validator, AccessRules.MinimumRole(method, form), method + " " + form);
            Equal(Api.Auth.Roles.Contributor, AccessRules.MinimumRole("PUT", "/api/scenarios/publication"), "un identifiant n'est pas une route");

            var seed = Small();
            seed.Scenarios["s"].Status = ScenarioStatus.Proposed;
            seed.Scenarios["b"] = new() { Id = "b", ProjectId = "proj", Name = "Brouillon", CreatedAt = DateTime.UtcNow, Steps = { new() { Id = "e1", Name = "E", Order = 1 } } };
            seed.Relationships["local"].Source = "archi";
            seed.Scenarios["s"].Steps[0].Changes.Add(new() { Id = "proto", Op = ChangeOps.Modify, Target = "relation", ElementId = "local", Set = [new() { Key = "connect.protocol", Value = "HTTPS" }] });
            ArchObject.StampEntries(seed, DateTime.UtcNow);
            using var rig = new WorkflowApiTests.Rig(path => new JsonFileStore(path).Save(seed));
            Repository Disk() => new JsonFileStore(Path.Combine(rig.Server.DataDirectory, "referentiel.json")).Load();
            const string Url = "/api/scenarios/s/etapes/e1/publication", Verdict = "/api/scenarios/s/verdict";
            foreach (var c in new[] { rig.Reader, rig.Contributor })
            {
                Equal(HttpStatusCode.Forbidden, c.Get(Url).StatusCode);
                Equal(HttpStatusCode.Forbidden, c.Post(Url + "/apercu", new { }).StatusCode);
                Equal(HttpStatusCode.Forbidden, c.Post(Url, new { }).StatusCode);
                Equal(HttpStatusCode.Forbidden, c.Post(Verdict, new { }).StatusCode);
            }
            Equal(HttpStatusCode.Conflict, rig.Validator.Get(Url).StatusCode, "pas encore retenu");
            var token = rig.Validator.GetJson(Verdict).GetProperty("token").GetString();
            Equal(HttpStatusCode.OK, rig.Contributor.Put("/api/scenarios/s", new { description = "Changé" }).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Validator.Post(Verdict, new { verdict = "Retenu", reason = "Le moins cher", attested = true, token }).StatusCode, "relu avant de décider");
            token = rig.Validator.GetJson(Verdict).GetProperty("token").GetString();
            Equal(HttpStatusCode.BadRequest, rig.Validator.Post(Verdict, new { verdict = "Retenu", reason = "Le moins cher", attested = false, token }).StatusCode, "attestation");
            Equal(HttpStatusCode.NoContent, rig.Validator.Post(Verdict, new { verdict = "Retenu", reason = "Le moins cher", attested = true, token }).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Validator.Post("/api/plan/annulation").StatusCode, "un « Annuler » d'un autre écran ne défait pas la décision");
            Equal(HttpStatusCode.Conflict, rig.Validator.Post("/api/plan/annulation?scenario=autre").StatusCode, "pas un autre scénario");
            Equal(HttpStatusCode.OK, rig.Validator.Post("/api/plan/annulation?scenario=s").StatusCode, "décision annulée");
            True(Disk().Scenarios["s"].Status == ScenarioStatus.Proposed && Disk().Journal[^1] is { Action: "Décision annulée", TargetKind: "scenario", TargetId: "s" }, "tracée sur le scénario");
            token = rig.Validator.GetJson(Verdict).GetProperty("token").GetString();
            Equal(HttpStatusCode.NoContent, rig.Validator.Post(Verdict, new { verdict = "Retenu", reason = "Le moins cher", attested = true, token }).StatusCode);
            True(Disk().Scenarios["s"].Participants?.Decider != null, "décideur conservé localement");
            True(!rig.Admin.GetJson("/api/export/json").GetProperty("Scenarios").GetProperty("s").TryGetProperty("Participants", out _), "attributions locales exclues des échanges");
            Equal(HttpStatusCode.Conflict, rig.Contributor.Put("/api/scenarios/s", new { description = "Après" }).StatusCode, "figé");

            object Body(string? t) => new { on = "2026-01-05", token = t, lines = new object[] {
                new { changeId = "r", verdict = "différent", reason = Secret, values = new[] { new { key = "adresse-ip", value = "10.77.0.7" } } },
                new { changeId = "proto", verdict = "différent", reason = "Le pare-feu impose LDAPS", values = new[] { new { key = "connect.protocol", value = "LDAPS" } } } } };
            var count = Disk().Journal.Count;
            var preview = rig.Validator.Post(Url + "/apercu", Body(null));
            Equal(HttpStatusCode.OK, preview.StatusCode);
            True(preview.Headers.CacheControl?.NoStore == true, "non conservé");
            var stamp = Client.Json(preview).GetProperty("token").GetString();
            Equal(count, Disk().Journal.Count, "aperçu sans trace");
            Equal(HttpStatusCode.Conflict, rig.Validator.Post(Url, Body("0")).StatusCode, "jeton faux");
            Equal(HttpStatusCode.OK, rig.Contributor.Put("/api/objects/ancien", new { name = "SRV-RENOMMÉ" }).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Validator.Post(Url, Body(stamp)).StatusCode, "l'existant a bougé");
            var backups = Directory.GetFiles(Path.Combine(rig.Server.DataDirectory, "sauvegardes")).Count(f => f.Contains("publication"));
            Equal(0, backups, "un refus ne consomme pas de sauvegarde");
            stamp = Client.Json(rig.Validator.Post(Url + "/apercu", Body(null))).GetProperty("token").GetString();
            var both = new[] { 1, 2 }.AsParallel().Select(_ => rig.Validator.Post(Url, Body(stamp)).StatusCode).ToList();
            True(both.Count(s => s == HttpStatusCode.OK) == 1 && both.Contains(HttpStatusCode.Conflict), "une seule passe : " + string.Join(",", both));
            var disk = Disk();
            Equal("10.77.0.7", disk.Objects["env"].Get("adresse-ip"));
            Equal(1, Directory.GetFiles(Path.Combine(rig.Server.DataDirectory, "sauvegardes")).Count(f => f.Contains("publication")));

            var all = rig.Account("tout", Api.Auth.Roles.Reader, "tout");
            foreach (var c in new[] { all, rig.Contributor })
                foreach (var path in new[] { "/api/projects/proj/scenarios", "/api/trajectoires/etats", "/api/trajectoires/etat?scenario=s&step=e2", "/api/objects/env", "/api/objects/env/history", "/api/objects/ancien/history", "/api/objects/proj/history", "/api/projects/proj/page" })
                {
                    var text = c.Get(path).Content.ReadAsStringAsync().Result;
                    True(!text.Contains(Secret) && !text.Contains("LDAPS") && !text.Contains("pare-feu"), "fuite : " + path);
                }
            True(all.GetJson("/api/projects/proj/scenarios")[0].GetProperty("steps")[0].GetProperty("awaiting").GetBoolean(), "le lecteur sait qu'une mise à jour est attendue");
            True(rig.Validator.Get(Url).Content.ReadAsStringAsync().Result.Contains("LDAPS"), "le valideur la lit");
            True(LeakTargets.Of(disk, disk).Values.ContainsKey(Secret), "la fouille d'export connaît le motif");

            Equal(HttpStatusCode.Conflict, rig.Contributor.Post("/api/plan/annulation").StatusCode, "pas son geste");
            Equal(HttpStatusCode.Conflict, rig.Validator.Post("/api/plan/annulation?etape=e2").StatusCode, "pas une autre étape");
            Equal(HttpStatusCode.Conflict, rig.Validator.Post("/api/plan/annulation").StatusCode, "sans dire quelle étape");
            Equal(HttpStatusCode.NotFound, rig.Contributor.Put("/api/scenarios/absent", new { name = "X" }).StatusCode, "demande refusée");
            Equal(HttpStatusCode.Conflict, rig.Contributor.Put("/api/scenarios/s", new { name = "X" }).StatusCode, "scénario figé");
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Post("/api/scenarios/b/retour", new { file = "illisible", token = "x", keys = new[] { "y" } }).StatusCode, "fichier refusé en cours de commande");
            Equal(HttpStatusCode.NotFound, rig.Admin.Post("/api/admin/backups/absente.json/restore").StatusCode, "sauvegarde inconnue");
            Equal(HttpStatusCode.Conflict, rig.Validator.Post("/api/plan/annulation?etape=e1&scenario=b").StatusCode, "même étape, autre scénario");
            Equal(HttpStatusCode.OK, rig.Validator.Post("/api/plan/annulation?etape=e1").StatusCode, "un refus n'est pas une écriture");
            disk = Disk();
            True(!disk.Objects.ContainsKey("env") && disk.Scenarios["s"].Steps[0] is { Status: "Prévue", Publication: null }, "état d'avant");
            True(disk.Journal.Any(j => j.Action == "Publication annulée" && j.TargetId == "env"), "entrée inverse sur la fiche");
            Equal(HttpStatusCode.Conflict, rig.Validator.Post("/api/plan/annulation").StatusCode, "une seule fois");
        });

        Test("Motif du constat : un texte déjà public ne bloque pas l'export, un motif propre reste cherché", () =>
        {
            var repo = Small();
            StepPublication With(string reason) => new() { Lines = [new() { ChangeId = "r", Verdict = PublishVerdicts.NotDone, Reason = reason }] };
            foreach (var (reason, sought) in new[] { ("Remplacement", false), ("remplacement ", false), ("Budget gelé", false), ("Serveur", false), ("Prévue", false), ("Budget gelé par la direction", true), (Secret, true) })
            {
                repo.Scenarios["s"].Steps[0].Publication = With(reason);
                var targets = LeakTargets.Of(repo, repo);
                Equal(sought, targets.Values.ContainsKey(reason.Trim()), reason);
                True(!targets.Names.ContainsKey(reason.Trim()), "jamais cherché à l'intérieur d'un texte");
            }
        });

        Test("Une propriété vide est refusée partout, et une clé piégée ne se publie pas", () =>
        {
            var seed = Small();
            seed.Scenarios["s"].Status = ScenarioStatus.Draft;
            using var rig = new WorkflowApiTests.Rig(path => new JsonFileStore(path).Save(seed));
            object?[] none = [null];
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Put("/api/scenarios/s/envisages/env", new { properties = none }).StatusCode);
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Post("/api/scenarios/s/envisages", new { name = "X", typeKey = "application", properties = none }).StatusCode);
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Post("/api/scenarios/s/etapes/e1/changements", new { op = ChangeOps.Modify, elementId = "app", set = none }).StatusCode);
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Post("/api/scenarios/s/etapes/e1/changements", new { op = ChangeOps.Add, target = "relation", relation = new { typeKey = "flux", sourceId = "app", targetId = "app2", properties = none } }).StatusCode);
            Equal(HttpStatusCode.BadRequest, rig.Contributor.Put("/api/objects/app", new { properties = none }).StatusCode, "fiche");
            Equal(HttpStatusCode.OK, rig.Contributor.Get("/api/projects/proj/scenarios").StatusCode, "la liste reste lisible");
            foreach (var key in new[] { "adresse-ip\u200B", new string('k', 5000) })
            {
                var repo = Small();
                repo.Scenarios["s"].Envisioned["env"].Properties.Add(new() { Key = key, Value = "1" });
                True(Preview(repo, "s", "e1", Input(repo, "s", "e1") with { On = new(2026, 1, 1) }).Problems.Any(p => p.Message.Contains("caractère invisible")), "clé refusée");
            }
        });

        Test("Fichier de trajectoires : aucun statut d'étape voisin de « Livrée », aucun vide, et une décision reprise se lit au journal", () =>
        {
            ImportReport Load(Repository repo, Action<JsonNode> change)
            {
                var node = JsonNode.Parse(JsonSerializer.Serialize(new { Scenarios = Small().Scenarios }))!;
                change(node["Scenarios"]!["s"]!);
                return TrajectoryImporter.Import(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(node)), repo, "admin");
            }
            foreach (var status in new[] { "Livrée", "Livrée ", "Livre\u0301e", "livrée", "" })
            {
                var repo = Small(); repo.Scenarios.Clear();
                True(Load(repo, s => s["Steps"]![0]!["Status"] = status).Anomalies.Any(a => a.Code == "publication-dans-fichier") && repo.Scenarios.Count == 0, "refusé : " + status);
            }
            foreach (var change in new Action<JsonNode>[] { s => s["Steps"] = null, s => s["Steps"]![0]!["After"] = new JsonObject { ["ScenarioId"] = null }, s => s["Steps"]![0]!["Changes"]!.AsArray().Add(null), s => s["Envisioned"]!["env"]!["Properties"] = JsonNode.Parse("[null]") })
            {
                var repo = Small(); repo.Scenarios.Clear();
                True(Load(repo, change).Anomalies.Count == 1 && repo.Scenarios.Count == 0, "vide refusé");
            }
            var ok = Small(); ok.Scenarios.Clear();
            Equal(0, Load(ok, _ => { }).Anomalies.Count);
            True(ok.Journal.Single(j => j.Action == "Décision reprise d'un fichier") is { TargetId: "s", TargetKind: "scenario" }, "tracée");
        });

        Test("Disque en échec : ni mémoire ni écriture suivante ne gardent la publication, et le journal du suivant est complet", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "ae-042-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var file = Path.Combine(folder, "referentiel.json");
                new JsonFileStore(file).Save(Small());
                var store = new Flaky(new JsonFileStore(file));
                var ws = new Workspace(store, TimeProvider.System);
                void Try()
                {
                    var input = ws.Read((r, _) =>
                    {
                        var draft = Input(r, "s", "e1") with { On = new(2026, 1, 1) };
                        return draft with { Token = Preview(r, "s", "e1", draft).Token };
                    });
                    ws.Publish("s", "e1", "vera", input);
                }
                store.BackupFails = true;
                Throws<IOException>(Try, "sauvegarde");
                (store.BackupFails, store.SaveFails) = (false, true);
                Throws<IOException>(Try, "référentiel");
                ws.Read((r, _) => { True(!r.Objects.ContainsKey("env") && r.Scenarios["s"].Steps[0].Status == StepStatus.Planned, "mémoire rendue"); return 0; });
                store.SaveFails = false;
                ws.Write(r => { r.Objects["app"].Name = "Renommée"; r.Log("paul", "Objet modifié", JournalKinds.Object, "app", null); return 0; });
                var disk = new JsonFileStore(file).Load();
                True(!disk.Objects.ContainsKey("env") && disk.Objects["app"].Name == "Renommée", "seule l'écriture suivante est là");
                True(disk.Journal.Any(j => j.Action == "Publication non enregistrée") && disk.Journal[^1] is { User: "paul", TargetId: "app" }, "journal complet");
                store.SaveFails = true;
                Throws<IOException>(() => ws.Write(r => { r.Objects["app"].Name = "Perdue"; r.Log("paul", "Objet modifié", JournalKinds.Object, "app", null); return 0; }), "écriture simple");
                store.SaveFails = false;
                Equal("Renommée", ws.Read((r, _) => r.Objects["app"].Name), "mémoire rendue");
                Throws<InvalidOperationException>(() => ws.Write<int>(r => { r.Objects["app"].Name = "À moitié"; throw new InvalidOperationException(); }), "commande interrompue");
                Equal("Renommée", ws.Read((r, _) => r.Objects["app"].Name), "rien à moitié");
                Try();
                True(new JsonFileStore(file).Load().Objects.ContainsKey("env"), "puis elle passe");
                store.SaveFails = true;
                Throws<IOException>(() => ws.Undo("vera", true, "e1"), "annulation");
                store.SaveFails = false;
                True(ws.Read((r, _) => r.Objects.ContainsKey("env")) && ws.Undo("vera", false, "e1") is null && ws.Undo("vera", true, "e1") is not null, "l'annulation reste possible, au valideur");
            }
            finally { Directory.Delete(folder, true); }
        });
    }

    /// <summary>Une application, deux serveurs, un remplacement puis une étape qui modifie le remplaçant.</summary>
    private static Repository Small()
    {
        var repo = new Repository();
        var server = Server(repo);
        void Add(string id, string name, string type) => repo.Objects[id] = new ArchObject { Id = id, Name = name, TypeKey = type, ValidationStatus = Validation.Validated };
        Add("app", "Application", "application"); Add("app2", "Portail", "application"); Add("ancien", "SRV-ANCIEN", server);
        Add("proj", "Projet", repo.Metamodel.TypeKeysWith(CoreRoles.Project).First());
        if (repo.Metamodel.Property("adresse-ip") is null) repo.Metamodel.PropertyDefinitions.Add(new() { Key = "adresse-ip", Label = "Adresse IP", DataType = PropertyTypes.Text, Infrastructure = true });
        repo.Relationships["local"] = new Relationship { Id = "local", TypeKey = "flux", SourceId = "app", TargetId = "ancien", Source = "saisie" };
        repo.Scenarios["s"] = new Scenario
        {
            Id = "s", ProjectId = "proj", Name = "Remplacement", Status = ScenarioStatus.Retained, CreatedBy = "paul",
            Envisioned = { ["env"] = new ArchObject { Id = "env", Name = "SRV-NEUF", TypeKey = server, Source = "scénario", ValidatedBy = "faux", ExternalRefs = { ["cmdb"] = "faux" }, Properties = [new() { Key = "adresse-ip", Value = "10.0.0.2" }] } },
            Steps =
            {
                new TrajectoryStep { Id = "e1", Name = "Bascule", Order = 1, Changes = { new() { Id = "r", Op = ChangeOps.Replace, ElementId = "ancien", ReplacementId = "env" } } },
                new TrajectoryStep { Id = "e2", Name = "Suite", Order = 2, Changes = { new() { Id = "m2", Op = ChangeOps.Modify, ElementId = "env", NewName = "Suivant" } } },
            },
        };
        return repo;
    }

    private static string Server(Repository repo) => repo.Metamodel.Transcoding.Elements.First(e => e.ArchimateType == "Node").TypeKey;
    private static void Throws<T>(Action action, string why) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException("Exception attendue : " + why);
    }
    private static string State(Repository repo) => JsonSerializer.Serialize(new { repo.Objects, repo.Relationships, repo.Scenarios });
    private static PublishLine Differs(string reason, params (string, string)[] values) => new(null, PublishVerdicts.Different, values.Select(v => new PublishValue(v.Item1, v.Item2)).ToList(), reason);
    private static PublishLine NotDone(string reason) => new(null, PublishVerdicts.NotDone, null, reason);

    private static PublishInput Input(Repository repo, string s, string step, Dictionary<string, PublishLine>? except = null) =>
        new(Day, repo.Scenarios[s].Steps.Single(x => x.Id == step).Changes
            .Select(c => (except?.GetValueOrDefault(c.Id) ?? new PublishLine(null, PublishVerdicts.AsPlanned, null, null)) with { ChangeId = c.Id }).ToList(), null, null, null);

    private static PublishPlan Preview(Repository repo, string s, string step, PublishInput input, DateTime? now = null) => StepPublishing.Plan(repo, s, step, input, "vera", now ?? Now);

    private static PublishPlan Publish(Repository repo, string s, string step, Dictionary<string, PublishLine>? except = null, Dictionary<string, string>? identities = null)
    {
        Equal(null, StepPublishing.Closed(repo, s, step)?.Message);
        var plan = Preview(repo, s, step, Input(repo, s, step, except) with { Identities = identities });
        Equal("", string.Join(" | ", plan.Problems.Select(p => p.Message)));
        plan.Write(repo);
        return plan;
    }

    private sealed class Flaky(JsonFileStore inner) : IRepositoryStore
    {
        public bool SaveFails, BackupFails;
        public int PersistedJournalCount => inner.PersistedJournalCount;
        public Repository Load() => inner.Load();
        // Le journal part le premier, comme dans le vrai stockage : c'est le référentiel qui échoue.
        public void Save(Repository r) { if (SaveFails) { inner.SaveJournal(r); throw new IOException("échec simulé"); } inner.Save(r); }
        public void SaveJournal(Repository r) => inner.SaveJournal(r);
        public BackupInfo Backup(Repository r, string reason, DateTime now) => BackupFails && reason == BackupReasons.Publication ? throw new IOException("échec simulé") : inner.Backup(r, reason, now);
        public List<BackupInfo> Backups() => inner.Backups();
        public string? BackupPath(string? name) => inner.BackupPath(name);
        public Repository ReadBackup(string path) => inner.ReadBackup(path);
    }
}
