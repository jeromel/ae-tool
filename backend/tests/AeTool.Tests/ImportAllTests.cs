using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>« Tout importer » (029 §5) : sources par fichier, lancement dans l'ordre, compte rendu unique, arrêt sur erreur bloquante.</summary>
public static class ImportAllTests
{
    private static (HttpStatusCode Status, string Body) Send(ApiTests.Server server, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = server.Client.SendAsync(request).GetAwaiter().GetResult();
        return (response.StatusCode, response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
    }

    private static object Entry(string nature, string path, bool included = true, string? sourceKey = null) =>
        new { nature, path, included, sourceKey };

    private static void Configure(ApiTests.Server server, params object[] entries)
    {
        var (status, text) = Send(server, HttpMethod.Put, "/api/import/tout/sources", entries);
        Equal(HttpStatusCode.NoContent, status, $"liste des sources : {text}");
    }

    private static JsonElement Run(ApiTests.Server server)
    {
        var (status, text) = Send(server, HttpMethod.Post, "/api/import/tout");
        Equal(HttpStatusCode.OK, status, $"tout importer : {text}");
        return JsonDocument.Parse(text).RootElement;
    }

    private static string Statuses(JsonElement run) =>
        string.Join(",", run.GetProperty("sections").EnumerateArray().Select(s => s.GetProperty("status").GetString()));

    private static string Resume(JsonElement run, int index = 0)
    {
        var section = run.GetProperty("sections").EnumerateArray().Single(s => s.GetProperty("index").GetInt32() == index);
        return $"/api/import/tout/fichier/{index}?reprise=" + section.GetProperty("resumeToken").GetString();
    }

    private static int Objects(ApiTests.Server server) => server.GetJson("/api/export/json").GetProperty("Objects").EnumerateObject().Count();

    private static string Diff(string a, string b)
    {
        var x = a.Split('\n').ToHashSet(); var y = b.Split('\n').ToHashSet();
        return $"en moins {string.Join(" ; ", x.Except(y).Take(4))} · en plus {string.Join(" ; ", y.Except(x).Take(4))}";
    }

    /// <summary>Un dossier temporaire hors du dossier de données du banc.</summary>
    private static string Outside()
    {
        var path = Path.Combine(Path.GetTempPath(), "ae-tout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DirectoryLink(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }
        catch (Exception e) when (e is UnauthorizedAccessException ||
            e is IOException && e.HResult == unchecked((int)0x80070522)) { }
        var start = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "cmd.exe",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in new[] { "/d", "/v:off", "/c", "mklink", "/J", link, target }) start.ArgumentList.Add(argument);
        using var process = System.Diagnostics.Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        True(process.ExitCode == 0 && Directory.Exists(link), $"jonction Windows : {output}{error}");
    }

    private static AeTool.Api.Sources.ImportAll Reopen(IServiceProvider s) => new(s.GetRequiredService<AeTool.Api.DataPaths>(), s.GetRequiredService<AeTool.Api.Workspace>(),
                s.GetRequiredService<AeTool.Api.Sources.SourceStore>(), s.GetRequiredService<AeTool.Api.Sources.SourceService>(),
                s.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>());
    public static void Run()
    {
        Console.WriteLine("Tout importer");
        const string drawing = """
            <mxfile><diagram id="plan" name="Échanges"><mxGraphModel><root>
              <mxCell id="0"/><mxCell id="1" parent="0"/>
              <mxCell id="a" value="Portail" style="shape=mxgraph.archimate3.application;appType=comp;" vertex="1" parent="1"><mxGeometry width="120" height="55" as="geometry"/></mxCell>
              <mxCell id="b" value="Facturation" style="shape=mxgraph.archimate3.application;appType=comp;" vertex="1" parent="1"><mxGeometry x="240" width="120" height="55" as="geometry"/></mxCell>
              <mxCell id="ab" value="Commandes" style="endArrow=block;dashed=1;" edge="1" parent="1" source="a" target="b"><mxGeometry relative="1" as="geometry"/></mxCell>
            </root></mxGraphModel></diagram></mxfile>
            """;

        foreach (var folders in new[] { false, true })
            Test($"S4 : retour BI par rapprochement puis Tout importer, dossiers présents = {folders}", () =>
            {
                using var server = new ApiTests.Server();
                var folder = Outside();
                try
                {
                    var path = Path.Combine(folder, "modele.xml");
                    File.WriteAllText(path, Fixtures.Model());
                    Configure(server, Entry("archi", path));
                    Equal("importé", Statuses(Run(server)));
                    JsonElement State() => server.GetJson("/api/export/json");
                    var typeKey = State().GetProperty("Objects").GetProperty("id-report").GetProperty("TypeKey").GetString();
                    var created = Send(server, HttpMethod.Post, "/api/objects", new { name = "Rapports BI", typeKey });
                    Equal(HttpStatusCode.OK, created.Status);
                    var local = JsonDocument.Parse(created.Body).RootElement.GetProperty("id").GetString()!;
                    var before = State();
                    static string[] Impacts(JsonElement state, string project) => state.GetProperty("Impacts").EnumerateArray()
                        .Where(i => i.GetProperty("ProjectId").GetString() == project).Select(i => i.GetRawText()).Order().ToArray();
                    var itsm = Impacts(before, "id-prj1");
                    True(itsm.Length > 0, "ITSM a des impacts");
                    void CheckProject(JsonElement state)
                    {
                        True(itsm.SequenceEqual(Impacts(state, "id-prj1")), "impacts ITSM conservés");
                        Equal(before.GetProperty("Folders").GetRawText(), state.GetProperty("Folders").GetRawText(), "classement");
                        foreach (var (key, id) in new[] { ("Objects", "id-prj1"), ("Objects", "id-itsm"), ("Relationships", "id-r1"), ("Relationships", "id-r3"), ("Diagrams", "id-v-cible") })
                            Equal(before.GetProperty(key).GetProperty(id).GetRawText(), state.GetProperty(key).GetProperty(id).GetRawText(), id);
                        Equal(before.GetProperty("Objects").EnumerateObject().Count(), state.GetProperty("Objects").EnumerateObject().Count());
                        True(!state.GetProperty("Objects").TryGetProperty("id-externe-bi", out _), "aucun doublon");
                    }

                    var xml = XDocument.Parse(server.Client.GetStringAsync("/api/export/archimate?diagram=id-v-bi").Result);
                    var ns = xml.Root!.Name.Namespace;
                    var app = xml.Descendants(ns + "element").Single(e => (string?)e.Attribute("identifier") == "id-report");
                    app.SetAttributeValue("identifier", "id-externe-bi");
                    app.Element(ns + "name")!.Value = "Rapports BI";
                    var occurrence = xml.Descendants(ns + "node").Single(n => (string?)n.Attribute("identifier") == "id-n7");
                    occurrence.SetAttributeValue("elementRef", "id-externe-bi");
                    var title = xml.Descendants(ns + "view").Single().Element(ns + "name")!;
                    title.Value = "BI rapprochée";
                    if (folders) xml.Root.Add(new XElement(ns + "organizations",
                        new XElement(ns + "item", new XElement(ns + "label", "Extrait"))));
                    Equal(folders, xml.Root.Element(ns + "organizations") != null, "classement dans l’extrait");
                    xml.Save(path);
                    var blocked = Run(server);
                    Equal("bloqué", Statuses(blocked), "aucun choix automatique");
                    True(blocked.GetProperty("sections")[0].GetProperty("error").GetString()!.Contains("rapprochement"), "homonyme à décider");
                    True(!blocked.GetRawText().Contains(local), "aucune référence au candidat dans le bilan");
                    var saved = Reopen(server.Services).Last!.Sections.Single();
                    True(saved.Report is null && saved.Error!.Contains("rapprochement"), "seul le motif subsiste après relecture");
                    var unchanged = State();
                    CheckProject(unchanged);
                    Equal(before.GetProperty("Diagrams").GetProperty("id-v-bi").GetRawText(),
                        unchanged.GetProperty("Diagrams").GetProperty("id-v-bi").GetRawText(), "vue inchangée avant décision");

                    const string route = "/api/import/archimate";
                    var bytes = File.ReadAllBytes(path);
                    using var first = server.Client.PostAsync(route, new ByteArrayContent(bytes)).Result;
                    Equal(HttpStatusCode.OK, first.StatusCode);
                    var review = JsonDocument.Parse(first.Content.ReadAsStringAsync().Result).RootElement.GetProperty("identityReview");
                    var resolved = Send(server, HttpMethod.Post, route + "/resolve", new
                    {
                        content = Convert.ToBase64String(bytes), token = review.GetProperty("token").GetString(),
                        choices = new Dictionary<string, string> { ["id-externe-bi"] = local }
                    });
                    Equal(HttpStatusCode.OK, resolved.Status, "validation de l’homonyme");
                    void CheckReturn(string name, int x)
                    {
                        var state = State();
                        CheckProject(state);
                        var view = state.GetProperty("Diagrams").GetProperty("id-v-bi");
                        Equal(name, view.GetProperty("Name").GetString());
                        var node = view.GetProperty("Nodes").EnumerateArray().Single(n => n.GetProperty("Id").GetString() == "id-n7");
                        Equal(local, node.GetProperty("ElementId").GetString(), "occurrence rattachée");
                        Equal(x, node.GetProperty("X").GetInt32(), "position du fichier reçu");
                        var match = state.GetProperty("Objects").EnumerateObject().Single(o =>
                            !o.Value.GetProperty("Archived").GetBoolean() && o.Value.GetProperty("Name").GetString() == "Rapports BI"
                            && o.Value.GetProperty("TypeKey").GetString() == typeKey);
                        Equal(local, match.Name, "une seule fiche active");
                    }
                    CheckReturn("BI rapprochée", 10);
                    title.Value = "BI rejouée";
                    occurrence.SetAttributeValue("x", 55);
                    xml.Save(path);
                    Equal("importé", Statuses(Run(server)), "identité mémorisée");
                    CheckReturn("BI rejouée", 55);
                }
                finally { Directory.Delete(folder, recursive: true); }
            });

        Test("tout importer : la reprise refuse une ligne déplacée et un dessin remplacé au même chemin", () =>
        {
            using var server = new ApiTests.Server();
            var outside = Outside();
            var pending = Path.Combine(outside, "rectangle.drawio");
            var other = Path.Combine(outside, "composants.drawio");
            var rectangle = drawing.Replace("shape=mxgraph.archimate3.application;appType=comp;", "rounded=0;");
            File.WriteAllText(pending, rectangle);
            File.WriteAllText(other, drawing);
            Configure(server, Entry("drawio", pending), Entry("drawio", other));
            var run = Run(server);
            Equal("à décider,importé", Statuses(run), "le dessin suivant est importé");
            var url = Resume(run);
            Equal(rectangle, Send(server, HttpMethod.Get, url).Body, "le dessin du compte rendu");
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Get, "/api/import/tout/fichier/0").Status, "lien sans rapport");
            Configure(server, Entry("drawio", other), Entry("drawio", pending));
            Equal(pending, server.GetJson("/api/import/tout").GetProperty("sections")[0].GetProperty("path").GetString(), "compte rendu conservé");
            var moved = Send(server, HttpMethod.Get, url);
            Equal(HttpStatusCode.Conflict, moved.Status, "ligne déplacée");
            True(moved.Body.Contains("Relancez"), "indication de reprise");
            Configure(server, Entry("drawio", pending), Entry("drawio", other));
            File.WriteAllText(pending, rectangle.Replace("Portail", "Accueil"));
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Get, url).Status, "contenu différent de même taille");
            Configure(server, Entry("drawio", other), Entry("drawio", pending));
            var latest = Run(server);
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Get, url).Status, "ancien onglet après permutation et nouveau lot");
            Equal(drawing, Send(server, HttpMethod.Get, Resume(latest)).Body, "version du nouveau lot");
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Get, Resume(latest).Replace("/fichier/0", "/fichier/1")).Status, "jeton d’une autre ligne");
            var replay = Run(server);
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Get, Resume(latest)).Status, "ancien jeton après rejeu sans changer la source");
            using var response = server.Client.GetAsync(Resume(replay)).GetAwaiter().GetResult();
            Equal(HttpStatusCode.OK, response.StatusCode, "jeton du rejeu");
            True(response.Headers.CacheControl?.NoStore == true, "la reprise repasse par le serveur à chaque ouverture");
            var otherNature = Path.Combine(outside, "autre.xml");
            File.WriteAllText(otherNature, drawing);
            Configure(server, Entry("archi", otherNature));
            Run(server);
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Get, "/api/import/tout/fichier/0").Status, "ancien lien sans jeton vers une autre nature");
        });

        Test("tout importer : une version suggérée reste à décider sans modifier la vue ni ses liens", () =>
        {
            using var server = new ApiTests.Server();
            var outside = Outside();
            var original = Path.Combine(outside, "original.drawio");
            var copy = Path.Combine(outside, "copie.drawio");
            File.WriteAllText(original, drawing);
            File.Copy(original, copy);
            Configure(server, Entry("drawio", original));
            Equal("importé", Statuses(Run(server)), "version initiale");
            Configure(server, Entry("drawio", copy));
            var before = server.GetJson("/api/export/json");
            Equal(1, before.GetProperty("Relationships").EnumerateObject().Count(), "relation initiale");
            var input = new { name = Path.GetFileName(copy), content = Convert.ToBase64String(File.ReadAllBytes(copy)) };
            var analysis = Send(server, HttpMethod.Post, "/api/import/drawio/analyse/choix", input);
            True(JsonDocument.Parse(analysis.Body).RootElement.GetProperty("versions")[0].GetProperty("suggested").GetBoolean(), "même dessin suggéré en interactif");
            var run = Run(server);
            Equal("à décider", Statuses(run), "aucune confirmation automatique");
            var section = run.GetProperty("sections")[0];
            Equal(JsonValueKind.Null, section.GetProperty("report").ValueKind, "aucun import");
            var question = section.GetProperty("toDecide")[0];
            Equal("plan", question.GetProperty("ref").GetString(), "page concernée");
            True(question.GetProperty("reason").GetString()!.Contains("original.drawio"), "version précédente identifiée");
            Equal("à décider", Statuses(Run(server)), "question maintenue au rejeu");
            var after = server.GetJson("/api/export/json");
            foreach (var key in new[] { "Objects", "Relationships", "Diagrams" })
                True(before.GetProperty(key).GetRawText() == after.GetProperty(key).GetRawText(), key + " inchangés");
            Equal(1, server.GetJson("/api/import/reports").GetArrayLength(), "seul le premier dessin est importé");
        });

        var dir = ExampleDatasetTests.Locate();
        if (dir is null) { Console.WriteLine("  (jeu exemples/hydreane introuvable, contrôles ignorés)"); return; }
        string F(string name) => Path.Combine(dir, name);

        Test("tout importer : les sources incluses, dans l'ordre, en un compte rendu ; le douteux du catalogue est « à décider »", () =>
        {
            using var server = new ApiTests.Server();
            Configure(server,
                Entry("archi", F("hydreane-referentiel.xml")),
                Entry("urbanisation", F("hydreane-referentiel-urbanisation.xlsx")),
                Entry("drawio", F("releve-cible.drawio"), included: false),
                Entry("catalogue", F("hydreane-catalogue-donnees-flux.xlsx")),
                Entry("drawio", F("facturation-cible.drawio")));
            var run = Run(server);
            var sections = run.GetProperty("sections").EnumerateArray().ToList();
            Equal("archi,urbanisation,catalogue,drawio", string.Join(",", sections.Select(s => s.GetProperty("nature").GetString())), "ordre, sans la source exclue");
            // Un dessin aux formes douteuses n'est pas importé : il attend sur son écran, la suite continue.
            Equal("importé,importé,importé,à décider", Statuses(run), "statuts");
            True(sections[3].GetProperty("toDecideTotal").GetInt32() > 0 && sections[3].GetProperty("report").ValueKind == JsonValueKind.Null, "dessin à décider, non importé");
            Equal(0, server.GetJson("/api/export/json").GetProperty("Diagrams").EnumerateObject().Count(d => d.Value.GetProperty("Source").GetString() == "drawio"), "aucune vue du dessin");
            True(run.GetProperty("stopped").ValueKind == JsonValueKind.Null, "aucun arrêt");
            Equal(3, sections[2].GetProperty("index").GetInt32(), "la ligne de la liste");
            True(sections[0].GetProperty("report").GetProperty("counts").EnumerateObject().Any(), "compte rendu d'Archi");
            var catalogue = sections[2];
            True(catalogue.GetProperty("toDecideTotal").GetInt32() > 0, "le catalogue a des cas à décider");
            var first = catalogue.GetProperty("toDecide")[0];
            True(first.GetProperty("ref").GetString()!.Length > 0 && first.GetProperty("reason").GetString()!.Length > 0, "cas à décider : la ligne et la raison");
            // Le douteux n'est pas appliqué : aucun objet ne porte son code catalogue.
            var codes = catalogue.GetProperty("toDecide").EnumerateArray().Select(x => x.GetProperty("ref").GetString()).ToHashSet();
            var json = server.GetJson("/api/export/json").GetProperty("Objects").EnumerateObject()
                .SelectMany(o => o.Value.GetProperty("Properties").EnumerateArray())
                .Where(p => p.GetProperty("Key").GetString() == "asset.code").Select(p => p.GetProperty("Value").GetString()).ToHashSet();
            True(json.Count > 0, "le certain est appliqué");
            True(!codes.Overlaps(json), "le douteux n'est pas appliqué : " + string.Join(", ", codes.Intersect(json).Take(5)));
            var notes = sections[2].GetProperty("report").GetProperty("notes").EnumerateArray().Select(n => n.GetString()!).ToList();
            True(notes.Any(n => n.Contains("laissé « à décider » par Tout importer")) && !notes.Any(n => n.Contains("à votre demande")), "le rapport ne dit pas « à votre demande »");
            // Les cas listés sont ceux que l'écran du catalogue montrera : une nouvelle analyse les retrouve tous, et rien d'autre.
            var again = Send(server, HttpMethod.Post, "/api/import/tout");
            Equal(HttpStatusCode.OK, again.Status, again.Body);
            var second = JsonDocument.Parse(again.Body).RootElement.GetProperty("sections")[2];
            Equal(catalogue.GetProperty("toDecideTotal").GetInt32(), second.GetProperty("toDecideTotal").GetInt32(), "relancé, le même nombre de cas");
            // Le dernier compte rendu se relit, et chaque import reste aussi dans la liste ordinaire des imports.
            Equal(4, server.GetJson("/api/import/tout").GetProperty("sections").GetArrayLength(), "dernier compte rendu");
            True(server.GetJson("/api/import/reports").GetArrayLength() >= 4, "rapports d'import ordinaires");
        });

        Test("tout importer : le premier import donne déjà le référentiel du second ; lignes du catalogue mélangées, même résultat", () =>
        {
            // Les relations actives, sans identifiant : extrémités, type, code catalogue ; et ce qui reste à décider.
            static string Shape(ApiTests.Server server, JsonElement run)
            {
                var rels = server.GetJson("/api/export/json").GetProperty("Relationships").EnumerateObject().Select(r => r.Value)
                    .Where(r => !r.GetProperty("Archived").GetBoolean())
                    .Select(r => string.Join("|", r.GetProperty("SourceId").GetString(), r.GetProperty("TargetId").GetString(), r.GetProperty("TypeKey").GetString(),
                        r.GetProperty("Properties").EnumerateArray().FirstOrDefault(p => p.GetProperty("Key").GetString() == "asset.code") is { ValueKind: JsonValueKind.Object } c ? c.GetProperty("Value").GetString() : ""))
                    .OrderBy(x => x, StringComparer.Ordinal);
                var toDecide = run.GetProperty("sections").EnumerateArray().Where(x => x.GetProperty("nature").GetString() == "catalogue")
                    .SelectMany(x => x.GetProperty("toDecide").EnumerateArray().Select(d => d.GetProperty("ref").GetString())).OrderBy(x => x);
                return string.Join("\n", rels) + "\n--\n" + string.Join(",", toDecide);
            }
            string Once(string catalogue, bool twice, string? archi = null)
            {
                using var server = new ApiTests.Server();
                Configure(server, Entry("archi", archi ?? F("hydreane-referentiel.xml")), Entry("urbanisation", F("hydreane-referentiel-urbanisation.xlsx")), Entry("catalogue", catalogue));
                var run = Run(server);
                if (twice) run = Run(server);
                return Shape(server, run);
            }
            var first = Once(F("hydreane-catalogue-donnees-flux.xlsx"), false);
            var second = Once(F("hydreane-catalogue-donnees-flux.xlsx"), true);
            True(first == second, "premier import = second : " + Diff(first, second));
            // Sans le code FA-009 que le jeu pose sur « envoie les ordres de travail », FA-009 et FA-021 en sont aussi proches
            // l'un que l'autre : à décider, tous deux, quel que soit l'ordre des lignes.
            var bare = Path.Combine(Outside(), "referentiel-sans-code.xml");
            var xml = File.ReadAllText(F("hydreane-referentiel.xml")).ReplaceLineEndings("\n");
            var coded = "<property propertyDefinitionRef=\"propid-23\">\n          <value xml:lang=\"fr\">FA-009</value>\n        </property>\n";
            True(xml.Contains(coded), "le jeu pose FA-009 sur la relation d'Archi");
            File.WriteAllText(bare, xml.Replace(coded, ""));
            var tied = Once(F("hydreane-catalogue-donnees-flux.xlsx"), false, bare);
            var decide = tied[(tied.LastIndexOf("--", StringComparison.Ordinal) + 3)..].Split(',');
            True(decide.Contains("FA-009") && decide.Contains("FA-021"), "égalité de proximité : à décider ; " + string.Join(",", decide));
            // Même classeur, lignes de l'onglet des flux applicatifs inversées puis mélangées.
            Dictionary<string, List<string?[]>> book;
            using (var f = File.OpenRead(F("hydreane-catalogue-donnees-flux.xlsx"))) book = AeTool.Connectors.XlsxReader.Read(f);
            var flows = book["Flux applicatifs"];
            var header = flows.FindIndex(r => r.Contains("Code app. source"));
            var body = flows.Skip(header + 1).ToList();
            body.Reverse();
            var mixed = body.Where((_, i) => i % 2 == 0).Concat(body.Where((_, i) => i % 2 == 1)).ToList();
            book["Flux applicatifs"] = flows.Take(header + 1).Concat(mixed).ToList();
            var path = Path.Combine(Outside(), "catalogue-melange.xlsx");
            using (var x = Fixtures.Xlsx(book.Select(kv => (kv.Key, kv.Value.ToArray())).ToArray())) using (var o = File.Create(path)) x.CopyTo(o);
            var shuffled = Once(path, false);
            True(first == shuffled, "lignes mélangées : " + Diff(first, shuffled));
        });

        Test("tout importer deux fois : la date d'entrée est gardée par l'identifiant ; « pas revues » vaut 0 le premier jour, « jamais revues » hors du total (0.19.1)", () =>
        {
            using var server = new ApiTests.Server();
            Configure(server, Entry("archi", F("hydreane-referentiel.xml")), Entry("urbanisation", F("hydreane-referentiel-urbanisation.xlsx")));
            Run(server);
            string Entered() => server.GetJson("/api/export/json").GetProperty("Objects").GetProperty("id-bb67328581d75a34b04840953308a3d1").GetProperty("EnteredAt").GetString()!;
            var first = Entered();
            True(first is not null, "la date d'entrée est posée par l'import");
            Thread.Sleep(30);
            Run(server);
            Equal(first, Entered(), "FINEO garde sa date d'entrée");
            var page = server.GetJson("/api/a-traiter");
            var groups = page.GetProperty("groups").EnumerateArray().ToDictionary(g => g.GetProperty("key").GetString()!);
            Equal(0, groups["pas-revus"].GetProperty("count").GetInt32(), "pas revues : 0 le premier jour");
            var never = groups["jamais-revues"].GetProperty("count").GetInt32();
            True(never > 0 && !groups["jamais-revues"].GetProperty("inTotal").GetBoolean(), "jamais revues, hors du total");
            Equal(groups.Values.Where(g => g.GetProperty("inTotal").GetBoolean()).Sum(g => g.GetProperty("count").GetInt32()), page.GetProperty("total").GetInt32(), "total sans « jamais revues »");
        });

        Test("tout importer : le dernier compte rendu survit au redémarrage", () =>
        {
            using var server = new ApiTests.Server();
            Configure(server, Entry("archi", F("hydreane-referentiel.xml")), Entry("catalogue", F("hydreane-catalogue-donnees-flux.xlsx")));
            var run = Run(server);
            var s = server.Services;
            var paths = s.GetRequiredService<AeTool.Api.DataPaths>();
            var again = Reopen(s);
            True(again.Last is not null, "compte rendu relu");
            Equal(Statuses(run), string.Join(",", again.Last!.Sections.Select(x => x.Status)), "statuts relus");
            Equal(run.GetProperty("sections")[1].GetProperty("toDecideTotal").GetInt32(), again.Last.Sections[1].ToDecideTotal, "cas à décider relus");
            Equal(run.GetProperty("sections")[0].GetProperty("report").GetRawText().Length > 10, again.Last.Sections[0].Report is not null, "rapport relu");
            Equal(HttpStatusCode.OK, Send(server, HttpMethod.Get, Resume(run, 1)).Status, "reprise du catalogue");
            Equal(run.GetProperty("sections")[1].GetProperty("resumeToken").GetString(), again.Last.Sections[1].ResumeToken, "jeton du catalogue relu");
            True(again.ReadFile(1, again.Last.Sections[1].ResumeToken).Bytes is not null, "reprise après redémarrage");

            var reportPath = paths.File("import-dernier.json");
            var legacy = JsonNode.Parse(paths.Files.Text(reportPath))!;
            foreach (var section in legacy["sections"]!.AsArray())
            {
                section!.AsObject().Remove("fileHash");
                section.AsObject().Remove("resumeToken");
            }
            paths.Files.Write(reportPath, Encoding.UTF8.GetBytes(legacy.ToJsonString()));
            var legacyRun = Reopen(s);
            True(legacyRun.Last is not null, "ancien compte rendu consultable");
            True(legacyRun.ReadFile(1, null).Stale, "ancien compte rendu à relancer avant reprise");
        });

        Test("tout importer : arrêt à la première erreur bloquante, ce qui précède est gardé, la suite n'est pas lancée", () =>
        {
            using var server = new ApiTests.Server();
            var outside = Outside();
            var garbage = Path.Combine(outside, "pas-du-xml.xml");
            File.WriteAllText(garbage, "ceci n'est pas un modèle");
            Configure(server,
                Entry("archi", F("hydreane-referentiel.xml")),
                Entry("catalogue", Path.Combine(outside, "absent.xlsx")),
                Entry("urbanisation", F("hydreane-referentiel-urbanisation.xlsx")));
            var run = Run(server);
            Equal("importé,bloqué,non lancé", Statuses(run), "statuts");
            var stopped = run.GetProperty("stopped").GetString()!;
            True(stopped.Contains("Catalogue") && stopped.Contains("introuvable"), "l'arrêt dit laquelle et pourquoi : " + stopped);
            True(Objects(server) > 600, "le modèle Archi importé avant est gardé");

            Configure(server, Entry("archi", garbage), Entry("urbanisation", F("hydreane-referentiel-urbanisation.xlsx")));
            run = Run(server);
            Equal("bloqué,non lancé", Statuses(run), "un fichier refusé en entier bloque");
            True(run.GetProperty("sections")[0].GetProperty("error").GetString()!.Contains("illisible"), "message du connecteur");
        });

        Test("tout importer : la liste refuse un chemin incomplet, une nature ou une source inconnue ; un lancement sans source incluse", () =>
        {
            using var server = new ApiTests.Server();
            foreach (var bad in new[] { Entry("archi", "modele.xml"), Entry("archi", ""), Entry("tableur", F("hydreane-referentiel.xml")), Entry("source", "", sourceKey: "cmdb") })
            {
                var (status, text) = Send(server, HttpMethod.Put, "/api/import/tout/sources", new[] { bad });
                Equal(HttpStatusCode.BadRequest, status, text);
                True(text.Contains("Ligne 1"), "le message dit la ligne : " + text);
            }
            Configure(server, Entry("archi", F("hydreane-referentiel.xml"), included: false));
            var list = server.GetJson("/api/import/tout/sources");
            True(list.GetProperty("entries")[0].GetProperty("exists").GetBoolean(), "le fichier est trouvé");
            Equal(7, list.GetProperty("natures").GetArrayLength(), "natures (031 : trajectoires ; 033 : décisions)");
            Equal(HttpStatusCode.BadRequest, Send(server, HttpMethod.Post, "/api/import/tout").Status, "aucune source incluse");
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Get, "/api/import/tout/fichier/7").Status, "ligne inconnue sans jeton");
            Equal(HttpStatusCode.Conflict, Send(server, HttpMethod.Get, "/api/import/tout/fichier/0").Status, "ligne exclue du lot");
        });

        Test("tout importer : jamais un fichier du dossier de données, même par un lien, ni d'une autre sorte que la nature", () =>
        {
            using var server = new ApiTests.Server();
            var copy = Path.Combine(server.DataDirectory, "copie.xml");
            File.Copy(F("hydreane-referentiel.xml"), copy);
            var link = Path.Combine(Outside(), "lien");
            DirectoryLink(link, server.DataDirectory);
            foreach (var (bad, why) in new[] { (Entry("archi", copy), "dossier de données"), (Entry("archi", Path.Combine(link, "copie.xml")), "dossier de données"),
                                               (Entry("archi", F("hydreane-referentiel-urbanisation.xlsx")), "est attendu"), (Entry("drawio", F("hydreane-cmdb-postes.csv")), "est attendu") })
            {
                var (status, text) = Send(server, HttpMethod.Put, "/api/import/tout/sources", new[] { bad });
                Equal(HttpStatusCode.BadRequest, status, text);
                True(text.Contains(why), $"refus « {why} » : {text}");
            }
        });

        Test("tout importer : un lien repointé vers le dossier de données après l'enregistrement n'est pas lu", () =>
        {
            using var server = new ApiTests.Server();
            const string name = "dessin.drawio";
            var outside = Outside();
            File.WriteAllText(Path.Combine(outside, name), drawing);
            File.WriteAllText(Path.Combine(server.DataDirectory, name), drawing);
            var link = Path.Combine(Outside(), "lien");
            DirectoryLink(link, outside);
            Configure(server, Entry("drawio", Path.Combine(link, name)));
            var resume = Resume(Run(server));
            Equal(HttpStatusCode.OK, Send(server, HttpMethod.Get, resume).Status, "lien extérieur au dossier de données");
            Directory.Delete(link);
            DirectoryLink(link, server.DataDirectory);
            var (status, text) = Send(server, HttpMethod.Get, resume);
            Equal(HttpStatusCode.NotFound, status, $"lien repointé : {text}");
            True(text.Contains("refusé"), text);
            var run = Run(server);
            Equal("bloqué", Statuses(run), "le lancement s'arrête aussi");
        });

        Test("tout importer : avec ImportAll:Racine, seuls les chemins sous la racine sont acceptés", () =>
        {
            using var server = new ApiTests.Server("--ImportAll:Racine=" + dir);
            Configure(server, Entry("archi", F("hydreane-referentiel.xml")));
            var other = Path.Combine(Outside(), "modele.xml");
            File.Copy(F("hydreane-referentiel.xml"), other);
            foreach (var path in new[] { other, Path.Combine(dir, "..", Path.GetFileName(dir) + "-voisin", "modele.xml") })
            {
                var (status, text) = Send(server, HttpMethod.Put, "/api/import/tout/sources", new[] { Entry("archi", path) });
                Equal(HttpStatusCode.BadRequest, status, text);
                True(text.Contains("sous"), "le message dit la racine : " + text);
            }
        });

        Test("tout importer : une source externe par fichier se rapproche sans rien écrire ; ses cas ouverts sont « à décider »", () =>
        {
            using var server = new ApiTests.Server();
            var csv = Path.Combine(Outside(), "cmdb.csv");
            File.WriteAllText(csv, "id;nom\n1;SRV-INCONNU-01\n2;SRV-INCONNU-02\n");
            var profile = JsonSerializer.Serialize(new { label = "CMDB d'essai", kind = "fichier", sourceIsMaster = false, mapping = new { idField = "id", nameField = "nom", defaultTypeKey = "noeud", types = Array.Empty<object>(), fields = Array.Empty<object>() } });
            var put = server.Client.PutAsync("/api/sources/cmdb", new StringContent(profile, Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
            Equal(HttpStatusCode.OK, put.StatusCode, put.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            var before = Objects(server);
            Configure(server, Entry("source", csv, sourceKey: "cmdb"));
            var run = Run(server);
            Equal("importé", Statuses(run), "statut");
            var s = run.GetProperty("sections")[0];
            True(s.GetProperty("label").GetString()!.Contains("CMDB d'essai"), "libellé de la source");
            Equal(2, s.GetProperty("toDecideTotal").GetInt32(), "deux lignes nouvelles à décider");
            Equal(before, Objects(server), "rien n'est écrit");
        });

        Test("tout importer : une source lue en partie ou sans complétude établie est signalée dans le compte rendu, avec les notes du rapport", () =>
        {
            using var raw = new SourcesApiTests.RawSource();
            using var server = new ApiTests.Server("--" + AeTool.Connectors.SourceDestinations.ConfigKey + "=" + raw.Destination);
            var profile = JsonSerializer.Serialize(new
            {
                label = "CMDB par API", kind = "api", sourceIsMaster = false, secret = "mdp",
                connection = new { url = raw.BaseUrl + "/elements", login = "svc-ae", authMode = "basic", pageSize = "2", itemsField = "records", totalField = "total_record_count", idField = "HREF" },
                mapping = new { idField = "@id", nameField = "NETWORK_IDENTIFIER", defaultTypeKey = "noeud", types = Array.Empty<object>(), fields = Array.Empty<object>() },
            });
            var put = server.Client.PutAsync("/api/sources/cmdb", new StringContent(profile, Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
            Equal(HttpStatusCode.OK, put.StatusCode, put.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            Configure(server, Entry("source", "", sourceKey: "cmdb"));
            string Page(string line, int? total) => SourcesApiTests.RawSource.Page(line.Contains("offset=") && total is not null ? "" : SourcesApiTests.RawSource.Two, total);
            foreach (var (total, truncated, note) in new (int?, bool, string?)[] { (5, true, "Lecture partielle"), (null, true, "Rien n'établit"), (2, false, null) })
            {
                raw.Reply = line => Page(line, total);
                Equal("importé", Statuses(Run(server)), "statut");
                // Relu tel qu'enregistré : c'est ce que l'écran affiche au retour sur la page.
                var section = server.GetJson("/api/import/tout").GetProperty("sections")[0];
                Equal(truncated, section.TryGetProperty("truncated", out var flag) && flag.GetBoolean(), "signalée : " + (note ?? "complète"));
                var notes = section.TryGetProperty("notes", out var list) ? string.Join("|", list.EnumerateArray().Select(n => n.GetString())) : "";
                var report = string.Join("|", server.GetJson("/api/sources/cmdb/report").GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
                Equal(report, notes, "mêmes notes que le rapport de la source");
                Equal(note is not null, notes.StartsWith(note ?? "aucune", StringComparison.Ordinal), "note attendue");
            }
        });
    }
}
