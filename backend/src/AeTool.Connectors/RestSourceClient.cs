using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AeTool.Core;

namespace AeTool.Connectors;

public enum SourceFailure { AccessDenied, InvalidSettings, Transient, Limit }

/// <summary>Échec d'accès à une source, avec un message présentable à l'utilisateur : aucun détail technique, jamais de secret.</summary>
public sealed class SourceAccessException : Exception
{
    public SourceFailure Failure { get; }

    public SourceAccessException(string message) : this(message, SourceFailure.Transient) { }
    public SourceAccessException(string message, SourceFailure failure) : base(message) => Failure = failure;
}

/// <summary>
/// Adaptateur « API REST » générique, en lecture seule : seules des requêtes GET sont émises. Il lit une ressource JSON
/// paginée, comme en exposent la plupart des CMDB et outils de gestion de projet. Tout ce qui varie d'une API à l'autre
/// se règle : adresse, paramètres de pagination, champ qui porte les éléments, le total, le lien de la page suivante et
/// l'identifiant. Le client HTTP est injecté pour être testé avec des réponses simulées.
/// </summary>
public sealed partial class RestSourceClient
{
    public const int MaxPages = 500;
    /// <summary>Décision 019, point 4 : octets au plus par page lue, comptés sur ce qui arrive réellement.</summary>
    public const int MaxPageBytes = 20 * 1024 * 1024;
    /// <summary>Message S5 (taille), libellé de Colbert revu par Camille.</summary>
    public const string PageTooLarge = "La source a renvoyé une page de plus de 20 Mo. Réduisez la taille de page dans les réglages de la source.";
    private const string ReadTooLarge = "La lecture de la source dépasse la limite de volume autorisée.";
    public const string Interrupted = "La réponse de la source a été interrompue avant la fin : relancez la lecture.";
    public const string IdColumn = "@id";
    /// <summary>Anomalie : la source ne dit pas s'il reste des lignes, et ne permet pas de le vérifier.</summary>
    public const string Unproven = "completude-non-etablie";
    /// <summary>Réglages reconnus dans Connection ; tout autre réglage est ignoré à l'enregistrement.</summary>
    public static readonly string[] ConnectionKeys =
        { "url", "query", "pageSize", "pageSizeParam", "offsetParam", "itemsField", "totalField", "nextField", "idField", "authMode", "login" };

    private readonly HttpClient _http;
    private readonly SourceDestinations _destinations;

    /// <summary>Délai d'attente par appel.</summary>
    public TimeSpan CallTimeout { get; set; } = TimeSpan.FromSeconds(30);
    /// <summary>Pause minimale entre deux pages, pour ménager les API qui limitent le nombre d'appels par minute.</summary>
    public TimeSpan MinInterval { get; set; } = TimeSpan.FromMilliseconds(600);

    /// <summary>Le client HTTP du serveur vient de <see cref="SourceDestinations.CreateHandler"/>, qui contrôle l'adresse jointe.</summary>
    public RestSourceClient(HttpClient http, SourceDestinations destinations) { _http = http; _destinations = destinations; }

    [GeneratedRegex("^[A-Za-z0-9._@-]+$")] private static partial Regex Name();

    // ---------- Réglages ----------

    /// <summary>Contrôle des réglages ; renvoie le message d'erreur, ou null s'ils sont utilisables.</summary>
    public static string? Validate(IReadOnlyDictionary<string, string> connection)
    {
        var url = Setting(connection, "url");
        if (url is null) return "L'adresse de la ressource est obligatoire.";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host) || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            return "L'adresse de la ressource n'est pas valide (sans identifiants ni paramètres : ceux-ci se règlent à part).";
        if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            return "L'adresse de la ressource doit être en https (http n'est accepté que pour localhost).";
        if (Setting(connection, "query") is { } query && (query.Contains('#') || query.Length > 1000 || query.StartsWith('?')))
            return "Les paramètres de requête ne sont pas valides (forme attendue : champ=valeur&autre=valeur).";
        foreach (var key in new[] { "pageSizeParam", "offsetParam", "itemsField", "totalField", "nextField", "idField" })
            if (Setting(connection, key) is { } name && !Name().IsMatch(name)) return $"Le réglage « {key} » ne doit contenir que des lettres, chiffres, points, tirets ou @.";
        if (Setting(connection, "pageSize") is { } size && !int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            return "La taille de page doit être un nombre entier.";
        var mode = AuthMode(connection);
        if (mode is null) return "Le mode d'authentification doit être « basic » ou « bearer ».";
        if (mode == "basic" && Setting(connection, "login") is null) return "L'identifiant de connexion est obligatoire en mode basic.";
        return null;
    }

    private static string? Setting(IReadOnlyDictionary<string, string> connection, string key) =>
        connection.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    private static string AuthModeOrDefault(IReadOnlyDictionary<string, string> connection) => AuthMode(connection) ?? "basic";

    private static string? AuthMode(IReadOnlyDictionary<string, string> connection) =>
        (Setting(connection, "authMode") ?? "basic").ToLowerInvariant() is var m && (m == "basic" || m == "bearer") ? m : null;

    private static int PageSize(IReadOnlyDictionary<string, string> connection) =>
        Math.Clamp(int.TryParse(Setting(connection, "pageSize"), out var n) ? n : 100, 1, 1000);

    private static string OffsetParam(IReadOnlyDictionary<string, string> c) => Setting(c, "offsetParam") ?? "offset";

    private static Uri PageUrl(IReadOnlyDictionary<string, string> c, int pageSize, int? offset = null)
    {
        var query = new StringBuilder();
        if (Setting(c, "query") is { } extra) query.Append(extra).Append('&');
        query.Append(Uri.EscapeDataString(Setting(c, "pageSizeParam") ?? "limit")).Append('=').Append(pageSize);
        if (offset is { } o) query.Append('&').Append(Uri.EscapeDataString(OffsetParam(c))).Append('=').Append(o);
        return new Uri($"{Setting(c, "url")!.TrimEnd('/')}?{query}");
    }

    // ---------- Appels ----------

    /// <summary>Un seul appel, une seule ligne demandée : sert à vérifier l'adresse, le compte et les identifiants. Renvoie le total annoncé.</summary>
    public async Task<long?> ProbeAsync(IReadOnlyDictionary<string, string> connection, string? secret, CancellationToken ct)
    {
        Check(connection, secret);
        var page = await GetPageAsync(PageUrl(connection, 1), connection, secret, ct);
        return page!.Total;
    }

    /// <summary>
    /// Lit les enregistrements de la ressource, page après page, et les aplatit en lignes.
    /// S'arrête à maxRecords ou à MaxPages ; la table est alors marquée tronquée. Elle l'est aussi quand la source rend moins
    /// de lignes qu'annoncé, ou quand rien n'établit que tout a été lu (<see cref="Unproven"/>) : ni total ni suite, ou lignes
    /// déjà lues revenues dans une autre page. Un identifiant en double dans une même page n'est pas une répétition de page.
    /// Si <paramref name="maxBytes"/> est fourni, la lecture est refusée quand les corps des pages dépassent ce plafond cumulé.
    /// </summary>
    public async Task<SourceTable> FetchAsync(IReadOnlyDictionary<string, string> connection, string? secret, int maxRecords, CancellationToken ct, long? maxBytes = null)
    {
        Check(connection, secret);
        if (maxBytes is < 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        var size = PageSize(connection);
        var table = new SourceTable();
        var columns = new List<string>();
        var seenColumns = new HashSet<string>();
        var url = PageUrl(connection, size);
        var seenRows = new HashSet<string>();
        // Lignes reçues, répétitions comprises : c'est le décalage à demander. Les répétitions, elles, ne rapprochent pas du total.
        var received = 0;
        var repeated = 0;
        // Vrai dès que le lien de page suivante a été reconnu : son absence annonce alors la fin.
        var linked = false;
        // Vrai si la page demandée n'a été annoncée ni par un lien ni par un total qui la contienne : on vérifie s'il reste des lignes.
        var unannounced = false;

        for (var pageNumber = 1; ; pageNumber++)
        {
            if (pageNumber > 1 && MinInterval > TimeSpan.Zero) await Task.Delay(MinInterval, ct);
            var page = await GetPageAsync(url, connection, secret, ct, unannounced, maxBytes);
            if (page is null) { MarkGap(table, received, repeated); break; }
            maxBytes -= page.ByteCount;
            // Au-delà de la fin, certaines API annoncent zéro : une page vide ne remplace pas le total déjà lu.
            if (page.Rows.Count > 0 || table.Total is null) table.Total = page.Total ?? table.Total;
            linked |= page.LinkKnown;
            if (page.Rows.Count == 0)
            {
                if (received - repeated < table.Total) MarkGap(table, received, repeated);
                else if (page.NextOffset is not null)
                {
                    table.Truncated = true;
                    table.Issues.Add(new SourceIssue("avertissement", "lecture-incomplete", "La source annonce une suite mais a renvoyé une page vide."));
                }
                break;
            }
            // API sans lien de page suivante : on retente avec le décalage ; si elle l'ignore, elle renvoie des lignes déjà lues.
            var keys = page.Rows.Select(r => r.GetValueOrDefault(IdColumn) ?? JsonSerializer.Serialize(r)).ToList();
            var again = keys.Count(seenRows.Contains);
            seenRows.UnionWith(keys);
            if (page.NextOffset is null && again == page.Rows.Count)
            {
                if (table.Total is null || repeated > 0) { MarkGap(table, received, repeated); break; }
                table.Truncated = true;
                table.Issues.Add(new SourceIssue("avertissement", "pagination-non-prise-en-charge",
                    $"Cette API ne tient pas compte du décalage : seules les {table.Rows.Count} premières lignes ont été lues."));
                break;
            }
            foreach (var row in page.Rows)
            {
                if (table.Rows.Count >= maxRecords) break;
                table.Rows.Add(row);
                foreach (var key in row.Keys) if (seenColumns.Add(key)) columns.Add(key);
            }
            received += page.Rows.Count;
            repeated += again;

            // Sans total ni lien reconnu, même une page courte peut être plafonnée par le serveur (039).
            var more = page.NextOffset is not null || (table.Total is { } t ? received - repeated < t : !linked);
            if (table.Rows.Count >= maxRecords)
            {
                table.Truncated = more || table.Rows.Count < received;
                break;
            }
            if (!more) break;
            if (pageNumber >= MaxPages)
            {
                table.Truncated = true;
                table.Issues.Add(new SourceIssue("avertissement", "limite-pages", $"Lecture arrêtée après {MaxPages} pages."));
                break;
            }
            unannounced = page.NextOffset is null && !(received < table.Total);
            url = PageUrl(connection, size, page.NextOffset ?? received);
        }
        // Lu jusqu'au bout, mais les pages se chevauchent et aucun total ne permet de vérifier que rien n'a été sauté.
        if (repeated > 0 && table.Total is null && !table.Truncated) MarkGap(table, received, repeated);
        table.Columns = columns;
        return table;
    }

    /// <summary>Lecture partielle si la source a rendu moins de lignes qu'annoncé ; sinon, complétude non établie.</summary>
    private static void MarkGap(SourceTable table, int received, int repeated)
    {
        var partial = received < table.Total;
        table.Truncated = true;
        table.Issues.Add(new SourceIssue("avertissement", partial ? "lecture-incomplete" : Unproven, repeated > 0
            ? (table.Total is { } total ? $"La source annonce {total} ligne(s)" : "La source n'annonce pas de total")
                + $" : {received} reçue(s), dont {repeated} déjà lue(s) dans une page précédente. Il en manque peut-être. Si la source le permet, demandez un tri par identifiant dans les paramètres de la requête."
            : partial ? $"La source annonce {table.Total} ligne(s) mais n'en a renvoyé que {received}."
            : $"La source n'annonce ni total ni page suivante et ne permet pas de lire au-delà des {received} premières lignes : il en reste peut-être. Réglez le champ du total ou celui de la page suivante."));
    }

    private void Check(IReadOnlyDictionary<string, string> connection, string? secret)
    {
        if (Validate(connection) is { } problem) throw new SourceAccessException(problem, SourceFailure.InvalidSettings);
        // Décision 019 : contrôlée à chaque appel aussi, la configuration a pu rétrécir depuis l'enregistrement.
        if (!_destinations.Allows(new Uri(Setting(connection, "url")!))) throw new SourceAccessException(SourceDestinations.Refused, SourceFailure.AccessDenied);
        if (string.IsNullOrEmpty(secret)) throw new SourceAccessException("Aucun mot de passe ou jeton n'est enregistré pour cette source.", SourceFailure.InvalidSettings);
    }

    /// <summary>LinkKnown : le champ du lien de page suivante est présent dans la réponse, même vide.</summary>
    private sealed record Page(List<Dictionary<string, string?>> Rows, long? Total, int? NextOffset, bool LinkKnown, int ByteCount);

    /// <summary>Lit une page. Null si la source refuse le décalage d'une page qu'elle n'a pas annoncée (<paramref name="unannounced"/>).</summary>
    private async Task<Page?> GetPageAsync(Uri url, IReadOnlyDictionary<string, string> connection, string? secret, CancellationToken ct,
        bool unannounced = false, long? remainingBytes = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Authorization = AuthModeOrDefault(connection) == "bearer"
            ? new AuthenticationHeaderValue("Bearer", secret)
            : new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Setting(connection, "login")}:{secret}")));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(CallTimeout);
        try
        {
            // En flux : l'en-tête d'abord, puis le corps compté au fil de la lecture (Content-Length absent ou mensonger compris).
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (unannounced && response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound
                or HttpStatusCode.RequestedRangeNotSatisfiable or HttpStatusCode.UnprocessableEntity) return null;
            ThrowIfRefused(response.StatusCode);
            var byteLimit = (int)Math.Min(remainingBytes ?? MaxPageBytes, MaxPageBytes);
            var limitMessage = byteLimit < MaxPageBytes ? ReadTooLarge : PageTooLarge;
            if (response.Content.Headers.ContentLength > byteLimit) throw new SourceAccessException(limitMessage, SourceFailure.Limit);
            var (json, byteCount) = await ReadBounded(response.Content, byteLimit, limitMessage, timeout.Token);
            return Parse(json, connection, byteCount);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new SourceAccessException("La source n'a pas répondu dans le délai imparti.");
        }
        catch (HttpRequestException e) when (e.InnerException is SourceAccessException refused)
        {
            // Refus du contrôle de l'adresse jointe (ConnectCallback) : son message, sans l'adresse résolue.
            throw new SourceAccessException(refused.Message, SourceFailure.AccessDenied);
        }
        catch (HttpRequestException)
        {
            throw new SourceAccessException("La source est injoignable : vérifiez l'adresse et le réseau.");
        }
        catch (IOException)
        {
            // Connexion coupée pendant la lecture du corps (HttpIOException comprise).
            throw new SourceAccessException(Interrupted);
        }
    }

    /// <summary>Lit au plus un octet au-delà du plafond pour distinguer une limite atteinte d'une limite dépassée.</summary>
    private static async Task<(string Json, int ByteCount)> ReadBounded(HttpContent content, int byteLimit, string limitMessage, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[Math.Min(81920, byteLimit + 1)];
        var bytesRead = 0;
        while (true)
        {
            var remainingBytes = byteLimit - bytesRead;
            var count = await stream.ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length, remainingBytes + 1)), ct);
            if (count == 0) break;
            if (count > remainingBytes) throw new SourceAccessException(limitMessage, SourceFailure.Limit);
            buffer.Write(chunk, 0, count);
            bytesRead += count;
        }
        var charset = content.Headers.ContentType?.CharSet;
        Encoding encoding;
        try { encoding = string.IsNullOrEmpty(charset) ? Encoding.UTF8 : Encoding.GetEncoding(charset.Trim('"')); }
        catch (ArgumentException) { encoding = Encoding.UTF8; }
        return (encoding.GetString(buffer.GetBuffer(), 0, bytesRead), bytesRead);
    }

    private static void ThrowIfRefused(HttpStatusCode status)
    {
        if ((int)status is >= 200 and < 300) return;
        var (message, failure) = status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => ("Identifiants refusés par la source.", SourceFailure.AccessDenied),
            HttpStatusCode.NotFound => ("Ressource introuvable : vérifiez l'adresse.", SourceFailure.InvalidSettings),
            HttpStatusCode.TooManyRequests => ("Limite d'appels de la source atteinte : réessayez dans une minute.", SourceFailure.Transient),
            _ when (int)status is >= 300 and < 500 && status != HttpStatusCode.RequestTimeout => ("La source a répondu par une erreur.", SourceFailure.InvalidSettings),
            _ => ("La source a répondu par une erreur.", SourceFailure.Transient),
        };
        throw new SourceAccessException(message, failure);
    }

    // ---------- Lecture de la réponse ----------

    private static Page Parse(string json, IReadOnlyDictionary<string, string> c, int byteCount)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var items = Items(root, Setting(c, "itemsField")) ?? throw new SourceAccessException("Réponse de la source illisible : liste d'éléments introuvable.", SourceFailure.InvalidSettings);
            var idField = Setting(c, "idField");
            var rows = items.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.Object).Select(r => Flatten(r, idField)).ToList();
            var total = root.ValueKind == JsonValueKind.Object && Setting(c, "totalField") is { } tf ? Counter(root, tf) : null;
            var nextField = root.ValueKind == JsonValueKind.Object ? Setting(c, "nextField") : null;
            var next = nextField is not null ? NextOffset(root, nextField, OffsetParam(c)) : null;
            var linkKnown = nextField is not null && root.TryGetProperty(nextField, out var link) && link.ValueKind is JsonValueKind.String or JsonValueKind.Null;
            return new Page(rows, total, next, linkKnown, byteCount);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            // InvalidOperationException : texte dont l'encodage est invalide.
            throw new SourceAccessException("Réponse de la source illisible.");
        }
    }

    /// <summary>Les éléments : la racine si c'est une liste, sinon le champ indiqué, sinon le premier champ de la racine qui est une liste.</summary>
    private static JsonElement? Items(JsonElement root, string? field)
    {
        if (root.ValueKind == JsonValueKind.Array) return root;
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (field is not null) return root.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Array ? v : null;
        foreach (var p in root.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.Array) return p.Value;
        return null;
    }

    /// <summary>
    /// Les compteurs sont souvent des chaînes dans les réponses ; un nombre JSON est aussi accepté. Une valeur qui n'est pas un
    /// compte (« inconnu », -1) vaut total non annoncé ; un champ d'une autre nature (booléen, objet, liste) rend la réponse illisible.
    /// </summary>
    private static long? Counter(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return null;
        if (v.ValueKind is not (JsonValueKind.Number or JsonValueKind.String)) throw new SourceAccessException("Réponse de la source illisible : total non reconnu.", SourceFailure.InvalidSettings);
        var text = v.ValueKind == JsonValueKind.Number ? v.GetRawText() : v.GetString();
        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    /// <summary>
    /// Décalage de la page suivante, lu dans le lien de page suivante. On ne suit pas le lien lui-même : il peut porter un
    /// nom de serveur interne, et surtout y envoyer les identifiants à un hôte non configuré serait une fuite.
    /// </summary>
    private static int? NextOffset(JsonElement root, string field, string offsetParam)
    {
        if (!root.TryGetProperty(field, out var next) || next.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(next.GetString())) return null;
        var match = Regex.Match(next.GetString()!, $@"[?&]{Regex.Escape(offsetParam)}=(\d+)");
        if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var offset)) return offset;
        throw new SourceAccessException("Réponse de la source illisible : lien de page suivante non reconnu.", SourceFailure.InvalidSettings);
    }

    /// <summary>
    /// Élément → colonnes : objets imbriqués en colonnes pointées. Le champ identifiant donne la colonne « @id » (dernier
    /// segment quand c'est un lien) ; les champs du même nom dans les objets imbriqués, des liens, sont ignorés.
    /// </summary>
    private static Dictionary<string, string?> Flatten(JsonElement record, string? idField)
    {
        var row = new Dictionary<string, string?>();
        if (idField is not null && record.TryGetProperty(idField, out var id) && id.ValueKind is JsonValueKind.String or JsonValueKind.Number)
            row[IdColumn] = LastSegment(id.ValueKind == JsonValueKind.Number ? id.GetRawText() : id.GetString()!);
        AddProperties(record, "", row, idField);
        return row;
    }

    private static void AddProperties(JsonElement element, string prefix, Dictionary<string, string?> row, string? idField)
    {
        foreach (var p in element.EnumerateObject())
        {
            if (p.Name == idField) continue;
            var name = prefix + p.Name;
            row[name] = p.Value.ValueKind switch
            {
                JsonValueKind.Object => null,
                JsonValueKind.String => p.Value.GetString(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => p.Value.GetRawText(),
            };
            if (p.Value.ValueKind == JsonValueKind.Object) { row.Remove(name); AddProperties(p.Value, name + ".", row, idField); }
        }
    }

    private static string? LastSegment(string value)
    {
        var path = value.Split('?', '#')[0].TrimEnd('/');
        var segment = path[(path.LastIndexOf('/') + 1)..];
        return segment.Length > 0 ? segment : null;
    }
}
