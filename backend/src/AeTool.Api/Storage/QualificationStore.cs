using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AeTool.Application.Qualification;

namespace AeTool.Api.Storage;

/// <summary>Un document par session. Un identifiant de compte ne devient jamais un chemin.</summary>
public sealed class QualificationStore(DataPaths paths) : IQualificationStore
{
    private string Folder(string owner, WorkshopKind kind) => Path.Combine(paths.Directory, "qualifications", kind == WorkshopKind.Drawing ? "drawio" : "",
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(owner))));
    private string Location(string owner, Guid id, WorkshopKind kind) => Path.Combine(Folder(owner, kind), $"{id:N}.json");

    public IReadOnlyList<SessionInfo> List(string owner, WorkshopKind kind)
    {
        var folder = Folder(owner, kind);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*.json").Select(ReadFile)
            .Select(s => s.Info).OrderByDescending(i => i.UpdatedAt).ToArray();
    }

    private static QualificationSession ReadFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return JsonSerializer.Deserialize<QualificationSession>(stream) ?? throw new InvalidDataException("Session illisible.");
    }

    public QualificationSession? Read(string owner, Guid id, WorkshopKind kind)
    {
        var file = Location(owner, id, kind);
        return File.Exists(file) ? ReadFile(file) : null;
    }

    public void Save(string owner, QualificationSession session, WorkshopKind kind) =>
        AtomicFile.Write(Location(owner, session.Info.Id, kind), stream => JsonSerializer.Serialize(stream, session), ownerOnly: true);
}
