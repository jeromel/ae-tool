using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AeTool.Connectors;
using AeTool.Core;

namespace AeTool.Api.Storage;

public sealed class ArchiExportStore(DataPaths paths) : XmlExportStore(paths, "archi-exports");
public sealed class DrawingExportStore(DataPaths paths) : XmlExportStore(paths, "drawio-exports");

public abstract class XmlExportStore(DataPaths paths, string directory)
{
    public sealed record Version(Guid Id, DateTime CreatedAt, string Filename);
    private string Folder(string owner, Repository repo) => Path.Combine(paths.Directory, directory,
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[] { Path.GetFileName(paths.RepositoryFile), owner, repo.ModelId }))));

    private static Version Info(Guid id, string path) =>
        new(id, File.GetLastWriteTimeUtc(path), $"archi-{id:N}.xml");

    public Version Save(string owner, Repository repo, byte[] xml, Guid? version = null)
    {
        if (xml.LongLength > SafeXml.MaxBytes) throw new InvalidDataException("Le XML dépasse la limite de lecture.");
        var id = version ?? Guid.NewGuid();
        var path = Path.Combine(Folder(owner, repo), $"{id:N}.xml.gz");
        AtomicFile.Write(path, stream =>
        {
            using var gzip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true);
            gzip.Write(xml);
        }, ownerOnly: true);
        return Info(id, path);
    }

    public Version[] List(string owner, Repository repo)
    {
        var folder = Folder(owner, repo);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*.xml.gz")
            .Select(path => (path, name: Path.GetFileName(path)[..^7]))
            .Where(item => Guid.TryParseExact(item.name, "N", out _))
            .Select(item => Info(Guid.Parse(item.name), item.path))
            .OrderByDescending(item => item.CreatedAt).ToArray();
    }

    public string Read(string owner, Repository repo, Guid id)
    {
        var path = Path.Combine(Folder(owner, repo), $"{id:N}.xml.gz");
        if (!File.Exists(path)) throw new ArgumentException("Export initial introuvable. Choisissez un autre export ou chargez le XML initial.");
        using var gzip = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        var buffer = new byte[65536];
        int n;
        while ((n = gzip.Read(buffer)) > 0)
        {
            if (bytes.Length + n > SafeXml.MaxBytes) throw new InvalidDataException("Export initial trop volumineux.");
            bytes.Write(buffer, 0, n);
        }
        return Encoding.UTF8.GetString(bytes.GetBuffer(), 0, (int)bytes.Length);
    }

    public void Delete(string owner, Repository repo, Guid id) =>
        File.Delete(Path.Combine(Folder(owner, repo), $"{id:N}.xml.gz"));
}
