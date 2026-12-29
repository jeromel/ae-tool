using AeTool.Application.Opinions;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class OpinionBasisTests
{
    public static void Run()
    {
        Console.WriteLine("Dossier de l’avis d’architecture (039)");
        Test("Projet actif et scénario rattaché au projet", () =>
        {
            var repo = Dossier();
            Reject("absent", null, "projectId");
            Reject("App", null, "projectId");
            Reject("P", "absent", "scenarioId");
            Reject("P", " ", "scenarioId");
            Reject("Q", "S", "scenarioId");
            repo.Objects["P"].Archived = true;
            Reject("P", "S", "projectId");

            void Reject(string project, string? scenario, string parameter)
            {
                try { OpinionBasis.Capture(repo, project, scenario); }
                catch (ArgumentException e) { Equal(parameter, e.ParamName); return; }
                throw new Exception("Périmètre invalide accepté");
            }
        });
        Test("Le jeton de relecture porte sur le texte : la même version restaurée avec un autre texte est à relire", () =>
        {
            var book = new Book(Dossier());
            var now = DateTimeOffset.UnixEpoch;
            string Token() => System.Text.Json.JsonSerializer.SerializeToElement(OpinionReview.Read(book, "P", null))[0].GetProperty("token").GetString()!;
            var text = new OpinionText("conforme", "Lu", Verdict: "favorable");
            var id = OpinionReview.Prepare(book, new Draft("P", null, text), "paul", now);
            var token = Token();
            Equal(token, Token(), "stable");
            book.Items[id] = book.Items[id] with { Text = text with { Justification = "Autre texte" } };
            try { OpinionReview.Act(book, id, "rendre", new Review(1, token, true), "vera", now); throw new Exception("rendu sur un texte non relu"); }
            catch (OpinionConflict) { }
            OpinionReview.Act(book, id, "rendre", new Review(1, Token(), true), "vera", now);
            Equal("rendu", book.Items[id].Status);
        });
        Test("La même personne se reconnaît à son compte, même quand son nom de connexion change", () =>
        {
            foreach (var (name, account, preparer, same) in new[] {
                ("paul.nouveau", "c1", "c1", true), ("paul", "c2", "c1", false), ("paul", "c1", null, true), ("vera", "c2", null, false) })
            {
                var book = new Book(Dossier());
                var now = DateTimeOffset.UnixEpoch;
                System.Text.Json.JsonElement Row() => System.Text.Json.JsonSerializer.SerializeToElement(OpinionReview.Read(book, "P", null))[0];
                var id = OpinionReview.Prepare(book, new Draft("P", null, new OpinionText("conforme", "Lu", Verdict: "favorable")), "paul", now, preparer);
                OpinionReview.Act(book, id, "rendre", new Review(1, Row().GetProperty("token").GetString(), true), name, now, account);
                Equal(same, Row().GetProperty("samePerson").GetBoolean(), $"{name} {account} {preparer}");
                True(!Row().GetRawText().Contains("ActorId") && !Row().GetRawText().Contains("PreparedById"), "l'identifiant de compte ne sort pas");
            }
        });
        Test("Un caractère qui change l'ordre de lecture est refusé ; les retours à la ligne d'un texte restent permis", () =>
        {
            new OpinionText(Justification: "Ligne 1\nLigne 2", Reservations: [new("À faire\nensuite", "Équipe", default)]).Validate(false);
            foreach (var bad in new[] { new OpinionText(Justification: "non \u202Eelbarovaf"), new OpinionText(Reason: "a\0b"),
                new OpinionText(Reservations: [new("Condition", "Équipe\nVerdict : favorable", default)]) })
            {
                try { bad.Validate(false); }
                catch (ArgumentException) { continue; }
                throw new Exception("caractère accepté");
            }
        });
        Test("Une section change quand son contenu métier change", () =>
        {
            var repo = Dossier();
            var before = OpinionBasis.Capture(repo, "P", "S");
            repo.Objects["P"].Documentation = "Objectif modifié";
            ChangeOnly(before, OpinionBasis.Capture(repo, "P", "S"), "Projet");
            before = OpinionBasis.Capture(repo, "P", "S");
            repo.Scenarios["S"].Steps[0].Date = new DateOnly(2028, 1, 15);
            ChangeOnly(before, OpinionBasis.Capture(repo, "P", "S"), "Scénarios et étapes");
            before = OpinionBasis.Capture(repo, "P", "S");
            repo.Impacts[0].Nature = "Évolution";
            ChangeOnly(before, OpinionBasis.Capture(repo, "P", "S"), "Impacts");
            before = OpinionBasis.Capture(repo, "P", "S");
            repo.Impacts.Add(new ProjectImpact { ProjectId = "Q", ObjectId = "App" });
            ChangeOnly(before, OpinionBasis.Capture(repo, "P", "S"), "Adhérences");
        });
        Test("Points d’attention calculés pour le scénario retenu uniquement", () =>
        {
            var repo = Dossier();
            var before = OpinionBasis.Capture(repo, "P", "S");
            True(before.ContainsKey("Points d’attention"), "points disponibles");
            repo.Objects["Interface"].Set(AccessPoints.Exposure, AccessPoints.Internet);
            ChangeOnly(before, OpinionBasis.Capture(repo, "P", "S"), "Points d’attention");
            True(!OpinionBasis.Capture(repo, "P", null).ContainsKey("Points d’attention"), "projet entier");
            foreach (var status in new[] { ScenarioStatus.Draft, ScenarioStatus.Proposed, ScenarioStatus.Rejected })
            {
                repo.Scenarios["S"].Status = status;
                True(!OpinionBasis.Capture(repo, "P", "S").ContainsKey("Points d’attention"), status);
            }
        });
        Test("Les propriétés CMDB et le support ne font pas varier le dossier", () =>
        {
            var repo = Dossier();
            repo.FieldOrigins["Interface"] = new()
            {
                [AccessPoints.Exposure] = new FieldOrigin { Authority = "inventaire" },
            };
            var change = repo.Scenarios["S"].Steps[0].Changes[0];
            change.Set = [new PropertyValue { Key = "cmdb:etiquette", Value = "A" }];
            var today = new DateOnly(2028, 1, 1);
            var scope = ProjectScope.Build(repo, "P");
            True(Attention.Of(repo, scope, today).Any(p => p.Code == "E2"), "point de support dans le dossier ordinaire");
            var before = OpinionBasis.Capture(repo, "P", "S");
            repo.Objects["Socle"].Set(Obsolescence.EndOfSupport, "2038-01-11");
            True(!Attention.Of(repo, scope, today).Any(p => p.Code == "E2"), "point de support levé dans le dossier ordinaire");
            repo.Objects["P"].Set("cmdb:numero-serie", "1234");
            repo.Objects["Interface"].Set(AccessPoints.Exposure, AccessPoints.Internet);
            change.Set[0].Value = "B";
            ChangeOnly(before, OpinionBasis.Capture(repo, "P", "S"));
            Equal(AccessPoints.Internet, repo.Objects["Interface"].Get(AccessPoints.Exposure), "référentiel intact");
        });
        Test("Le choix du scénario isole sa chaîne et les collections non ordonnées", () =>
        {
            var repo = Dossier();
            var before = OpinionBasis.Capture(repo, "P", "S");
            var project = OpinionBasis.Capture(repo, "P", null);
            repo.Scenarios.Add("T", new Scenario { Id = "T", ProjectId = "P", Status = ScenarioStatus.Draft, Name = "Autre piste" });
            ChangeOnly(before, OpinionBasis.Capture(repo, "P", "S"));
            ChangeOnly(project, OpinionBasis.Capture(repo, "P", null), "Scénarios et étapes");
            repo.Objects = repo.Objects.Reverse().ToDictionary(x => x.Key, x => x.Value);
            repo.Relationships = repo.Relationships.Reverse().ToDictionary(x => x.Key, x => x.Value);
            repo.Impacts.Reverse();
            ChangeOnly(before, OpinionBasis.Capture(repo, "P", "S"));
        });
    }

    private static void ChangeOnly(Dictionary<string, string> expected, Dictionary<string, string> actual, params string[] changed)
    {
        Equal(expected.Count, actual.Count, "nombre de sections");
        foreach (var (section, before) in expected)
            Equal(changed.Contains(section), before != actual[section], section);
    }

    private static Repository Dossier()
    {
        var repo = new Repository();
        Add("P", "projet");
        Add("Q", "projet");
        Add("App", "application");
        Add("Interface", AccessPoints.TypeKey);
        Add("Socle", "logiciel-systeme");
        repo.Relationships["acces"] = new Relationship { Id = "acces", TypeKey = "composition", SourceId = "App", TargetId = "Interface" };
        repo.Relationships["socle"] = new Relationship { Id = "socle", TypeKey = "composition", SourceId = "Socle", TargetId = "App" };
        repo.Impacts.Add(new ProjectImpact { ProjectId = "P", ObjectId = "App" });
        repo.Impacts.Add(new ProjectImpact { ProjectId = "P", ObjectId = "Socle" });
        repo.Scenarios["S"] = new Scenario
        {
            Id = "S", ProjectId = "P", Status = ScenarioStatus.Retained,
            Steps = [new TrajectoryStep
            {
                Id = "J", Order = 1,
                Changes = [new TrajectoryChange { Id = "C", Op = ChangeOps.Modify, ElementId = "App", NewName = "Application modifiée" }],
            }],
        };
        return repo;

        void Add(string id, string type) => repo.Objects[id] = new ArchObject { Id = id, TypeKey = type, Name = id };
    }

    private sealed class Book(Repository repo) : IOpinionBook
    {
        public Dictionary<string, ArchitectureOpinion> Items { get; } = new();
        public IEnumerable<ArchitectureOpinion> Entries => Items.Values;
        public ILookup<string, OpinionDecision> ReadDecisions() => Array.Empty<OpinionDecision>().ToLookup(d => d.Id);
        public Dictionary<string, string> Capture(string projectId, string? scenarioId) => OpinionBasis.Capture(repo, projectId, scenarioId);
        public void Save(ArchitectureOpinion opinion) => Items[opinion.Id] = opinion;
    }
}
