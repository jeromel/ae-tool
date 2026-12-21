using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;
using System.Text.Json;

namespace AeTool.Api.Storage;

/// <summary>Fichiers annexes du poste. L'état de référence vit avec les clés, hors du dossier copiable.</summary>
public sealed class PrivateFiles
{
    private readonly string _root;
    private readonly IDataProtector? _files;
    private readonly IDataProtector? _state;
    private readonly string? _index;
    private readonly Dictionary<string,string> _hashes = new();
    private bool _ready;
    private readonly object _gate = new();
    public bool Protected => _files != null;
    public string? KeyDirectory { get; }
    internal string? CertificateId { get; set; }
    public string LogicalName { get; }

    internal PrivateFiles(string path)
    {
        _root = Path.GetDirectoryName(path)!;
        LogicalName = Path.GetFileName(path);
    }

    private sealed record Index(string LogicalName, Dictionary<string,string> Hashes, bool Ready, string? CertificateId);

    internal PrivateFiles(string path, DirectoryInfo keys, IDataProtectionProvider provider, bool init, string? original) : this(path)
    {
        KeyDirectory = keys.FullName;
        _files = provider.CreateProtector("auxiliary-v1");
        _state = provider.CreateProtector("inventory-v1");
        _index = Path.Combine(keys.FullName, "inventory.ae");
        if (init)
        {
            LogicalName = original ?? LogicalName;
            return;
        }
        if (!File.Exists(_index)) throw new InvalidOperationException("Inventaire de contrôle absent. Reprise requise.");
        using var stream = ProtectedStore.Unprotect(_state, File.ReadAllBytes(_index));
        var index = JsonSerializer.Deserialize<Index>(stream) ?? throw new InvalidDataException("Inventaire absent.");
        if (!index.Ready) throw new InvalidDataException("Initialisation ou migration interrompue. Dossier non publié.");
        _ready = true;
        CertificateId = index.CertificateId;
        LogicalName = index.LogicalName;
        _hashes = index.Hashes;
        if (!_hashes.ContainsKey(ProtectedStore.FileName) || !_hashes.ContainsKey("utilisateurs.json"))
            throw new InvalidDataException("Inventaire incomplet.");
        foreach (var name in _hashes.Keys)
        {
            var file = Path.Combine(_root, name);
            if (!File.Exists(file) || Name(file) != name) throw new InvalidDataException("Fichier protégé absent.");
            using var input = File.OpenRead(file);
            Verify(name, SHA256.HashData(input));
        }
    }

    internal void Publish()
    {
        _ready = true;
        Commit();
    }

    internal static void RejectLinks(DirectoryInfo folder)
    {
        foreach (var item in folder.EnumerateFileSystemInfos())
        {
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) || item.LinkTarget != null)
                throw new InvalidOperationException("Lien ou jonction interdit dans le stockage protégé.");
            if (item is DirectoryInfo child) RejectLinks(child);
        }
    }

    private string Name(string path)
    {
        var relative = Path.GetRelativePath(_root, path).Replace(Path.DirectorySeparatorChar, '/');
        if (relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            throw new InvalidOperationException("Fichier hors dossier.");
        var current = _root;
        foreach (var part in relative.Split('/'))
        {
            current = Path.Combine(current, part);
            if (new FileInfo(current).LinkTarget != null || new DirectoryInfo(current).LinkTarget != null)
                throw new InvalidOperationException("Lien interdit dans le stockage protégé.");
        }
        return relative;
    }

    private void Verify(string name, byte[] hash)
    {
        if (!_hashes.TryGetValue(name, out var expected) || expected != Convert.ToHexString(hash))
            throw new InvalidDataException("Dossier incohérent ou antérieur au dernier enregistrement.");
    }

    private void Commit() => AtomicFile.Write(_index!, _state!.Protect(JsonSerializer.SerializeToUtf8Bytes(
        new Index(LogicalName, _hashes, _ready, CertificateId))), ownerOnly: true);

    // Vérifier exactement les octets qui seront déchiffrés, même après l'ouverture du magasin.
    internal byte[] ReadSnapshot(string path)
    {
        lock (_gate)
        {
            var name = Name(path);
            var bytes = File.ReadAllBytes(path);
            // Seule la source historique v1 du transfert hors ligne n'a pas d'inventaire.
            if (Protected) Verify(name, SHA256.HashData(bytes));
            return bytes;
        }
    }

    internal void WriteEncrypted(string path, byte[] encrypted)
    {
        lock (_gate)
        {
            var name = Name(path);
            if (_hashes.ContainsKey(name))
            {
                using var input = File.OpenRead(path);
                Verify(name, SHA256.HashData(input));
            }
            else if (File.Exists(path)) throw new InvalidDataException("Fichier inconnu de l’inventaire.");
            AtomicFile.Write(path, encrypted, ownerOnly: true);
            _hashes[name] = Convert.ToHexString(SHA256.HashData(encrypted));
            Commit();
        }
    }

    public void Write(string path, byte[] bytes)
    {
        if (_files == null) AtomicFile.Write(path, bytes, ownerOnly: true);
        else WriteEncrypted(path, _files.CreateProtector(Name(path)).Protect(bytes));
    }

    public void Write(string path, Action<Stream> write)
    {
        if (!Protected) { AtomicFile.Write(path, write, ownerOnly: true); return; }
        using var buffer = new MemoryStream();
        write(buffer);
        Write(path, buffer.ToArray());
    }

    public Stream Read(string path)
    {
        if (_files == null) return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        lock (_gate)
        {
            var name = Name(path);
            var bytes = File.ReadAllBytes(path);
            Verify(name, SHA256.HashData(bytes));
            return ProtectedStore.Unprotect(_files.CreateProtector(name), bytes);
        }
    }

    public string Text(string path)
    {
        using var reader = new StreamReader(Read(path));
        return reader.ReadToEnd();
    }

    public void Delete(string path)
    {
        lock (_gate)
        {
            if (!Protected) { File.Delete(path); return; }
            var name = Name(path);
            if (File.Exists(path)) Verify(name, SHA256.HashData(File.ReadAllBytes(path)));
            File.Delete(path);
            if (_hashes.Remove(name)) Commit();
        }
    }
}
