using System.Text.RegularExpressions;

namespace AeTool.Core;

/// <summary>Un lien vers un document : un libellé (facultatif), une adresse, et la case « visible dans les vues exportées ».</summary>
public sealed record DocumentLink(string Label, string Address, bool Exported)
{
    /// <summary>Adresse web : la seule qui devienne cliquable (032 §1 point 2).</summary>
    public bool IsWeb => DocumentLinks.IsWeb(Address);
}

/// <summary>
/// Propriété de type « lien » (décision 032 §1). Sa valeur garde une ligne par lien, lisible telle quelle dans Archi où
/// elle part comme un texte : « Libellé | adresse », suivi de « | exporté » quand la case est cochée.
/// - Seuls https:// et http:// sont cliquables ; un chemin local ou réseau (C:\…, \\serveur\…, file://) est accepté et
///   s'affiche comme un chemin à copier ; tout autre schéma (javascript:, data:…) est refusé à la saisie et à l'import.
/// - Dans une vue (aperçu, export, lecteur « métier »), seuls les liens web cochés restent ; un chemin ne sort jamais.
/// </summary>
public static class DocumentLinks
{
    /// <summary>La propriété « Documents » livrée avec le métamodèle (ShippedProperties).</summary>
    public const string Property = "documents";
    public const string ExportedMark = "exporté";
    private const string Separator = " | ";

    private static readonly Regex LocalPath = new(@"^([A-Za-z]:[\\/]|\\\\[^\\]|file:///?)", RegexOptions.Compiled);

    public static bool IsWeb(string address) =>
        Uri.TryCreate(address.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
        && !string.IsNullOrEmpty(u.Host);

    public static bool IsLocal(string address) => LocalPath.IsMatch(address.Trim());

    public static List<DocumentLink> Parse(string? value)
    {
        var list = new List<DocumentLink>();
        foreach (var raw in (value ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var parts = line.Split(Separator).Select(p => p.Trim()).ToList();
            var exported = parts.Count > 1 && parts[^1].Equals(ExportedMark, StringComparison.OrdinalIgnoreCase);
            if (exported) parts.RemoveAt(parts.Count - 1);
            // Une seule partie : l'adresse seule, sans libellé.
            var (label, address) = parts.Count == 1 ? ("", parts[0]) : (string.Join(Separator, parts.Take(parts.Count - 1)), parts[^1]);
            list.Add(new DocumentLink(label, address, exported));
        }
        return list;
    }

    public static string Format(IEnumerable<DocumentLink> links) => string.Join("\n", links.Select(l =>
        (l.Label.Length > 0 ? l.Label + Separator : "") + l.Address.Trim() + (l.Exported ? Separator + ExportedMark : "")));

    /// <summary>Problème d'une valeur : une adresse qui n'est ni web ni un chemin de fichier ; null si tout est accepté.</summary>
    public static string? Problem(string? value)
    {
        var bad = Parse(value).Where(l => !IsWeb(l.Address) && !IsLocal(l.Address)).Select(l => l.Address).ToList();
        return bad.Count == 0 ? null
            : $"adresse refusée : « {bad[0]} ». Seules les adresses https:// et http://, ou un chemin de fichier (C:\\…, \\\\serveur\\…), sont acceptés.";
    }

    /// <summary>Ce qu'une valeur importée garde : les liens acceptés seulement (un schéma refusé ne s'importe pas).</summary>
    public static string? Accepted(string? value)
    {
        var kept = Parse(value).Where(l => IsWeb(l.Address) || IsLocal(l.Address)).ToList();
        return kept.Count == 0 ? null : Format(kept);
    }

    /// <summary>Ce qu'une vue montre : les liens web cochés « visible dans les vues exportées » ; null si aucun.</summary>
    public static string? ForView(string? value)
    {
        var kept = Parse(value).Where(l => l.Exported && l.IsWeb).ToList();
        return kept.Count == 0 ? null : Format(kept);
    }

    /// <summary>Les adresses qu'une vue retire : la fouille de l'export les cherche comme des fuites.</summary>
    public static IEnumerable<string> Removed(string? value) => Parse(value).Where(l => !(l.Exported && l.IsWeb)).Select(l => l.Address.Trim());
}
