using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;
using System.Text.Json;
using AeTool.Application.Continuity;

namespace AeTool.Api.Storage;

/// <summary>Comment un dossier protégé s'ouvre.</summary>
internal enum StorageOpening
{
    /// <summary>L'outil démarre : il refuse un dossier qui ne fait pas suite au dernier état connu.</summary>
    Normal,
    /// <summary>Source d'un transfert : mêmes refus, et rien n'est écrit.</summary>
    Source,
    /// <summary>Commande de reprise, sur la machine, raison donnée.</summary>
    Resume,
}

/// <summary>Fichiers annexes du poste. L'état de référence vit avec les clés, hors du dossier copiable.</summary>
public sealed class PrivateFiles
{
    private readonly string _root;
    private readonly IDataProtector? _files;
    private readonly IDataProtector? _state;
    private readonly string? _index;
    private readonly Dictionary<string,string> _hashes = new();
    private bool _ready;
    private readonly LastKnownState? _witness;
    /// <summary>Repère tel qu'il est sur le disque ; nul tant que cet emplacement n'est pas suivi.</summary>
    private Witness? _known;
    private Track? _track;
    internal Continuity Found { get; private set; }
    internal Witness? Known => _known;
    internal Track? Track => _track;
    /// <summary>Le dernier enregistrement est sûr, mais le repère n'a pas pu le suivre : un retour récent passerait inaperçu.</summary>
    public bool WitnessLate { get; private set; }
    /// <summary>Un ancien état a été repris ici : un compte né depuis a pu être retiré, il n'entre plus sans revue.</summary>
    public bool ReviewNewAccounts => _track?.Resumed == true;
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

    /// <param name="Removed">Suppressions décidées par ce dernier enregistrement : nom et empreinte du fichier à retirer.</param>
    private sealed record Index(string LogicalName, Dictionary<string,string> Hashes, bool Ready, string? CertificateId,
        Dictionary<string,string>? Removed = null, Track? Track = null);

    internal PrivateFiles(string path, DirectoryInfo keys, IDataProtectionProvider provider, bool init, string? original,
        LastKnownState witness, StorageOpening opening) : this(path)
    {
        KeyDirectory = keys.FullName;
        _files = provider.CreateProtector("auxiliary-v1");
        _state = provider.CreateProtector("inventory-v1");
        _index = Path.Combine(keys.FullName, "inventory.ae");
        _witness = witness;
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
        // Avant toute reprise et toute écriture : un dossier qui ne fait pas suite reste intact, pour l'examen.
        _track = index.Track;
        var (known, unreadable) = witness.Read();
        Found = ContinuityRule.Judge(_track, known, unreadable);
        if (opening != StorageOpening.Resume && Found is not (Continuity.Follows or Continuity.FirstTracking))
            throw new ContinuityException(Found, known?.At, _track?.At);
        FinishInterrupted(index, opening != StorageOpening.Source);
        foreach (var name in _hashes.Keys)
        {
            var file = Path.Combine(_root, name);
            if (!File.Exists(file) || Name(file) != name) throw new InvalidDataException("Fichier protégé absent.");
            using var input = File.OpenRead(file);
            Verify(name, SHA256.HashData(input));
        }
        if (opening == StorageOpening.Source) return;
        if (opening == StorageOpening.Resume) { (_known, _resuming) = (known, true); return; }
        if (known is null)
        {
            try { StartTracking([]); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new StorageRefusedException("Le repère du dernier état connu ne peut pas être écrit. Vérifier l’espace disque et les droits du compte qui lance l’outil, puis relancer. Le dossier de données est intact.");
            }
            return;
        }
        _known = known;
        if (known.State != _track!.State) Confirm();
        if (!_track.Pending) return;
        // Le repère est là : la marque du premier suivi n'a plus lieu d'être. Un échec se rattrape au prochain enregistrement.
        _track = _track with { Pending = false };
        try { Commit(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Pendant une reprise, le repère n'avance pas : une commande interrompue laisse l'outil fermé.</summary>
    private bool _resuming;

    private void StartTracking(List<Resume> resumes)
    {
        // Le numéro d'emplacement est nouveau : aucun état d'avant ne s'y rattache.
        var place = ContinuityRule.NewId();
        _track = ContinuityRule.Next(_track, place, null, DateTime.UtcNow) with { Pending = _witness!.Read() is (null, false) };
        Commit();
        _known = new(place, _track.State, _track.At, resumes);
        _witness.Write(_known);
        if (!_track.Pending) return;
        // Fenêtre refermée : à partir d'ici, un repère absent est un repère effacé.
        _track = _track with { Pending = false };
        Commit();
    }

    /// <summary>Après l'enregistrement : le repère suit. S'il ne peut pas, l'enregistrement reste valable et le prochain réessaie.</summary>
    private void Confirm()
    {
        if (_resuming || _known is null || _track is null) return;
        var next = _known with { State = _track.State, At = _track.At };
        try { _witness!.Write(next); _known = next; WitnessLate = false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { WitnessLate = true; }
    }

    /// <summary>Dernier geste d'une reprise : l'état ouvert devient le dernier connu, l'ancien repère est remplacé ou mis de côté.</summary>
    internal void Accept(Resume entry, bool reviewed)
    {
        lock (_gate)
        {
            if (Found == Continuity.Unreadable) _witness!.SetAside(DateTime.UtcNow);
            _resuming = false;
            if (reviewed) _track = (_track ?? ContinuityRule.Next(null, null, null, DateTime.UtcNow)) with { Resumed = true };
            StartTracking([.. _known?.Resumes ?? [], entry]);
        }
    }

    /// <summary>Un transfert garde l'histoire de sa source : revenir ensuite à l'ancien emplacement reste une suite.</summary>
    internal void Inherit(PrivateFiles source)
    {
        if (source._track is { } track) _track = ContinuityRule.Next(track, null, null, DateTime.UtcNow);
    }

    /// <summary>
    /// L'inventaire est écrit avant le remplacement du fichier. Après une coupure entre les deux, le temporaire est repris si
    /// son empreinte est exactement celle de l'inventaire. Rien d'autre n'est repris : le contrôle qui suit refuse le reste.
    /// </summary>
    private void FinishInterrupted(Index index, bool recover)
    {
        void Finish(Action action)
        {
            if (!recover) throw new InvalidDataException("Enregistrement interrompu. Lancer l’outil, l’arrêter normalement, puis recommencer.");
            action();
        }
        foreach (var (name, expected) in _hashes)
        {
            var file = Path.Combine(_root, name);
            if (Matches(file, name, expected) || !Matches(file + ".tmp", name + ".tmp", expected)) continue;
            Finish(() => AtomicFile.Complete(file));
        }
        foreach (var (name, expected) in index.Removed ?? new())
            if (!_hashes.ContainsKey(name) && Matches(Path.Combine(_root, name), name, expected))
                Finish(() => File.Delete(Path.Combine(_root, name)));
    }

    private bool Matches(string file, string name, string expected)
    {
        if (!File.Exists(file) || Name(file) != name) return false;
        using var input = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(input)) == expected;
    }

    internal void Publish()
    {
        _ready = true;
        var (known, unreadable) = _witness!.Read();
        if (unreadable) _witness.SetAside(DateTime.UtcNow);
        StartTracking(known?.Resumes ?? []);
    }

    internal static void RejectLinks(DirectoryInfo folder, string? privateRole = null)
    {
        foreach (var item in folder.EnumerateFileSystemInfos())
        {
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) || item.LinkTarget != null)
                throw new InvalidOperationException("Lien ou jonction interdit dans le stockage protégé.");
            if (privateRole is not null && OperatingSystem.IsWindows()) StoragePermissions.RequirePrivate(item, privateRole);
            if (item is DirectoryInfo child) RejectLinks(child, privateRole);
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

    private void Commit(Dictionary<string,string>? removed = null) => AtomicFile.Write(_index!, _state!.Protect(JsonSerializer.SerializeToUtf8Bytes(
        new Index(LogicalName, _hashes, _ready, CertificateId, removed, _track))), ownerOnly: true);

    /// <summary>L'inventaire du disque annonce encore un enregistrement refusé : son temporaire ne doit pas être écrasé avant le retour.</summary>
    private bool _unsettled;

    private void Settle()
    {
        if (!_unsettled) return;
        Commit();
        _unsettled = false;
    }

    /// <summary>Inventaire d'abord, fichier ensuite. Si l'une des deux écritures échoue, l'inventaire d'avant est rétabli.</summary>
    private void Record(string name, string? hash, Action apply)
    {
        var before = _hashes.GetValueOrDefault(name);
        var track = _track;
        if (_ready) _track = ContinuityRule.Next(_track, _resuming ? null : _known?.Place, _known?.State, DateTime.UtcNow);
        if (hash is null) _hashes.Remove(name); else _hashes[name] = hash;
        try
        {
            Commit(hash is null && before is not null ? new() { [name] = before } : null);
            apply();
        }
        catch
        {
            _track = track;
            if (before is null) _hashes.Remove(name); else _hashes[name] = before;
            // Si même ce retour échoue, le temporaire suffit à finir l'enregistrement à la prochaine ouverture.
            try { Commit(); _unsettled = false; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _unsettled = true; }
            throw;
        }
        Confirm();
    }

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
            Settle();
            AtomicFile.Prepare(path, s => s.Write(encrypted), ownerOnly: true);
            Record(name, Convert.ToHexString(SHA256.HashData(encrypted)), () => AtomicFile.Complete(path));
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
            Settle();
            if (_hashes.ContainsKey(name)) Record(name, null, () => File.Delete(path));
            else File.Delete(path);
        }
    }
}
