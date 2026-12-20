using AeTool.Api.Storage;
using AeTool.Application.Qualification;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public static class ArchiReturnEndpoints
{
    public sealed record Files(string? Original, string Returned, string? Token = null, int[]? Indexes = null, Guid? ExportId = null);

    public static void Map(RouteGroupBuilder api)
    {
        var exports = api.MapGroup("/import/archimate/exports");
        exports.MapGet("", (Workspace ws, ArchiExportStore store, HttpRequest req) =>
            WithModel(ws, repo => Results.Ok(store.List(User(req), repo))));
        exports.MapPost("", (Workspace ws, ArchiExportStore store, HttpRequest req) =>
            WithModel(ws, repo =>
            {
                if (repo.ReadOnly) return Results.StatusCode(403);
                var xml = ExchangeEndpoints.ExportXml(repo);
                var version = store.Save(User(req), repo, xml);
                return Results.File(xml, "application/xml", version.Filename);
            }));
        exports.MapDelete("/{id:guid}", (Guid id, Workspace ws, ArchiExportStore store, HttpRequest req) =>
            WithModel(ws, repo =>
            {
                if (repo.ReadOnly) return Results.StatusCode(403);
                store.Delete(User(req), repo, id);
                return Results.Ok(new { deleted = id });
            }));
        api.MapPost("/import/archimate/compare", (Workspace ws, ArchiExportStore store, Files files, HttpRequest req) => Run(ws, store, files, req, false));
        api.MapPost("/import/archimate/apply", (Workspace ws, ArchiExportStore store, Files files, HttpRequest req) => Run(ws, store, files, req, true));
    }

    private static IResult WithModel(Workspace ws, Func<Repository, IResult> action)
    {
        if (ScopeContext.View != null || ProjectionContext.Current != null) return Results.StatusCode(403);
        try { return ws.Read((repo, _) => action(repo)); }
        catch (InvalidDataException e) { return Results.BadRequest(new { error = e.Message }); }
    }

    private static IResult Run(Workspace ws, ArchiExportStore store, Files files, HttpRequest req, bool apply)
    {
        if (ScopeContext.View != null || ProjectionContext.Current != null) return Results.StatusCode(403);
        IResult Review(Repository repo)
        {
            if ((files.ExportId == null) == (files.Original == null))
                return Results.BadRequest(new { error = "Choisissez une seule version initiale." });
            var original = files.Original ?? store.Read(User(req), repo, files.ExportId!.Value);
            var result = ArchiReturn.Compare(repo, ArchimateExchange.ReadReturn(original, repo.Metamodel, repo),
                ArchimateExchange.ReadReturn(files.Returned, repo.Metamodel, repo));
            if (!apply) return Results.Ok(result);
            if (files.Token != result.Token) return Results.Conflict(new { error = "Les écarts ont changé. Relancez la comparaison." });
            return Results.Ok(new { updated = result.Apply(repo, files.Indexes ?? [], User(req)) });
        }
        try
        {
            return apply ? ws.Write(Review, BackupReasons.ArchiImport) : ws.Read((repo, _) => Review(repo));
        }
        catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
        catch (InvalidDataException e) { return Results.BadRequest(new { error = e.Message }); }
        catch (System.Xml.XmlException) { return Results.BadRequest(new { error = "Fichier XML illisible." }); }
    }
}
