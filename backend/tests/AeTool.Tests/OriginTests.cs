using AeTool.Application.Origins;
using AeTool.Connectors;
using AeTool.Core;
using System.Net;
using System.Text.Json;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class OriginTests
{
    private const string Field = "parc.direction";
    private const string Id = "id-parc-hyd-101";
    private static SourceProfile Inventory() => new()
    {
        Key = "inventaire", Label = "Inventaire des affectations", Kind = SourceProfile.KindFile,
        Mapping = new()
        {
            IdField = "Code inventaire", NameField = "Poste", TypeField = "Famille", DefaultTypeKey = "equipement",
            Fields = [new FieldMapping { SourceField = "Direction utilisatrice", PropertyKey = Field }]
        }
    };

    private static void Import(Repository repo, string csv, ApplyRequest request)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(csv));
        var profile = Inventory();
        var rows = SourceRecords.From(TabularReader.Read(stream, "inventaire.csv").Rows, profile.Mapping).Records;
        Reconciler.Apply(repo, profile, Reconciler.Compare(repo, profile, rows), rows, request, "test");
    }

    public static Repository Demo(string dir)
    {
        var repo = GroupTests.Demo(dir);
        Import(repo, File.ReadAllText(Path.Combine(dir, "hydreane-affectations.csv")), new ApplyRequest { AcceptProposals = true });
        return repo;
    }

    public static void Run()
    {
        var dir = ExampleDatasetTests.Locate()!;
        var csv = File.ReadAllText(Path.Combine(dir, "hydreane-affectations.csv"));
        Test("Origines : deux identités externes, conflit sans écrasement, choix persistant et gel local", () =>
        {
            var repo = Demo(dir);
            var obj = repo.Objects[Id];
            OriginField Current() => OriginReview.Read(repo, obj).Single(f => f.Key == Field);
            var field = Current();
            True(field.Conflict && field.Values.Count == 2, "deux sources");
            Equal("DRH", field.Current);
            var other = field.Values.Single(v => v.Source == "inventaire");
            Equal("INV-401", other.ExternalId);
            Equal("Informatique/Postes/Portables", other.Category);
            Equal("Direction utilisatrice", other.Column);
            Import(repo, csv, new());
            Equal(field.Token, Current().Token, "rejeu stable");
            True(OriginReview.Decide(repo, obj, new(Field, "inventaire", field.Token), "admin"), "choix");
            Equal("DAF", Current().Current);
            True(!OriginReview.Decide(repo, obj, new(Field, "parc", field.Token), "admin"), "choix périmé");
            Import(repo, csv.Replace(";DAF", ";Achats"), new());
            Equal("Achats", Current().Current);
            True(OriginReview.Decide(repo, obj, new(Field, FieldOrigin.Local, Current().Token), "admin"), "gel");
            Import(repo, csv, new());
            Equal("Achats", Current().Current);
            using var json = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(repo));
            repo = RepositoryUpgrader.Read(json, out _);
            obj = repo.Objects[Id];
            Equal(FieldOrigin.Local, Current().Authority);
            Import(repo, csv, new() { Decisions = [new() { Action = DecisionAction.Unlink, ExternalId = "INV-401" }] });
            True(!Current().Conflict && !OriginReview.Decide(repo, obj, new(Field, "inventaire", Current().Token), "admin"), "source déliée");
        });
        Test("Origines : une lecture conserve les observations même après une nouvelle importation", () =>
        {
            var repo = Demo(dir);
            var obj = repo.Objects[Id];
            var snapshot = OriginReview.Read(repo, obj).Single(f => f.Key == Field);
            var before = snapshot.Values.Single(v => v.Source == "inventaire");
            Equal("DAF", before.Value);

            Import(repo, csv.Replace(";DAF", ";Achats"), new());
            var after = OriginReview.Read(repo, obj).Single(f => f.Key == Field);
            Equal("DAF", snapshot.Values.Single(v => v.Source == "inventaire").Value);
            Equal("Achats", after.Values.Single(v => v.Source == "inventaire").Value);
            True(snapshot.Token != after.Token, "le jeton reflète la nouvelle observation");
            True(snapshot.Values is not IList<FieldObservation> { IsReadOnly: false }, "observations en lecture seule");
            True(!OriginReview.Decide(repo, obj, new(Field, "inventaire", snapshot.Token), "admin"), "ancienne observation refusée");
        });
        Test("Origines : une identité ambiguë ne modifie aucune des fiches", () =>
        {
            var repo = Demo(dir);
            var obj = repo.Objects[Id];
            var other = repo.Objects["id-parc-hyd-102"];
            other.ExternalRefs["inventaire"] = "INV-401";
            Import(repo, csv.Replace(";DAF", ";Achats"), new());
            Equal("DRH", obj.Get(Field));
            Equal("DRH", other.Get(Field));
            Equal("DAF", repo.FieldOrigins[Id][Field].Values["inventaire"].Value);
        });
        Test("Origines : arbitrage réservé à l'administration et refus d'une décision périmée", () =>
        {
            using var rig = new WorkflowApiTests.Rig(path => new AeTool.Api.Storage.JsonFileStore(path).Save(Demo(dir)));
            var url = $"/api/objects/{Id}/origins";
            Equal(HttpStatusCode.Forbidden, rig.Contributor.Get(url).StatusCode);
            var row = rig.Admin.GetJson(url).GetProperty("fields").EnumerateArray().Single(r => r.GetProperty("key").GetString() == Field);
            var body = new { key = Field, authority = "inventaire", token = row.GetProperty("token").GetString() };
            Equal(HttpStatusCode.Forbidden, rig.Contributor.Put(url, body).StatusCode);
            Equal(HttpStatusCode.OK, rig.Admin.Put(url, body).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Admin.Put(url, body).StatusCode);
        });
    }
}
