using System.Reflection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace AeTool.Api;

/// <summary>
/// EV-19, décision 022 point 4 : l'interface est incorporée à l'exe portable (ressources « wwwroot/… »), et servie par ce
/// fournisseur, écrit ici sans paquet (006). Rien ne s'extrait sur le disque. Il ne sert que des ressources exactement
/// nommées : un chemin qui n'en est pas une, « .. » compris, n'existe pas. Le type de contenu et l'ETag viennent du cadre
/// (UseStaticFiles), l'ETag à partir de la date donnée ici et de la taille.
/// </summary>
public sealed class EmbeddedWebRoot : IFileProvider
{
    public const string Prefix = "wwwroot/";
    private readonly Dictionary<string, string> _files;
    private readonly Func<string, Stream?> _open;
    private readonly DateTimeOffset _modified;

    /// <param name="names">Noms des ressources ; seuls ceux qui commencent par « wwwroot/ » (ou « wwwroot\ ») sont servis.</param>
    public EmbeddedWebRoot(IEnumerable<string> names, Func<string, Stream?> open, DateTimeOffset modified)
    {
        _files = names.Select(n => (name: n, path: n.Replace('\\', '/')))
            .Where(x => x.path.StartsWith(Prefix, StringComparison.Ordinal))
            .ToDictionary(x => "/" + x.path[Prefix.Length..], x => x.name, StringComparer.Ordinal);
        _open = open;
        _modified = modified;
    }

    /// <summary>Les ressources « wwwroot/… » d'un assemblage ; vide pour l'API ordinaire, qui n'en porte pas.</summary>
    public static EmbeddedWebRoot Of(Assembly assembly) =>
        new(assembly.GetManifestResourceNames(), assembly.GetManifestResourceStream, DateTimeOffset.UtcNow);

    public bool IsEmpty => _files.Count == 0;

    public IFileInfo GetFileInfo(string subpath)
    {
        var key = "/" + (subpath ?? "").Replace('\\', '/').TrimStart('/');
        if (!_files.TryGetValue(key, out var name) || _open(name) is not { } probe) return new NotFoundFileInfo(subpath ?? "");
        using (probe) return new Resource(Path.GetFileName(key), probe.Length, () => _open(name)!, _modified);
    }

    // Aucun parcours de dossier : le renvoi vers index.html se fait par MapFallbackToFile, qui lit un fichier.
    public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;

    public IChangeToken Watch(string filter) => NullChangeToken.Singleton;

    private sealed class Resource(string name, long length, Func<Stream> open, DateTimeOffset modified) : IFileInfo
    {
        public bool Exists => true;
        public long Length => length;
        public string? PhysicalPath => null;
        public string Name => name;
        public DateTimeOffset LastModified => modified;
        public bool IsDirectory => false;
        public Stream CreateReadStream() => open();
    }
}

/// <summary>EV-19, point 7 : Hydréane, incorporé à l'exe portable, se charge à la demande dans un référentiel vide.</summary>
public static class ExampleDataset
{
    public const string Resource = "exemples/hydreane-referentiel.xml";

    public static Stream? Open(Assembly assembly) => assembly.GetManifestResourceStream(Resource);
}
