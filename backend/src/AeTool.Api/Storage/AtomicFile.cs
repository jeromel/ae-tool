using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace AeTool.Api.Storage;

/// <summary>
/// Écriture sûre, **la seule** du dossier de données (EV-19, décision 022 point 8 ; W8, W9) : fichier temporaire, vidage sur
/// le disque, puis remplacement. Une coupure, ou une clé USB retirée juste après un enregistrement, ne laisse jamais un fichier
/// tronqué : référentiel, journal, sauvegardes, comptes, sources, exécutions et code de première connexion. Un test de garde
/// refuse tout autre <c>File.Move</c> ou <c>File.WriteAll…</c> dans l'API.
/// </summary>
public static class AtomicFile
{
    /// <param name="ownerOnly">Hors Windows, fichier lisible par son seul propriétaire (hachages, secrets chiffrés, code) dès sa création.</param>
    public static void Write(string path, Action<Stream> write, bool ownerOnly = false)
    {
        Prepare(path, write, ownerOnly);
        Complete(path);
    }

    /// <summary>Premier temps : le temporaire complet est sur le disque, la cible est intacte.</summary>
    internal static void Prepare(string path, Action<Stream> write, bool ownerOnly = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        if (new FileInfo(tmp).LinkTarget != null) throw new IOException("Lien interdit pour un fichier temporaire.");
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
        if (ownerOnly && !OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var s = new FileStream(tmp, options))
        {
            write(s);
            // Sans ce vidage, le remplacement pourrait précéder l'arrivée des données sur le disque.
            s.Flush(true);
        }
        // Un .tmp resté d'une écriture interrompue a gardé ses droits : on les reprend avant de remplacer.
        if (ownerOnly && !OperatingSystem.IsWindows()) File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    /// <summary>Second temps : le temporaire préparé prend la place de la cible.</summary>
    internal static void Complete(string path) => File.Move(path + ".tmp", path, overwrite: true);

    /// <summary>Met un fichier ou un dossier de côté, à côté de sa place, sans rien effacer.</summary>
    internal static void SetAside(string path, string aside)
    {
        if (Directory.Exists(path) && new DirectoryInfo(path).LinkTarget == null) Directory.Move(path, aside);
        else File.Move(path, aside);
    }

    public static void Write(string path, byte[] content, bool ownerOnly = false) => Write(path, s => s.Write(content), ownerOnly);

    public static void WriteText(string path, string text, bool ownerOnly = false) => Write(path, new UTF8Encoding(false).GetBytes(text), ownerOnly);

    /// <summary>Ce que la reprise a fait : fichiers rétablis depuis leur temporaire, temporaires laissés parce qu'incomplets.</summary>
    public sealed record Recovery(List<string> Restored, List<string> Refused);

    /// <summary>
    /// W9, FAT32 et exFAT (revue EV-19 de Colbert) : sans journal, le remplacement y supprime la cible puis renomme le
    /// temporaire ; une clé retirée entre les deux laisse le temporaire seul. Au démarrage, pour chaque fichier absent dont le
    /// temporaire existe et se relit en entier, le temporaire reprend sa place. Un temporaire qui ne se relit pas est laissé là
    /// et signalé : il ne remplace rien. Un temporaire à côté d'une cible présente est une écriture interrompue avant le
    /// remplacement : la cible est intacte, la prochaine écriture le réécrit. Les clés (<c>cles</c>) sont l'affaire du cadre.
    /// </summary>
    public static Recovery RecoverInterrupted(string directory)
    {
        var result = new Recovery(new(), new());
        if (!Directory.Exists(directory)) return result;
        var keys = Path.Combine(Path.GetFullPath(directory), "cles") + Path.DirectorySeparatorChar;
        foreach (var tmp in Directory.EnumerateFiles(directory, "*.tmp", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (Path.GetFullPath(tmp).StartsWith(keys, StringComparison.Ordinal)) continue;
            var target = tmp[..^".tmp".Length];
            if (File.Exists(target)) continue;
            if (IsComplete(target, tmp)) { File.Move(tmp, target); result.Restored.Add(target); }
            else result.Refused.Add(tmp);
        }
        return result;
    }

    /// <summary>Le temporaire se relit-il en entier, selon le format de sa cible ? Un format inconnu ne se reprend pas.</summary>
    public static bool IsComplete(string target, string tmp)
    {
        try
        {
            var name = Path.GetFileName(target);
            if (name.EndsWith(".json.gz", StringComparison.Ordinal))
            {
                using var zip = new GZipStream(File.OpenRead(tmp), CompressionMode.Decompress);
                using var doc = JsonDocument.Parse(zip);
                return true;
            }
            if (name.EndsWith(".jsonl", StringComparison.Ordinal))
            {
                var text = File.ReadAllText(tmp);
                if (text.Length > 0 && !text.EndsWith('\n')) return false;
                foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries)) JsonDocument.Parse(line).Dispose();
                return true;
            }
            if (name.EndsWith(".json", StringComparison.Ordinal)) { using var doc = JsonDocument.Parse(File.ReadAllBytes(tmp)); return true; }
            if (name.EndsWith(".txt", StringComparison.Ordinal)) { var t = File.ReadAllText(tmp); return t.Trim().Length > 0 && t.EndsWith('\n'); }
            return false;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or IOException or DecoderFallbackException) { return false; }
    }
}
