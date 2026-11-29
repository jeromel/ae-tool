namespace AeTool.Core;

/// <summary>
/// Libellés des propriétés connues, venues d'Archi sans libellé (revue de navigation du 29/11, N9 : la fiche d'un serveur
/// affichait « run.perimeter » et « asset.subtype »). Ils servent à la création d'une définition et, à défaut, à
/// l'affichage : une instance déjà installée n'a rien à migrer. <c>Technical</c> : propriété d'exploitation ou de dessin,
/// montrée à l'administrateur seulement, comme avant, et jamais au lecteur « métier ».
/// </summary>
public static class PropertyLabels
{
    private static readonly Dictionary<string, (string Label, bool Technical)> Known = new()
    {
        [CatalogueModel.Subtype] = ("Sous-type", false),
        [CatalogueModel.Code] = ("Code catalogue", false),
        ["asset.origin"] = ("Origine", false),
        // N10 (Haussman, 29/11) : « Propriétaire métier » et non « Responsable », que la fiche montre déjà (champ Owner).
        [CatalogueModel.BusinessOwner] = ("Propriétaire métier", false),
        [CatalogueModel.TechnicalOwner] = ("Support", false),
        [CatalogueModel.Lifecycle] = ("Cycle de vie", false),
        ["capability.level"] = ("Niveau de capacité", false),
        [StepGrid.NatureProperty] = ("Nature de la capacité", false),
        ["data.master"] = ("Source maîtresse", false),
        ["project.id"] = ("Identifiant de projet", false),
        ["project.status"] = ("Statut du projet", false),
        ["urbanisation.id"] = ("Identifiant d'urbanisation", false),
        ["vendor.name"] = ("Éditeur", false),
        ["wp.type"] = ("Type de lot", false),
        ["run.perimeter"] = ("Périmètre d'exploitation", true),
        ["product.version"] = ("Version du produit", true),
        ["vlan.id"] = ("VLAN", true),
        ["connect.protocol"] = ("Protocole", true),
        ["security.encryption"] = ("Chiffrement", true),
        ["classification.defaultLevel"] = ("Niveau de classification par défaut", true),
        ["pos.fill"] = ("Remplissage (dessin)", true),
        ["pos.niveau"] = ("Niveau (dessin)", true),
        ["pos.order"] = ("Ordre (dessin)", true),
    };

    public static string? LabelOf(string key) => Known.TryGetValue(key, out var k) ? k.Label : null;

    /// <summary>
    /// Valeurs d'Archi en anglais, à l'affichage seulement (N10) : la valeur stockée ne change pas (la règle « SaaS → chez
    /// l'éditeur » du DICT la lit). Une valeur inconnue reste telle quelle.
    /// </summary>
    private static readonly Dictionary<string, Dictionary<string, string>> Values = new()
    {
        ["asset.origin"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["PurchasedSoftware"] = "Progiciel acheté", ["SaaS"] = "SaaS, chez l'éditeur", ["DevelopedInHouse"] = "Développé en interne",
        },
        [CatalogueModel.Lifecycle] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Active"] = "En service", ["Plan"] = "Prévue", ["Planned"] = "Prévue", ["PhaseOut"] = "En retrait",
            ["Retired"] = "Retirée", ["EndOfLife"] = "Retirée",
        },
    };

    public static string? ValueLabel(string key, string? value) =>
        value is null ? null : Values.TryGetValue(key, out var map) && map.TryGetValue(value.Trim(), out var label) ? label : value;

    /// <summary>
    /// Même information venue de deux sources (N10) : la clé d'Archi, puis celle du classeur d'urbanisation. Valeurs égales :
    /// une seule ligne, au libellé d'Archi ; différentes : deux lignes, chacune avec sa source (un écart est une information).
    /// </summary>
    public static readonly IReadOnlyList<(string Archi, string Classeur)> Equivalents = new[]
    {
        ("urbanisation.id", "urba:ID"),
    };

    /// <summary>
    /// Applique <see cref="Equivalents"/> à la liste des propriétés d'une fiche : valeurs égales → la ligne du classeur
    /// disparaît ; valeurs différentes → chaque ligne prend sa source, « (Archi) » et « (classeur) ».
    /// </summary>
    public static List<T> MergeSources<T>(List<T> items, Func<T, string> key, Func<T, string?> value, Func<T, string, T> relabel)
    {
        foreach (var (archi, classeur) in Equivalents)
        {
            var a = items.FindIndex(x => key(x) == archi);
            var c = items.FindIndex(x => key(x) == classeur);
            if (a < 0 || c < 0) continue;
            var label = LabelOf(archi) ?? archi;
            if (string.Equals(value(items[a])?.Trim(), value(items[c])?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                items[a] = relabel(items[a], label);
                items.RemoveAt(c);
            }
            else
            {
                items[a] = relabel(items[a], label + " (Archi)");
                items[c] = relabel(items[c], label + " (classeur)");
            }
        }
        return items;
    }
    public static bool IsTechnical(string key) => Known.TryGetValue(key, out var k) && k.Technical;
}
