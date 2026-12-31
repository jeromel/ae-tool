using System.Net;
using System.Net.Sockets;

namespace AeTool.Connectors;

/// <summary>
/// Décision 019, points 1 et 2 : destinations permises aux sources REST. La liste vient de la configuration du serveur
/// seule (<c>Sources:Destinations</c>) ; vide, aucune source REST n'est utilisable. L'adresse réellement jointe est
/// contrôlée au moment de la connexion, et la connexion se fait vers l'adresse contrôlée, sans seconde résolution.
/// Aucun message ne donne l'adresse IP résolue.
/// </summary>
public sealed class SourceDestinations
{
    public const string ConfigKey = "Sources:Destinations";
    /// <summary>Libellé S5 (destination), celui de Colbert retouché par Camille.</summary>
    public const string Refused = "Cette adresse n'est pas autorisée sur ce serveur. Demandez à l'administrateur du serveur d'ajouter cette adresse aux destinations permises.";
    /// <summary>Libellé S5 bis (Camille) : hôte listé, mais résolu vers une adresse toujours refusée. Jamais l'adresse IP.</summary>
    public const string ForbiddenNetwork = "Cette adresse mène à un réseau que le serveur n'a pas le droit de joindre. Vérifiez l'adresse de la source ; si elle est juste, voyez avec l'administrateur du serveur.";

    /// <summary>Hôte normalisé (minuscules, IDN en ASCII) et port ; port absent = port par défaut du schéma de l'adresse.</summary>
    private readonly List<(string Host, int? Port)> _entries;

    /// <summary>
    /// Journal du serveur (revue de Colbert) : un hôte listé résolu aussi vers une adresse interdite est le signe d'un DNS
    /// altéré. Ce journal est réservé à l'exploitant ; il porte l'hôte, jamais les adresses.
    /// </summary>
    public Action<string>? Warn { get; set; }

    public IReadOnlyList<string> Entries => _entries.Select(e => e.Port is { } p ? $"{e.Host}:{p}" : e.Host).ToList();

    public SourceDestinations(IEnumerable<string> entries)
    {
        _entries = new();
        foreach (var raw in entries.Select(e => e.Trim()).Where(e => e.Length > 0))
        {
            if (raw.Contains('/') || raw.Contains('@') || raw.Contains('[') || !Uri.TryCreate("https://" + raw, UriKind.Absolute, out var u)
                || u.AbsolutePath != "/" || u.Query.Length > 0 || u.Host.Length == 0)
                throw new InvalidOperationException(
                    $"Réglage {ConfigKey} : « {raw} » n'est pas un hôte (forme attendue : hote ou hote:port, sans schéma ni chemin).");
            var explicitPort = raw.LastIndexOf(':') > 0 ? u.Port : (int?)null;
            _entries.Add((u.IdnHost.ToLowerInvariant(), explicitPort));
        }
    }

    /// <summary>L'adresse vise-t-elle un hôte listé (et son port) ?</summary>
    public bool Allows(Uri url) => Allows(url.IdnHost, url.Port, url.IsDefaultPort);

    private bool Allows(string host, int port, bool isDefaultPort)
    {
        host = host.ToLowerInvariant();
        return _entries.Any(e => e.Host == host && (e.Port is { } p ? p == port : isDefaultPort));
    }

    /// <summary>
    /// Adresse refusée quel que soit l'hôte : boucle locale, lien local, non spécifiée, diffusion et multidiffusion. Les réseaux
    /// privés ne le sont pas : la CMDB est interne, c'est la liste qui les permet, hôte par hôte.
    /// </summary>
    public static bool IsForbidden(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 0                                  // 0.0.0.0/8, non spécifiée
                || (b[0] == 169 && b[1] == 254)               // lien local, dont 169.254.169.254
                || b[0] >= 224;                               // multidiffusion, réservé, diffusion 255.255.255.255
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return address.Equals(IPAddress.IPv6None) || address.IsIPv6LinkLocal || address.IsIPv6Multicast;
        return true;
    }

    /// <summary>
    /// Adresses joignables pour cet hôte, dans l'ordre de la résolution : celles qui ne sont pas interdites, ou la boucle
    /// locale pour <c>localhost</c> listé (essais). Aucune : refus, avec le message S5 bis.
    /// </summary>
    public IReadOnlyList<IPAddress> Reachable(string host, int port, IEnumerable<IPAddress> resolved)
    {
        var isLocalhost = string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase);
        var list = resolved.Where(a => isLocalhost ? IPAddress.IsLoopback(a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a) : !IsForbidden(a)).ToList();
        if (list.Count == 0) throw new SourceAccessException(ForbiddenNetwork);
        if (!isLocalhost && list.Count < resolved.Count())
            Warn?.Invoke($"Source REST : l'hôte « {host} » se résout aussi vers une adresse interdite (boucle locale, lien local…), écartée. Vérifiez le DNS.");
        return list;
    }

    /// <summary>Résolution par défaut : le DNS du système.</summary>
    public static Task<IPAddress[]> SystemResolver(string host, CancellationToken ct) =>
        IPAddress.TryParse(host, out var literal) ? Task.FromResult(new[] { literal }) : Dns.GetHostAddressesAsync(host, ct);

    /// <summary>
    /// Gestionnaire HTTP des sources REST : pas de redirection suivie, et chaque connexion passe par la liste et le contrôle
    /// de l'adresse jointe. Le résolveur est injectable pour les tests.
    /// </summary>
    public SocketsHttpHandler CreateHandler(Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null)
    {
        resolver ??= SystemResolver;
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            // Connexion directe : à travers un proxy, ConnectCallback ne contrôlerait que l'adresse du proxy, pas celle de la source.
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectCallback = async (context, ct) =>
            {
                var host = context.DnsEndPoint.Host;
                var port = context.DnsEndPoint.Port;
                var uri = context.InitialRequestMessage.RequestUri!;
                // Troisième rempart : la liste, sur l'hôte que la connexion vise vraiment.
                if (!Allows(host, port, uri.IsDefaultPort && uri.Port == port)) throw new SourceAccessException(Refused);
                var addresses = Reachable(host, port, await resolver(host, ct));
                Exception? last = null;
                foreach (var address in addresses)
                {
                    var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(address, port), ct);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (SocketException e) { socket.Dispose(); last = e; }
                }
                throw last!;
            },
        };
    }
}
