using System.Net;
using AeTool.Api.Auth;
using AeTool.Api.Storage;
using AeTool.Application.Projects;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class FieldReturnTests
{
    public static void Run()
    {
        Test("Retour terrain réservé au valideur, sans écrasement du prévu ni rejeu", () =>
        {
            foreach (var method in new[] { "GET", "HEAD", "POST" })
                Equal(AeTool.Api.Auth.Roles.Validator, AccessRules.MinimumRole(method, "/API/RETOURS-TERRAIN/s/e/c/"));
            var repo = Imported(out _, Fixtures.Model(withLegacy: true));
            var original = repo.Objects["id-srv"];
            var s = repo.Scenarios["s"] = new Scenario { Id = "s", ProjectId = "id-proj", Name = "Plan" };
            s.Envisioned["env"] = new ArchObject { Id = "env", Name = "Prévu", Source = "scénario", TypeKey = original.TypeKey };
            var step = new TrajectoryStep { Id = "e", Name = "Étape", Order = 1 };
            s.Steps.Add(step);
            step.Changes.Add(new() { Id = "c", Op = ChangeOps.Replace, ElementId = original.Id, ReplacementId = "env" });
            var def = repo.Metamodel.EnsureProperty("adresse-ip");
            def.Source = "cmdb";
            Equal(0, FieldReturns.Read(repo, "s", "e", "c")!.Fields.Length);
            def.Source = "saisie";
            def.AppliesTo.Clear();
            def.Infrastructure = true;
            ArchObject.StampEntries(repo, DateTime.UtcNow);
            using var rig = new WorkflowApiTests.Rig(path => new JsonFileStore(path).Save(repo));
            const string url = "/api/retours-terrain/s/e/c";
            Equal(HttpStatusCode.Forbidden, rig.Contributor.Get(url).StatusCode);
            Equal(HttpStatusCode.Forbidden, rig.Reader.Get(url).StatusCode);
            Equal(HttpStatusCode.NotFound, rig.Validator.Get(url + "2").StatusCode);
            var review = rig.Validator.GetJson(url);
            var input = new DeploymentObservation(review.GetProperty("version").GetString(), "Constaté", "adresse-ip", "192.0.2.9");
            Equal(HttpStatusCode.Forbidden, rig.Contributor.Post(url, input).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Validator.Post(url, input with { Key = "asset.code" }).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Validator.Post(url, input with { Value = "invalid" }).StatusCode);
            Equal(HttpStatusCode.NoContent, rig.Validator.Post(url, input).StatusCode);
            Equal(HttpStatusCode.Conflict, rig.Validator.Post(url, input).StatusCode);
            var updated = rig.Validator.GetJson(url);
            Equal("Constaté", updated.GetProperty("name").GetString());
            Equal("192.0.2.9", updated.GetProperty("fields")[0].GetProperty("value").GetString());
            var history = updated.GetProperty("history");
            Equal(1, history.GetArrayLength());
            Equal("Prévu", history[0].GetProperty("changes")[0].GetProperty("before").GetString());
            Equal("vera", history[0].GetProperty("user").GetString());
            step.Status = "Livrée";
            True(FieldReturns.Read(repo, "s", "e", "c") == null, "étape livrée fermée");
        });
    }
}
