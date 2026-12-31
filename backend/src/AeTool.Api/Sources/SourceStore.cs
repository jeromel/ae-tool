using System.Text.Json;
using AeTool.Connectors;
using AeTool.Core;
using AeTool.Api.Storage;
using Microsoft.AspNetCore.DataProtection;

namespace AeTool.Api.Sources;

// Référence pour une exécution planifiée, révision persistée pour lier les lectures au profil configuré.
internal sealed record SourceSnapshot(SourceProfile Profile, object Revision, Guid ProfileRevision);

/// <summary>
/// Profils des sources externes, dans sources.json du dossier de données (écriture atomique).
/// Le secret de chaque source (mot de passe ou jeton) n'y est jamais en clair : il est chiffré par ASP.NET Core Data Protection.
/// Les profils rendus sont des copies : on les modifie puis on les enregistre avec Save.
/// </summary>
public sealed class SourceStore
{
    private sealed class StoredSource
    {
        public SourceProfile Profile { get; set; } = new();
        // Un profil ancien reçoit une révision en mémoire, persistée à la prochaine sauvegarde.
        public Guid ProfileRevision { get; set; } = Guid.NewGuid();
        public string? ProtectedSecret { get; set; }
        /// <summary>Décision 019, point 3 : origine (schéma, hôte, port) pour laquelle le secret a été saisi.</summary>
        public string? SecretOrigin { get; set; }
    }

    /// <summary>
    /// Origine d'un profil d'API : schéma, hôte (minuscules, IDN en ASCII) et port, sans le chemin. Null pour un profil sans
    /// adresse lisible (fichier, ou adresse invalide).
    /// </summary>
    public static string? Origin(SourceProfile p) =>
        p.Connection.TryGetValue("url", out var url) && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) && u.Host.Length > 0
            ? $"{u.Scheme.ToLowerInvariant()}://{u.IdnHost.ToLowerInvariant()}:{u.Port}"
            : null;

    /// <summary>Message rendu quand l'enregistrement a effacé le secret (S4, libellé de Colbert revu par Camille).</summary>
    public const string SecretClearedNotice = "L'adresse de la source a changé : le mot de passe ou le jeton d'accès enregistré a été effacé, pour ne pas l'envoyer à un autre serveur. Saisissez-le à nouveau.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    // Sérialise également les mutations du profil avec le dépôt et l’application des rapports.
    internal object Gate { get; } = new();
    private readonly string _path;
    private readonly PrivateFiles _files;
    private readonly IDataProtector _protector;
    private readonly Dictionary<string, StoredSource> _sources;

    private readonly ComparisonScheduleStore? _schedules;

    public SourceStore(DataPaths paths, IDataProtectionProvider protection, ComparisonScheduleStore? schedules = null)
    {
        _schedules = schedules;
        _files = paths.Files;
        _path = paths.File("sources.json");
        _protector = protection.CreateProtector("ae-tool.sources.secret.v1");
        _sources = File.Exists(_path)
            ? (JsonSerializer.Deserialize<List<StoredSource>>(_files.Text(_path), Json) ?? new()).ToDictionary(s => s.Profile.Key)
            : new();
        foreach (var s in _sources.Values)
        {
            UpgradeApiProfile(s.Profile);
            // Secret enregistré avant la décision 019 : il est lié à l'origine qu'il sert aujourd'hui.
            if (s.ProtectedSecret is not null && s.SecretOrigin is null) s.SecretOrigin = Origin(s.Profile);
        }
    }

    /// <summary>
    /// Reprise des profils d'API enregistrés avant le connecteur générique (version 0.13 et avant) : adresse décomposée
    /// en serveur, compte et ressource, et pagination implicite. On les traduit en réglages génériques équivalents.
    /// </summary>
    public static void UpgradeApiProfile(SourceProfile p)
    {
        var c = p.Connection;
        if (p.Kind is SourceProfile.KindFile or SourceProfile.KindApi || !c.ContainsKey("baseUrl")) return;
        string Get(string key) => c.TryGetValue(key, out var v) ? v.Trim() : "";
        var resource = Get("resource") is { Length: > 0 } r ? r : "configuration-items";
        var query = string.Join("&", new[] { ("fields", Get("fields")), ("search", Get("search")) }
            .Where(x => x.Item2.Length > 0).Select(x => $"{x.Item1}={Uri.EscapeDataString(x.Item2)}"));
        p.Kind = SourceProfile.KindApi;
        p.Connection = new Dictionary<string, string>
        {
            ["url"] = $"{Get("baseUrl").TrimEnd('/')}/api/v1/{Get("account")}/{resource}", ["query"] = query,
            ["pageSize"] = Get("pageSize") is { Length: > 0 } size ? size : "100", ["pageSizeParam"] = "max_rows", ["offsetParam"] = "offset",
            ["itemsField"] = "records", ["totalField"] = "total_record_count", ["nextField"] = "@next", ["idField"] = "HREF",
            ["authMode"] = Get("authMode") is { Length: > 0 } mode ? mode : "basic", ["login"] = Get("login"),
        };
    }

    public List<SourceProfile> List()
    {
        lock (Gate) return _sources.Values.OrderBy(s => s.Profile.Key, StringComparer.Ordinal).Select(s => Copy(s.Profile)).ToList();
    }

    public SourceProfile? Get(string key)
    {
        lock (Gate) return _sources.TryGetValue(key, out var s) ? Copy(s.Profile) : null;
    }

    // La référence du profil change à chaque écriture, même si seul le secret change.
    internal SourceSnapshot? Snapshot(string key)
    {
        lock (Gate) return _sources.TryGetValue(key, out var item) ? new(Copy(item.Profile), item.Profile, item.ProfileRevision) : null;
    }

    internal bool IsCurrent(SourceSnapshot snapshot)
    {
        lock (Gate) return _sources.TryGetValue(snapshot.Profile.Key, out var item)
            && item.ProfileRevision == snapshot.ProfileRevision;
    }

    internal SavedRun? CurrentReport(string key, SourceRuns runs)
    {
        lock (Gate) return _sources.TryGetValue(key, out var item) && runs.Get(key) is { } run
            && run.ProfileRevision == item.ProfileRevision && run.Report.ProfileKey == key ? run : null;
    }

    internal T IfCurrent<T>(string key, object revision, Func<T> action, T stale)
    {
        lock (Gate) return _sources.TryGetValue(key, out var item) && ReferenceEquals(item.Profile, revision)
            ? action() : stale;
    }

    public bool HasSecret(string key)
    {
        lock (Gate) return _sources.TryGetValue(key, out var s) && s.ProtectedSecret is not null;
    }

    /// <summary>
    /// Secret en clair, pour un appel à la source uniquement. Null si aucun n'est enregistré, ou s'il a été saisi pour une
    /// autre origine que celle du profil (décision 019 : il ne part jamais vers un autre serveur).
    /// </summary>
    public string? Secret(string key)
    {
        lock (Gate)
        {
            if (!_sources.TryGetValue(key, out var s) || s.ProtectedSecret is null) return null;
            if (s.SecretOrigin != Origin(s.Profile)) return null;
            try { return _protector.Unprotect(s.ProtectedSecret); }
            catch (System.Security.Cryptography.CryptographicException)
            {
                // Clés de chiffrement perdues ou remplacées : message sans détail, le secret est à ressaisir.
                throw new SourceAccessException("Le secret enregistré est illisible : saisissez-le à nouveau.", SourceFailure.InvalidSettings);
            }
        }
    }

    /// <summary>
    /// Crée ou remplace un profil. Secret : null = inchangé, chaîne vide = effacé, sinon remplacé (chiffré) et lié à
    /// l'origine du profil. Décision 019, point 3 : si l'origine change sans que le secret soit ressaisi, il est effacé.
    /// Renvoie vrai dans ce cas, pour que la réponse le dise.
    /// </summary>
    public bool Put(SourceProfile profile, string? secret) => Put(profile, secret, out _);

    internal bool Put(SourceProfile profile, string? secret, out bool changed)
    {
        lock (Gate)
        {
            var stored = _sources.GetValueOrDefault(profile.Key) ?? new StoredSource();
            var old = stored.Profile;
            changed = secret is not null || old.Key != profile.Key || old.Kind != profile.Kind || old.Label != profile.Label
                || old.Connection.Count != profile.Connection.Count || old.Connection.Any(c => profile.Connection.GetValueOrDefault(c.Key) != c.Value)
                || FieldOrigin.Version(old) != FieldOrigin.Version(profile) || !old.IgnoredIds.SequenceEqual(profile.IgnoredIds);
            if (changed)
            {
                stored.ProfileRevision = Guid.NewGuid();
                profile.LastRunAt = null;
                profile.LastRunBy = null;
            }
            if (stored.Profile.Kind == SourceProfile.KindApi && (profile.Kind != SourceProfile.KindApi ||
                ComparisonWorker.Scope(profile) != ComparisonWorker.Scope(stored.Profile)))
                ForgetSchedule(profile.Key);
            stored.Profile = Copy(profile);
            var origin = Origin(profile);
            var cleared = false;
            if (secret is not null)
            {
                stored.ProtectedSecret = secret.Length == 0 ? null : _protector.Protect(secret);
                stored.SecretOrigin = secret.Length == 0 ? null : origin;
            }
            else if (stored.ProtectedSecret is not null && stored.SecretOrigin != origin)
            {
                stored.ProtectedSecret = null;
                stored.SecretOrigin = null;
                cleared = true;
            }
            _sources[profile.Key] = stored;
            Persist();
            return cleared;
        }
    }

    /// <summary>Enregistre un profil modifié (lignes ignorées, dernier rapprochement) sans toucher au secret.</summary>
    internal void Save(SourceProfile profile)
    {
        lock (Gate)
        {
            var stored = _sources[profile.Key];
            var copy = Copy(stored.Profile);
            copy.IgnoredIds = [.. profile.IgnoredIds];
            copy.LastRunAt = profile.LastRunAt;
            copy.LastRunBy = profile.LastRunBy;
            stored.Profile = copy;
            Persist();
        }
    }

    public bool Delete(string key)
    {
        lock (Gate)
        {
            if (!_sources.ContainsKey(key)) return false;
            ForgetSchedule(key);
            _sources.Remove(key);
            Persist();
            return true;
        }
    }

    private void ForgetSchedule(string key) => _schedules?.Update(state => state.Sources.ContainsKey(key)
        ? state with { Sources = state.Sources.Remove(key) } : state);

    private static SourceProfile Copy(SourceProfile p) => JsonSerializer.Deserialize<SourceProfile>(JsonSerializer.Serialize(p, Json), Json)!;

    private void Persist() => _files.Write(_path, JsonSerializer.SerializeToUtf8Bytes(_sources.Values.ToList(), Json));
}
