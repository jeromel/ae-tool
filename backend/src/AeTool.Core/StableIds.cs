using System.Security.Cryptography;
using System.Text;

namespace AeTool.Core;

/// <summary>
/// Refonte statique (décision 026, lot 0) : identifiants déterministes. Un objet ou une relation créés par l'outil
/// (saisie, catalogue, dessin) tirent leur identifiant de leur clé naturelle, et non du hasard : deux constructions sur les
/// mêmes sources et les mêmes saisies donnent les mêmes identifiants, donc les mêmes tables et les mêmes adresses de pages.
/// Même forme qu'avant (« id- » et 32 chiffres hexadécimaux). Une clé déjà prise reçoit un rang (« …:2 ») avant hachage.
/// </summary>
public static class StableIds
{
    /// <summary>Objet : source, type et nom (à la casse et aux accents près).</summary>
    public static string Object(Repository repo, string source, string typeKey, string name) =>
        Free(k => repo.Objects.ContainsKey(k), "o", source, typeKey, Text.Key(name));

    /// <summary>Relation : type, origine, cible, et nom s'il y en a un (deux flux nommés entre les mêmes applications).</summary>
    public static string Relation(Repository repo, string typeKey, string sourceId, string targetId, string? name = null) =>
        Free(k => repo.Relationships.ContainsKey(k), "r", typeKey, sourceId, targetId, Text.Key(name));

    /// <summary>Identifiant d'une clé, hors de tout référentiel (scénarios, jalons) : préfixe et 32 chiffres hexadécimaux.</summary>
    public static string Of(string prefix, params string?[] parts) => prefix + "-" + Hash(string.Join("\u001f", parts.Select(p => p ?? "")));

    private static string Free(Func<string, bool> taken, params string?[] parts)
    {
        var key = string.Join("\u001f", parts.Select(p => p ?? ""));
        for (var rank = 1; ; rank++)
        {
            var id = "id-" + Hash(rank == 1 ? key : key + "\u001f" + rank);
            if (!taken(id)) return id;
        }
    }

    private static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)), 0, 16).ToLowerInvariant();
}
