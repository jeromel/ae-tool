using AeTool.Core.Qualification;
using System.Text;
using AeTool.Core;

namespace AeTool.Application.Qualification;

public record BatchEntry(string Key, string TypeKey);
public record BatchResult(List<string> AddedKeys, List<string> UnchangedKeys, List<string> Conflicts)
{
    public int Added => AddedKeys.Count;
    public int Unchanged => UnchangedKeys.Count;
}

public sealed record BatchSource(IReadOnlyDictionary<string, ArchObject> Objects, IReadOnlyList<PropertyDefinition> Definitions);

public interface IArchiBatchReader
{
    BatchSource Read(Metamodel metamodel, string xml, IReadOnlySet<string> keys, string user);
}

/// <summary>ADR 036 : seules les créations sans ambiguïté sont intégrées. Aucun rapprochement automatique par nom.</summary>
public sealed class IntegrateBatch(IArchiBatchReader reader, TimeProvider clock)
{
    public BatchResult Execute(Repository repo, string xml, IReadOnlyList<BatchEntry> entries, string user, bool preview = false)
    {
        if (entries is null || entries.Count is < 1 or > 1000)
            throw new ArgumentException("Sélectionnez entre 1 et 1 000 éléments.");
        if (string.IsNullOrWhiteSpace(xml) || Encoding.UTF8.GetByteCount(xml) > 10_000_000)
            throw new ArgumentException("Un modèle Archi de 10 Mo maximum est attendu.");

        var keys = new HashSet<string>();
        foreach (var e in entries)
        {
            if (e is null || string.IsNullOrWhiteSpace(e.Key) || !keys.Add(e.Key))
                throw new ArgumentException("Identifiant absent ou répété dans la sélection.");
            if (string.IsNullOrWhiteSpace(e.TypeKey) || repo.Metamodel.Type(e.TypeKey) is not { Archived: false })
                throw new ArgumentException($"Type inconnu ou archivé pour {e.Key}.");
        }

        var incoming = reader.Read(repo.Metamodel, xml, keys, user);
        var objects = incoming.Objects;
        foreach (var key in keys)
            if (!objects.TryGetValue(key, out var item) || string.IsNullOrWhiteSpace(item.Name))
                throw new ArgumentException($"Élément absent ou sans nom dans le fichier : {key}.");

        var policy = new BatchPolicy(repo, objects.Values);
        var conflicts = new List<string>();
        var unchanged = new List<string>();
        var added = new List<string>();
        var definitions = incoming.Definitions.ToLookup(d => d.Key);
        foreach (var entry in entries)
        {
            var item = objects[entry.Key];
            var decision = policy.Evaluate(item, entry.TypeKey);
            if (decision == BatchDecision.Unchanged) { unchanged.Add(entry.Key); continue; }
            if (decision != BatchDecision.Add)
            {
                var reason = decision switch
                {
                    BatchDecision.ExistingConflict => "fiche archivée ou contenu différent",
                    BatchDecision.NameConflict => "même nom sous un autre identifiant",
                    _ => "identifiant déjà utilisé"
                };
                conflicts.Add($"{item.Name} ({item.Id}) · {reason}");
                continue;
            }

            added.Add(entry.Key);
            if (preview) continue;
            foreach (var key in item.Properties.Select(p => p.Key).Distinct())
                if (repo.Metamodel.Property(key) is null && definitions[key].FirstOrDefault() is { } definition)
                    repo.Metamodel.PropertyDefinitions.Add(definition);
            item.TypeKey = entry.TypeKey;
            item.TypeOrigin = TypeOrigins.Manual;
            item.EnteredAt = clock.GetUtcNow().UtcDateTime;
            repo.Objects.Add(entry.Key, item);
        }
        return new(added, unchanged, conflicts);
    }
}
