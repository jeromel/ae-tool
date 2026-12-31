using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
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
    private readonly PrivateFiles _files;

    public static IRepositoryStore Open(DataPaths paths, IConfiguration config) =>
        Open(paths, config, null, false);

    /// <summary>Verrou d'un dossier protégé, à prendre avant de l'ouvrir ; nul pour l'installation standard.</summary>
    internal static IDisposable? Hold(DataPaths paths, IConfiguration config) =>
        config["Storage:KeyDirectory"] is { Length: > 0 } keys && Path.IsPathFullyQualified(keys) && Path.GetFileName(paths.RepositoryFile) == FileName
            ? CheckedWitness(paths, keys, config).Hold() : null;

    internal static IRepositoryStore Open(DataPaths paths, IConfiguration config, string? originalName, bool legacySource, StorageOpening opening = StorageOpening.Normal)
    {
        var keep = config.GetValue("Storage:BackupsToKeep", BackupStore.DefaultToKeep);
        var daily = config.GetValue("Storage:DailyBackupsToKeep", BackupStore.DefaultDailyToKeep);
        var keys = config["Storage:KeyDirectory"];
        var init = config.GetValue<bool>("Storage:InitializeProtected");
        var thumbprint = config["Storage:Certificate"];
        if (thumbprint == null && keys == null && !init && !paths.RepositoryFile.EndsWith(".ae", StringComparison.OrdinalIgnoreCase)
            && !File.Exists(Path.Combine(paths.Directory, Marker)) && !File.Exists(Path.Combine(paths.Directory, FileName)))
            return new JsonFileStore(paths.RepositoryFile, keep, daily);
        if (Path.GetFileName(paths.RepositoryFile) != FileName || string.IsNullOrWhiteSpace(keys) || !Path.IsPathFullyQualified(keys))
            throw new InvalidOperationException("Stockage protégé · préciser le chemin de referentiel.ae et un dossier de clés absolu séparé.");
        return new ProtectedStore(paths, new DirectoryInfo(keys), init, keep, daily, originalName, legacySource, thumbprint,
            CheckedWitness(paths, keys, config), opening);
    }

    // Avant le verrou et l’inventaire d’un transfert, puis de nouveau à l’ouverture.
    internal static LastKnownState CheckedWitness(DataPaths paths, string keyDirectory, IConfiguration config)
    {
        var data = new DirectoryInfo(paths.Directory);
        var keys = new DirectoryInfo(keyDirectory);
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
            throw new StorageRefusedException("Deux dossiers privés existants, séparés et sans lien sont requis.");
        StoragePermissions.CheckTree(data, "données");
        StoragePermissions.CheckTree(keys, "trousseau");
        return LastKnownState.For(paths, keyDirectory, config);
    }

    private ProtectedStore(DataPaths paths, DirectoryInfo keys, bool init, int keep, int daily, string? original, bool legacy, string? thumbprint,
        LastKnownState witness, StorageOpening opening)
    {
        _path = paths.RepositoryFile;
        var data = new DirectoryInfo(paths.Directory);
        var marker = Path.Combine(data.FullName, Marker);
        if (init)
        {
            if (data.EnumerateFileSystemInfos().Any() || keys.EnumerateFileSystemInfos().Any())
                throw new InvalidOperationException("Initialisation refusée. Les deux dossiers doivent être vides.");
        }
        else if (!File.Exists(marker) || File.ReadAllText(marker) != (legacy ? "v1" : "v2") || !File.Exists(_path) || !keys.EnumerateFiles("key-*.xml").Any()
                 || File.Exists(Path.Combine(paths.Directory, JournalFile.FileName))
                 || File.Exists(Path.Combine(paths.Directory, "referentiel.json")))
            throw new InvalidOperationException("Stockage protégé incomplet ou mixte. Rétablir les fichiers et les clés.");
        var certificate = thumbprint == null ? null : Certificate(thumbprint, init);
        var provider = DataProtectionProvider.Create(keys, builder =>
        {
            builder.SetApplicationName("ae-tool-storage-v1");
            if (certificate != null) builder.ProtectKeysWithCertificate(certificate).UnprotectKeysWithAnyCertificate(certificate);
            else if (OperatingSystem.IsWindows()) builder.ProtectKeysWithDpapi();
            if (!init) builder.DisableAutomaticKeyGeneration();
        });
        _files = paths.Files = legacy ? paths.Files : new PrivateFiles(_path, keys, provider, init, original, witness, opening);
        if (!legacy && !init && !string.Equals(_files.CertificateId, certificate?.Thumbprint, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Certificat de stockage différent de celui attendu.");
        if (init) _files.CertificateId = certificate?.Thumbprint;
        _snapshot = provider.CreateProtector("snapshot-v1");
        _backups = new BackupStore(Path.Combine(paths.Directory, BackupStore.FolderName), keep, daily,
            provider.CreateProtector("backup-v1"));
        if (init)
        {
            AtomicFile.WriteText(marker, "v2", true);
            _files.Write(paths.File("utilisateurs.json"), "[]"u8.ToArray());
            Save(new Repository());
        }
        // Contrôler avant le démarrage des autres services et avant la reprise de temporaires.
        Load();
        if (init && original == null) _files.Publish();
    }

    private static X509Certificate2 Certificate(string id, bool init)
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        var cert = store.Certificates.SingleOrDefault(c => c.Thumbprint.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (cert == null || !cert.HasPrivateKey || (init && (cert.NotBefore > DateTime.Now || cert.NotAfter < DateTime.Now)))
            throw new InvalidOperationException("Certificat de stockage absent, sans clé privée ou hors validité pour l’initialisation.");
        using var rsa = cert.GetRSAPrivateKey();
        if (rsa is null || rsa.KeySize < 2048) throw new InvalidOperationException("Certificat RSA de stockage requis.");
        return cert;
    }

    internal void TransferBackup(BackupInfo info, Repository repository)
    {
        _backups.Import(info, repository);
    }

    internal void Publish() => _files.Publish();

    public Repository Load()
    {
        var bytes = Decrypt(_snapshot, _files.ReadSnapshot(_path));
        try { return RepositoryUpgrader.ReadCurrentSnapshot(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private sealed class ClearOnDispose : MemoryStream
    {
        private readonly byte[] _content;
        public ClearOnDispose(byte[] content) : base(content, writable: false) => _content = content;

        protected override void Dispose(bool disposing)
        {
            if (disposing) CryptographicOperations.ZeroMemory(_content);
            base.Dispose(disposing);
        }
    }

    internal static MemoryStream Unprotect(IDataProtector protector, byte[] encrypted) =>
        new ClearOnDispose(Decrypt(protector, encrypted));

    private static byte[] Decrypt(IDataProtector protector, byte[] encrypted)
    {
        try { return protector.Unprotect(encrypted); }
        catch (CryptographicException) { throw new InvalidDataException("Fichier protégé illisible. Vérifier la clé et l’intégrité."); }
    }

    public void Save(Repository repository)
    {
        if (repository.ReadOnly) throw new InvalidOperationException("Schéma en lecture seule.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(repository);
        try
        {
            var encrypted = _snapshot.Protect(bytes);
            _files.WriteEncrypted(_path, encrypted);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void SaveJournal(Repository repository) => Save(repository);
    public BackupInfo Backup(Repository repository, string reason, DateTime now) => _backups.Create(repository, reason, now);
    public List<BackupInfo> Backups() => _backups.List();
    public string? BackupPath(string? name) => _backups.PathOf(name);
    public Repository ReadBackup(string path) => _backups.Read(path);
}
