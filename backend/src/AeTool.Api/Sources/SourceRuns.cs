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
    public string? MappingVersion { get; set; }
    public ReconciliationReport Report { get; set; } = new();
    public List<SourceRecord> Records { get; set; } = new();
    /// <summary>Nom du fichier lu (mode fichier).</summary>
    public string? SourceName { get; set; }
    /// <summary>Nombre de lignes lues dans la source, avant écartement des lignes en anomalie.</summary>
    public int RowsRead { get; set; }
    public long? SourceTotal { get; set; }
    public bool Truncated { get; set; }
}

/// <summary>Dernier rapprochement de chaque source, en mémoire et dans rapprochement-&lt;clé&gt;.json (reprise après redémarrage).</summary>
public sealed class SourceRuns
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();
    private readonly DataPaths _paths;
    private readonly Dictionary<string, SavedRun> _cache = new();

    public SourceRuns(DataPaths paths) => _paths = paths;

    // La clé de source est contrainte par la validation du profil (minuscules, chiffres, tirets) : elle ne peut pas sortir du dossier.
    private string PathOf(string key) => _paths.File($"rapprochement-{key}.json");

    public SavedRun? Get(string key)
    {
        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var run)) return run;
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
            return _cache[key] = loaded;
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
