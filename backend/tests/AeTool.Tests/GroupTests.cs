using AeTool.Application.Groups;
using System.Net;
using AeTool.Connectors;
using AeTool.Core;
using System.Text.Json;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class GroupTests
{
    private static SourceProfile Profile() => new()
    {
        Key = "parc", Label = "Parc", Kind = SourceProfile.KindFile, SourceIsMaster = true,
        Mapping = new()
        {
            IdField = "Code matériel", NameField = "Nom", TypeField = "Catégorie",
            Types = [new() { SourceValue = "Poste de travail", TypeKey = "equipement" }],
            Fields = new[] { "Direction", "Usage", "Statut" }.Select(x => new FieldMapping { SourceField = x, PropertyKey = "parc." + Text.Key(x), Label = x }).ToList()
        }
    };

    private static void Sync(Repository repo, string csv, bool first)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(csv));
        var profile = Profile();
        var rows = SourceRecords.From(TabularReader.Read(stream, "parc.csv").Rows, profile.Mapping).Records;
        var request = new ApplyRequest();
        if (first) foreach (var r in rows) request.Decisions.Add(new() { ExternalId = r.ExternalId, Action = DecisionAction.Create });
        Reconciler.Apply(repo, profile, Reconciler.Compare(repo, profile, rows), rows, request, "test");
    }

    public static Repository Demo(string dir)
    {
        var repo = new Repository();
        repo.Objects["profil"] = new ArchObject { Id = "profil", TypeKey = "equipement", Source = "archi", Name = "PC bureautiques DRH" };
        Sync(repo, File.ReadAllText(Path.Combine(dir, "hydreane-groupes.csv")), true);
        GroupMembership.Save(repo, "profil", new("equipement", false, [
            new("parc.direction", "equals", "DRH"), new("parc.usage", "equals", "bureautique"),
            new("parc.statut", "equals", "En service")], [], []), "test");
        return repo;
    }

    public static void Run()
    {
        var dir = ExampleDatasetTests.Locate()!;
        Test("Groupes : droits, simulation sans écriture et désactivation sans perte de fiche", () =>
        {
            var model = Demo(dir);
            using var rig = new WorkflowApiTests.Rig(path => new AeTool.Api.Storage.JsonFileStore(path).Save(model));
            const string url = "/api/groups/profil";
            var reader = rig.Account("lecteurparc", AeTool.Api.Auth.Roles.Reader, ReadScope.All);
            var rule = model.DynamicGroups["profil"] with { Criteria = [new("@name","starts","PC-DAF")] };
            Equal(HttpStatusCode.Forbidden, reader.Put(url, rule).StatusCode);
            True(!rig.Reader.Get(url).Content.ReadAsStringAsync().Result.Contains("PC-RH-101"), "périmètre métier");
            Equal(HttpStatusCode.OK, rig.Contributor.Post(url + "/preview", rule).StatusCode);
            int Count() => reader.GetJson(url).GetProperty("result").GetProperty("members").GetArrayLength();
            Equal(2, Count(), "simulation");
            Equal(HttpStatusCode.OK, rig.Contributor.Put(url, rule).StatusCode);
            Equal(1, Count(), "modification enregistrée");
            Equal(HttpStatusCode.NoContent, rig.Contributor.Send(HttpMethod.Delete, url).StatusCode);
            Equal(HttpStatusCode.OK, rig.Contributor.Get("/api/objects/profil").StatusCode);
        });
        Test("Groupes : le rapprochement CMDB recalcule sans modifier le modèle Archi", () =>
        {
            var repo = Demo(dir);
            var view = GroupMembership.Read(repo, "profil");
            Equal(null, DynamicGroups.Validate(repo, "profil", view.Rule!));
            Equal(6, view.Result!.Total);
            Equal(2, view.Result.Members.Count);
            Equal("PC-RH-103", view.Result.Unknown.Single().Name);
            var csv = File.ReadAllText(Path.Combine(dir, "hydreane-groupes.csv"));
            Sync(repo, csv.Replace("PC-RH-101;Poste de travail;DRH", "PC-RH-101;Poste de travail;DAF"), false);
            Equal("PC-RH-106", GroupMembership.Read(repo, "profil").Result!.Members.Single().Name);
            Equal(0, repo.ActiveRelationships.Count());
            var homonym = new SourceRecord("autre", repo.Objects["profil"].Name, "Poste de travail", new());
            True(Reconciler.Compare(repo, Profile(), [homonym]).Lines.Single().ObjectId != "profil", "pas de rapprochement à un groupe");
            using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(repo));
            var copy = RepositoryUpgrader.Read(stream, out var upgraded);
            Equal(1, GroupMembership.Read(copy, "profil").Result!.Members.Count);
            GroupMembership.Save(copy, "profil", null, "test");
            Equal(7, copy.ActiveObjects.Count());
        });
        Test("Groupes : règles OU, exceptions, archives et données manquantes", () =>
        {
            var repo = Demo(dir);
            string Id(string n) => repo.ActiveObjects.Single(o => o.Name.EndsWith(n)).Id;
            var rule = new GroupRule("equipement", true, [new("@name","starts","PC-DAF"),new("parc.usage","contains","Mét")], [Id("101")], [Id("102")]);
            var result = DynamicGroups.Evaluate(repo, "profil", rule);
            Equal(2, result.Members.Count);
            Equal(1, result.Unknown.Count);
            Equal(1, result.Excluded.Count);
            True(DynamicGroups.Validate(repo,"profil",rule with { Include = rule.Exclude }) != null, "exceptions contradictoires");
            True(DynamicGroups.Validate(repo,"profil",rule with { Criteria = [] }) != null, "règle vide");
            repo.Objects[Id("104")].Archived = true;
            Equal(5, DynamicGroups.Evaluate(repo, "profil", rule with { Criteria = [new("@source","equals","parc")], Exclude = [] }).Members.Count);
        });
    }
}
