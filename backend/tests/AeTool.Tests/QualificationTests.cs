using System.Net;
using System.Text.Json;
using AeTool.Api;
using AeTool.Api.Storage;
using Microsoft.Extensions.DependencyInjection;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class QualificationTests
{
    public static void Run()
    {
        Test("Qualification : session privée, version, sélection, intégration partielle, reprise et conflit", () =>
        {
            using var rig = new WorkflowApiTests.Rig();
            var admin = rig.Admin;
            var ws = rig.Server.Services.GetRequiredService<Workspace>();
            const string path = "/api/import/qualification";
            var xml = Fixtures.Model().Replace("lifecycle.state", "demo.etat").Replace("project.status", "demo.horslot");
            var choices = new[] { new { key = "id-itsm", typeKey = "application", value = "application" } };
            string State(string source) => JsonSerializer.Serialize(new { xml = source, choices, property = "ae.type", rules = Array.Empty<string>() });
            var state = State(xml);
            var created = admin.Post(path, new { name = "Lot", version = 0, state });
            Equal(HttpStatusCode.OK, created.StatusCode, created.Content.ReadAsStringAsync().Result);
            var id = WorkflowApiTests.Client.Json(created).GetProperty("id").GetGuid();
            var url = path + "/" + id;
            Equal(HttpStatusCode.Forbidden, rig.Reader.Get(path).StatusCode);
            Equal(HttpStatusCode.Forbidden, rig.Contributor.Get(url).StatusCode);
            Equal(HttpStatusCode.NotFound, rig.Account("autre", AeTool.Api.Auth.Roles.Administrator).Get(url).StatusCode);
            Equal(state, admin.GetJson(url).GetProperty("state").GetString());
            Equal(1, admin.GetJson(path).GetArrayLength());
            var apply = url + "/integrer";
            var lot = new { version = 1, entries = choices };
            Equal(HttpStatusCode.Conflict, admin.Post(path, new { id, version = 0, name = "Lot", state }).StatusCode);
            Equal(HttpStatusCode.Conflict, admin.Post(apply + "?etat=x", lot).StatusCode);
            Equal(HttpStatusCode.BadRequest, admin.Post(apply, new { version = 1, entries = new[] { new { key = "id-cap", typeKey = "application" } } }).StatusCode);
            var other = admin.Post(path, new { name = "À revoir", version = 0, state = JsonSerializer.Serialize(
                new { xml, choices, property = "ae.type", excluded = new[] { "id-itsm" } }) });
            var otherId = WorkflowApiTests.Client.Json(other).GetProperty("id").GetGuid();
            Equal(HttpStatusCode.BadRequest, admin.Post(path + "/" + otherId + "/integrer", lot).StatusCode);
            var preview = WorkflowApiTests.Client.Json(admin.Post(url + "/simuler", lot));
            Equal("id-itsm", preview.GetProperty("addedKeys")[0].GetString());
            Equal(0, ws.ReadCurrent((r, _) => r.Objects.Count));
            var first = admin.Post(apply, lot);
            Equal(HttpStatusCode.OK, first.StatusCode, first.Content.ReadAsStringAsync().Result);
            Equal(1, WorkflowApiTests.Client.Json(first).GetProperty("added").GetInt32());
            Equal(1, WorkflowApiTests.Client.Json(admin.Post(apply, lot)).GetProperty("unchanged").GetInt32());
            var saved = new JsonFileStore(Path.Combine(rig.Server.DataDirectory, "referentiel.json")).Load();
            Equal(1, saved.Objects.Count);
            Equal(0, saved.Relationships.Count + saved.Diagrams.Count);
            True(saved.Metamodel.Property("demo.etat") is not null && saved.Metamodel.Property("demo.horslot") is null, "définitions du lot uniquement");
            Equal(HttpStatusCode.OK, admin.Post(path, new { id, version = 1, name = "Lot", state = State(xml.Replace("ITSM-SUITE", "Autre")) }).StatusCode);
            Equal(HttpStatusCode.Conflict, admin.Post(apply, lot).StatusCode);
            var conflict = admin.Post(apply, new { version = 2, entries = choices });
            Equal(1, WorkflowApiTests.Client.Json(conflict).GetProperty("conflicts").GetArrayLength());
            Equal("ITSM-SUITE", ws.ReadCurrent((r, _) => r.Objects["id-itsm"].Name));
        });
    }
}
