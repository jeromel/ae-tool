using System.Text;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public sealed record AccessInput(
    string? PointId, string? Address, string? Protocol, string? Exposure, string? For, string? PrivateAccess, string? Solution, string? VerifiedOn, bool Force);
public sealed record AccessPointRef(string? PointId);
public sealed record AccessImportInput(string? Name, string? Content);

/// <summary>
/// Points d'accès des applications (décision 023, chemin juste) : section « Accès » de la fiche, liste de travail de
/// l'accès à distance (A10) et son export, import de l'inventaire des adresses. La liste et l'import sont fermés à une
/// vue sans l'infrastructure (ScopeContext.IsClosed) ; la fiche passe par la projection, qui y met la valeur réduite.
/// </summary>
public static class AccessEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/objects/{id}/acces", (Workspace ws, string id) => ws.Read((repo, _) =>
        {
            if (!repo.Objects.TryGetValue(id, out var o) || o.Archived) return Results.NotFound();
            var isApp = repo.Metamodel.TypeKeysWith(Roles.Application).Contains(o.TypeKey);
            var solutions = repo.Metamodel.Property(AccessPoints.Solution)?.AllowedValues ?? new List<string>();
            return Results.Ok(new { application = isApp, points = isApp ? AccessPoints.Of(repo, id) : new List<AccessPoint>(), solutions });
        }));

        api.MapPost("/objects/{id}/acces", (Workspace ws, string id, AccessInput input, HttpRequest req) =>
        {
            var normal = AccessPoints.Normalize(input.Address);
            if (normal is null) return Bad("Ce n'est ni une adresse web (https://…, http://…) ni un nom d'hôte.");
            if (!In(input.Exposure, AccessPoints.Exposures)) return Bad("Choisissez l'exposition : internet, réseau interne ou réseau partenaire.");
            if (!Empty(input.Protocol) && !In(input.Protocol, AccessPoints.Protocols)) return Bad("Protocole inconnu : HTTPS, HTTP ou autre.");
            if (!Empty(input.For) && !In(input.For, AccessPoints.Uses)) return Bad("« Pour » inconnu.");
            if (!Empty(input.PrivateAccess) && !In(input.PrivateAccess, AccessPoints.PrivateStates)) return Bad("Accès à distance inconnu.");
            DateOnly verified = DateOnly.FromDateTime(DateTime.Today);
            if (!Empty(input.VerifiedOn) && !DateOnly.TryParseExact(input.VerifiedOn!.Trim(), "yyyy-MM-dd", out verified)) return Bad("Date de vérification illisible (AAAA-MM-JJ).");
            string? warning = null;
            var status = ws.WriteUndoable(repo =>
            {
                if (!repo.Objects.TryGetValue(id, out var app) || app.Archived || !repo.Metamodel.TypeKeysWith(Roles.Application).Contains(app.TypeKey)) return 404;
                if (repo.Metamodel.Property(AccessPoints.Address) is null) ShippedProperties.Apply(repo.Metamodel);
                var solutions = repo.Metamodel.Property(AccessPoints.Solution)!.AllowedValues;
                if (!Empty(input.Solution) && solutions.Count > 0 && !In(input.Solution, solutions)) return 400;
                var mine = AccessPoints.Of(repo, id);
                if (input.PointId is { } pid && mine.All(p => p.Id != pid)) return 404;
                if (mine.Any(p => p.Address == normal && p.Id != input.PointId)) return 409;
                var other = AccessPoints.Of(repo).FirstOrDefault(p => p.Address == normal && p.ApplicationId != id);
                if (other is not null && !input.Force) { warning = $"Déjà déclarée pour {other.ApplicationName}. Enregistrer quand même ?"; return 202; }
                var value = (string? s, string[] list) => s is null ? null : s.Trim().Length == 0 ? "" : list.First(v => AccessPoints.Same(s, v));
                AccessPoints.Upsert(repo, app, input.PointId, new AccessValues(normal, value(input.Protocol, AccessPoints.Protocols),
                    value(input.Exposure, AccessPoints.Exposures), value(input.For, AccessPoints.Uses), value(input.PrivateAccess, AccessPoints.PrivateStates),
                    input.Solution?.Trim(), verified), User(req), Validation.Draft, "fiche");
                return 200;
            }, s => s == 200, User(req), _ => input.PointId is null ? "Point d'accès ajouté" : "Point d'accès modifié", _ => null);
            return status switch
            {
                404 => Results.NotFound(),
                400 => Bad("Solution d'accès privé inconnue : elle se règle dans le métamodèle."),
                409 => Bad("Cette adresse est déjà dans la liste."),
                202 => Results.Conflict(new { error = warning, warning }),
                _ => Results.Ok(new { Message = "Adresse enregistrée : " + normal + ".", address = normal }),
            };
        });

        api.MapPost("/objects/{id}/acces/retrait", (Workspace ws, string id, AccessPointRef input, HttpRequest req) =>
            Touch(ws, id, input.PointId, req, "Point d'accès retiré", p => { p.Archived = true; return true; }));

        // « Marquer publiée » (A10) : la date du jour est la date de vérification.
        api.MapPost("/objects/{id}/acces/publie", (Workspace ws, string id, AccessPointRef input, HttpRequest req) =>
            Touch(ws, id, input.PointId, req, "Point d'accès marqué publié", p =>
            {
                if (AccessPoints.Same(p.Get(AccessPoints.Exposure), AccessPoints.Internet)) return false;
                p.Set(AccessPoints.PrivateAccess, AccessPoints.Published);
                p.Set(AccessPoints.VerifiedOn, DateTime.Today.ToString("yyyy-MM-dd"));
                return true;
            }));

        api.MapGet("/acces/distance", (Workspace ws) => ws.Read((repo, _) => Results.Ok(Remote(repo))));

        api.MapGet("/acces/distance.csv", (Workspace ws, string? groupe) => ws.Read((repo, _) =>
        {
            var rows = Remote(repo).Where(r => groupe is null || r.Group == groupe).ToList();
            // Dans l'ordre où l'on configure une application dans un accès privé : hôte, protocole, port, puis application.
            var lines = new List<IEnumerable<string?>> { new[] { "hôte", "protocole", "port", "application", "adresse", "pour", "état", "solution", "vérifié le" } };
            lines.AddRange(rows.Select(r => new[] { r.Host, r.Protocol, r.Port, r.Application, r.Address, r.For, r.State, r.Solution, r.VerifiedOn }));
            return Results.File(CsvCell.File(lines), "text/csv", $"acces-a-distance-{groupe ?? "tout"}-{DateTime.Today:yyyy-MM-dd}.csv");
        }));

        // Lignes « à décider » d'un inventaire (contrôle de Colbert, point 2) : le PO corrige son classeur et le réimporte ;
        // l'import est idempotent. Le classeur n'est pas gardé : il est renvoyé, comme pour l'import.
        api.MapPost("/import/acces/a-decider", (Workspace ws, HttpRequest req, AccessImportInput input) =>
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(input.Content ?? ""); }
            catch (FormatException) { return Bad("Contenu du fichier illisible."); }
            try
            {
                var report = ws.Read((repo, _) => AccessImport.Run(TabularReader.Read(new MemoryStream(bytes), input.Name), repo, User(req), DateOnly.FromDateTime(DateTime.Today), false));
                var lines = new List<IEnumerable<string?>> { new[] { "ligne", "adresse", "application", "exposition", "accès privé", "état", "raison" } };
                lines.AddRange(report.Lines.Where(l => l.State is AccessImport.Undecided or AccessImport.Rejected)
                    .Select(l => new[] { l.Row.ToString(), l.Address, l.Application, l.Exposure, l.PrivateAccess, l.State, l.Note }));
                return Results.File(CsvCell.File(lines), "text/csv", "inventaire-a-decider.csv");
            }
            catch (InvalidDataException e) { return Bad(e.Message); }
        });

        api.MapPost("/import/acces/analyse", async (Workspace ws, HttpRequest req, string? name) =>
        {
            var body = await Body(req);
            try { return Results.Ok(ws.Read((repo, _) => AccessImport.Run(TabularReader.Read(body, name), repo, User(req), DateOnly.FromDateTime(DateTime.Today), false))); }
            catch (InvalidDataException e) { return Bad(e.Message); }
        });

        api.MapPost("/import/acces", (Workspace ws, HttpRequest req, AccessImportInput input) =>
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(input.Content ?? ""); }
            catch (FormatException) { return Bad("Contenu du fichier illisible."); }
            if (bytes.Length == 0) return Bad("Fichier vide.");
            SourceTable table;
            try { table = TabularReader.Read(new MemoryStream(bytes), input.Name); }
            catch (InvalidDataException e) { return Bad(e.Message); }
            try
            {
                var report = ws.WriteUndoable(repo =>
                {
                    if (repo.Metamodel.Property(AccessPoints.Address) is null) ShippedProperties.Apply(repo.Metamodel);
                    var r = AccessImport.Run(table, repo, User(req), DateOnly.FromDateTime(DateTime.Today), true);
                    repo.Log(User(req), "Inventaire des adresses importé", null, $"{r.Created} nouvelles, {r.Verified} vérifiées, {r.ToDecide} à décider");
                    return r;
                }, r => r.Created + r.Verified > 0, User(req), _ => "Import de l'inventaire des adresses", _ => null);
                return Results.Ok(report);
            }
            catch (InvalidDataException e) { return Bad(e.Message); }
        });
    }

    /// <summary>Une ligne de la liste de travail de l'accès à distance (A10).</summary>
    public sealed record RemoteRow(
        string Group, string State, string ApplicationId, string Application, string PointId, string Address, string Host, string? Protocol,
        string Port, string? For, string? Solution, string? VerifiedOn);

    /// <summary>Points internes, dans l'ordre de travail : à publier, non renseigné, publiés, non concernés (023, point 10).</summary>
    public static List<RemoteRow> Remote(Repository repo)
    {
        string[] order = { "a-publier", "non-renseigne", "publies", "non-concernes" };
        return AccessPoints.Of(repo).Where(p => AccessPoints.Same(p.Exposure, AccessPoints.Internal) && p.Address is not null).Select(p =>
        {
            var (group, state) = p.PrivateAccess switch
            {
                var s when AccessPoints.Same(s, AccessPoints.ToPublish) => ("a-publier", AccessPoints.ToPublish),
                var s when AccessPoints.Same(s, AccessPoints.Published) => ("publies", AccessPoints.Published),
                var s when AccessPoints.Same(s, AccessPoints.NotConcerned) => ("non-concernes", AccessPoints.NotConcerned),
                _ => ("non-renseigne", "non renseigné"),
            };
            var protocol = p.Protocol ?? AccessPoints.ProtocolOf(p.Address);
            var port = p.Address!.Contains("://") ? new Uri(p.Address).Port.ToString() : protocol == "HTTP" ? "80" : "443";
            return new RemoteRow(group, state, p.ApplicationId, p.ApplicationName, p.Id, p.Address, AccessPoints.HostOf(p.Address), protocol, port, p.For, p.Solution, p.VerifiedOn);
        }).OrderBy(r => Array.IndexOf(order, r.Group)).ThenBy(r => r.Application, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static IResult Touch(Workspace ws, string appId, string? pointId, HttpRequest req, string action, Func<ArchObject, bool> change)
    {
        var status = ws.WriteUndoable(repo =>
        {
            var point = AccessPoints.Of(repo, appId).FirstOrDefault(p => p.Id == pointId);
            if (point is null) return 404;
            var p = repo.Objects[point.Id];
            var before = ChangeSet.Capture(p);
            if (!change(p)) return 204;
            p.UpdatedAt = DateTime.UtcNow;
            p.UpdatedBy = User(req);
            repo.Log(User(req), action, JournalKinds.Object, p.Id, ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(p)), $"{point.Address} sur {point.ApplicationName}");
            return 200;
        }, s => s == 200, User(req), _ => action, _ => null);
        return status switch { 404 => Results.NotFound(), 204 => Results.NoContent(), _ => Results.Ok(new { Message = action + "." }) };
    }

    private static bool Empty(string? s) => string.IsNullOrWhiteSpace(s);
    private static bool In(string? s, IEnumerable<string> list) => s is not null && list.Any(v => AccessPoints.Same(s, v));
    private static IResult Bad(string error) => Results.BadRequest(new { error });
}
