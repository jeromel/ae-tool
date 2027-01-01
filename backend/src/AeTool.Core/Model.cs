using System.Text.Json;
using System.Text.Json.Serialization;

namespace AeTool.Core;

// Modèle du référentiel. Principe : le référentiel est un graphe (objets + relations) ;
// les dossiers classent, les diagrammes projettent. Rien ici ne dépend du web, du stockage ou d'Archi.

/// <summary>Valeur d'une propriété, rattachée à sa définition par la clé (le nom) de celle-ci.</summary>
public sealed class PropertyValue
{
    public string Key { get; set; } = "";
    public string? Value { get; set; }

    public PropertyValue Copy() => (PropertyValue)MemberwiseClone();
}

/// <summary>Apparence d'un élément : portée par le type, redéfinissable pour un objet précis.</summary>
public sealed class Visual
{
    public string? Shape { get; set; }      // rectangle | arrondi | ellipse | hexagone
    public string? Fill { get; set; }       // #rrggbb
    public string? Stroke { get; set; }
    public string? TextColor { get; set; }
    public string? Icon { get; set; }       // clé du pictogramme (application, acteur, noeud…) ; vide = celui du type
    /// <summary>Gabarit du rendu soigné : carte | rond | zone. Vide = gabarit par défaut du type.</summary>
    public string? Template { get; set; }

    internal Visual Copy() => (Visual)MemberwiseClone();
}

public sealed class ArchObject
{
    public string Id { get; set; } = "";
    public string TypeKey { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Documentation { get; set; }
    public List<PropertyValue> Properties { get; set; } = new();
    public Visual? VisualOverride { get; set; }
    public string Source { get; set; } = "saisie";            // archi | urba | saisie
    public string ValidationStatus { get; set; } = "Brouillon"; // Brouillon | Proposé | Validé
    public string? Owner { get; set; }
    public bool Archived { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    /// <summary>
    /// « Revu le » (032 §2 point 3) : une date à part, que l'import ne touche pas. Elle ne bouge que sur une modification
    /// faite à la main ou sur « Marquer revu ». Vide au départ.
    /// </summary>
    public DateTime? ReviewedAt { get; set; }
    /// <summary>
    /// Première entrée dans le référentiel (review-029, correctif 0.19.1) : posée une fois, gardée d'un import à l'autre par
    /// l'identifiant. Sans « Revu le », c'est d'elle que se comptent les 12 mois de « pas revues ».
    /// </summary>
    public DateTime? EnteredAt { get; set; }

    /// <summary>Pose la date d'entrée des objets qui n'en ont pas encore ; sans effet sur les autres.</summary>
    public static void StampEntries(Repository repo, DateTime now)
    {
        foreach (var o in repo.Objects.Values) o.EnteredAt ??= now;
    }

    /// <summary>Concept ArchiMate d'origine quand l'objet vient d'un import Archi ; sert à le réexporter à l'identique.</summary>
    public string? ArchimateType { get; set; }
    /// <summary>D'où vient le type (ADR 017, point 8) : null = la matrice (règle), sinon <see cref="TypeOrigins"/>.</summary>
    public string? TypeOrigin { get; set; }
    /// <summary>Identifiant de l'objet dans chaque source externe rapprochée : clé de la source → identifiant chez elle.</summary>
    public Dictionary<string, string> ExternalRefs { get; set; } = new();

    // Circuit de validation (Brouillon → Proposé → Validé) : qui a proposé, qui a validé, et le commentaire d'un refus.
    public string? ProposedBy { get; set; }
    public DateTime? ProposedAt { get; set; }
    public string? ValidatedBy { get; set; }
    public DateTime? ValidatedAt { get; set; }
    public string? ValidationComment { get; set; }

    public string? Get(string key) => Properties.FirstOrDefault(p => p.Key == key)?.Value;

    public void Set(string key, string? value)
    {
        var existing = Properties.FirstOrDefault(p => p.Key == key);
        if (existing is null) Properties.Add(new PropertyValue { Key = key, Value = value });
        else existing.Value = value;
    }

    public ArchObject Copy()
    {
        var copy = (ArchObject)MemberwiseClone();
        copy.Properties = Properties.Select(p => p.Copy()).ToList();
        copy.VisualOverride = VisualOverride?.Copy();
        copy.ExternalRefs = new(ExternalRefs, ExternalRefs.Comparer);
        return copy;
    }
}

public sealed class Relationship
{
    public string Id { get; set; } = "";
    public string TypeKey { get; set; } = "";
    /// <summary>Identifiant d'un objet ou, comme ArchiMate l'autorise, d'une autre relation.</summary>
    public string SourceId { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string? Name { get; set; }
    public string? Documentation { get; set; }
    public List<PropertyValue> Properties { get; set; } = new();
    public string? AccessType { get; set; }
    public bool? IsDirected { get; set; }
    public string? Modifier { get; set; }
    public string Source { get; set; } = "saisie";
    public bool Archived { get; set; }
    /// <summary>Type de relation ArchiMate d'origine quand la relation vient d'un import Archi.</summary>
    public string? ArchimateType { get; set; }
    /// <summary>D'où vient le type, comme pour un objet : null = la matrice.</summary>
    public string? TypeOrigin { get; set; }

    public Relationship Copy()
    {
        var copy = (Relationship)MemberwiseClone();
        copy.Properties = Properties.Select(p => p.Copy()).ToList();
        return copy;
    }
}

/// <summary>
/// Origine d'un type (ADR 017, point 8). La règle (valeur absente, ancien JSON compris) se recalcule quand on réapplique
/// la matrice ; un type fixé par un marqueur Archi ou par une saisie dans l'outil n'est jamais défait par elle.
/// </summary>
public static class TypeOrigins
{
    public const string Rule = "regle";
    public const string Marker = "marqueur";
    public const string Manual = "saisie";
    public static bool IsFixed(string? origin) => origin is Marker or Manual;
    /// <summary>La règle s'écrit null : un objet d'avant ce champ et un objet classé par la matrice se lisent pareil.</summary>
    public static string? Stored(string? origin) => IsFixed(origin) ? origin : null;
}

/// <summary>Dossier de classement. Ce n'est pas une relation d'architecture.</summary>
public sealed class Folder
{
    public string Label { get; set; } = "";
    public string? Documentation { get; set; }
    public List<Folder> Children { get; set; } = new();
    /// <summary>Identifiants d'objets, de relations ou de diagrammes rangés dans ce dossier.</summary>
    public List<string> Entries { get; set; } = new();
    /// <summary>Origine du dossier quand il ne vient pas d'Archi (« drawio ») : un import Archi le garde tel quel.</summary>
    public string? Source { get; set; }
}

public sealed class Rgba
{
    public int R { get; set; }
    public int G { get; set; }
    public int B { get; set; }
    public int? A { get; set; }
    [JsonIgnore] public string Hex => $"#{R:x2}{G:x2}{B:x2}";
}

public sealed class FontSpec
{
    public string? Name { get; set; }
    public string? Size { get; set; }
    public string? Style { get; set; }
    public Rgba? Color { get; set; }
}

public sealed class DiagramStyle
{
    public Rgba? Fill { get; set; }
    public Rgba? Line { get; set; }
    public string? LineWidth { get; set; }
    public FontSpec? Font { get; set; }
}

/// <summary>Occurrence graphique : un même objet peut en avoir plusieurs, il n'est jamais dupliqué.</summary>
public sealed class DiagramNode
{
    /// <summary>Forme d’un élément dans le dessin source (« ellipse », « losange », « arrondi ») : un dessin draw.io garde ses formes.</summary>
    public string? Shape { get; set; }
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "Element"; // Element | Label | Container
    public string? ElementId { get; set; }
    public string? Label { get; set; }
    public string? ViewRefId { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    public DiagramStyle? Style { get; set; }
    public List<DiagramNode> Children { get; set; } = new();
}

public sealed class Point
{
    public int X { get; set; }
    public int Y { get; set; }
}

public sealed class DiagramConnection
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "Relationship";
    public string? RelationshipId { get; set; }
    public string SourceNodeId { get; set; } = "";
    public string TargetNodeId { get; set; } = "";
    public DiagramStyle? Style { get; set; }
    public List<Point> Bendpoints { get; set; } = new();
    /// <summary>Texte d'un trait de dessin qui ne porte pas de relation (lien draw.io non rapproché).</summary>
    public string? Label { get; set; }
    /// <summary>Trait de dessin : extrémité (« fleche » ou « aucune »), tirets, tracé à angles droits.</summary>
    public string? Head { get; set; }
    public bool Dashed { get; set; }
    public bool Orthogonal { get; set; }
}

/// <summary>Position et taille d'un nœud, en coordonnées de vue.</summary>
public sealed record Box(int X, int Y, int W, int H);

public sealed class Diagram
{
    /// <summary>Source d'une vue dessinée dans l'outil : son contenu s'y modifie.</summary>
    public const string DrawnHere = "saisie";

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Documentation { get; set; }
    public string? Viewpoint { get; set; }
    public List<PropertyValue> Properties { get; set; } = new();
    public List<DiagramNode> Nodes { get; set; } = new();
    public List<DiagramConnection> Connections { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? DrawioLinks { get; set; }
    public string Source { get; set; } = "saisie";
    public bool Archived { get; set; }
    /// <summary>
    /// Disposition retouchée dans l'outil : position et taille de nœuds, par identifiant. Elle se superpose à la géométrie
    /// venue d'Archi ou de draw.io et survit à leurs réimports ; l'effacer rend la disposition d'origine.
    /// </summary>
    public Dictionary<string, Box>? Layout { get; set; }
    public string? LayoutBy { get; set; }
    public DateTime? LayoutAt { get; set; }

    public IEnumerable<DiagramNode> AllNodes() => Flatten(Nodes);

    /// <summary>Position et taille affichées d'un nœud : la disposition retouchée si elle existe, sinon l'origine.</summary>
    public Box Placed(DiagramNode n) => Layout is not null && Layout.TryGetValue(n.Id, out var b) ? b : new Box(n.X, n.Y, n.W, n.H);

    /// <summary>Un nœud déplacé rend caducs les points de passage des liens qui y aboutissent.</summary>
    public bool Moved(string nodeId) => Layout?.ContainsKey(nodeId) == true;

    /// <summary>Reprend la disposition retouchée d'une version précédente de la vue, pour les nœuds qui existent encore.</summary>
    public void KeepLayoutFrom(Diagram? previous)
    {
        if (previous?.Layout is null) return;
        var ids = AllNodes().Select(n => n.Id).ToHashSet();
        var kept = previous.Layout.Where(kv => ids.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        if (kept.Count == 0) return;
        Layout = kept; LayoutBy = previous.LayoutBy; LayoutAt = previous.LayoutAt;
    }

    private static IEnumerable<DiagramNode> Flatten(IEnumerable<DiagramNode> nodes)
    {
        foreach (var n in nodes)
        {
            yield return n;
            foreach (var c in Flatten(n.Children)) yield return c;
        }
    }

    public Diagram Copy() => JsonSerializer.Deserialize<Diagram>(JsonSerializer.SerializeToUtf8Bytes(this))!;
}

/// <summary>Partie d'une vue modifiée par un scénario. Les formes et traits absents restent inchangés.</summary>
public sealed class PlannedView
{
    public string? Name { get; set; }
    public string? Documentation { get; set; }
    public bool DocumentationSet { get; set; }
    public List<DiagramNode> Nodes { get; set; } = new();
    public List<DiagramConnection> Connections { get; set; } = new();
    public List<string> RemovedNodeIds { get; set; } = new();
    public List<string> RemovedConnectionIds { get; set; } = new();
    public Dictionary<string, Box> Layout { get; set; } = new();

    internal PlannedView Copy() => JsonSerializer.Deserialize<PlannedView>(JsonSerializer.SerializeToUtf8Bytes(this))!;

    public void ApplyTo(Diagram diagram)
    {
        foreach (var id in RemovedConnectionIds) diagram.Connections.RemoveAll(x => x.Id == id);
        foreach (var id in RemovedNodeIds) { RemoveNode(diagram.Nodes, id); diagram.Layout?.Remove(id); }
        foreach (var node in Nodes) UpsertNode(diagram.Nodes, node);
        foreach (var link in Connections)
        {
            diagram.Connections.RemoveAll(x => x.Id == link.Id);
            diagram.Connections.Add(link);
        }
        if (Name is not null) diagram.Name = Name;
        if (DocumentationSet) diagram.Documentation = Documentation;
        if (Layout.Count > 0)
        {
            diagram.Layout ??= new();
            foreach (var (id, box) in Layout) diagram.Layout[id] = box;
        }
    }

    private static bool RemoveNode(List<DiagramNode> nodes, string id)
    {
        var removed = nodes.RemoveAll(n => n.Id == id) > 0;
        foreach (var n in nodes) removed |= RemoveNode(n.Children, id);
        return removed;
    }

    private static bool UpsertNode(List<DiagramNode> nodes, DiagramNode value)
    {
        var index = nodes.FindIndex(n => n.Id == value.Id);
        if (index >= 0) { nodes[index] = value; return true; }
        foreach (var n in nodes) if (UpsertNode(n.Children, value)) return true;
        nodes.Add(value);
        return true;
    }
}

/// <summary>Impact d'un projet sur un objet. Entité dédiée, exportable en association ArchiMate.</summary>
public sealed class ProjectImpact
{
    public string ProjectId { get; set; } = "";
    public string ObjectId { get; set; } = "";
    /// <summary>À qualifier | Création | Évolution | Remplacement | Retrait.</summary>
    public string Nature { get; set; } = ImpactNature.ToQualify;
    /// <summary>« vue » si déduit d'un diagramme du dossier projet, « saisie » sinon.</summary>
    public string Origin { get; set; } = "saisie";
    public List<string> DiagramIds { get; set; } = new();
    public string? Comment { get; set; }
}

public static class ImpactNature
{
    public const string ToQualify = "À qualifier";
    public static readonly string[] All = { ToQualify, "Création", "Évolution", "Remplacement", "Retrait", "Hors périmètre" };
}

/// <summary>Modification d'un champ : valeur avant et valeur après (exigence EF-52).</summary>
public sealed record FieldChange(string Field, string? Before, string? After);

public sealed class JournalEntry
{
    public DateTime At { get; set; }
    public string User { get; set; } = "";
    public string Action { get; set; } = "";
    public string? TargetId { get; set; }
    /// <summary>Nature de la cible : objet, relation, impact, notation, métamodèle, import…</summary>
    public string? TargetKind { get; set; }
    public string? Detail { get; set; }
    /// <summary>Champs modifiés, avec leur valeur avant et après. Vide pour une action sans modification de champ.</summary>
    public List<FieldChange>? Changes { get; set; }
}

/// <summary>Tout l'état de l'outil. Sérialisable en un seul fichier JSON (réversibilité, exigence ED-01).</summary>
public sealed class Repository : IDecisionBook
{
    ArchDecision? IDecisionBook.ById(string id) => Decisions.GetValueOrDefault(id);
    ArchDecision? IDecisionBook.ByToken(string token) => Decisions.Values.FirstOrDefault(d => d.CreationToken == token);
    bool IDecisionBook.HasObject(string id) => Objects.ContainsKey(id);
    string? IDecisionBook.OpinionProject(string id, bool requireCurrent) =>
        Opinions.GetValueOrDefault(id)?.ProjectForCitation(requireCurrent);
    void IDecisionBook.AddDecision(ArchDecision decision) => Decisions.Add(decision.Id, decision);
    void IDecisionBook.RecordAction(string id, string action, string user, DateTime at) =>
        Journal.Add(new JournalEntry { At = at, User = user, Action = "Décision " + action, TargetKind = DecisionRegister.Kind, TargetId = id });


    public const int CurrentSchemaVersion = 18;

    /// <summary>Version du format de stockage. Un fichier sans cette propriété est en version 1 (voir <see cref="RepositoryUpgrader"/>).</summary>
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string ModelId { get; set; } = "";
    public string ModelName { get; set; } = "Référentiel";
    public string Language { get; set; } = "fr";
    public string? SchemaLocation { get; set; }
    public Metamodel Metamodel { get; set; } = Metamodel.Default();
    public Dictionary<string, ArchObject> Objects { get; set; } = new();
    public Dictionary<string, Relationship> Relationships { get; set; } = new();
    public Dictionary<string, Diagram> Diagrams { get; set; } = new();
    public List<Folder> Folders { get; set; } = new();
    public List<ProjectImpact> Impacts { get; set; } = new();
    public Dictionary<string, Assessment> Assessments { get; set; } = new();
    public List<JournalEntry> Journal { get; set; } = new();
    /// <summary>Scénarios et étapes de transition des projets.</summary>
    public Dictionary<string, Scenario> Scenarios { get; set; } = new();
    /// <summary>046 : empreintes des retours de terrain déjà utilisés, conservées après suppression d'un brouillon.</summary>
    public Dictionary<string, FieldReturnProvenance> FieldReturnReceipts { get; set; } = new();
    /// <summary>Attributs métier des objets de données (catalogue) : identifiant de l'objet de données → attributs.</summary>
    public Dictionary<string, List<DataAttribute>> DataAttributes { get; set; } = new();
    /// <summary>Listes de valeurs de référence du catalogue (onglet « Listes ») : nom de liste → valeurs.</summary>
    public Dictionary<string, List<string>> CatalogueLists { get; set; } = new();
    /// <summary>
    /// Registre des décisions d'architecture (033, schéma 13). Jamais recopié par la projection d'une vue : on ne l'ajoute pas
    /// à ce que recopie `ReadScope.Project` sans une décision qui définisse sa valeur réduite (033 §1, règle durable).
    /// </summary>
    public Dictionary<string, ArchDecision> Decisions { get; set; } = new();
    public Dictionary<string, ArchitectureOpinion> Opinions { get; set; } = new();
    /// <summary>Règle par objet représentant un groupe. Les membres sont recalculés à la lecture.</summary>
    public Dictionary<string, GroupRule> DynamicGroups { get; set; } = new();
    /// <summary>Observations CMDB par objet et champ, hors projections et exports de dessins.</summary>
    public Dictionary<string, Dictionary<string, FieldOrigin>> FieldOrigins { get; set; } = new();
    /// <summary>
    /// Vrai si le fichier vient d'une version plus récente de l'outil (033 §7) : il s'ouvre en lecture seule, pour qu'un
    /// exe plus ancien n'efface pas ce qu'il ne connaît pas à sa première écriture.
    /// </summary>
    [JsonIgnore] public bool ReadOnly => SchemaVersion > CurrentSchemaVersion;
    /// <summary>Dernier comptage des postes de travail lus dans la CMDB, par profil de poste.</summary>
    public WorkstationCensus? Workstations { get; set; }

    /// <summary>Référentiel projeté seulement : ce qui a changé à l'étape lue (identifiant → ajouté, modifié, retiré).</summary>
    [JsonIgnore] public Dictionary<string, string>? Projection { get; set; }
    /// <summary>
    /// Posé par la seule projection d'une vue sans l'infrastructure (Colbert, contrôle d'EV-22) : c'est lui, et non la présence
    /// d'une valeur réduite dans les propriétés, qui dit qu'une valeur réduite doit être lue plutôt que calculée.
    /// </summary>
    [JsonIgnore] public bool Reduced { get; set; }
    /// <summary>Référentiel projeté seulement : objet remplacé → remplaçant. Les vues dessinent le remplaçant à la place.</summary>
    [JsonIgnore] public Dictionary<string, string>? Replacements { get; set; }
    /// <summary>Périmètre « métier » : ce que la projection a retiré (vues et objets touchés). Nul hors de ce périmètre.</summary>
    [JsonIgnore] public ScopeTrim? Scope { get; set; }

    /// <summary>Remplaçant final d'un objet dans un état projeté (en suivant les remplacements successifs), sinon l'objet lui-même.</summary>
    public string ReplacedBy(string id)
    {
        for (var i = 0; i < 20 && Replacements is not null && Replacements.TryGetValue(id, out var next); i++) id = next;
        return id;
    }

    [JsonIgnore] public IEnumerable<ArchObject> ActiveObjects => Objects.Values.Where(o => !o.Archived);
    [JsonIgnore] public IEnumerable<Relationship> ActiveRelationships => Relationships.Values.Where(r => !r.Archived);
    [JsonIgnore] public IEnumerable<Diagram> ActiveDiagrams => Diagrams.Values.Where(d => !d.Archived);

    /// <summary>Entrée de journal sans champ modifié (import, métamodèle…). La nature de la cible se déduit de l'action.</summary>
    public void Log(string user, string action, string? targetId = null, string? detail = null) =>
        Journal.Add(new JournalEntry { At = DateTime.UtcNow, User = user, Action = action, TargetId = targetId, TargetKind = JournalKinds.Infer(action), Detail = detail });

    /// <summary>Entrée de journal portant les champs modifiés avec leur valeur avant et après (EF-52). Le journal n'est jamais tronqué.</summary>
    public void Log(string user, string action, string kind, string? targetId, IReadOnlyList<FieldChange>? changes, string? detail = null) =>
        Journal.Add(new JournalEntry
        {
            At = DateTime.UtcNow, User = user, Action = action, TargetKind = kind, TargetId = targetId, Detail = detail,
            Changes = changes is { Count: > 0 } ? changes.ToList() : null,
        });
}

/// <summary>Natures de cible du journal.</summary>
public static class JournalKinds
{
    public const string Object = "objet";
    public const string Relationship = "relation";
    public const string Impact = "impact";
    public const string Assessment = "notation";
    public const string Metamodel = "métamodèle";
    public const string Import = "import";
    public const string Account = "compte";
    /// <summary>033 §4 point 5 : une ligne par action sur une décision, sans aucun texte libre.</summary>
    public const string Decision = DecisionRegister.Kind;

    public static readonly string[] All = { Object, Relationship, Impact, Assessment, Metamodel, Import, Account, Decision };

    /// <summary>Nature déduite du libellé d'une action écrite sans nature explicite (métamodèle, imports, rapprochements).</summary>
    public static string? Infer(string action) =>
        action.StartsWith("Métamodèle", StringComparison.Ordinal) ? Metamodel
        : action.StartsWith("Import", StringComparison.Ordinal) || action.StartsWith("Rapprochement", StringComparison.Ordinal) ? Import
        : null;
}
