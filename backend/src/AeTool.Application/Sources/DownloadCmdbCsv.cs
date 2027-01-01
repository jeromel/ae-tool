using AeTool.Core;

namespace AeTool.Application.Sources;

/// <summary>À exécuter sous la transaction de la source et du référentiel.</summary>
public static class DownloadCmdbCsv
{
    public abstract record Result;
    public sealed record Expired : Result;
    public sealed record Empty : Result;
    public sealed record Accepted(byte[] Bytes) : Result;

    public static Result Execute(Repository repo, SourceProfile profile, Guid revision, ExportRequest request, string user)
    {
        var batch = CmdbExport.Prepare(repo, profile, request, revision);
        if (batch.Token != request.Token) return new Expired();
        if (batch.Rows.Count == 0) return new Empty();

        var bytes = CsvCell.File(batch.Rows.Prepend(batch.Headers));
        repo.Log(user, "Export CSV CMDB", null,
            $"{profile.Key} {FieldOrigin.Version(profile)} · {request.Mode} {request.ProjectId} {request.ScenarioId} {request.StepId} · {batch.Rows.Count} objets · {batch.Headers.Length} colonnes · {batch.Token}");
        return new Accepted(bytes);
    }
}
