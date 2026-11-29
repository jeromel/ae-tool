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
    public static bool IsTechnical(string key) => Known.TryGetValue(key, out var k) && k.Technical;
}
