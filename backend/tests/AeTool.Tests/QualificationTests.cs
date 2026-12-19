using System.Net;
using System.Text.Json;
using AeTool.Api;
using AeTool.Application.Qualification;
using AeTool.Core;
using AeTool.Api.Storage;
using Microsoft.Extensions.DependencyInjection;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

public static class QualificationTests
{
    public static void Run()
    {
        Test("Sessions draw.io : isolation des ateliers, des comptes et des versions", () =>
        {
            using var rig = new WorkflowApiTests.Rig();
            const string path = "/api/import/drawio/sessions";
            var state = JsonSerializer.Serialize(new { fileName = "atelier.drawio",
                content = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(DrawioTests.Page())),
                choices = new { }, sameDrawing = new { }, rules = Array.Empty<string>() });
            var member = rig.Contributor;
            var input = new { name = "Processus", version = 0, state };
            Equal(HttpStatusCode.Forbidden, rig.Reader.Get(path).StatusCode);
            Equal(HttpStatusCode.BadRequest, member.Post(path, new { name = "vide", version = 0, state = "{}" }).StatusCode);
            var id = WorkflowApiTests.Client.Json(member.Post(path, input)).GetProperty("id").GetGuid();
            var url = path + "/" + id;
            Equal(1, member.GetJson(path).GetArrayLength());
            Equal(state, member.GetJson(url).GetProperty("state").GetString());
            Equal(HttpStatusCode.NotFound, rig.Admin.Get(url).StatusCode);
            Equal(HttpStatusCode.Forbidden, member.Get("/api/import/qualification/" + id).StatusCode);
            var update = new { id, version = 1, name = "V2", state };
            Equal(HttpStatusCode.OK, member.Post(path, update).StatusCode);
            Equal(HttpStatusCode.Conflict, member.Post(path, update).StatusCode);
            var adminId = WorkflowApiTests.Client.Json(rig.Admin.Post(path, input)).GetProperty("id").GetGuid();
            Equal(HttpStatusCode.NotFound, rig.Admin.Get("/api/import/qualification/" + adminId).StatusCode);
            Equal(0, rig.Admin.GetJson("/api/import/qualification").GetArrayLength());
        });

        Test("Qualification : dépendances différées, lien vers lien, vue complète et rejeu", () =>
        {
            var batch = new IntegrateBatch(new ArchiBatchReader(), TimeProvider.System);
            var repo = new Repository();
            var xml = Fixtures.Model();
            string[] links = ["id-r5", "id-r3"];
            string[] views = ["id-v-cible", "id-v-pos"];
            BatchEntry[] entries = [new("id-itsm", "application"), new("id-report", "application"),
                new("id-ticket", "objet-donnees"), new("id-cap", "capacite")];
            var pending = batch.Execute(repo, xml, [], "test", false, links, views);
            Equal(4, pending.Pending.Count);
            Equal(0, repo.Diagrams.Count + repo.Relationships.Count);
            var preview = batch.Execute(repo, xml, entries, "test", true, links, views);
            Equal(8, preview.Added, string.Join(" / ", preview.Pending.Concat(preview.Conflicts)));
            Equal(0, repo.Objects.Count + repo.Diagrams.Count + repo.Relationships.Count);
            Equal(4, batch.Execute(repo, xml, entries, "test", false, [], []).Added);
            Equal(4, batch.Execute(repo, xml, [], "test", false, links, views).Added);
            Equal("id-r3", repo.Relationships["id-r5"].TargetId);
            Equal("id-r3", repo.Diagrams["id-v-cible"].Connections.Single().RelationshipId);
            Equal(3, repo.Diagrams["id-v-pos"].AllNodes().Count());
            Equal(4, batch.Execute(repo, xml, [], "test", false, links, views).Unchanged);
            repo.Diagrams["id-v-pos"].Name = "Fiche locale";
            repo.Relationships["id-r3"].Name = "Flux local";
            var retry = batch.Execute(repo, xml, [], "test", false, links, views);
            Equal(2, retry.Conflicts.Count);
            Equal(2, retry.Pending.Count);
            Equal("Fiche locale", repo.Diagrams["id-v-pos"].Name);
            Equal("Flux local", repo.Relationships["id-r3"].Name);
        });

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
            Equal(HttpStatusCode.BadRequest, admin.Post(apply, new { version = 1, entries = choices, relationIds = new[] { "id-r3" } }).StatusCode);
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
