using System.Net;
using System.Text;
using AeTool.Connectors;
using AeTool.Core;
using static AeTool.Tests.Harness;

namespace AeTool.Tests;

/// <summary>
/// Le client API REST générique est testé contre des réponses simulées : une API paginée par un lien de page suivante,
/// avec un total, des éléments sous « records » et un identifiant porté par un lien. Aucune API réelle n'est jointe.
/// </summary>
public static class RestSourceClientTests
{
    /// <summary>Flux de <c>head</c>, puis <c>size</c> octets « a », puis <c>tail</c>, sans longueur connue.</summary>
    private sealed class PaddingStream(string head, long size, string tail) : Stream
    {
        private readonly byte[] _head = Encoding.UTF8.GetBytes(head), _tail = Encoding.UTF8.GetBytes(tail);
        private long _pos;
        public override int Read(byte[] buffer, int offset, int count)
        {
            var total = _head.Length + size + _tail.Length;
            var n = 0;
            for (; n < count && _pos < total; n++, _pos++)
                buffer[offset + n] = _pos < _head.Length ? _head[_pos] : _pos < _head.Length + size ? (byte)'a' : _tail[_pos - _head.Length - size];
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    /// <summary>Flux coupé : <c>head</c> arrive, puis la lecture échoue.</summary>
    private sealed class CutStream(string head, Exception cut) : MemoryStream(Encoding.UTF8.GetBytes(head))
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
            await base.ReadAsync(buffer, ct) is var n and > 0 ? n : throw cut;
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _reply;
        public List<HttpRequestMessage> Requests { get; } = new();
        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) => _reply = reply;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            if (request.RequestUri!.Host == "lent.example") await Task.Delay(Timeout.Infinite, ct);
            return _reply(request);
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static Dictionary<string, string> Settings(string host = "https://cmdb.example", string auth = "basic") => new()
    {
        ["url"] = host + "/api/v1/demo/configuration-items", ["query"] = "fields=ASSET_TAG,LOCATION.LOCATION_PATH",
        ["login"] = "svc-ae", ["authMode"] = auth, ["pageSize"] = "2", ["pageSizeParam"] = "max_rows", ["offsetParam"] = "offset",
        ["itemsField"] = "records", ["totalField"] = "total_record_count", ["nextField"] = "@next", ["idField"] = "HREF",
    };

    private static string Record(int id, string tag, string path = "Europe/Spain/Madrid") => $$"""
        { "HREF": "https://cmdb.example/api/v1/demo/configuration-items/{{id}}", "ASSET_TAG": "{{tag}}", "SERIAL_NUMBER": "S{{id}}",
          "INSTALLATION_DATE": "2007-10-15T00:00:00.000Z", "RETIRED": false, "COUNT": 3,
          "LOCATION": { "HREF": "https://cmdb.example/api/v1/demo/locations/257", "LOCATION_PATH": "{{path}}" } }
        """;

    private static string PageJson(IEnumerable<string> records, int total, string? next = null) =>
        $$"""{ "HREF": "x", "record_count": "{{records.Count()}}", "total_record_count": "{{total}}", {{(next is null ? "" : $"\"@next\": \"{next}\",")}} "records": [ {{string.Join(",", records)}} ] }""";

    /// <summary>Lignes 1 à <paramref name="count"/> servies selon la taille de page et le décalage demandés.</summary>
    private static IEnumerable<string> Slice(HttpRequestMessage request, int count)
    {
        var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
        return Enumerable.Range(1, count).Skip(int.Parse(query["offset"] ?? "0")).Take(int.Parse(query["max_rows"]!)).Select(i => Record(i, "T" + i));
    }

    private static string[] Records(params int[] ids) => ids.Select(i => Record(i, "T" + i)).ToArray();

    private static int Offset(HttpRequestMessage request) => int.Parse(System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query)["offset"] ?? "0");

    private static RestSourceClient Client(FakeHandler handler) =>
        new(new HttpClient(handler), TestDestinations) { MinInterval = TimeSpan.Zero, CallTimeout = TimeSpan.FromSeconds(30) };

    private static readonly SourceDestinations TestDestinations = new(new[] { "cmdb.example", "lent.example", "interne.local", "x", "localhost:5000" });

    private static bool Throws<TException>(Action action) where TException : Exception
    {
        try { action(); return false; } catch (TException) { return true; }
    }

    /// <summary>Joue <paramref name="body"/> avec un proxy par défaut du processus, puis rétablit celui d'avant.</summary>
    private static void WithDefaultProxy(string url, Action body)
    {
        var before = HttpClient.DefaultProxy;
        HttpClient.DefaultProxy = new WebProxy(url);
        try { body(); }
        finally { HttpClient.DefaultProxy = before; }
    }

    private static T Wait<T>(Task<T> task) => task.GetAwaiter().GetResult();

    private static string Failure(Func<Task> call) => AccessFailure(call).Message;

    private static SourceAccessException AccessFailure(Func<Task> call)
    {
        try { call().GetAwaiter().GetResult(); }
        catch (SourceAccessException e) { return e; }
        throw new Exception("une erreur d'accès à la source était attendue");
    }

    public static void Run()
    {
        Console.WriteLine("Adaptateur API REST (réponses simulées)");

        Test("pagination par lien de page suivante : toutes les pages sont lues, décalage repris du lien", () =>
        {
            var handler = new FakeHandler(r => r.RequestUri!.Query.Contains("offset=2")
                ? Json(PageJson(new[] { Record(3, "C") }, 3))
                : Json(PageJson(new[] { Record(1, "A"), Record(2, "B") }, 3, "https://interne.local/api/v1/demo/configuration-items?max_rows=2&offset=2")));
            var table = Wait(Client(handler).FetchAsync(Settings(), "mdp", 1000, default));
            Equal(3, table.Rows.Count, "lignes");
            Equal(3L, table.Total, "total annoncé");
            Equal(false, table.Truncated, "complet");
            Equal(2, handler.Requests.Count, "appels");
            True(handler.Requests.All(r => r.RequestUri!.Host == "cmdb.example"), "jamais d'appel vers l'hôte du lien de page suivante");
            True(handler.Requests[0].RequestUri!.Query.Contains("max_rows=2") && handler.Requests[0].RequestUri!.AbsolutePath == "/api/v1/demo/configuration-items", "première adresse");
            True(Uri.UnescapeDataString(handler.Requests[0].RequestUri!.Query).Contains("fields=ASSET_TAG,LOCATION.LOCATION_PATH"), "champs demandés");
        });

        Test("sans lien de page suivante : une page suffit si le compteur atteint le total", () =>
        {
            var handler = new FakeHandler(_ => Json(PageJson(new[] { Record(1, "A"), Record(2, "B") }, 2)));
            var table = Wait(Client(handler).FetchAsync(Settings(), "mdp", 1000, default));
            Equal(2, table.Rows.Count, "lignes");
            Equal(1, handler.Requests.Count, "appels");
        });

        Test("sans lien de page suivante : on retente avec le décalage tant qu'il en reste", () =>
        {
            var handler = new FakeHandler(r => r.RequestUri!.Query.Contains("offset=2")
                ? Json(PageJson(new[] { Record(3, "C") }, 3))
                : Json(PageJson(new[] { Record(1, "A"), Record(2, "B") }, 3)));
            var table = Wait(Client(handler).FetchAsync(Settings(), "mdp", 1000, default));
            Equal(3, table.Rows.Count, "lignes");
            Equal(2, handler.Requests.Count, "appels");
        });

        Test("API qui ignore le décalage : arrêt sans doublon, lecture déclarée partielle", () =>
        {
            var handler = new FakeHandler(_ => Json(PageJson(new[] { Record(1, "A"), Record(2, "B") }, 5)));
            var table = Wait(Client(handler).FetchAsync(Settings(), "mdp", 1000, default));
            Equal(2, table.Rows.Count, "lignes sans doublon");
            True(table.Truncated, "partielle");
            True(table.Issues.Any(i => i.Code == "pagination-non-prise-en-charge"), "anomalie");
        });

        Test("page vide avant le total annoncé : lecture partielle, avec sa note", () =>
        {
            // La page vide répète le total, l'omet, ou annonce zéro : le total de la première page fait foi.
            foreach (var empty in new[] { PageJson(Array.Empty<string>(), 5), """{ "records": [] }""", PageJson(Array.Empty<string>(), 0) })
            {
                var handler = new FakeHandler(r => r.RequestUri!.Query.Contains("offset=2") ? Json(empty) : Json(PageJson(new[] { Record(1, "A"), Record(2, "B") }, 5)));
                var table = Wait(Client(handler).FetchAsync(Settings(), "mdp", 1000, default));
                Equal(2, table.Rows.Count, "lignes");
                Equal(5L, table.Total, "total annoncé");
                True(table.Truncated, "partielle : " + empty);
                Equal("lecture-incomplete", table.Issues.Single().Code, "anomalie");
                Equal(2, handler.Requests.Count, "appels");
            }
            var linked = new FakeHandler(_ => Json("""{ "@next": "https://x/y?offset=2", "records": [] }"""));
            True(Wait(Client(linked).FetchAsync(Settings(), "mdp", 1000, default)).Truncated, "page vide qui annonce une suite");
            var none = new FakeHandler(_ => Json(PageJson(Array.Empty<string>(), 0)));
            True(!Wait(Client(none).FetchAsync(Settings(), "mdp", 1000, default)).Truncated, "source réellement vide : complète");
        });

        Test("API qui ignore le décalage, total multiple de la page : ni doublon, ni lecture dite complète", () =>
        {
            var handler = new FakeHandler(_ => Json(PageJson(new[] { Record(1, "A"), Record(2, "B") }, 4)));
            var table = Wait(Client(handler).FetchAsync(Settings(), "mdp", 1000, default));
            Equal("1,2", string.Join(",", table.Rows.Select(r => r["@id"])), "lignes sans doublon");
            True(table.Truncated, "partielle");
        });

        Test("sans total ni lien suivant, ou total mal nommé : une page pleine fait lire la suite par décalage", () =>
        {
            foreach (var totalField in new[] { null, "meta.total" })
                foreach (var count in new[] { 5, 4 })
                {
                    var settings = Settings();
                    settings.Remove("nextField");
                    if (totalField is null) settings.Remove("totalField"); else settings["totalField"] = totalField;
                    var handler = new FakeHandler(r => Json(PageJson(Slice(r, count), count)));
                    var table = Wait(Client(handler).FetchAsync(settings, "mdp", 1000, default));
                    Equal(count, table.Rows.Count, "lignes");
                    True(!table.Truncated && table.Issues.Count == 0, "complète, sans alerte");
                    Equal(count / 2 + count % 2 + 1, handler.Requests.Count, "une page vide confirme la fin");
                }
        });

        Test("sans total ni lien suivant, décalage ignoré ou refusé : pas de boucle ni de doublon, complétude déclarée non établie", () =>
        {
            var settings = new Dictionary<string, string> { ["url"] = "https://cmdb.example/elements", ["authMode"] = "bearer", ["idField"] = "id", ["pageSize"] = "2" };
            foreach (var (what, body, rows) in new[]
            {
                ("page courte", """[ { "id": 1 } ]""", 1),
                ("page pleine", """[ { "id": 1 }, { "id": 2 } ]""", 2),
                ("plus de lignes que demandé", """[ { "id": 1 }, { "id": 2 }, { "id": 3 } ]""", 3),
                ("sans identifiant", """[ { "nom": "A" }, { "nom": "B" } ]""", 2),
            })
            {
                var handler = new FakeHandler(_ => Json(body));
                var table = Wait(Client(handler).FetchAsync(settings, "jeton", 1000, default));
                Equal(rows, table.Rows.Count, what + " : lignes sans doublon");
                Equal(2, handler.Requests.Count, what + " : appels");
                True(table.Truncated, what + " : disparus non fiables");
                Equal(RestSourceClient.Unproven, table.Issues.Single().Code, what + " : anomalie");
            }
            var unordered = 0;
            var shuffled = new FakeHandler(_ => Json(unordered++ % 2 == 0 ? """[ { "id": 1 }, { "id": 2 } ]""" : """[ { "id": 2 }, { "id": 1 } ]"""));
            Equal(2, Wait(Client(shuffled).FetchAsync(settings, "jeton", 1000, default)).Rows.Count, "ordre instable : lignes sans doublon");
            var strict = new FakeHandler(r => r.RequestUri!.Query.Contains("offset=") ? Json("{}", HttpStatusCode.BadRequest) : Json("""[ { "id": 1 }, { "id": 2 } ]"""));
            var kept = Wait(Client(strict).FetchAsync(settings, "jeton", 1000, default));
            True(kept.Rows.Count == 2 && kept.Truncated && kept.Issues.Single().Code == RestSourceClient.Unproven, "paramètre de décalage refusé : première page gardée");
            var broken = new FakeHandler(r => r.RequestUri!.Query.Contains("offset=") ? Json("{}", HttpStatusCode.InternalServerError) : Json("""[ { "id": 1 }, { "id": 2 } ]"""));
            Failure(() => Client(broken).FetchAsync(settings, "jeton", 1000, default));
        });

        Test("039 : sans total ni lien, déjouer un plafond inférieur à la page demandée", () =>
        {
            var settings = Settings();
            settings.Remove("totalField");
            settings["pageSize"] = "100";
            var handler = new FakeHandler(r => Json(PageJson(Slice(r, 5).Take(2), 0)));
            var table = Wait(Client(handler).FetchAsync(settings, "mdp", 1000, default));
            Equal(5, table.Rows.Count, "les cinq lignes malgré le plafond de deux");
            Equal(4, handler.Requests.Count, "trois pages puis une vérification vide");
            True(!table.Truncated && table.Issues.Count == 0, "fin confirmée");
            var refused = new FakeHandler(r => Offset(r) == 0 ? Json(PageJson(Records(1), 0)) : Json("{}", HttpStatusCode.BadRequest));
            var partial = Wait(Client(refused).FetchAsync(settings, "mdp", 1000, default));
            True(partial.Rows.Count == 1 && partial.Truncated && partial.Issues.Single().Code == RestSourceClient.Unproven,
                "décalage refusé après une page courte : les disparus ne sont pas fiables");
            foreach (var error in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.TooManyRequests, HttpStatusCode.InternalServerError })
            {
                var broken = new FakeHandler(r => Offset(r) == 0 ? Json(PageJson(Records(1), 0)) : Json("{}", error));
                Failure(() => Client(broken).FetchAsync(settings, "mdp", 1000, default));
                Equal(2, broken.Requests.Count, "une erreur ne vaut pas confirmation de fin");
            }
        });

        Test("sans total : lien suivant reconnu et vide, fin en un appel", () =>
        {
            var settings = Settings();
            settings.Remove("totalField");
            foreach (var body in new[]
            {
                $$"""{ "@next": null, "records": [ {{Record(1, "A")}} ] }""",
                $$"""{ "@next": null, "records": [ {{Record(1, "A")}}, {{Record(2, "B")}} ] }""",
            })
            {
                var handler = new FakeHandler(_ => Json(body));
                var table = Wait(Client(handler).FetchAsync(settings, "mdp", 1000, default));
                Equal(1, handler.Requests.Count, "appels");
                True(!table.Truncated && table.Issues.Count == 0, "complète, sans alerte");
            }
            // Les API qui omettent le lien sur la dernière page : il a déjà été vu, son absence termine la lecture.
            var omitted = new FakeHandler(r => r.RequestUri!.Query.Contains("offset=2")
                ? Json($$"""{ "records": [ {{Record(3, "C")}}, {{Record(4, "D")}} ] }""")
                : Json($$"""{ "@next": "https://x/y?offset=2", "records": [ {{Record(1, "A")}}, {{Record(2, "B")}} ] }"""));
            var read = Wait(Client(omitted).FetchAsync(settings, "mdp", 1000, default));
            True(read.Rows.Count == 4 && !read.Truncated && omitted.Requests.Count == 2, "lien omis sur la dernière page");
        });

        Test("pages qui se chevauchent, total annoncé : une ligne déjà lue ne compte pas ; vérifiée au-delà du total, jamais dite complète à tort", () =>
        {
            // Au-delà du total, la source rend une page vide, la dernière page, ou refuse le décalage.
            foreach (var (what, beyond) in new (string, Func<HttpResponseMessage>)[]
            {
                ("page vide", () => Json(PageJson(Array.Empty<string>(), 6))),
                ("dernière page répétée", () => Json(PageJson(Records(4, 5), 6))),
                ("décalage refusé", () => Json("{}", HttpStatusCode.BadRequest)),
            })
            {
                var handler = new FakeHandler(r => Offset(r) switch { 0 => Json(PageJson(Records(1, 2), 6)), 2 => Json(PageJson(Records(2, 3), 6)), 4 => Json(PageJson(Records(4, 5), 6)), _ => beyond() });
                var table = Wait(Client(handler).FetchAsync(Settings(), "mdp", 1000, default));
                True(table.Truncated, what + " : disparus non fiables");
                Equal(RestSourceClient.Unproven, table.Issues.Single().Code, what + " : anomalie");
                Equal("0,2,4,6", string.Join(",", handler.Requests.Select(Offset)), what + " : décalages demandés");
                Equal("1,2,3,4,5", string.Join(",", table.Rows.Select(r => r["@id"]).Distinct()), what + " : lignes gardées");
            }
            var early = new FakeHandler(r => Json(PageJson(Offset(r) switch { 0 => Records(1, 2), 2 => Records(2, 3), _ => Records() }, 6)));
            Equal("lecture-incomplete", Wait(Client(early).FetchAsync(Settings(), "mdp", 1000, default)).Issues.Single().Code, "arrêt avant le total");
            var recovered = new FakeHandler(r => Json(PageJson(Offset(r) switch { 0 => Records(1, 2), 2 => Records(2, 3), 4 => Records(4, 5), _ => Records(6) }, 6)));
            var whole = Wait(Client(recovered).FetchAsync(Settings(), "mdp", 1000, default));
            True(!whole.Truncated && whole.Issues.Count == 0 && whole.Rows.Any(r => r["@id"] == "6"), "les 6 lignes annoncées ont été lues : complète");
        });

        Test("pages qui se chevauchent sans total, par décalage ou par lien : complétude déclarée non établie", () =>
        {
            foreach (var linked in new[] { false, true })
            {
                var settings = Settings();
                settings.Remove("totalField");
                if (!linked) settings.Remove("nextField");
                string? Next(int offset) => linked && offset < 4 ? $"https://x/y?offset={offset + 2}" : null;
                var handler = new FakeHandler(r => Json(PageJson(Offset(r) switch { 0 => Records(1, 2), 2 => Records(2, 3), 4 => Records(4), _ => Array.Empty<string>() }, 0, Next(Offset(r)))));
                var table = Wait(Client(handler).FetchAsync(settings, "mdp", 1000, default));
                Equal(linked ? 3 : 4, handler.Requests.Count, "appels");
                True(table.Truncated, "disparus non fiables");
                Equal(RestSourceClient.Unproven, table.Issues.Single().Code, "anomalie");
            }
        });

        Test("identifiants en double dans une même page : liste complète, ni alerte ni appel de plus", () =>
        {
            foreach (var total in new[] { true, false })
            {
                var settings = Settings();
                settings.Remove("nextField");
                if (!total) settings.Remove("totalField");
                var handler = new FakeHandler(r => Json(PageJson(Offset(r) switch { 0 => Records(1, 1), 2 => Records(2), _ => Array.Empty<string>() }, 3)));
                var table = Wait(Client(handler).FetchAsync(settings, "mdp", 1000, default));
                Equal(3, table.Rows.Count, "lignes gardées, l'anomalie identifiant-duplique reste possible");
                Equal(total ? 2 : 3, handler.Requests.Count, "appels");
                True(!table.Truncated && table.Issues.Count == 0, "complète, sans alerte");
            }
        });

        Test("aplatissement : colonnes pointées, liens imbriqués ignorés, @id tiré du champ identifiant", () =>
        {
            var handler = new FakeHandler(_ => Json(PageJson(new[] { Record(9478, "PHOEBE_4") }, 1)));
            var table = Wait(Client(handler).FetchAsync(Settings(), "mdp", 1000, default));
            var row = table.Rows.Single();
            Equal("9478", row["@id"], "@id");
            Equal("Europe/Spain/Madrid", row["LOCATION.LOCATION_PATH"], "objet imbriqué");
            Equal("PHOEBE_4", row["ASSET_TAG"], "champ simple");
            Equal("false", row["RETIRED"], "booléen");
            Equal("3", row["COUNT"], "nombre");
            True(!row.ContainsKey("LOCATION.HREF") && !row.ContainsKey("HREF") && !row.ContainsKey("LOCATION"), "aucun HREF ni objet brut");
            Equal("@id", table.Columns[0], "@id en première colonne");
        });

        Test("authentification : en-tête Basic (identifiant et mot de passe) ou Bearer (jeton)", () =>
        {
            var handler = new FakeHandler(_ => Json(PageJson(new[] { Record(1, "A") }, 1)));
            Wait(Client(handler).FetchAsync(Settings(), "mdp", 10, default));
            Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("svc-ae:mdp")), handler.Requests[0].Headers.Authorization!.ToString(), "Basic");
            var bearer = new FakeHandler(_ => Json(PageJson(new[] { Record(1, "A") }, 1)));
            Wait(Client(bearer).FetchAsync(Settings(auth: "bearer"), "jeton-123", 10, default));
            Equal("Bearer jeton-123", bearer.Requests[0].Headers.Authorization!.ToString(), "Bearer");
        });

        Test("lecture seule : seules des requêtes GET sont émises", () =>
        {
            var handler = new FakeHandler(r => Json(PageJson(new[] { Record(1, "A"), Record(2, "B") }, 3, "https://x/y?offset=2")));
            Wait(Client(handler).FetchAsync(Settings(), "mdp", 10, default));
            Wait(Client(handler).ProbeAsync(Settings(), "mdp", default));
            True(handler.Requests.All(r => r.Method == HttpMethod.Get), "GET uniquement");
        });

        Test("erreurs traduites : 401 et 403, 404, 429, 500, réponse illisible, injoignable", () =>
        {
            string Message(HttpStatusCode code, string body = "{}") =>
                Failure(() => Client(new FakeHandler(_ => Json(body, code))).FetchAsync(Settings(), "mdp", 10, default));
            Equal("Identifiants refusés par la source.", Message(HttpStatusCode.Unauthorized), "401");
            Equal("Identifiants refusés par la source.", Message(HttpStatusCode.Forbidden), "403");
            True(Message(HttpStatusCode.NotFound).StartsWith("Ressource introuvable"), "404");
            True(Message(HttpStatusCode.TooManyRequests).Contains("Limite d'appels"), "429");
            True(Message(HttpStatusCode.InternalServerError, "trace interne secrète").Contains("erreur"), "500");
            True(!Message(HttpStatusCode.InternalServerError, "trace interne secrète").Contains("secrète"), "le corps de l'erreur n'est pas répété");
            Equal("Réponse de la source illisible.", Message(HttpStatusCode.OK, "<html>pas du json</html>"), "réponse illisible");
            True(Message(HttpStatusCode.OK, "{\"autre\": 1}").Contains("liste d'éléments introuvable"), "réponse sans le champ des éléments");
            var down = Failure(() => Client(new FakeHandler(_ => throw new HttpRequestException("tls: certificat rejeté"))).FetchAsync(Settings(), "mdp", 10, default));
            True(down.Contains("injoignable") && !down.Contains("certificat"), "injoignable sans détail technique");
        });

        Test("réponse interrompue pendant la lecture du corps : message dédié, sans détail technique", () =>
        {
            foreach (var cut in new Exception[] { new HttpIOException(HttpRequestError.ResponseEnded, "60 additional bytes expected"), new IOException("Connection reset by peer") })
            {
                var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new CutStream("{\"records\":[", cut)) });
                foreach (var call in new Func<Task>[] { () => Client(handler).FetchAsync(Settings(), "mdp", 10, default), () => Client(handler).ProbeAsync(Settings(), "mdp", default) })
                    Equal(RestSourceClient.Interrupted, Failure(call), cut.GetType().Name);
            }
        });

        Test("total mal formé : réponse déclarée illisible ; total absent, nul ou sans nombre : non annoncé", () =>
        {
            string Body(string total) => $$"""{ "total_record_count": {{total}}, "records": [ {{Record(1, "A")}} ] }""";
            foreach (var total in new[] { "true", "false", "{ \"value\": 5 }", "[5]" })
            {
                var message = Failure(() => Client(new FakeHandler(_ => Json(Body(total)))).FetchAsync(Settings(), "mdp", 10, default));
                Equal("Réponse de la source illisible : total non reconnu.", message, total);
            }
            Equal("Réponse de la source illisible.", Failure(() => Client(new FakeHandler(_ => Json("""{ "records": [ { "ASSET_TAG": "\ud800" } ] }"""))).FetchAsync(Settings(), "mdp", 10, default)), "texte invalide");
            foreach (var total in new[] { "null", "\"inconnu\"", "-1" })
            {
                var table = Wait(Client(new FakeHandler(_ => Json(Body(total)))).FetchAsync(Settings(), "mdp", 10, default));
                True(table.Total is null && table.Rows.Count == 1, total + " : total non annoncé");
            }
        });

        Test("SEC-01 point 3 : une page de plus de 20 Mo est refusée, Content-Length annoncé, absent ou mensonger ; 1 Mo passe", () =>
        {
            // Corps produit à la demande : les 25 Mo ne sont jamais tenus en mémoire par le test.
            static HttpResponseMessage Big(long size, bool announce, long? lie = null)
            {
                var content = new StreamContent(new PaddingStream("{\"records\":[],\"pad\":\"", size, "\"}"));
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                content.Headers.ContentLength = lie ?? (announce ? size + 25 : null);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }
            const long Mo = 1024 * 1024;
            foreach (var (what, reply) in new (string, Func<HttpResponseMessage>)[]
            {
                ("annoncé", () => Big(25 * Mo, true)), ("absent", () => Big(25 * Mo, false)), ("mensonger (1 ko annoncé)", () => Big(25 * Mo, false, 1024)),
            })
            {
                var client = Client(new FakeHandler(_ => reply()));
                Equal(RestSourceClient.PageTooLarge, Failure(() => client.ProbeAsync(Settings(), "secret", default)), "25 Mo, Content-Length " + what);
            }
            var small = Client(new FakeHandler(_ => Big(1 * Mo, false)));
            Equal(0L, Wait(small.FetchAsync(Settings(), "secret", 10, default)).Rows.Count, "1 Mo lu");
        });

        Test("SEC-01 point 1 : liste des destinations, vide = fermé ; hôte, port, casse et IDN comparés après normalisation ; entrée illisible refusée", () =>
        {
            var calls = new FakeHandler(_ => Json(PageJson(new[] { Record(1, "A") }, 1)));
            var closed = new RestSourceClient(new HttpClient(calls), new SourceDestinations(Array.Empty<string>())) { MinInterval = TimeSpan.Zero };
            Equal(SourceDestinations.Refused, Failure(() => closed.ProbeAsync(Settings(), "secret", default)), "liste vide : fermé");
            var other = new RestSourceClient(new HttpClient(calls), new SourceDestinations(new[] { "autre.example" })) { MinInterval = TimeSpan.Zero };
            Equal(SourceDestinations.Refused, Failure(() => other.ProbeAsync(Settings(), "secret", default)), "hôte hors liste refusé à l'appel");
            Equal(0, calls.Requests.Count, "aucune requête émise");

            var list = new SourceDestinations(new[] { "CMDB.example", "api.example:8443", "café.example", " " });
            True(list.Allows(new Uri("https://cmdb.EXAMPLE/x")), "casse");
            True(list.Allows(new Uri("https://cmdb.example:443/x")), "port par défaut écrit");
            True(!list.Allows(new Uri("https://cmdb.example:8443/x")), "hôte sans port : seul le port par défaut");
            True(list.Allows(new Uri("https://api.example:8443/x")) && !list.Allows(new Uri("https://api.example/x")), "hôte:port : ce port seul");
            True(list.Allows(new Uri("https://xn--caf-dma.example/x")) && list.Allows(new Uri("https://CAFÉ.example/x")), "IDN");
            True(!list.Allows(new Uri("https://cmdb.example.attaquant.example/x")) && !list.Allows(new Uri("https://example/x")), "pas de suffixe ni de parent");
            foreach (var bad in new[] { "https://cmdb.example", "cmdb.example/api", "svc@cmdb.example", "[::1]" })
                True(Throws<InvalidOperationException>(() => new SourceDestinations(new[] { bad })), "entrée illisible refusée : " + bad);
        });

        Test("SEC-01 point 1 : un nom listé résolu vers la boucle locale, le lien local ou une adresse non spécifiée est refusé à la connexion, sans l'adresse dans le message", () =>
        {
            // Un vrai service écoute sur la boucle locale : le refus doit venir avant toute connexion.
            var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var destinations = new SourceDestinations(new[] { $"cmdb.example:{port}" });
            foreach (var ip in new[] { "127.0.0.1", "169.254.169.254", "::1", "::ffff:127.0.0.1", "0.0.0.0", "fe80::1", "255.255.255.255", "224.0.0.1" })
            {
                var address = IPAddress.Parse(ip);
                using var handler = destinations.CreateHandler((_, _) => Task.FromResult(new[] { address }));
                using var http = new HttpClient(handler);
                var client = new RestSourceClient(http, destinations)
                { MinInterval = TimeSpan.Zero };
                var settings = Settings($"https://cmdb.example:{port}");
                var message = Failure(() => client.ProbeAsync(settings, "secret", default));
                Equal(SourceDestinations.ForbiddenNetwork, message, ip + " refusé (S5 bis)");
                True(!message.Contains(ip) && !message.Contains(port.ToString()), ip + " absent du message");
            }
            True(!listener.Pending(), "aucune connexion reçue par le service de la boucle locale");
            listener.Stop();
            Equal(SourceDestinations.ForbiddenNetwork, Failure(() => Task.FromResult(destinations.Reachable("cmdb.example", 443,
                new[] { IPAddress.Loopback, IPAddress.Parse("169.254.169.254") }))), "aucune adresse permise : refus");
        });

        Test("019 point 2 : les sources REST sont jointes en direct, le proxy du serveur n'est jamais utilisé, listé ou non", () =>
        {
            using var direct = TestDestinations.CreateHandler();
            Equal(false, direct.UseProxy, "gestionnaire sans proxy");
        });

        Test("019 point 2 : proxy du serveur listé, nom résolu vers 127.0.0.1 : refus, proxy jamais contacté", () =>
        {
            var contacts = 0;
            using var proxy = new SourcesApiTests.RawSource { Reply = _ => { Interlocked.Increment(ref contacts); return "HTTP/1.1 502 x\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"; } };
            WithDefaultProxy(proxy.BaseUrl, () =>
            {
                var destinations = new SourceDestinations(new[] { "cmdb.example", proxy.Destination });
                using var http = new HttpClient(destinations.CreateHandler((_, _) => Task.FromResult(new[] { IPAddress.Loopback })));
                var message = Failure(() => new RestSourceClient(http, destinations).ProbeAsync(Settings(), "secret", default));
                Equal(0, contacts, "requêtes reçues par le proxy");
                Equal(SourceDestinations.ForbiddenNetwork, message, "refus S5 bis");
            });
        });

        Test("019 point 2 : proxy du serveur non listé : une source permise est lue en direct", () =>
        {
            var contacts = 0;
            using var proxy = new SourcesApiTests.RawSource { Reply = _ => { Interlocked.Increment(ref contacts); return SourcesApiTests.RawSource.Page("", 0); } };
            using var source = new SourcesApiTests.RawSource();
            WithDefaultProxy(proxy.BaseUrl, () =>
            {
                var destinations = new SourceDestinations(new[] { source.Destination });
                using var http = new HttpClient(destinations.CreateHandler());
                Equal(2, Wait(new RestSourceClient(http, destinations).FetchAsync(Settings(source.BaseUrl), "secret", 10, default)).Rows.Count, "lignes lues");
                Equal(0, contacts, "requêtes reçues par le proxy");
            });
        });

        Test("SEC-01 point 1 : réseau privé permis pour un hôte listé ; la boucle locale seulement pour localhost listé ; seules les adresses permises sont jointes", () =>
        {
            var warnings = new List<string>();
            var destinations = new SourceDestinations(new[] { "cmdb.interne", "localhost" }) { Warn = warnings.Add };
            foreach (var ip in new[] { "10.0.0.5", "172.16.3.4", "192.168.1.10", "fd00::5", "203.0.113.7" })
                Equal(ip, destinations.Reachable("cmdb.interne", 443, new[] { IPAddress.Parse(ip) }).Single().ToString(), ip + " permis");
            Equal("10.0.0.5", string.Join(",", destinations.Reachable("cmdb.interne", 443, new[] { IPAddress.Loopback, IPAddress.Parse("10.0.0.5") })),
                "nom résolu vers une adresse interdite et une permise : seule la permise est jointe");
            True(warnings.Count == 1 && warnings[0].Contains("cmdb.interne") && !warnings[0].Contains("127.0.0.1"), "journalisé pour l'exploitant, sans l'adresse : " + string.Join(" | ", warnings));
            Equal("127.0.0.1", string.Join(",", destinations.Reachable("localhost", 80, new[] { IPAddress.Loopback, IPAddress.Parse("10.0.0.5") })),
                "localhost : la boucle locale seulement");
        });

        Test("délai dépassé : message dédié", () =>
        {
            var client = Client(new FakeHandler(_ => Json("{}")));
            client.CallTimeout = TimeSpan.FromMilliseconds(100);
            var message = Failure(() => client.FetchAsync(Settings("https://lent.example"), "mdp", 10, default));
            True(message.Contains("délai"), message);
        });

        Test("le secret n'apparaît dans aucun message d'erreur", () =>
        {
            const string secret = "S3cr3t-à-ne-pas-fuiter";
            foreach (var code in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.NotFound, HttpStatusCode.BadGateway })
            {
                var message = Failure(() => Client(new FakeHandler(_ => Json("{\"erreur\": \"" + secret + "\"}", code))).FetchAsync(Settings(), secret, 10, default));
                True(!message.Contains(secret), $"secret dans le message ({code})");
            }
        });

        Test("réglages refusés : http hors localhost, adresse invalide, paramètres douteux", () =>
        {
            string? Check(Action<Dictionary<string, string>> change)
            {
                var s = Settings();
                change(s);
                return RestSourceClient.Validate(s);
            }
            True(Check(s => s["url"] = "http://cmdb.example/x") is not null, "http distant");
            True(Check(s => s["url"] = "http://localhost:5000/x") is null, "http localhost");
            True(Check(s => s["url"] = "http://127.0.0.1:5000/x") is null, "http boucle locale");
            True(Check(s => s["url"] = "ftp://cmdb.example/x") is not null, "autre protocole");
            True(Check(s => s["url"] = "https://user:pw@cmdb.example/x") is not null, "identifiants dans l'adresse");
            True(Check(s => s["url"] = "pas une adresse") is not null, "adresse invalide");
            True(Check(s => s["url"] = "https://cmdb.example/x?max_rows=5") is not null, "paramètres dans l'adresse");
            True(Check(s => s["offsetParam"] = "a/b") is not null, "nom de paramètre douteux");
            True(Check(s => s["query"] = "?a=1") is not null, "paramètres commençant par ?");
            True(Check(s => s.Remove("login")) is not null, "login manquant en mode basic");
            True(Check(s => { s["authMode"] = "bearer"; s.Remove("login"); }) is null, "jeton sans login");
            True(Check(s => { }) is null, "réglages valides");
            var handler = new FakeHandler(_ => Json("{}"));
            var message = Failure(() => Client(handler).FetchAsync(Settings("http://cmdb.example"), "mdp", 10, default));
            True(message.Contains("https"), message);
            Equal(0, handler.Requests.Count, "aucun appel émis");
        });

        Test("comparaison planifiée : les refus, les réglages et les pannes sont distingués", () =>
        {
            var handler = new FakeHandler(_ => Json("{}"));
            var client = Client(handler);
            Equal(SourceFailure.InvalidSettings, AccessFailure(() => client.FetchAsync(Settings(), null, 10, default)).Failure, "secret absent");
            Equal(SourceFailure.InvalidSettings, AccessFailure(() => client.FetchAsync(Settings("http://cmdb.example"), "mdp", 10, default)).Failure, "adresse invalide");
            Equal(SourceFailure.AccessDenied, AccessFailure(() => client.FetchAsync(Settings("https://autre.example"), "mdp", 10, default)).Failure, "destination refusée");
            Equal(0, handler.Requests.Count, "aucun appel émis");

            foreach (var (status, expected) in new[]
            {
                (HttpStatusCode.Unauthorized, SourceFailure.AccessDenied), (HttpStatusCode.Forbidden, SourceFailure.AccessDenied),
                (HttpStatusCode.NotFound, SourceFailure.InvalidSettings), (HttpStatusCode.TooManyRequests, SourceFailure.Transient),
                (HttpStatusCode.RequestTimeout, SourceFailure.Transient), (HttpStatusCode.ServiceUnavailable, SourceFailure.Transient),
            })
            {
                var failing = Client(new FakeHandler(_ => Json("{}", status)));
                Equal(expected, AccessFailure(() => failing.FetchAsync(Settings(), "mdp", 10, default)).Failure, status.ToString());
            }
        });

        Test("comparaison planifiée : le plafond d'octets est cumulé et vérifié avant de décoder la page", () =>
        {
            var first = PageJson(new[] { Record(1, "É") }, 2);
            var second = PageJson(new[] { Record(2, "B") }, 2);
            var exact = Encoding.UTF8.GetByteCount(first) + Encoding.UTF8.GetByteCount(second);
            var valid = Client(new FakeHandler(r => Json(Offset(r) == 0 ? first : second)));
            Equal(2, Wait(valid.FetchAsync(Settings(), "mdp", 10, default, maxBytes: exact)).Rows.Count, "le budget exact passe");

            foreach (var announced in new long?[] { null, 1, Encoding.UTF8.GetByteCount(second) })
            {
                // Même taille en octets que la deuxième page valide, mais le décodage de cette page serait une erreur.
                var handler = new FakeHandler(r =>
                {
                    if (Offset(r) == 0) return Json(first);
                    var content = new StreamContent(new PaddingStream("x", Encoding.UTF8.GetByteCount(second) - 1, ""));
                    content.Headers.ContentLength = announced;
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
                });
                var failure = AccessFailure(() => Client(handler).FetchAsync(Settings(), "mdp", 10, default, maxBytes: exact - 1));
                Equal(SourceFailure.Limit, failure.Failure, "budget cumulé dépassé");
                Equal(2, handler.Requests.Count, "chacune des pages tient seule dans le budget");
            }
        });

        Test("garde-fou : le nombre d'enregistrements est plafonné et la lecture déclarée tronquée", () =>
        {
            var handler = new FakeHandler(r => Json(PageJson(new[] { Record(1, "A"), Record(2, "B") }, 100, "https://x/y?offset=2")));
            var table = Wait(Client(handler).FetchAsync(Settings(), "mdp", 3, default));
            Equal(3, table.Rows.Count, "lignes");
            True(table.Truncated, "tronquée");
        });

        Test("garde-fou : 500 pages au plus", () =>
        {
            var calls = 0;
            var handler = new FakeHandler(_ => { calls++; return Json(PageJson(new[] { Record(calls * 2, "A"), Record(calls * 2 + 1, "B") }, 1_000_000, $"https://x/y?offset={calls * 2}")); });
            var table = Wait(Client(handler).FetchAsync(Settings(), "mdp", 1_000_000, default));
            Equal(RestSourceClient.MaxPages, handler.Requests.Count, "appels");
            True(table.Truncated && table.Issues.Any(i => i.Code == "limite-pages"), "anomalie");
        });

        Test("test de connexion : un appel d'une seule ligne, total annoncé renvoyé", () =>
        {
            var handler = new FakeHandler(_ => Json(PageJson(new[] { Record(1, "A") }, 805)));
            Equal(805L, Wait(Client(handler).ProbeAsync(Settings(), "mdp", default)), "total");
            True(handler.Requests.Single().RequestUri!.Query.Contains("max_rows=1"), "max_rows=1");
        });

        Test("profil de départ API REST : réglages valides une fois l'adresse saisie, aucun type en dur", () =>
        {
            var p = SourceProfile.ApiTemplate();
            Equal("@id", p.Mapping.IdField, "identifiant");
            True(p.Mapping.Fields.All(f => f.PropertyKey.StartsWith("cmdb:")), "propriétés préfixées");
            True(p.Mapping.DefaultTypeKey is null && p.Mapping.Types.Count == 0, "aucun type choisi à la place de l'utilisateur");
            Equal(null, RestSourceClient.Validate(new Dictionary<string, string>(p.Connection) { ["url"] = "https://cmdb.example/api/elements" }), "réglages cohérents");
        });

        Test("API à liste nue ou à champ deviné : la liste est trouvée sans réglage", () =>
        {
            var bare = new FakeHandler(_ => Json("""[ { "id": 1, "name": "A" }, { "id": 2, "name": "B" } ]"""));
            var simple = new Dictionary<string, string> { ["url"] = "https://cmdb.example/elements", ["authMode"] = "bearer", ["idField"] = "id" };
            var table = Wait(Client(bare).FetchAsync(simple, "jeton", 1000, default));
            Equal("1,2", string.Join(",", table.Rows.Select(r => r["@id"])), "identifiants");
            True(bare.Requests[0].RequestUri!.Query.Contains("limit=100"), "paramètres par défaut");
            var wrapped = new FakeHandler(_ => Json("""{ "count": 1, "data": [ { "id": "x", "name": "C" } ] }"""));
            Equal("C", Wait(Client(wrapped).FetchAsync(simple, "jeton", 1000, default)).Rows.Single()["name"], "premier champ qui est une liste");
        });

        Test("reprise d'un profil d'API enregistré avant le connecteur générique : réglages équivalents", () =>
        {
            var old = new SourceProfile
            {
                Key = "cmdb", Kind = "ancien", Connection = new Dictionary<string, string>
                {
                    ["baseUrl"] = "https://cmdb.example/", ["account"] = "demo", ["resource"] = "configuration-items", ["fields"] = "A,B",
                    ["pageSize"] = "50", ["authMode"] = "basic", ["login"] = "svc-ae",
                },
            };
            AeTool.Api.Sources.SourceStore.UpgradeApiProfile(old);
            Equal(SourceProfile.KindApi, old.Kind, "type");
            Equal("https://cmdb.example/api/v1/demo/configuration-items", old.Connection["url"], "adresse");
            Equal("fields=A%2CB", old.Connection["query"], "paramètres");
            Equal(null, RestSourceClient.Validate(old.Connection), "réglages valides");
            var handler = new FakeHandler(_ => Json(PageJson(new[] { Record(1, "A") }, 1)));
            Equal("1", Wait(Client(handler).FetchAsync(old.Connection, "mdp", 10, default)).Rows.Single()["@id"], "lecture identique");
        });
    }
}
