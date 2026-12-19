using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AeTool.Application.Qualification;

namespace AeTool.Api.Storage;

/// <summary>Un document par session. Un identifiant de compte ne devient jamais un chemin.</summary>
public sealed class QualificationStore(DataPaths paths) : IQualificationStore
{
    private string Folder(string owner) => Path.Combine(paths.Directory, "qualifications",
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(owner))));
    private string Location(string owner, Guid id) => Path.Combine(Folder(owner), $"{id:N}.json");

    public IReadOnlyList<SessionInfo> List(string owner)
    {
        var folder = Folder(owner);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*.json").Select(ReadFile)
            .Select(s => s.Info).OrderByDescending(i => i.UpdatedAt).ToArray();
    }

    private static QualificationSession ReadFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return JsonSerializer.Deserialize<QualificationSession>(stream) ?? throw new InvalidDataException("Session illisible.");
    }

    public QualificationSession? Read(string owner, Guid id)
    {
        var file = Location(owner, id);
        return File.Exists(file) ? ReadFile(file) : null;
    }

    public void Save(string owner, QualificationSession session) =>
        AtomicFile.Write(Location(owner, session.Info.Id), stream => JsonSerializer.Serialize(stream, session), ownerOnly: true);
}
