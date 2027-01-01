namespace AeTool.Core;

// Le métamodèle est une donnée propre à l'outil : couches, types, rôles, relations, propriétés typées, visuels,
// grille de notation et matrice de transcodification vers ArchiMate. ArchiMate n'est qu'un format d'échange.

public sealed class Layer
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public int Order { get; set; }
}

public sealed class ObjectType
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Description { get; set; }
    public string LayerKey { get; set; } = "autre";
    /// <summary>Rôles fonctionnels portés par le type (voir <see cref="Core.Roles"/>). Vide = aucun effet fonctionnel.</summary>
    public List<string> Roles { get; set; } = new();
    public Visual Visual { get; set; } = new();
    public ObjectType ArchivedCopy()
    {
        var copy = (ObjectType)MemberwiseClone();
        copy.Archived = true;
        return copy;
    }

    public bool Archived { get; set; }
}

public sealed class RelationshipType
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>Sens de lecture inverse (« Est servi par »). Il n'existe pas de type de relation inversé.</summary>
    public string? ReverseLabel { get; set; }
    public string? Description { get; set; }
    public List<string> Roles { get; set; } = new();
    /// <summary>Trait du rendu fidèle à Archi : plein | tirets | pointillés.</summary>
    public string LineStyle { get; set; } = "plein";
    /// <summary>Rendu soigné : trait (plein | tirets | pointillés) et tête. Vide = valeur de repli.</summary>
    public string? SoftLine { get; set; }
    /// <summary>fleche | ouverte | triangle | losange | losange-creux | point | aucune.</summary>
    public string? Head { get; set; }
    /// <summary>Couples « TypeSource&gt;TypeCible » autorisés. Vide = aucun contrôle.</summary>
    public List<string> AllowedPairs { get; set; } = new();
    public RelationshipType ArchivedCopy()
    {
        var copy = (RelationshipType)MemberwiseClone();
        copy.Archived = true;
        return copy;
    }

    public bool Archived { get; set; }
}

/// <summary>Types de données d'une propriété.</summary>
public static class PropertyTypes
{
    public const string Text = "texte";
    public const string Number = "nombre";
    public const string Date = "date";
    public const string Boolean = "booleen";
    public const string List = "liste";
    /// <summary>Liens vers des documents, une ligne par lien (décision 032 §1, DocumentLinks).</summary>
    public const string Link = "lien";

    public static readonly IReadOnlyList<(string Key, string Label)> All = new[]
    {
        (Text, "Texte"), (Number, "Nombre"), (Date, "Date (AAAA-MM-JJ)"), (Boolean, "Oui / non"), (List, "Liste de valeurs"),
        (Link, "Liens vers des documents"),
    };

    public static bool IsKnown(string key) => All.Any(t => t.Key == key);
}

public sealed class PropertyDefinition
{
    public string Key { get; set; } = "";
    public string? Label { get; set; }
    public string? Description { get; set; }
    /// <summary>texte | nombre | date | booleen | liste. L'ancienne valeur « string » se lit comme texte.</summary>
    public string DataType { get; set; } = PropertyTypes.Text;
    /// <summary>Valeurs permises quand le type de donnée est « liste ».</summary>
    public List<string> AllowedValues { get; set; } = new();
    /// <summary>Clés des types d'objets concernés ; vide = tous.</summary>
    public List<string> AppliesTo { get; set; } = new();
    public bool Required { get; set; }
    public string Source { get; set; } = "saisie";
    /// <summary>Proposée comme calque sur les vues : sa valeur s'affiche en pastille sur les cartes et peut les colorer.</summary>
    public bool Displayable { get; set; }
    /// <summary>Nom de la propriété dans Archi ; vide = identique à la clé.</summary>
    public string? ArchiName { get; set; }

    public string ArchiPropertyName => string.IsNullOrEmpty(ArchiName) ? Key : ArchiName;

    /// <summary>
    /// Décision 024 : marque « infrastructure ». true : la valeur est retirée au périmètre « métier » ; false : classée
    /// visible au « métier » (seule valeur qui passe au jeu « métier » publié, 027 §1 point 4) ; null : jamais classée.
    /// </summary>
    public bool? Infrastructure { get; set; }

    /// <summary>
    /// Marquées par défaut (024 point 3) : sans marque posée, ces clés valent « infrastructure ». Sauf `asset.code`, qui est
    /// aussi le code catalogue des applications et des données (`CatalogueModel.Code`) : marqué, il vidait les contrôles du
    /// catalogue au « métier » (à ratifier par Colbert).
    /// </summary>
    public static readonly IReadOnlySet<string> DefaultInfrastructure =
        new HashSet<string> { ShippedProperties.FlowPort, ShippedProperties.ListeningPorts, "vlan.id", "asset.subtype", "product.version", "run.perimeter", "adresse-ip" };

    /// <summary>Marque effective : celle posée à la main, sinon le défaut de la 024. Un référentiel ancien l'a sans migration.</summary>
    public bool? EffectiveInfrastructure => Infrastructure ?? (DefaultInfrastructure.Contains(Key) ? true : null);
    public bool AppliesToType(string typeKey) => AppliesTo.Count == 0 || AppliesTo.Contains(typeKey);
}

/// <summary>
/// Styles de repli du rendu soigné des vues, appliqués quand le métamodèle ne précise rien (type créé à la main).
/// Les têtes reprennent la notation ArchiMate pour que les lecteurs d'Archi s'y retrouvent.
/// </summary>
public static class DrawingDefaults
{
    public static readonly string[] Heads = { "fleche", "ouverte", "triangle", "losange", "losange-creux", "point", "aucune" };
    public static readonly string[] Templates = { "carte", "rond", "zone" };
    public static readonly string[] Lines = { "plein", "tirets", "pointillés" };
    public static readonly string[] Shapes = { "rectangle", "arrondi", "ellipse", "hexagone" };

    public const string FallbackTemplate = "carte";
    public const string FallbackGlyph = "defaut";
    public const string FallbackLine = "plein";
    public const string FallbackHead = "aucune";
}

public sealed class MetamodelSettings
{
    /// <summary>Nom du dossier dont les sous-dossiers portent le nom des projets.</summary>
    public string ProjectFolderLabel { get; set; } = "Projets";
    /// <summary>Propriétés d'une relation de flux affichées sur sa pastille : protocole et chiffrement.</summary>
    public string FlowPortKey { get; set; } = ShippedProperties.FlowPort;
    public string FlowProtocolKey { get; set; } = "connect.protocol";
    /// <summary>Clé de la propriété technique saisie sur le récepteur, distincte du protocole de chaque flux.</summary>
    public string ListeningPortsKey { get; set; } = ShippedProperties.ListeningPorts;
    public string FlowEncryptionKey { get; set; } = "security.encryption";
    /// <summary>État des objets qui entrent par un import Archi : le modèle Archi est la référence de l'architecte, donc « Validé » par défaut.</summary>
    public string ArchiImportStatus { get; set; } = Validation.Validated;
}

public sealed class Metamodel
{
    public List<Layer> Layers { get; set; } = new();
    public List<ObjectType> ObjectTypes { get; set; } = new();
    public List<RelationshipType> RelationshipTypes { get; set; } = new();
    public List<PropertyDefinition> PropertyDefinitions { get; set; } = new();
    public MetamodelSettings Settings { get; set; } = new();
    public ScoringGrid Scoring { get; set; } = ScoringGrid.Default();
    public Transcoding Transcoding { get; set; } = new();

    public ObjectType? Type(string key) => ObjectTypes.FirstOrDefault(t => t.Key == key);

    /// <summary>
    /// Concept ArchiMate d'un type : la règle principale sans condition, sinon la première règle du type. Un type au rôle
    /// « application » sans aucune règle vaut un composant applicatif. C'est la seule lecture du concept d'un type : le cœur
    /// (règle « flux de données ») et l'interface (servi par /api/metamodel) la lisent tous deux. Null si rien ne le dit.
    /// </summary>
    public string? ConceptOf(string typeKey)
    {
        var rules = Transcoding.Elements.Where(r => r.TypeKey == typeKey && !string.IsNullOrEmpty(r.ArchimateType)).ToList();
        var rule = rules.FirstOrDefault(r => r.Principal && !r.Conditional) ?? rules.FirstOrDefault();
        if (rule is not null) return rule.ArchimateType;
        return IsA(typeKey, Core.Roles.Application) ? "ApplicationComponent" : null;
    }
    public RelationshipType? RelType(string key) => RelationshipTypes.FirstOrDefault(t => t.Key == key);
    /// <summary>Concept ArchiMate d'un type de relation (règle principale, sinon la première) : l'infobulle du verbe (R4).</summary>
    public string? RelConceptOf(string typeKey)
    {
        var rules = Transcoding.Relations.Where(r => r.TypeKey == typeKey && !string.IsNullOrEmpty(r.ArchimateType)).ToList();
        return (rules.FirstOrDefault(r => r.Principal) ?? rules.FirstOrDefault())?.ArchimateType;
    }
    public PropertyDefinition? Property(string key) => PropertyDefinitions.FirstOrDefault(p => p.Key == key);
    public string LayerOf(string typeKey) => Type(typeKey)?.LayerKey ?? "autre";

    // ---- Rôles ----

    public bool IsA(string typeKey, string role) => Type(typeKey)?.Roles.Contains(role) == true;
    public IEnumerable<ObjectType> TypesWith(string role) => ObjectTypes.Where(t => t.Roles.Contains(role));
    /// <summary>Clés des types portant un rôle : à calculer une fois avant de parcourir beaucoup d'objets.</summary>
    public HashSet<string> TypeKeysWith(string role) => TypesWith(role).Select(t => t.Key).ToHashSet();
    /// <summary>Premier type actif portant le rôle (à défaut, un type archivé).</summary>
    public ObjectType? FirstTypeWith(string role) => TypesWith(role).FirstOrDefault(t => !t.Archived) ?? TypesWith(role).FirstOrDefault();
    public bool CanSetFlowPort(string type) => RelIsA(type, Roles.Flow)
        && Property(Settings.FlowPortKey) is { EffectiveInfrastructure: true, DataType: PropertyTypes.Text };
    public string? DestinationPort(Relationship r) => CanSetFlowPort(r.TypeKey)
        ? r.Properties.FirstOrDefault(p => p.Key == Settings.FlowPortKey)?.Value?.Trim() : null;

    public bool RelIsA(string relTypeKey, string role) => RelType(relTypeKey)?.Roles.Contains(role) == true;
    public HashSet<string> RelTypeKeysWith(string role) => RelationshipTypes.Where(t => t.Roles.Contains(role)).Select(t => t.Key).ToHashSet();

    public PropertyDefinition EnsureProperty(string key, string? label = null, string source = "saisie")
    {
        var def = Property(key);
        if (def is null)
        {
            def = new PropertyDefinition { Key = key, Label = label ?? PropertyLabels.LabelOf(key) ?? key, Source = source };
            PropertyDefinitions.Add(def);
        }
        // Définition venue sans libellé (la clé en tient lieu) : le libellé connu la complète (N9).
        else if (def.Label == key && PropertyLabels.LabelOf(key) is { } known) def.Label = known;
        return def;
    }

    /// <summary>Visuel effectif hors diagramme : celui de l'objet s'il est défini, sinon celui du type.</summary>
    public Visual EffectiveVisual(ArchObject o) => Merge(Type(o.TypeKey)?.Visual ?? new Visual(), o.VisualOverride);

    public static Visual Merge(Visual baseVisual, Visual? over) => over is null ? baseVisual : new Visual
    {
        Shape = over.Shape ?? baseVisual.Shape,
        Fill = over.Fill ?? baseVisual.Fill,
        Stroke = over.Stroke ?? baseVisual.Stroke,
        TextColor = over.TextColor ?? baseVisual.TextColor,
        Icon = over.Icon ?? baseVisual.Icon,
        Template = over.Template ?? baseVisual.Template,
    };

    /// <summary>Vérifie qu'une relation respecte les couples autorisés ; null si elle est conforme.</summary>
    public string? CheckRelationship(string relTypeKey, string sourceTypeKey, string targetTypeKey)
    {
        var rt = RelType(relTypeKey);
        if (rt is null) return $"type de relation inconnu : {relTypeKey}";
        if (rt.AllowedPairs.Count == 0) return null;
        return rt.AllowedPairs.Contains($"{sourceTypeKey}>{targetTypeKey}") ? null
            : $"relation {rt.Label} non autorisée entre {sourceTypeKey} et {targetTypeKey}";
    }

    public static Metamodel Default() => MetamodelDefault.Create();

    /// <summary>
    /// Clé dérivée d'un libellé : minuscules, sans accents, tout ce qui n'est pas alphanumérique devient « - ».
    /// Un suffixe « -2 », « -3 »… est ajouté si la clé existe déjà.
    /// </summary>
    public static string DeriveKey(string label, IEnumerable<string> existing)
    {
        var taken = existing.ToHashSet();
        var key = Text.Slug(label);
        if (key == "") key = "type";
        var candidate = key;
        for (var n = 2; taken.Contains(candidate); n++) candidate = $"{key}-{n}";
        return candidate;
    }
}
