using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AeTool.Application.Continuity;

namespace AeTool.Api.Storage;

/// <summary>L'outil reste fermé : le dossier ouvert ne fait pas suite au dernier état connu, ou rien ne permet de le savoir.</summary>
public sealed class ContinuityException(Continuity found, DateTime? knownAt, DateTime? openedAt, bool target = false)
    : InvalidOperationException("Le dossier ouvert ne fait pas suite au dernier état connu sur ce poste. Reprise à confirmer sur la machine.")
{
    public Continuity Found { get; } = found;
    /// <summary>Le désaccord vient de la destination d'un transfert, déjà suivie.</summary>
    public bool Target { get; } = target;
    public DateTime? KnownAt { get; } = knownAt;
    public DateTime? OpenedAt { get; } = openedAt;
}

/// <summary>Refus d'ouvrir dont le message suffit à agir : la console le montre seul, sans trace technique.</summary>
public sealed class StorageRefusedException(string message) : InvalidOperationException(message);

/// <summary>
/// Le repère sur le disque (décision 043). Un petit fichier par dossier de données, dans le profil local du compte qui lance
/// l'outil. Il n'est pas chiffré : il doit rester lisible quand un ancien trousseau revient. Il ne contient que des numéros au
/// hasard, des dates et des raisons prises dans une liste.
/// </summary>
public sealed class LastKnownState
{
    public const string Setting = "Storage:WitnessDirectory";
    /// <summary>Remplacé par les tests, pour ne jamais écrire dans le vrai profil.</summary>
    public static Func<string> DefaultDirectory { get; set; } = () =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify) is { Length: > 0 } profile
            ? Path.Combine(profile, "AeTool", "reperes") : "";

    private const UnixFileMode Shared = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
    private readonly string _path;

    private LastKnownState(string path) => _path = path;

    public static LastKnownState For(DataPaths paths, string keyDirectory, IConfiguration config)
    {
        var directory = config[Setting] ?? DefaultDirectory();
        if (!Path.IsPathFullyQualified(directory))
            throw new StorageRefusedException($"Aucun emplacement pour le repère du dernier état connu. Préciser un dossier local absolu avec {Setting}.");
        directory = Path.GetFullPath(directory);
        static string Root(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) + Path.DirectorySeparatorChar;
        if (new[] { paths.Directory, keyDirectory }.Any(d => Root(directory).StartsWith(Root(d), StringComparison.OrdinalIgnoreCase)))
            throw new StorageRefusedException($"Le repère du dernier état connu doit rester hors du dossier de données et du trousseau ({Setting}).");
        for (var d = new DirectoryInfo(directory); d != null; d = d.Parent)
            if (d.LinkTarget != null) throw new StorageRefusedException($"Lien interdit pour le dossier du repère ({Setting}).");
        try
        {
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(directory);
            else Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            StoragePermissions.RequirePrivate(new DirectoryInfo(directory), "dossier du repère");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new StorageRefusedException($"Le dossier du repère du dernier état connu ne peut pas être créé. Préciser un dossier local accessible avec {Setting}.");
        }
        var data = Path.TrimEndingDirectorySeparator(paths.Directory);
        if (OperatingSystem.IsWindows()) data = data.ToUpperInvariant();
        var path = Path.Combine(directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data)))[..32].ToLowerInvariant() + ".json");
        if (new FileInfo(path + ".lock").LinkTarget is not null)
            throw new StorageRefusedException("Lien interdit pour le verrou du repère.");
        if (OperatingSystem.IsWindows())
            foreach (var name in new[] { path, path + ".lock", path + ".tmp" })
            {
                FileSystemInfo item;
                try { item = File.GetAttributes(name).HasFlag(FileAttributes.Directory) ? new DirectoryInfo(name) : new FileInfo(name); }
                catch (FileNotFoundException) { continue; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    throw new StorageRefusedException("Stockage protégé · accès au repère invérifiable.");
                }
                StoragePermissions.RequirePrivate(item, "repère, temporaire ou verrou");
            }
        return new(path);
    }

    /// <summary>Un seul processus par dossier : tenu tant que l'outil tourne, refusé sinon.</summary>
    public IDisposable Hold()
    {
        try { return new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (UnauthorizedAccessException) { throw new StorageRefusedException($"Le compte qui lance l’outil ne peut pas écrire dans le dossier du repère. Corriger les droits, ou en choisir un autre avec {Setting}."); }
        catch (IOException) { throw new StorageRefusedException("Ce dossier de données est déjà ouvert par l’outil. Arrêter l’autre exécution, puis recommencer."); }
    }

    public (Witness? Known, bool Unreadable) Read()
    {
        var file = new FileInfo(_path);
        if (file.LinkTarget != null) return (null, true);
        if (!file.Exists) return (null, Directory.Exists(_path));
        try
        {
            // Un repère que d'autres comptes peuvent modifier ne prouve plus rien.
            if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(_path) & Shared) != 0) return (null, true);
            var known = JsonSerializer.Deserialize<Witness>(File.ReadAllBytes(_path));
            return known is { Place.Length: > 0, State.Length: > 0, Resumes: not null } ? (known, false) : (null, true);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return (null, true); }
    }

    public void Write(Witness known) => AtomicFile.Write(_path, JsonSerializer.SerializeToUtf8Bytes(known), ownerOnly: true);

    /// <summary>Un repère illisible n'est pas effacé : il est mis de côté pour l'examen.</summary>
    public void SetAside(DateTime now) => AtomicFile.SetAside(_path, $"{_path}.ecarte-{now:yyyyMMdd-HHmmss-fff}");
}
