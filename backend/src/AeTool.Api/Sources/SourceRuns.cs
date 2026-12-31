using System.Security.Cryptography;
using System.Text.Json;
using AeTool.Core;
using AeTool.Api.Storage;

namespace AeTool.Api.Sources;

/// <summary>Dernier rapprochement d'une source : le rapport et les enregistrements lus, pour pouvoir appliquer des décisions plus tard.</summary>
public sealed class SavedRun
{
    /// <summary>
    /// Identifiant du rapport, renvoyé à l'application des décisions : elle ne porte que sur le rapport vu. Un rapport enregistré
    /// avant cette règle prend l'empreinte de son fichier : la même à chaque redémarrage, sans rien écrire.
    /// </summary>
    public string Token { get; set; } = "";
    public Guid? ProfileRevision { get; set; }
    public string? MappingVersion { get; set; }
    public ReconciliationReport Report { get; set; } = new();
    public List<SourceRecord> Records { get; set; } = new();
    /// <summary>Nom du fichier lu (mode fichier).</summary>
    public string? SourceName { get; set; }
    /// <summary>Nombre de lignes lues dans la source, avant écartement des lignes en anomalie.</summary>
    public int RowsRead { get; set; }
    public long? SourceTotal { get; set; }
    public bool Truncated { get; set; }
    /// <summary>Dernière confirmation du rapport automatique. Absent sur les lectures manuelles.</summary>
    public DateTimeOffset? ConfirmedAt { get; set; }
}

/// <summary>Dernier rapprochement de chaque source, en mémoire et dans rapprochement-&lt;clé&gt;.json (reprise après redémarrage).</summary>
public sealed class SourceRuns
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();
    private readonly DataPaths _paths;
    private readonly Dictionary<string, SavedRun> _cache = new();

    // Comparer le contenu utile, sans l’heure du calcul ni le jeton du rapport.
    internal static bool Equivalent(SavedRun a, SavedRun b)
    {
        static byte[] Digest(SavedRun run)
        {
            using var sha = SHA256.Create();
            using var stream = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
            var report = run.Report;
            JsonSerializer.Serialize(stream, new {
                run.ProfileRevision, run.MappingVersion, run.Records, run.SourceName, run.RowsRead, run.SourceTotal, run.Truncated,
                report.ProfileKey, report.Counts, report.Lines, report.Missing, report.UnlinkedCount,
                report.Unlinked, report.Issues, report.Notes
            }, Json);
            stream.FlushFinalBlock();
            return sha.Hash!;
        }
        return Digest(a).AsSpan().SequenceEqual(Digest(b));
    }

    private readonly TimeProvider _clock;
    public SourceRuns(DataPaths paths, TimeProvider? clock = null)
    {
        _paths = paths;
        _clock = clock ?? TimeProvider.System;
    }

    // La clé de source est contrainte par la validation du profil (minuscules, chiffres, tirets) : elle ne peut pas sortir du dossier.
    private string PathOf(string key) => _paths.File($"rapprochement-{key}.json");

    public SavedRun? Get(string key)
    {
        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var run)) return Retained(key, run);
            var path = PathOf(key);
            if (!File.Exists(path)) return null;
            SavedRun? loaded;
            using (var stream = _paths.Files.Read(path)) loaded = JsonSerializer.Deserialize<SavedRun>(stream, Json);
            if (loaded is null) return null;
            if (string.IsNullOrEmpty(loaded.Token))
            {
                using var stream = _paths.Files.Read(path);
                loaded.Token = Convert.ToHexString(SHA256.HashData(stream));
            }
            return Retained(key, _cache[key] = loaded);
        }
    }

    private SavedRun? Retained(string key, SavedRun run)
    {
        if (run.ConfirmedAt is not { } at || at > _clock.GetUtcNow().AddDays(-90)) return run;
        Delete(key);
        return null;
    }

    // Ne pas remplir le cache avec tous les rapports du poste lors du balayage.
    internal void Expire(string key)
    {
        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var cached)) { Retained(key, cached); return; }
            if (!File.Exists(PathOf(key))) return;
            try { Get(key); }
            finally { _cache.Remove(key); }
        }
    }

    internal void PutScheduled(string key, SavedRun next, string? preservedToken)
    {
        lock (_gate)
        {
            next.ConfirmedAt = _clock.GetUtcNow();
            next.Token = preservedToken ?? Guid.NewGuid().ToString("N");
            _paths.Files.Write(PathOf(key), JsonSerializer.SerializeToUtf8Bytes(next, Json));
            _cache[key] = next;
        }
    }

    /// <summary>Enregistre un nouveau rapport, avec un identifiant neuf.</summary>
    public void Put(string key, SavedRun run)
    {
        lock (_gate)
        {
            run.Token = Guid.NewGuid().ToString("N");
            _paths.Files.Write(PathOf(key), JsonSerializer.SerializeToUtf8Bytes(run, Json));
            _cache[key] = run;
        }
    }

    public void Delete(string key)
    {
        lock (_gate)
        {
            _cache.Remove(key);
            _paths.Files.Delete(PathOf(key));
        }
    }
}
