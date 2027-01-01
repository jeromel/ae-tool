using AeTool.Application.Trajectories;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class InterventionDatasetTests
{
    private const string Project = "id-1e234036189855199b23efe756fbb337";
    private const string Departure = "scn-fac-terrain-depart";
    private const string DepartureStep = "etp-fac-terrain-depart-j1";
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
            Equal(7, repo.Scenarios.Count, "quatre scénarios ITSM et migration, trois scénarios facturation");
            Equal(ScenarioStatus.Proposed, repo.Scenarios[Departure].Status, "le départ terrain est proposé, sans décision de comité");
            Equal(ScenarioStatus.Proposed, repo.Scenarios[Planned].Status, "le prévu est proposé, sans décision de comité");
            Equal(ScenarioStatus.Draft, repo.Scenarios[Actual].Status, "le cas terrain reste un brouillon de démonstration");
            Equal(null, repo.Scenarios[Actual].StartScenarioId, "la copie terrain est autonome, pas une variante");
            var replay = Import(dir, repo, "trajectoires-prj-fac.json");
            Equal(3, replay.Counts[TrajectoryImporter.Category].Updated, "trois scénarios remplacés");
            Equal(0, replay.Counts[TrajectoryImporter.Category].Added, "aucun doublon");
            Equal(0, replay.Counts[TrajectoryImporter.Category].Archived, "aucun scénario retiré");
            Equal(7, repo.Scenarios.Count, "les scénarios ITSM sont conservés");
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

        Test("le départ S0 emporte exactement les deux serveurs, leur flux et des vues utiles", () =>
        {
            var repo = Load(dir);
            var (refusal, step) = FieldScenario.Open(repo, Departure, DepartureStep);
            Equal(null, refusal);
            var projected = Projection.Build(repo, Departure, step!);
            True(projected.Repo.ActiveObjects.Any(o => o.Id == ExistingFact) && projected.Repo.ActiveObjects.Any(o => o.Id == ExistingFin), "les deux serveurs existants");
            True(!projected.Repo.Objects.ContainsKey(PlannedVm) && !projected.Repo.Objects.ContainsKey(ActualVm), "aucun troisième ou quatrième serveur au départ");
            var pack = FieldPackCapture.Capture(repo, Departure, step!, null, null);
            Equal(2, pack.Objects.Count(o => o.TypeKey == repo.Objects[ExistingFact].TypeKey), "deux serveurs dans le dossier");
            True(pack.Objects.Any(o => o.Id == ExistingFact) && pack.Objects.Any(o => o.Id == ExistingFin), "les deux identités sont emportées");
            True(pack.Relations.Any(r => r.Id == "id-flux-serveurs-fin"), "le flux modifié est emporté");
            True(pack.Views.Count > 0, "des vues utiles sont emportées");
            var shown = pack.Views.SelectMany(v => v.Nodes).Select(n => n.ElementId).ToHashSet();
            True(shown.Contains(ExistingFact) && shown.Contains(ExistingFin), "les deux serveurs ont une position modifiable");
            True(pack.Objects.All(o => o.Id != PlannedVm && o.Id != ActualVm), "les serveurs des autres scénarios restent hors du pack");
        });

        Test("la page projet actuelle distingue le scénario proposé de la copie terrain en brouillon", () =>
        {
            var repo = Load(dir);
            var page = ProjectPage.Build(repo, Project, new DateOnly(2027, 4, 17))!;
            Equal(2, page.Scenarios.Count, "S0 et S1 sont proposés, T1 reste un brouillon");
            True(page.Scenarios.Any(s => s.Id == Departure) && page.Scenarios.Any(s => s.Id == Planned), "les deux scénarios proposés sont étudiés");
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
