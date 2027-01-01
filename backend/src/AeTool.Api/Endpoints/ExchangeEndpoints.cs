using System.Text.Json.Serialization.Metadata;
using System.Text;
using System.Text.Json;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

/// <summary>Imports (Archi, classeur d'urbanisation) et exports.</summary>
/// <param name="SameDrawing">EV-05 R3 : réponse à « Même dessin ? », par identifiant de page (absente : la suggestion).</param>
public sealed record DrawioImportInput(string? Name, string? Content, Dictionary<string, DrawioDecision>? Decisions, Dictionary<string, bool>? SameDrawing = null, string[]? Withdraw = null);

public static class ExchangeEndpoints
{
    // Exclus des échanges uniquement. Le stockage et ses sauvegardes restent complets.
    private static readonly JsonSerializerOptions ExportOptions = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers = { info =>
            {
                if (info.Type == typeof(Repository))
                    info.Properties.Remove(info.Properties.Single(p => p.Name == nameof(Repository.Opinions)));
                if (info.Type == typeof(Scenario))
                    info.Properties.Remove(info.Properties.Single(p => p.Name == nameof(Scenario.Participants)));
                if (info.Type == typeof(ArchDecision))
                    info.Properties.Remove(info.Properties.Single(p => p.Name == nameof(ArchDecision.OpinionId)));
                if (info.Type == typeof(DecisionEvent))
                    info.Properties.Single(p => p.Name == nameof(DecisionEvent.Changes)).Get =
                        item => ((DecisionEvent)item).Changes?.Where(c => c.Field != DecisionRegister.OpinionChangeField).ToList();
            } }
        }
    };
    public sealed record Resolution(string Content, string Token, Dictionary<string,string?> Choices, bool ReplaceFolders = false);
    /// <summary>Nom de fichier affiché et gardé sur les vues : sans chemin, et jamais vide.</summary>
    private static string FileName(string? name)
    {
        var n = Path.GetFileName((name ?? "").Replace('\\', '/')).Trim();
        return n.Length == 0 ? "dessin.drawio" : n.Length > 120 ? n[..120] : n;
    }

    /// <summary>État de « Pas encore dans Archi » : nombres toujours, listes pour la partie repliée, exclusions comptées.</summary>
    private static object PendingSummary(Repository repo, ArchiPending p)
    {
        var meta = repo.Metamodel;
        string NameOf(string id) => repo.Objects.TryGetValue(id, out var o) ? o.Name : repo.Relationships.TryGetValue(id, out var r) ? r.Name ?? meta.RelType(r.TypeKey)?.Label ?? r.TypeKey : id;
        return new
        {
            p.LastImport, p.NeverImported,
            Objects = p.Objects.Select(o => new { Brief = Dto.Brief(repo, o), o.ValidatedBy, o.ValidatedAt }),
            Relations = p.Relations.Select(r => new
            {
                r.Id, r.Name, TypeLabel = meta.RelType(r.TypeKey)?.Label ?? r.TypeKey, r.Source,
                // R8 : la relation se lit en phrase, « source verbe cible » ; le nom ArchiMate en infobulle du verbe.
                Verb = RelationVerbs.Phrase(RelationVerbs.Verb(meta.RelType(r.TypeKey), r.TypeKey, r.AccessType, true)), Concept = meta.RelConceptOf(r.TypeKey),
                From = NameOf(r.SourceId), To = NameOf(r.TargetId),
            }).Concat(p.Impacts.Select(i => new
            {
                Id = ArchiPending.ImpactId(i), Name = (string?)$"Impact : {i.Nature}", TypeLabel = "Impact de projet", Source = "impact",
                Verb = "a un impact sur", Concept = (string?)"Association",
                From = NameOf(i.ProjectId), To = NameOf(i.ObjectId),
            })),
            p.ExcludedProposed, p.ExcludedDrafts, p.ExcludedRelations,
            CitedObjects = p.CitedObjects.Count,
            // Vues créées ici (dessins draw.io, parcours enregistrés) : elles ne partent pas, l'écran le dit.
            ViewsHere = repo.ActiveDiagrams.Count(d => d.Source != ArchimateExchange.SourceTag),
        };
    }

    internal static byte[] ExportXml(Repository repo, string? diagram = null)
    {
        var doc = ArchimateExchange.Export(repo, diagram is null ? null : new[] { diagram });
        using var ms = new MemoryStream();
        using (var writer = System.Xml.XmlWriter.Create(ms, new System.Xml.XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
            doc.Save(writer);
        return ms.ToArray();
    }

    public static void Map(RouteGroupBuilder api)
    {
        ArchiReturnEndpoints.Map(api);
        DrawingLayoutEndpoints.Map(api);
        api.MapPost("/import/archimate/resolve", (Workspace ws, HttpRequest req, Resolution input) =>
        {
            if (ScopeContext.View != null || ProjectionContext.Current != null) return Results.StatusCode(403);
            byte[] xml;
            try { xml = Convert.FromBase64String(input.Content ?? ""); }
            catch (FormatException) { return Results.BadRequest(new { error = "Fichier XML illisible." }); }
            var report = ws.Import(repo => ArchimateExchange.Import(new MemoryStream(xml), repo, User(req),
                new IdentityAnswers(input.Token, input.Choices), input.ReplaceFolders), BackupReasons.ArchiImport);
            if (report.Counts.Count == 0 && report.Anomalies.FirstOrDefault(a => a.Severity == "erreur") is { } problem)
                return Results.Conflict(new { error = problem.Message });
            return Results.Ok(report);
        });

        api.MapPost("/import/archimate", async (Workspace ws, HttpRequest req, bool? replaceFolders) =>
        {
            var body = await Body(req);
            return ws.Import(repo => ArchimateExchange.Import(body, repo, User(req), replaceFolders: replaceFolders == true), BackupReasons.ArchiImport);
        });

        // EV-19, décision 022 point 7 : Hydréane, incorporé à l'exe portable, se charge à la demande, dans un référentiel vide
        // seulement (il ne se mêle jamais à de vraies données). Ailleurs, la ressource n'existe pas : « available » est faux.
        api.MapGet("/import/exemple", (Workspace ws) =>
        {
            return Results.Ok(new { available = ExampleDataset.Available(typeof(ExampleDataset).Assembly), empty = ws.Read((repo, _) => !repo.ActiveObjects.Any()) });
        });
        api.MapPost("/import/exemple", (Workspace ws, HttpRequest req) =>
        {
            var assembly = typeof(ExampleDataset).Assembly;
            if (!ExampleDataset.Available(assembly)) return Results.NotFound(new { error = "L'exemple n'est livré qu'avec l'exe portable." });
            if (ws.Read((repo, _) => repo.ActiveObjects.Any()))
                return Results.Conflict(new { error = "Le référentiel n'est pas vide : l'exemple ne se charge que dans un référentiel vide." });
            // Un compte rendu par fichier, comme deux imports faits à la main.
            var reports = new List<ImportReport>();
            foreach (var step in ExampleDataset.Steps)
            {
                using var s = assembly.GetManifestResourceStream(step.Resource)!;
                reports.Add(ws.Import(repo => step.Import(s, repo, User(req)), step.Backup));
            }
            return Results.Ok(reports);
        });

        api.MapPost("/import/urba", async (Workspace ws, HttpRequest req) =>
        {
            var body = await Body(req);
            return ws.Import(repo => UrbaImporter.Import(body, repo, User(req)), BackupReasons.UrbaImport);
        });

        // draw.io en deux temps : l'analyse propose sans rien écrire, l'import applique les choix.
        api.MapPost("/import/drawio/analyse", async (Workspace ws, HttpRequest req, string? name) =>
        {
            var body = await Body(req);
            try { return Results.Ok(ws.Read((repo, _) => DrawioImporter.Analyse(body, FileName(name), repo))); }
            catch (InvalidDataException e) { return Results.BadRequest(new { error = e.Message }); }
        });

        // EV-05 R2 relations : la même analyse, rejouée avec les choix en cours (une forme reliée à la main recalcule ses flèches).
        api.MapPost("/import/drawio/analyse/choix", (Workspace ws, DrawioImportInput input) =>
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(input.Content ?? ""); }
            catch (FormatException) { return Results.BadRequest(new { error = "Contenu du fichier illisible." }); }
            if (bytes.Length == 0) return Results.BadRequest(new { error = "Fichier vide." });
            try { return Results.Ok(ws.Read((repo, _) => DrawioImporter.Analyse(new MemoryStream(bytes), FileName(input.Name), repo, input.Decisions, input.SameDrawing))); }
            catch (InvalidDataException e) { return Results.BadRequest(new { error = e.Message }); }
        });

        // Pas d'« async » : rien n'y est attendu. Le SDK 8 en fait un avertissement (CS1998), bloquant ici (Cadre.props).
        api.MapPost("/import/drawio", (Workspace ws, HttpRequest req, DrawioImportInput input) =>
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(input.Content ?? ""); }
            catch (FormatException) { return Results.BadRequest(new { error = "Contenu du fichier illisible." }); }
            if (bytes.Length == 0) return Results.BadRequest(new { error = "Fichier vide." });
            var name = FileName(input.Name);
            return Results.Ok(ws.Import(repo => DrawioImporter.Apply(new MemoryStream(bytes), name, repo, User(req), input.Decisions, input.SameDrawing, explicitOnly: true, withdraw: input.Withdraw, validator: ValidationEndpoints.IsValidator(req)), BackupReasons.DrawioImport));
        });

        api.MapGet("/import/reports", (Workspace ws) => ws.Reports);

        api.MapGet("/export/archimate", (Workspace ws, string? diagram) => ws.Read((repo, _) =>
        {
            return Results.File(ExportXml(repo, diagram), "application/xml", diagram is null ? "referentiel-archimate.xml" : "vue-archimate.xml");
        }));

        // Export B, « Pas encore dans Archi » (maquette de Camille, décisions 014 et 015) : l'état, puis le fichier. Sous
        // /api/export, donc fermé au périmètre « métier » : la sélection lit tout le référentiel, pas la lecture filtrée.
        api.MapGet("/export/a-reporter", (Workspace ws) => ws.Read((repo, _) => PendingSummary(repo, ArchiPending.Of(repo))));

        api.MapGet("/export/a-reporter/fichier", (Workspace ws) => ws.Read((repo, _) =>
        {
            var pending = ArchiPending.Of(repo);
            if (pending.NeverImported)
                return Results.Json(new { error = "Aucun modèle Archi n'a encore été importé : utilisez l'export complet." }, statusCode: StatusCodes.Status409Conflict);
            if (pending.IsEmpty)
                return Results.Json(new { error = "Rien à reporter : tout ce qui a été créé et validé ici est déjà dans Archi." }, statusCode: StatusCodes.Status409Conflict);
            var doc = ArchimateExchange.Export(repo, pending: pending);
            using var ms = new MemoryStream();
            using (var writer = System.Xml.XmlWriter.Create(ms, new System.Xml.XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
                doc.Save(writer);
            return Results.File(ms.ToArray(), "application/xml", "pas-encore-dans-archi.xml");
        }));

        api.MapGet("/export/json", (Workspace ws) => ws.Read((repo, _) =>
            Results.File(JsonSerializer.SerializeToUtf8Bytes(repo, ExportOptions), "application/json", "referentiel-complet.json")));

        api.MapGet("/export/objects.csv", (Workspace ws, HttpResponse response, string? type, string? layer, string? q, string? status) =>
            Export(ws, response, type, layer, q, status, excel: false));
        api.MapGet("/export/objects.xlsx", (Workspace ws, HttpResponse response, string? type, string? layer, string? q, string? status) =>
            Export(ws, response, type, layer, q, status, excel: true));
    }

    private static IResult Export(Workspace ws, HttpResponse response, string? type, string? layer, string? q, string? status, bool excel) =>
        ws.Read<IResult>((repo, _) =>
        {
            response.Headers.CacheControl = "no-store";
            var rows = AeTool.Application.Catalogue.ObjectTable.Rows(ObjectSelection.Filter(repo, type, layer, q, status), repo.Metamodel);
            if (excel)
            {
                try
                {
                    return Results.File(XlsxWriter.Write(rows),
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "objets.xlsx");
                }
                catch (InvalidDataException e) { return Results.BadRequest(new { error = e.Message }); }
            }
            var sb = new StringBuilder();
            foreach (var row in rows) sb.AppendLine(CsvCell.Line(row));
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", "objets.csv");
        });
}
