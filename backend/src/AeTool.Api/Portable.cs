using System.Diagnostics;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;

namespace AeTool.Api;

/// <summary>
/// EV-19, décision 022 point 5 : le mode portable est une **marque de publication** (métadonnée d'assemblage « ModePortable »,
/// posée par la seule publication portable), jamais un argument ni un nom de fichier. Sous la marque, l'outil se lance d'un
/// double-clic : écoute sur la boucle locale, HTTP permis (020 : boucle locale seulement), données dans <c>donnees\</c> à côté
/// de l'exe, navigateur ouvert une fois l'écoute prête. Ce sont des valeurs par défaut : variables AETOOL_ et ligne de
/// commande les écrasent. Le port, et lui seul, se change par un <c>ae-tool.json</c> facultatif à côté de l'exe.
/// </summary>
public static class Portable
{
    public const string MarkKey = "ModePortable";
    public const string SettingsFile = "ae-tool.json";
    public const string DataFolder = "donnees";
    public const string OpenBrowserKey = "Navigateur:Ouvrir";
    public const int DefaultPort = 5080;

    /// <summary>Vrai seulement pour l'exe de la publication portable.</summary>
    public static bool IsMarked(Assembly assembly) =>
        assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(m => m.Key == MarkKey && m.Value == "true");

    public static bool Current { get; } = IsMarked(typeof(Portable).Assembly);

    /// <summary>
    /// Valeurs par défaut du mode portable ; vide hors de la marque. <paramref name="settingsJson"/> : le contenu de
    /// ae-tool.json, null s'il n'existe pas. Un champ autre que « port », ou un port invalide, est refusé avec un message clair.
    /// </summary>
    public static Dictionary<string, string?> Defaults(bool marked, string baseDirectory, string? settingsJson)
    {
        if (!marked) return new();
        var port = PortOf(settingsJson);
        return new()
        {
            ["urls"] = $"http://127.0.0.1:{port}",
            [Hosting.AllowHttpKey] = "true",
            ["DataPath"] = Path.Combine(baseDirectory, DataFolder, "referentiel.json"),
            [OpenBrowserKey] = "true",
            // La console d'un double-clic : le bandeau et nos messages, pas la pile d'un port pris ni les lignes de démarrage du cadre.
            ["Logging:LogLevel:Microsoft.Extensions.Hosting.Internal.Host"] = "Critical",
            ["Logging:LogLevel:Microsoft.Hosting.Lifetime"] = "Warning",
        };
    }

    public static int PortOf(string? settingsJson)
    {
        if (string.IsNullOrWhiteSpace(settingsJson)) return DefaultPort;
        JsonElement root;
        try { root = JsonDocument.Parse(settingsJson).RootElement; }
        catch (JsonException) { throw new InvalidOperationException($"{SettingsFile} n'est pas lisible : il doit contenir {{ \"port\": {DefaultPort} }}, rien d'autre."); }
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidOperationException($"{SettingsFile} doit contenir {{ \"port\": {DefaultPort} }}, rien d'autre.");
        var other = root.EnumerateObject().Select(p => p.Name).Where(n => n != "port").ToList();
        if (other.Count > 0)
            throw new InvalidOperationException($"{SettingsFile} ne règle que le port ; « {string.Join(" », « ", other)} » n'y a pas sa place.");
        if (!root.TryGetProperty("port", out var p)) return DefaultPort;
        if (p.ValueKind != JsonValueKind.Number || !p.TryGetInt32(out var port) || port < 1024 || port > 65535)
            throw new InvalidOperationException($"{SettingsFile} : le port doit être un nombre entre 1024 et 65535.");
        return port;
    }

    /// <summary>L'adresse à ouvrir dans le navigateur, ou null : seulement si <c>Navigateur:Ouvrir</c> est vrai (mode portable).</summary>
    public static string? BrowserUrl(IConfiguration configuration, IEnumerable<string> listening)
    {
        if (!string.Equals(configuration[OpenBrowserKey], "true", StringComparison.OrdinalIgnoreCase)) return null;
        var url = listening.FirstOrDefault();
        return url is null ? null : url.TrimEnd('/') + "/";
    }

    /// <summary>Port déjà pris au démarrage : un message clair au lieu de la pile de Kestrel ; null pour toute autre erreur.</summary>
    public static string? PortTakenMessage(Exception e, IEnumerable<string> urls)
    {
        for (var x = e; x is not null; x = x.InnerException)
            if (x.GetType().Name == "AddressInUseException" || x is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse })
            {
                var url = urls.FirstOrDefault() ?? "";
                var port = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Port : DefaultPort;
                return $"Le port {port} est déjà pris : l'outil est peut-être déjà ouvert (voir les autres fenêtres), ou un autre "
                       + $"programme l'occupe. Pour changer de port, créez à côté de l'exe un fichier {SettingsFile} contenant "
                       + $"{{ \"port\": {port + 1} }}, puis relancez.";
            }
        return null;
    }

    /// <summary>Les quelques lignes de la console au démarrage (la place de l'ancien LISEZMOI.txt).</summary>
    public static string Banner(string url, string dataDirectory, string? fileSystem = null) =>
        $"""

         Outil d'architecture d'entreprise {Hosting.Version}, prêt : {url}
         Le navigateur s'ouvre sur cette adresse ; sinon, copiez-la dans votre navigateur.
         Vos données : {dataDirectory}
         Pour arrêter : fermez cette fenêtre, ou Ctrl+C. Tout ce qui est enregistré est déjà sur le disque.
        {RemovableWarning(fileSystem)}
        """;

    /// <summary>W9 : FAT32 et exFAT n'ont pas de journal ; la bannière le dit (revue EV-19 de Colbert). Rien ailleurs.</summary>
    public static string RemovableWarning(string? fileSystem) =>
        fileSystem is { } fs && (fs.Equals("FAT32", StringComparison.OrdinalIgnoreCase) || fs.Equals("exFAT", StringComparison.OrdinalIgnoreCase))
            ? $" Disque en {fs} : arrêtez l'outil avant de retirer la clé.\n"
            : "";

    /// <summary>Le système de fichiers du dossier, ou null s'il ne se lit pas.</summary>
    public static string? FileSystemOf(string directory)
    {
        try { return new DriveInfo(Path.GetFullPath(directory)).DriveFormat; } catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    public static void OpenBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception) { /* l'adresse est dans la console : rien de plus à faire */ }
    }
}
