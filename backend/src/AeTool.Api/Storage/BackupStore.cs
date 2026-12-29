using Microsoft.AspNetCore.DataProtection;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using AeTool.Core;

namespace AeTool.Api.Storage;

/// <summary>Une sauvegarde du dossier <c>sauvegardes/</c>. Le motif et la date se lisent dans le nom du fichier.</summary>
public sealed record BackupInfo(string Name, string Reason, DateTime At, long Size);

/// <summary>
/// Sauvegardes compressées du référentiel et de son journal : <c>referentiel-AAAAMMJJ-HHMMSS-motif.json.gz</c> (heure UTC).
/// Chaque fichier est un référentiel complet, journal compris : il se relit par le même migrateur de schéma que le fichier courant.
/// </summary>
public sealed class BackupStore
{
    public const string FolderName = "sauvegardes";
    public const int DefaultToKeep = 40;
    public const int DefaultDailyToKeep = 30;
    /// <summary>Motif de la sauvegarde automatique prise à la première écriture de chaque jour.</summary>
    public const string DailyReason = "auto";
    public const string PublicationReason = "publication-etape";
    private static readonly Regex NamePattern = new(@"^referentiel-(\d{8})-(\d{6})-([a-z0-9-]+)\.json\.gz$", RegexOptions.Compiled);

    private readonly IDataProtector? _protector;
    private string Extension => _protector == null ? ".json.gz" : ".json.gz.ae";
    private Match MatchName(string name) => name.EndsWith(Extension, StringComparison.Ordinal)
        ? NamePattern.Match(_protector == null ? name : name[..^3]) : Match.Empty;
    private readonly string _folder;
    private readonly int _toKeep;
    private readonly int _dailyToKeep;

    public BackupStore(string folder, int toKeep, int dailyToKeep = DefaultDailyToKeep, IDataProtector? protector = null)
    {
        _protector = protector;
        _folder = folder;
        _toKeep = toKeep > 0 ? toKeep : DefaultToKeep;
        _dailyToKeep = dailyToKeep > 0 ? dailyToKeep : DefaultDailyToKeep;
    }

    public BackupInfo Create(Repository repository, string reason, DateTime now)
    {
        Directory.CreateDirectory(_folder);
        var motif = Text.Slug(reason) is { Length: > 0 } slug ? slug : "sauvegarde";
        var stem = $"referentiel-{now:yyyyMMdd-HHmmss}-";
        var name = stem + motif + Extension;
        // Deux sauvegardes dans la même seconde ne s'écrasent jamais : un numéro s'ajoute au motif.
        for (var n = 2; File.Exists(Path.Combine(_folder, name)); n++) name = $"{stem}{motif}-{n}{Extension}";
        Write(repository, name);
        Rotate();
        return Describe(Path.Combine(_folder, name))!;
    }

    // Reprise hors ligne : les quotas ne s'appliquent pas pendant le transfert.
    internal void Import(BackupInfo info, Repository repository)
    {
        var name = info.Name.EndsWith(".ae", StringComparison.Ordinal) ? info.Name : info.Name + ".ae";
        if (_protector == null || !MatchName(name).Success || File.Exists(Path.Combine(_folder, name)))
            throw new InvalidDataException("Sauvegarde incompatible ou dupliquée.");
        Write(repository, name);
    }

    private void Write(Repository repository, string name)
    {
        void Compress(Stream file)
        {
            using var zip = new GZipStream(file, CompressionLevel.Optimal, leaveOpen: true);
            JsonSerializer.Serialize(zip, repository);
        }
        var path = Path.Combine(_folder, name);
        if (_protector == null) AtomicFile.Write(path, Compress);
        else
        {
            using var compressed = new MemoryStream();
            Compress(compressed);
            AtomicFile.Write(path, _protector.CreateProtector(name).Protect(compressed.ToArray()), ownerOnly: true);
        }
    }

    /// <summary>Sauvegardes présentes, les plus récentes d'abord.</summary>
    public List<BackupInfo> List() =>
        (Directory.Exists(_folder) ? Directory.GetFiles(_folder, "referentiel-*" + Extension) : Array.Empty<string>())
            .Select(f => (File: f, Info: Describe(f))).Where(x => x.Info is not null)
            // À la même seconde, la date d'écriture départage (un motif numéroté vient après l'autre).
            .OrderByDescending(x => x.Info!.At).ThenByDescending(x => File.GetLastWriteTimeUtc(x.File)).Select(x => x.Info!).ToList();

    /// <summary>Chemin d'une sauvegarde par son nom, ou null si le nom n'est pas celui d'une sauvegarde existante (aucun chemin n'est jamais accepté).</summary>
    public string? PathOf(string? name)
    {
        if (name is null || !MatchName(name).Success) return null;
        var path = Path.Combine(_folder, name);
        return File.Exists(path) ? path : null;
    }

    public Repository Read(string path)
    {
        using Stream file = _protector == null ? File.OpenRead(path)
            : ProtectedStore.Unprotect(_protector.CreateProtector(Path.GetFileName(path)), File.ReadAllBytes(path));
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        return RepositoryUpgrader.Read(zip, out _);
    }

    private BackupInfo? Describe(string path)
    {
        var name = Path.GetFileName(path);
        var m = MatchName(name);
        if (!m.Success || !DateTime.TryParseExact(m.Groups[1].Value + m.Groups[2].Value, "yyyyMMddHHmmss", null,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var at)) return null;
        return new BackupInfo(name, m.Groups[3].Value, at, new FileInfo(path).Length);
    }

    /// <summary>
    /// Conserve les plus récentes, supprime les autres, avec trois quotas distincts : les sauvegardes quotidiennes, celles d'avant une
    /// publication, celles d'avant opération et manuelles. Une série d'imports ou de publications n'évince donc pas les autres.
    /// Ce sont des copies : la règle de non-suppression porte sur les données métier.
    /// </summary>
    private void Rotate()
    {
        var all = List();
        var expired = all.Where(IsDaily).Skip(_dailyToKeep).Concat(all.Where(IsPublication).Skip(_toKeep)).Concat(all.Where(b => !IsDaily(b) && !IsPublication(b)).Skip(_toKeep)).ToList();
        foreach (var old in expired) File.Delete(Path.Combine(_folder, old.Name));
    }

    private static bool IsPublication(BackupInfo b) => b.Reason == PublicationReason || b.Reason.StartsWith(PublicationReason + "-", StringComparison.Ordinal);

    /// <summary>Deux sauvegardes quotidiennes de la même seconde portent un numéro à la suite du motif (« auto-2 »).</summary>
    private static bool IsDaily(BackupInfo b) => b.Reason == DailyReason || b.Reason.StartsWith(DailyReason + "-", StringComparison.Ordinal);
}
