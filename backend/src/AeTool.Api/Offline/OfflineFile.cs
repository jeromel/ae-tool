using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AeTool.Application.Trajectories;
using Microsoft.AspNetCore.DataProtection;

namespace AeTool.Api.Offline;

public sealed class OfflineRefused(string message) : Exception(message);

/// <summary>
/// Extrait d'un scénario pour un poste sans serveur (041). Le contenu est chiffré par un mot de passe montré une fois.
/// Le sceau, lisible par ce seul référentiel, porte les valeurs de départ, l'échéance et la clé du retour : rien n'est gardé ici.
/// </summary>
public sealed class OfflineFile(IDataProtectionProvider protection, TimeProvider clock)
{
    public const int Days = 30, MaxBytes = 4 * 1024 * 1024;
    private const int Rounds = 600_000;
    // Sans 0, 1, I, O, L ni U : le mot de passe se dicte. 20 signes sur 30 donnent 98 bits.
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTVWXYZ";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    private readonly IDataProtector _seal = protection.CreateProtector("ae-tool.scenario.hors-ligne.v1");

    public sealed record Issued(string FileName, string Html, string Password, DateTimeOffset Due, string Mark);
    public sealed record Opened(IReadOnlyDictionary<string, OfflineField> Start, IReadOnlyList<OfflineValue> Values, string? Author, string Mark);
    public sealed record FieldOpened(FieldPack Start, FieldPack Returned, string Author, DateOnly InterventionOn, string Mark, string Fingerprint);
    private sealed record Seal(string Scenario, DateTimeOffset Due, string Key, List<OfflineField> Start);
    private sealed record FieldSeal(string Scenario, string Step, DateTimeOffset Due, string Key, FieldPack Start);
    private sealed record Envelope(string? Format, int Version, string? Seal, string? Iv, string? Data);
    private sealed record Body(string? Author, List<OfflineValue>? Values);
    private sealed record FieldBody(string? Author, string? InterventionOn, FieldPack? Content);

    public Issued Issue(string scenario, OfflineContent content, IReadOnlyCollection<OfflineField> start)
    {
        var due = clock.GetUtcNow().AddDays(Days);
        var key = RandomNumberGenerator.GetBytes(32);
        // Le sceau suit le contenu dans la partie chiffrée : il ne se lit ni ne se sépare sans le mot de passe.
        var seal = _seal.Protect(JsonSerializer.SerializeToUtf8Bytes(new Seal(scenario, due, Convert.ToBase64String(key), start.ToList()), Json));
        var plain = JsonSerializer.SerializeToUtf8Bytes(new { content, key = Convert.ToBase64String(key), seal = Convert.ToBase64String(seal) }, Json);
        if (plain.Length > MaxBytes / 2) throw new OfflineRefused("Ce scénario est trop volumineux pour être emporté.");

        var password = RandomNumberGenerator.GetString(Alphabet, 20);
        var (salt, iv) = (RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(12));
        var derived = Rfc2898DeriveBytes.Pbkdf2(Encoding.ASCII.GetBytes(password), salt, Rounds, HashAlgorithmName.SHA256, 32);
        var data = JsonSerializer.Serialize(new
        {
            salt = Convert.ToBase64String(salt), iv = Convert.ToBase64String(iv), rounds = Rounds, data = Convert.ToBase64String(Encrypt(derived, iv, plain)),
            name = OfflineScenario.NameSize, text = OfflineScenario.TextSize,
        }, Json);

        var (script, style) = (Resource("extrait.js"), Resource("extrait.css"));
        var csp = $"default-src 'none'; script-src 'sha256-{Hash(script)}'; style-src 'sha256-{Hash(style)}'; base-uri 'none'; form-action 'none'";
        var html = Resource("extrait.html").Replace("@CSP@", csp).Replace("@STYLE@", style).Replace("@SCRIPT@", script)
            .Replace("@DUE@", due.ToString("dd/MM/yyyy")).Replace("@DATA@", data);
        // Le nom du fichier ne dit ni le projet ni le scénario.
        return new($"scenario-hors-ligne-{clock.GetUtcNow():yyyy-MM-dd}.html", html,
            string.Join('-', password.Chunk(5).Select(c => new string(c))), due, MarkOf(seal));
    }

    public Issued IssueField(string scenario, string step, FieldPack content)
    {
        var due = clock.GetUtcNow().AddDays(Days);
        var key = RandomNumberGenerator.GetBytes(32);
        var seal = _seal.Protect(JsonSerializer.SerializeToUtf8Bytes(new FieldSeal(scenario, step, due, Convert.ToBase64String(key), content), Json));
        var plain = JsonSerializer.SerializeToUtf8Bytes(new { content, key = Convert.ToBase64String(key), seal = Convert.ToBase64String(seal) }, Json);
        if (plain.Length > MaxBytes / 2) throw new OfflineRefused("Ce dossier de terrain est trop volumineux pour être emporté.");
        var password = RandomNumberGenerator.GetString(Alphabet, 20);
        var (salt, iv) = (RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(12));
        var derived = Rfc2898DeriveBytes.Pbkdf2(Encoding.ASCII.GetBytes(password), salt, Rounds, HashAlgorithmName.SHA256, 32);
        var data = JsonSerializer.Serialize(new
        {
            salt = Convert.ToBase64String(salt), iv = Convert.ToBase64String(iv), rounds = Rounds, data = Convert.ToBase64String(Encrypt(derived, iv, plain)),
            name = OfflineScenario.NameSize, text = OfflineScenario.TextSize,
        }, Json);
        var (script, style) = (Resource("terrain.js"), Resource("terrain.css"));
        var csp = $"default-src 'none'; script-src 'sha256-{Hash(script)}'; style-src 'sha256-{Hash(style)}'; base-uri 'none'; form-action 'none'";
        var html = Resource("terrain.html").Replace("@CSP@", csp).Replace("@STYLE@", style).Replace("@SCRIPT@", script)
            .Replace("@DUE@", due.ToString("dd/MM/yyyy")).Replace("@DATA@", data);
        return new($"dossier-terrain-{clock.GetUtcNow():yyyy-MM-dd}.html", html,
            string.Join('-', password.Chunk(5).Select(c => new string(c))), due, MarkOf(seal));
    }

    public FieldOpened OpenField(string scenario, byte[] file)
    {
        const string foreign = "Ce fichier n'est pas un retour de ce dossier de terrain, ou il a été modifié.";
        Envelope? envelope;
        FieldSeal seal;
        FieldBody? body;
        try
        {
            envelope = JsonSerializer.Deserialize<Envelope>(file, Json);
            if (envelope is not { Format: "ae-tool-retour", Version: 2, Seal: { } s, Iv: { } i, Data: { } d }) throw new OfflineRefused(foreign);
            seal = JsonSerializer.Deserialize<FieldSeal>(_seal.Unprotect(Convert.FromBase64String(s)), Json)!;
            body = JsonSerializer.Deserialize<FieldBody>(Decrypt(Convert.FromBase64String(seal.Key), Convert.FromBase64String(i), Convert.FromBase64String(d)), Json);
        }
        catch (Exception e) when (e is JsonException or FormatException or CryptographicException or ArgumentException) { throw new OfflineRefused(foreign); }
        if (seal.Scenario != scenario || seal.Step != body?.Content?.StepId) throw new OfflineRefused(foreign);
        if (seal.Due < clock.GetUtcNow()) throw new OfflineRefused("Ce dossier a dépassé sa date de retour. Emportez-en un nouveau.");
        if (string.IsNullOrWhiteSpace(body?.Author)) throw new OfflineRefused("L'auteur de l'intervention est obligatoire.");
        var author = AeTool.Core.Text.Visible(body.Author.ReplaceLineEndings(" ")).Trim();
        if (author.Length is 0 or > 100 || AeTool.Core.Text.Hidden(author, false)) throw new OfflineRefused("Le nom de l'auteur n'est pas valide.");
        if (!DateOnly.TryParseExact(body.InterventionOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var interventionOn))
            throw new OfflineRefused("La date de l'intervention est obligatoire, au format AAAA-MM-JJ.");
        if (FieldScenario.Check(seal.Start, body.Content) is { } problem) throw new OfflineRefused(problem);
        return new(seal.Start, body.Content!, author, interventionOn, MarkOf(Convert.FromBase64String(envelope.Seal)), Convert.ToHexStringLower(SHA256.HashData(file)));
    }

    public Opened Open(string scenario, byte[] file)
    {
        const string foreign = "Ce fichier n'est pas un retour de ce scénario, ou il a été modifié.";
        Envelope? envelope;
        Seal seal;
        Body? body;
        try
        {
            envelope = JsonSerializer.Deserialize<Envelope>(file, Json);
            if (envelope is not { Format: "ae-tool-retour", Version: 1, Seal: { } s, Iv: { } i, Data: { } d }) throw new OfflineRefused(foreign);
            seal = JsonSerializer.Deserialize<Seal>(_seal.Unprotect(Convert.FromBase64String(s)), Json)!;
            body = JsonSerializer.Deserialize<Body>(Decrypt(Convert.FromBase64String(seal.Key), Convert.FromBase64String(i), Convert.FromBase64String(d)), Json);
        }
        catch (Exception e) when (e is JsonException or FormatException or CryptographicException or ArgumentException) { throw new OfflineRefused(foreign); }
        if (seal.Scenario != scenario) throw new OfflineRefused(foreign);
        if (seal.Due < clock.GetUtcNow()) throw new OfflineRefused("Cet extrait a dépassé sa date de retour. Emportez-en un nouveau.");
        var start = seal.Start.ToDictionary(f => f.Key);
        if (OfflineScenario.Check(start, body?.Values) is { } problem) throw new OfflineRefused(problem);
        var author = string.IsNullOrWhiteSpace(body!.Author) ? null : AeTool.Core.Text.Visible(body.Author.ReplaceLineEndings(" ")).Trim();
        if (author?.Length > 100 || AeTool.Core.Text.Hidden(author, false)) throw new OfflineRefused("Le nom de l'auteur n'est pas valide.");
        return new(start, body.Values!, author, MarkOf(Convert.FromBase64String(envelope.Seal)));
    }

    // WebCrypto attend l'étiquette d'authentification à la suite du texte chiffré.
    private static byte[] Encrypt(byte[] key, byte[] iv, byte[] plain)
    {
        using var aes = new AesGcm(key, 16);
        var result = new byte[plain.Length + 16];
        aes.Encrypt(iv, plain, result.AsSpan(0, plain.Length), result.AsSpan(plain.Length));
        return result;
    }

    private static byte[] Decrypt(byte[] key, byte[] iv, byte[] data)
    {
        if (iv.Length != 12 || data.Length < 16) throw new FormatException();
        using var aes = new AesGcm(key, 16);
        var plain = new byte[data.Length - 16];
        aes.Decrypt(iv, data.AsSpan(0, plain.Length), data.AsSpan(plain.Length), plain);
        return plain;
    }

    /// <summary>Empreinte courte du sceau : elle relie au journal un départ et ses retours.</summary>
    private static string MarkOf(byte[] seal) => Convert.ToHexStringLower(SHA256.HashData(seal))[..8];

    private static string Hash(string text) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // Fins de ligne fixées : le navigateur calcule l'empreinte de la CSP après les avoir ramenées à « \n ».
    private static string Resource(string name)
    {
        using var stream = typeof(OfflineFile).Assembly.GetManifestResourceStream("hors-ligne/" + name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
