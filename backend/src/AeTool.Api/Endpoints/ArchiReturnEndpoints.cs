using AeTool.Application.Qualification;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Api.Http;

namespace AeTool.Api.Endpoints;

public static class ArchiReturnEndpoints
{
    public sealed record Files(string Original, string Returned, string? Token = null, int[]? Indexes = null);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/import/archimate/compare", (Workspace ws, Files files, HttpRequest req) => Run(ws, files, req, false));
        api.MapPost("/import/archimate/apply", (Workspace ws, Files files, HttpRequest req) => Run(ws, files, req, true));
    }

    private static IResult Run(Workspace ws, Files files, HttpRequest req, bool apply)
    {
        if (ScopeContext.View != null || ProjectionContext.Current != null) return Results.StatusCode(403);
        IResult Review(Repository repo)
        {
            var result = ArchiReturn.Compare(repo, ArchimateExchange.ReadReturn(files.Original, repo.Metamodel),
                ArchimateExchange.ReadReturn(files.Returned, repo.Metamodel));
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
