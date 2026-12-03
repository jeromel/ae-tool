using System.Text;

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
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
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
        File.Move(tmp, path, overwrite: true);
    }

    public static void Write(string path, byte[] content, bool ownerOnly = false) => Write(path, s => s.Write(content), ownerOnly);

    public static void WriteText(string path, string text, bool ownerOnly = false) => Write(path, new UTF8Encoding(false).GetBytes(text), ownerOnly);
}
