using System.Net;
using System.Text.Json;
using AeTool.Application.Drawings;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>Dessiner dans l'outil : EF-60 (créer, déposer), EF-62 (relations autorisées), EF-65 (imbriquer, placer).</summary>
public static class CompositionTests
{
    private static Repository Bench()
    {
        var repo = new Repository();
        foreach (var (id, type) in new[] { ("a", "application"), ("b", "application"), ("s", "serveur") })
            repo.Objects[id] = new ArchObject { Id = id, Name = "Objet " + id, TypeKey = type };
        repo.Relationships["r"] = new Relationship { Id = "r", TypeKey = "flux", SourceId = "a", TargetId = "b" };
        return repo;
    }

    private static string Refused(Action act, bool conflict = false)
    {
        try { act(); }
        catch (DrawingRefusedException e) { Equal(conflict, e.Conflict, "nature du refus : " + e.Message); return e.Message; }
        throw new Exception("refus attendu");
    }

    public static void Run()
    {
        Console.WriteLine("Composition d'une vue dans l'outil");

        Test("déposer deux objets montre leur relation connue, sans rien changer au référentiel", () =>
        {
            var repo = Bench();
            var d = EditDrawing.Create(repo, "  Ma vue ", "paul");
            EditDrawing.AddObject(repo, d.Id, "a", null, null, null, true, "paul");
            EditDrawing.AddObject(repo, d.Id, "b", 404, 207, null, true, "paul");
            Equal("Ma vue", d.Name);
            Equal("400,210", $"{d.Nodes[1].X},{d.Nodes[1].Y}", "calé sur la grille");
            var c = d.Connections.Single();
            Equal($"r {d.Nodes[0].Id} {d.Nodes[1].Id}", $"{c.RelationshipId} {c.SourceNodeId} {c.TargetNodeId}", "sens de la relation");
            Equal("3 1", $"{repo.Objects.Count} {repo.Relationships.Count}", "référentiel");
            EditDrawing.AddObject(repo, d.Id, "b", null, null, null, false, "paul");
            Equal(1, d.Connections.Count, "sans les relations, sur demande");
            var spots = d.Nodes.Select(n => (n.X, n.Y)).Distinct().Count();
            Equal(3, spots, "aucune forme posée sur une autre");
        });

        Test("refus : nom vide ou pris, objet inconnu ou archivé, relation qui ne relie pas ces formes", () =>
        {
            var repo = Bench();
            var d = EditDrawing.Create(repo, "Vue", "paul");
            Refused(() => EditDrawing.Create(repo, " ", "paul"));
            Refused(() => EditDrawing.Create(repo, "a\nb", "paul"));
            Refused(() => EditDrawing.Create(repo, "VUE", "paul"));
            Refused(() => EditDrawing.AddObject(repo, d.Id, "x", null, null, null, true, "paul"));
            repo.Objects["s"].Archived = true;
            Refused(() => EditDrawing.AddObject(repo, d.Id, "s", null, null, null, true, "paul"));
            foreach (var o in new[] { "a", "b" }) EditDrawing.AddObject(repo, d.Id, o, null, null, null, false, "paul");
            Refused(() => EditDrawing.ShowRelation(repo, d.Id, "r", d.Nodes[1].Id, d.Nodes[0].Id, "paul"));
            EditDrawing.ShowRelation(repo, d.Id, "r", d.Nodes[0].Id, d.Nodes[1].Id, "paul");
            EditDrawing.ShowRelation(repo, d.Id, "r", d.Nodes[0].Id, d.Nodes[1].Id, "paul");
            Equal(1, d.Connections.Count, "une seule fois");
            EditDrawing.HideRelation(repo, d.Id, d.Connections[0].Id, "paul");
            Equal("0 1", $"{d.Connections.Count} {repo.Relationships.Count}", "retirée du dessin seulement");
            Equal(true, EditDrawing.AddObject(repo, "absente", "a", null, null, null, true, "paul") is null, "vue absente");
        });

        Test("imbriquer : le cadre contient la forme et s'agrandit ; pas de boucle ; sortir la rend au plan", () =>
        {
            var repo = Bench();
            var d = EditDrawing.Create(repo, "Vue", "paul");
            foreach (var o in new[] { "s", "a", "b" }) EditDrawing.AddObject(repo, d.Id, o, null, null, null, true, "paul");
            var (s, a, b) = (d.Nodes[0], d.Nodes[1], d.Nodes[2]);
            EditDrawing.Nest(repo, d.Id, a.Id, s.Id, "paul");
            EditDrawing.Nest(repo, d.Id, b.Id, a.Id, "paul");
            foreach (var (frame, inner) in new[] { (s, a), (a, b) })
                True(inner.X >= frame.X && inner.Y > frame.Y && inner.X + inner.W <= frame.X + frame.W && inner.Y + inner.H <= frame.Y + frame.H, "contenu dans son cadre");
            Refused(() => EditDrawing.Nest(repo, d.Id, s.Id, b.Id, "paul"));
            Refused(() => EditDrawing.Nest(repo, d.Id, s.Id, s.Id, "paul"));
            EditDrawing.Nest(repo, d.Id, b.Id, null, "paul");
            Equal(2, d.Nodes.Count, "sorti du cadre");
            EditDrawing.RemoveNode(repo, d.Id, s.Id, "paul");
            Equal("1 0 3", $"{d.AllNodes().Count()} {d.Connections.Count} {repo.Objects.Count}", "le cadre part avec son contenu et ses liens, pas les objets");
        });

        Test("revenue d'Archi, une vue dessinée ici passe sous sa maîtrise et le rapport le dit ; absente, elle reste", () =>
        {
            var repo = Bench();
            repo.ModelId = "id-m";
            var d = EditDrawing.Create(repo, "Atelier", "paul");
            EditDrawing.AddObject(repo, d.Id, "a", null, null, null, true, "paul");
            var xml = ArchimateExchange.Export(repo).ToString();
            ImportReport Import() { using var s = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)); return ArchimateExchange.Import(s, repo); }
            var report = Import();
            Equal("archi", repo.Diagrams[d.Id].Source, "maître");
            True(report.Notes.Any(n => n.Contains("vue(s) dessinée(s)") && n.Contains("Atelier")), "dit au rapport");
            var other = EditDrawing.Create(repo, "Autre", "paul");
            True(!Import().Notes.Any(n => n.Contains("vue(s) dessinée(s)")) && !other.Archived, "la vue absente du fichier reste");
        });

        Test("une relation d'un objet vers lui-même ne relie pas ses copies ; un dépôt hors du cadre y est ramené", () =>
        {
            var repo = Bench();
            repo.Relationships["soi"] = new Relationship { Id = "soi", TypeKey = "flux", SourceId = "a", TargetId = "a" };
            var d = EditDrawing.Create(repo, "Vue", "paul");
            for (var i = 0; i < 3; i++) EditDrawing.AddObject(repo, d.Id, "a", null, null, null, true, "paul");
            Equal(0, d.Connections.Count, "liens");
            EditDrawing.AddObject(repo, d.Id, "s", 99000, 99000, d.Nodes[0].Id, true, "paul");
            True(d.Nodes[0].W < 1000 && d.Nodes[0].H < 1000, "cadre raisonnable");
        });

        Test("un dessin reste borné : profondeur, liens, tailles ; un refus ne laisse aucune trace", () =>
        {
            var repo = Bench();
            var d = EditDrawing.Create(repo, "Vue", "paul");
            string State() => System.Text.Json.JsonSerializer.Serialize(d);
            string? parent = null;
            for (var i = 0; i < EditDrawing.MaxDepth; i++)
            {
                EditDrawing.AddObject(repo, d.Id, "a", null, null, parent, false, "paul");
                parent = d.AllNodes().Last().Id;
            }
            var before = State();
            Refused(() => EditDrawing.AddObject(repo, d.Id, "a", null, null, parent, false, "paul"));
            EditDrawing.AddObject(repo, d.Id, "s", null, null, null, false, "paul");
            Refused(() => EditDrawing.Nest(repo, d.Id, d.Nodes[1].Id, parent, "paul"));
            EditDrawing.RemoveNode(repo, d.Id, d.Nodes[1].Id, "paul");
            Equal(before, State(), "profondeur");

            var wide = EditDrawing.Create(repo, "Liens", "paul");
            for (var i = 0; i < 80; i++) EditDrawing.AddObject(repo, wide.Id, i % 2 == 0 ? "a" : "b", i * 200, 0, null, i < 60, "paul");
            Refused(() => { for (var i = 0; i < 200; i++) EditDrawing.AddObject(repo, wide.Id, "a", 0, 500, null, true, "paul"); });
            True(wide.Connections.Count <= EditDrawing.MaxLinks, "liens bornés");

            var tall = EditDrawing.Create(repo, "Cadres", "paul");
            foreach (var o in new[] { "a", "b", "s" }) EditDrawing.AddObject(repo, tall.Id, o, null, null, null, false, "paul");
            var ids = tall.Nodes.Select(n => n.Id).ToList();
            try
            {
                for (var i = 0; i < 300; i++)
                {
                    EditDrawing.Nest(repo, tall.Id, ids[i % 3], ids[(i + 1) % 3], "paul");
                    EditDrawing.Nest(repo, tall.Id, ids[i % 3], null, "paul");
                }
            }
            catch (DrawingRefusedException) { }
            True(tall.AllNodes().All(n => n.W <= 20000 && n.H <= 20000), "tailles bornées");
            Equal(3, tall.AllNodes().Count(), "aucune forme perdue");
        });

        Test("une vue d'Archi, de draw.io ou un parcours garde son maître : contenu refusé en conflit", () =>
        {
            foreach (var source in new[] { ArchimateExchange.SourceTag, DrawioImporter.SourceTag, LineageView.SourceTag })
            {
                var repo = Bench();
                repo.Diagrams["v"] = new Diagram { Id = "v", Name = "Vue", Source = source };
                Refused(() => EditDrawing.AddObject(repo, "v", "a", null, null, null, true, "paul"), true);
                Refused(() => EditDrawing.Rename(repo, "v", "Autre", "paul"), true);
                Refused(() => EditDrawing.Archive(repo, "v", "paul"), true);
                Equal(0, repo.Diagrams["v"].Nodes.Count + repo.Journal.Count, source);
            }
        });

        Test("à une étape de scénario, la vue montre les objets et relations ajoutés, sans rien enregistrer", () =>
        {
            var repo = Bench();
            var d = EditDrawing.Create(repo, "Vue", "paul");
            foreach (var o in new[] { "a", "s" }) EditDrawing.AddObject(repo, d.Id, o, null, null, null, true, "paul");
            repo.Objects["p"] = new ArchObject { Id = "p", Name = "Projet", TypeKey = "projet" };
            TrajectoryChange Link(string id, string from, string to) => new() { Id = id, Op = ChangeOps.Add, Target = "relation", Relation = new PlannedRelation { TypeKey = "flux", SourceId = from, TargetId = to } };
            var scenario = new Scenario { Id = "sc", ProjectId = "p", Name = "Cible" };
            foreach (var id in new[] { "n", "seul" }) scenario.Envisioned[id] = new ArchObject { Id = id, Name = "Nouveau " + id, TypeKey = "application" };
            scenario.Steps.Add(new TrajectoryStep { Id = "e", Name = "Étape", Changes = { Link("c1", "a", "n"), Link("c2", "a", "s"), new() { Id = "c3", Op = ChangeOps.Add, Target = "objet", ElementId = "seul" } } });
            repo.Scenarios["sc"] = scenario;
            var seen = ProjectedDrawing.Of(Projection.Build(repo, "sc", "e").Repo, d);
            Equal("a,s,n", string.Join(",", seen.AllNodes().Select(n => n.ElementId)), "l'objet sans lien avec le dessin n'y entre pas");
            Equal(2, seen.Connections.Count, "relations ajoutées");
            True(seen.Nodes[2].Y >= d.Nodes.Max(n => n.Y + n.H), "sous le dessin");
            Equal("2 0", $"{d.Nodes.Count} {d.Connections.Count}", "vue enregistrée intacte");
            True(ReferenceEquals(d, ProjectedDrawing.Of(repo, d)), "existant inchangé");
        });

        Test("API : contributeur seulement, relation non autorisée refusée, export Archi relu à l'identique", () =>
        {
            using var rig = new WorkflowApiTests.Rig();
            JsonElement J(HttpResponseMessage r, HttpStatusCode expected = HttpStatusCode.OK)
            {
                Equal(expected, r.StatusCode, r.Content.ReadAsStringAsync().Result);
                return WorkflowApiTests.Client.Json(r);
            }
            foreach (var reader in new[] { rig.Reader, rig.Account("tom", AeTool.Api.Auth.Roles.Reader, "tout") })
                Equal(HttpStatusCode.Forbidden, reader.Post("/api/diagrams", new { name = "Non" }).StatusCode, "lecteur");
            var paul = rig.Contributor;
            var app = J(paul.Post("/api/objects", new { typeKey = "application", name = "Portail" })).GetProperty("id").GetString();
            var data = J(paul.Post("/api/objects", new { typeKey = "application", name = "Socle" })).GetProperty("id").GetString();
            var id = J(paul.Post("/api/diagrams", new { name = "Atelier" })).GetProperty("id").GetString();
            J(paul.Post($"/api/diagrams/{id}/formes", new { objectId = app, x = 40, y = 40 }));
            var view = J(paul.Post($"/api/diagrams/{id}/formes", new { objectId = data, x = 400, y = 40 }));
            var (n1, n2) = (view.GetProperty("nodes")[0].GetProperty("id").GetString()!, view.GetProperty("nodes")[1].GetProperty("id").GetString()!);
            // Le métamodèle décide des relations possibles, à la source (EF-62) : aucun trait ne peut naître d'une relation refusée.
            J(paul.Post("/api/relationships", new { typeKey = "inconnue", sourceId = app, targetId = data }), HttpStatusCode.BadRequest);
            var rel = J(paul.Post("/api/relationships", new { typeKey = "flux", sourceId = app, targetId = data })).GetProperty("id").GetString();
            J(paul.Post($"/api/diagrams/{id}/liens", new { relationshipId = rel, sourceNodeId = n2, targetNodeId = n1 }), HttpStatusCode.BadRequest);
            view = J(paul.Post($"/api/diagrams/{id}/liens", new { relationshipId = rel, sourceNodeId = n1, targetNodeId = n2 }));
            Equal(1, view.GetProperty("connections").GetArrayLength(), "lien montré");
            view = J(paul.Put($"/api/diagrams/{id}/layout", new { boxes = new Dictionary<string, Box> { [n1] = new(100, 120, 200, 80) } }));
            Equal("100 Null", $"{view.GetProperty("nodes")[0].GetProperty("x").GetInt32()} {view.GetProperty("layout").ValueKind}", "position du dessin, sans surcouche");

            var xml = rig.Admin.Get($"/api/export/archimate?diagram={id}").Content.ReadAsStringAsync().Result;
            var back = new Repository();
            using (var s = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml))) ArchimateExchange.Import(s, back);
            var read = back.Diagrams[id!];
            Equal("Atelier 2 1", $"{read.Name} {read.AllNodes().Count()} {read.Connections.Count}", "aller vers Archi");
            Equal("100,120,200,80", $"{read.Nodes[0].X},{read.Nodes[0].Y},{read.Nodes[0].W},{read.Nodes[0].H}", "position");

            // Retours de la contre-vérification : valeurs extrêmes, forme retirée par une autre personne, décalage et retour d'Archi.
            foreach (var x in new[] { int.MinValue, int.MaxValue })
                J(paul.Post($"/api/diagrams/{id}/formes", new { objectId = app, x, y = 0 }), HttpStatusCode.BadRequest);
            J(paul.Put($"/api/diagrams/{id}/layout", new { boxes = new Dictionary<string, Box> { [n1] = new(int.MinValue, 0, 100, 100) } }), HttpStatusCode.BadRequest);
            J(paul.Put($"/api/diagrams/{id}/layout", new { boxes = new Dictionary<string, Box?> { [n1] = null } }), HttpStatusCode.BadRequest);
            foreach (var name in new[] { "x\uffff", "\u0007" }) J(paul.Post("/api/diagrams", new { name }), HttpStatusCode.BadRequest);
            view = J(paul.Put($"/api/diagrams/{id}/layout", new { boxes = new Dictionary<string, Box> { [n1] = new(-300, -200, 200, 80), ["partie"] = new(0, 0, 100, 100) } }));
            Equal(-300, view.GetProperty("nodes")[0].GetProperty("x").GetInt32(), "forme disparue ignorée");
            xml = rig.Admin.Get($"/api/export/archimate?diagram={id}").Content.ReadAsStringAsync().Result;
            True(!xml.Contains("x=\"-") && !xml.Contains("y=\"-") && xml.Contains("x=\"0\" y=\"0\""), "aucune position négative vers Archi");

            Equal(HttpStatusCode.NotFound, paul.Post("/api/diagrams/absente/formes", new { objectId = app }).StatusCode, "vue absente");
            J(paul.Send(HttpMethod.Delete, $"/api/diagrams/{id}"));
            Equal(HttpStatusCode.OK, paul.Get($"/api/objects/{app}").StatusCode, "l'objet reste");
            Equal(HttpStatusCode.NotFound, paul.Post($"/api/diagrams/{id}/formes", new { objectId = app }).StatusCode, "vue archivée");
        });
    }
}
