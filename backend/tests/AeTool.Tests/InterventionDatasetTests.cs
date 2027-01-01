using AeTool.Application.Trajectories;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class InterventionDatasetTests
{
    private const string Project = "id-1e234036189855199b23efe756fbb337";
    private const string Planned = "scn-fac-intervention-prevue";
    private const string PlannedStep = "etp-fac-intervention-prevue-j1";
    private const string PlannedVm = "env-fac-prevu-vm-02";
    private const string PlannedFlow = "chg-fac-prevu-flux";
    private const string Actual = "scn-fac-intervention-constat";
    private const string ActualStep = "etp-fac-intervention-constat-j1";
    private const string ActualVm = "env-fac-reel-vm-03";
    private const string ActualFlow = "chg-fac-reel-flux";
    private const string ExistingFact = "id-55bb877fe53d5b3d95a60eb93a64c50b";
    private const string ExistingFin = "id-8f055c3a99a7543ca8008cdbe937a767";

    public static void Run()
    {
        Console.WriteLine("Jeu Hydréane : intervention terrain");
        var dir = ExampleDatasetTests.Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable, contrôles ignorés)"); return; }

        Test("le pack charge les scénarios ITSM et facturation sans écrasement au rejeu", () =>
        {
            var repo = Load(dir, withItsm: true);
            Equal(6, repo.Scenarios.Count, "quatre scénarios ITSM et migration, deux scénarios facturation");
            Equal(ScenarioStatus.Proposed, repo.Scenarios[Planned].Status, "le prévu est proposé, sans décision de comité");
            Equal(ScenarioStatus.Draft, repo.Scenarios[Actual].Status, "le cas terrain reste un brouillon de démonstration");
            Equal(null, repo.Scenarios[Actual].StartScenarioId, "la copie terrain est autonome, pas une variante");
            var replay = Import(dir, repo, "trajectoires-prj-fac.json");
            Equal(2, replay.Counts[TrajectoryImporter.Category].Updated, "deux scénarios remplacés");
            Equal(0, replay.Counts[TrajectoryImporter.Category].Added, "aucun doublon");
            Equal(0, replay.Counts[TrajectoryImporter.Category].Archived, "aucun scénario retiré");
            Equal(6, repo.Scenarios.Count, "les scénarios ITSM sont conservés");
        });

        Test("le prévu et la copie terrain projettent trois serveurs sans modifier l'existant ni se rejouer", () =>
        {
            var repo = Load(dir);
            var before = System.Text.Json.JsonSerializer.Serialize(new { repo.Objects, repo.Relationships });
            var planned = Projection.Build(repo, Planned, PlannedStep);
            var actual = Projection.Build(repo, Actual, ActualStep);
            foreach (var id in new[] { ExistingFact, ExistingFin, PlannedVm })
                True(planned.Repo.ActiveObjects.Any(o => o.Id == id), "serveur présent dans le prévu : " + id);
            foreach (var id in new[] { ExistingFact, ExistingFin, ActualVm })
                True(actual.Repo.ActiveObjects.Any(o => o.Id == id), "serveur présent dans la copie terrain : " + id);
            Equal("VM-FACT-02", planned.Repo.Objects[PlannedVm].Name, "nom prévu");
            Equal("192.0.2.20", planned.Repo.Objects[PlannedVm].Get("adresse-ip"), "adresse prévue");
            Equal(null, repo.Metamodel.DestinationPort(planned.Repo.Relationships[PlannedFlow]), "port prévu inconnu");
            Equal("2027-04-15", planned.Step.Date?.ToString("yyyy-MM-dd"), "date prévue");
            Equal("VM-FACT-03", actual.Repo.Objects[ActualVm].Name, "nom de la copie terrain");
            Equal("192.0.2.21", actual.Repo.Objects[ActualVm].Get("adresse-ip"), "adresse de la copie terrain");
            Equal("TCP 1433", repo.Metamodel.DestinationPort(actual.Repo.Relationships[ActualFlow]), "port de la copie terrain");
            Equal("2027-04-16", actual.Step.Date?.ToString("yyyy-MM-dd"), "date de la copie terrain");
            True(!actual.Repo.Objects.ContainsKey(PlannedVm) && !actual.Repo.Relationships.ContainsKey(PlannedFlow), "la copie terrain ne rejoue pas le prévu");
            True(!repo.Objects.ContainsKey(PlannedVm) && !repo.Objects.ContainsKey(ActualVm), "aucun serveur envisagé dans l'existant");
            Equal(before, System.Text.Json.JsonSerializer.Serialize(new { repo.Objects, repo.Relationships }), "existant intact après les deux projections");
        });

        Test("la page projet actuelle distingue le scénario proposé de la copie terrain en brouillon", () =>
        {
            var repo = Load(dir);
            var page = ProjectPage.Build(repo, Project, new DateOnly(2027, 4, 17))!;
            Equal(Planned, page.Scenarios.Single().Id, "seul le scénario proposé est étudié");
            Equal(0, page.Milestones.Count, "aucun jalon sans scénario retenu");
            Equal(0, page.Changes.Count, "aucun changement P5 sans scénario retenu");
            Equal(0, page.States.Count, "aucune cartographie P4 sans scénario retenu");
            var scope = ProjectScope.Build(repo, Project);
            Equal(1, scope.Ids.Count, "l'export statique actuel se limite au projet");
            True(scope.Contains(Project), "le projet reste présent dans son export");
        });

        Test("l'extrait 041 de la copie terrain expose les champs actuels, pas les propriétés techniques ni le port", () =>
        {
            var repo = Load(dir);
            var content = OfflineScenario.Capture(repo, Actual);
            Equal(1, content.Steps.Count, "une étape dans la copie autonome");
            Equal(2, content.Steps[0].Changes.Count, "un objet et un flux cités");
            Equal(2, content.Objects.Count, "seuls le nom et la description de l'objet envisagé");
            var fields = OfflineScenario.Fields(repo, Actual);
            True(fields.ContainsKey($"objet:{ActualVm}:nom"), "le nom reste modifiable");
            True(fields.ContainsKey($"etape:{ActualStep}:date"), "la date reste modifiable");
            True(fields.Keys.All(k => !k.Contains("adresse-ip") && !k.Contains("flow.destination-port")), "l'IP et le port ne sont pas des champs hors ligne 041");
        });
    }

    private static Repository Load(string dir, bool withItsm = false)
    {
        var repo = new Repository();
        using (var s = File.OpenRead(Path.Combine(dir, "hydreane-referentiel.xml"))) ArchimateExchange.Import(s, repo);
        if (withItsm) Import(dir, repo, "trajectoires-prj-itsm.json");
        Import(dir, repo, "trajectoires-prj-fac.json");
        return repo;
    }

    private static ImportReport Import(string dir, Repository repo, string file)
    {
        using var s = File.OpenRead(Path.Combine(dir, file));
        var report = TrajectoryImporter.Import(s, repo, "test");
        Equal(0, report.Anomalies.Count(a => a.Severity == "erreur"), string.Join(" ; ", report.Anomalies.Select(a => a.Message)));
        return report;
    }
}
