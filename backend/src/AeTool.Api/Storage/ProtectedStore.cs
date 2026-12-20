using System.Security.Cryptography;
using System.Text.Json;
using AeTool.Core;
using Microsoft.AspNetCore.DataProtection;

namespace AeTool.Api.Storage;

/// <summary>Pilote ADR 038 sur dossier neuf. Un instantané atomique inclut le journal.</summary>
public sealed class ProtectedStore : IRepositoryStore
{
    public const string FileName = "referentiel.ae";
    private const string Marker = ".ae-protected";
    private readonly string _path;
    private readonly IDataProtector _snapshot;
    private readonly BackupStore _backups;
    private byte[]? _lastSnapshot;

    public static IRepositoryStore Open(DataPaths paths, IConfiguration config)
    {
        var keep = config.GetValue("Storage:BackupsToKeep", BackupStore.DefaultToKeep);
        var daily = config.GetValue("Storage:DailyBackupsToKeep", BackupStore.DefaultDailyToKeep);
        var keys = config["Storage:KeyDirectory"];
        var init = config.GetValue<bool>("Storage:InitializeProtected");
        if (keys == null && !init && !paths.RepositoryFile.EndsWith(".ae", StringComparison.OrdinalIgnoreCase)
            && !File.Exists(Path.Combine(paths.Directory, Marker)) && !File.Exists(Path.Combine(paths.Directory, FileName)))
            return new JsonFileStore(paths.RepositoryFile, keep, daily);
        if (Path.GetFileName(paths.RepositoryFile) != FileName || string.IsNullOrWhiteSpace(keys) || !Path.IsPathFullyQualified(keys))
            throw new InvalidOperationException("Stockage protégé · préciser le chemin de referentiel.ae et un dossier de clés absolu séparé.");
        return new ProtectedStore(paths, new DirectoryInfo(keys), init, keep, daily);
    }

    private ProtectedStore(DataPaths paths, DirectoryInfo keys, bool init, int keep, int daily)
    {
        _path = paths.RepositoryFile;
        var data = new DirectoryInfo(paths.Directory);
        static bool Inside(DirectoryInfo child, DirectoryInfo parent) =>
            (Path.TrimEndingDirectorySeparator(child.FullName) + Path.DirectorySeparatorChar).StartsWith(
                Path.TrimEndingDirectorySeparator(parent.FullName) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        static bool Linked(DirectoryInfo? directory)
        {
            for (; directory != null; directory = directory.Parent)
                if (directory.LinkTarget != null) return true;
            return false;
        }
        if (!data.Exists || !keys.Exists || Inside(keys, data) || Inside(data, keys) || Linked(keys) || Linked(data))
            throw new InvalidOperationException("Deux dossiers privés existants, séparés et sans lien sont requis.");
        if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(keys.FullName) &
            (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
             UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) != 0)
            throw new InvalidOperationException("Réserver le dossier des clés au compte d’exécution.");
        var marker = Path.Combine(data.FullName, Marker);
        if (init)
        {
            if (data.EnumerateFileSystemInfos().Any() || keys.EnumerateFileSystemInfos().Any())
                throw new InvalidOperationException("Initialisation refusée. Les deux dossiers doivent être vides.");
        }
        else if (!File.Exists(marker) || !File.Exists(_path) || !keys.EnumerateFiles("key-*.xml").Any()
                 || File.Exists(Path.Combine(paths.Directory, JournalFile.FileName))
                 || File.Exists(Path.Combine(paths.Directory, "referentiel.json")))
            throw new InvalidOperationException("Stockage protégé incomplet ou mixte. Rétablir les fichiers et les clés.");
        var provider = DataProtectionProvider.Create(keys, builder =>
        {
            builder.SetApplicationName("ae-tool-storage-v1");
            if (OperatingSystem.IsWindows()) builder.ProtectKeysWithDpapi();
            if (!init) builder.DisableAutomaticKeyGeneration();
        });
        _snapshot = provider.CreateProtector("snapshot-v1");
        _backups = new BackupStore(Path.Combine(paths.Directory, BackupStore.FolderName), keep, daily,
            provider.CreateProtector("backup-v1"));
        if (init)
        {
            AtomicFile.WriteText(marker, "v1", true);
            Save(new Repository());
        }
        // Contrôler avant le démarrage des autres services et avant la reprise de temporaires.
        Load();
    }

    public Repository Load()
    {
        var encrypted = File.ReadAllBytes(_path);
        using var stream = Unprotect(_snapshot, encrypted);
        var repo = RepositoryUpgrader.Read(stream, out var upgraded);
        if (upgraded || repo.ReadOnly) throw new InvalidOperationException("Schéma incompatible avec le pilote protégé.");
        _lastSnapshot = SHA256.HashData(encrypted);
        return repo;
    }

    internal static MemoryStream Unprotect(IDataProtector protector, byte[] encrypted)
    {
        try { return new MemoryStream(protector.Unprotect(encrypted), writable: false); }
        catch (CryptographicException) { throw new InvalidDataException("Fichier protégé illisible. Vérifier la clé et l’intégrité."); }
    }

    public void Save(Repository repository)
    {
        if (repository.ReadOnly) throw new InvalidOperationException("Schéma en lecture seule.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(repository);
        try
        {
            var encrypted = _snapshot.Protect(bytes);
            // Un seul écrivain. Détecter une substitution depuis la dernière lecture avant remplacement.
            if (_lastSnapshot != null)
            {
                using var previous = File.OpenRead(_path);
                if (!_lastSnapshot.AsSpan().SequenceEqual(SHA256.HashData(previous)))
                    throw new InvalidDataException("Le fichier protégé a changé. Écriture refusée.");
            }
            AtomicFile.Write(_path, encrypted, ownerOnly: true);
            _lastSnapshot = SHA256.HashData(encrypted);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void SaveJournal(Repository repository) => Save(repository);
    public BackupInfo Backup(Repository repository, string reason, DateTime now) => _backups.Create(repository, reason, now);
    public List<BackupInfo> Backups() => _backups.List();
    public string? BackupPath(string? name) => _backups.PathOf(name);
    public Repository ReadBackup(string path) => _backups.Read(path);
}
