namespace AeTool.Core;

/// <summary>
/// Vocabulaire des relations (R4, recette de rendu du 29/11, sens décidé par Haussman) : plus aucun nom de relation ArchiMate
/// à l'écran ; chaque relation se lit par un verbe, dans les deux sens. Le nom ArchiMate reste en infobulle. Un libellé
/// modifié par un administrateur est son vocabulaire : il n'est jamais renommé.
/// </summary>
public static class RelationVerbs
{
    /// <summary>Clé, libellé et lecture inverse par défaut, puis ceux des versions antérieures (pour la reprise).</summary>
    public sealed record Default(string Key, string Label, string Reverse, string OldLabel, string OldReverse);

    public static readonly IReadOnlyList<Default> Defaults = new[]
    {
        new Default("composition", "Se compose de", "Fait partie de", "Composition", "Fait partie de"),
        new Default("agregation", "Regroupe", "Est regroupé dans", "Agrégation", "Est regroupé dans"),
        new Default("affectation", "Est affecté à", "Est assuré par", "Affectation", "Reçoit l'affectation de"),
        new Default("realisation", "Réalise", "Est réalisé par", "Réalisation", "Est réalisé par"),
        new Default("service", "Sert", "Est servi par", "Sert", "Est servi par"),
        new Default("acces", AccessLabel, AccessReverse, "Accès", "Est accédé par"),
        new Default("influence", "Influence", "Est influencé par", "Influence", "Est influencé par"),
        new Default("declenchement", "Déclenche", "Est déclenché par", "Déclenche", "Est déclenché par"),
        new Default("flux", "Envoie à", "Reçoit de", "Flux", "Reçoit un flux de"),
        new Default("specialisation", "Est une sorte de", "A pour sorte", "Spécialisation", "Est spécialisé par"),
        new Default("association", "Est associé à", "Est associé à", "Association", "Est associé à"),
    };

    /// <summary>Libellés génériques de l'accès : précisés à l'affichage par le sens de chaque relation.</summary>
    public const string AccessLabel = "Lit ou écrit", AccessReverse = "Est lu ou écrit par";

    /// <summary>
    /// Reprise : un libellé (ou une lecture inverse) resté à sa valeur par défaut d'avant prend la nouvelle ; un libellé
    /// modifié localement n'est pas touché. Rend le nombre de libellés renommés.
    /// </summary>
    public static int RenameDefaults(Metamodel m)
    {
        var renamed = 0;
        foreach (var d in Defaults)
        {
            if (m.RelType(d.Key) is not { } t) continue;
            if (t.Label == d.OldLabel && t.Label != d.Label) { t.Label = d.Label; renamed++; }
            if (t.ReverseLabel == d.OldReverse && t.ReverseLabel != d.Reverse) { t.ReverseLabel = d.Reverse; renamed++; }
        }
        // Type de repli des relations sans règle (Transcoding), créé avec « Association » comme libellé : lui seul, jamais
        // un autre type qu'un administrateur aurait appelé ainsi (revue ET-13 de Colbert).
        if (m.RelType(m.Transcoding.UnmappedRelationTypeKey) is { Label: "Association", ReverseLabel: "Est associé à" } fallback)
        {
            fallback.Label = "Est associé à";
            renamed++;
        }
        return renamed;
    }

    /// <summary>Verbe au fil d'une phrase (« DICT Express se compose de ATLAS SIG ») : sa première lettre en minuscule.</summary>
    public static string Phrase(string verb) => verb.Length == 0 ? verb : char.ToLowerInvariant(verb[0]) + verb[1..];

    /// <summary>
    /// Verbe d'une relation lue depuis l'un de ses bouts. Accès au libellé par défaut : le sens de la relation le précise
    /// (« Lit », « Écrit », « Lit et écrit » ; « Est lu par »…). Sans lecture inverse, le libellé suivi de « (entrante) ».
    /// </summary>
    public static string Verb(RelationshipType? type, string typeKey, string? accessType, bool outgoing)
    {
        if (type is null) return typeKey;
        if (outgoing && type.Label == AccessLabel || !outgoing && type.ReverseLabel == AccessReverse)
        {
            var (o, i) = accessType switch
            {
                "Read" => ("Lit", "Est lu par"),
                "Write" => ("Écrit", "Est écrit par"),
                "ReadWrite" => ("Lit et écrit", "Est lu et écrit par"),
                _ => (AccessLabel, AccessReverse),
            };
            return outgoing ? o : i;
        }
        if (outgoing) return type.Label;
        return string.IsNullOrWhiteSpace(type.ReverseLabel) ? $"{type.Label} (entrante)" : type.ReverseLabel!;
    }
}
