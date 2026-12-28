namespace AeTool.Core;

/// <summary>
/// Périmètre de lecture d'un compte (décision 012) : « tout » ou « métier ». Le périmètre « métier » retire l'infrastructure :
/// les objets de la couche « technique » et ceux dont le type porte le rôle « infrastructure », les relations qui y
/// aboutissent, et leurs formes dans les vues. Le filtre est une projection du référentiel, appliquée à la lecture comme
/// l'état projeté d'un scénario : tous les espaces, vues et analyses la reçoivent sans code propre.
/// </summary>
public static class ReadScope
{
    public const string All = "tout";
    public const string Business = "metier";
    public const string TechnicalLayer = "technique";

    public static bool IsKnown(string? scope) => scope is All or Business;

    /// <summary>Vrai si les objets de ce type sont de l'infrastructure.</summary>
    public static bool IsInfrastructureType(Metamodel metamodel, string typeKey) =>
        metamodel.Type(typeKey) is { } t && (t.LayerKey == TechnicalLayer || t.Roles.Contains(Roles.Infrastructure));

    /// <summary>
    /// Référentiel vu au périmètre « métier ». Les objets gardés sont partagés avec la source (lecture seule) ; les
    /// collections et les vues sont des copies filtrées. Les scénarios, le journal et le comptage des postes n'y sont pas :
    /// les routes qui en ont besoin sont fermées à ce périmètre.
    /// </summary>
    public static Repository Project(Repository source) => Project(source, ViewFilter.Business);

    /// <summary>
    /// Les clés de propriété qu'une vue retire, parmi celles données : marquées « infrastructure » (024) sans l'infrastructure,
    /// exclues par le point de vue, libres et non classées si le point de vue les retire. Une seule règle, pour la projection
    /// et pour ce qu'une page écrit elle-même (031b, contrôle de Colbert : P5 et P6).
    /// </summary>
    public static HashSet<string> RemovedKeys(Repository source, ViewFilter filter, IEnumerable<string> keys)
    {
        var marked = (filter.IncludeInfrastructure ? Enumerable.Empty<string>()
                : source.Metamodel.PropertyDefinitions.Where(d => d.EffectiveInfrastructure == true).Select(d => d.Key)
                    .Concat(PropertyDefinition.DefaultInfrastructure.Where(k => source.Metamodel.Property(k) is null)))
            .Concat(filter.RemovedProperties).ToHashSet();
        if (filter.RemoveUnclassified)
        {
            var visible = source.Metamodel.PropertyDefinitions.Where(d => d.Infrastructure == false).Select(d => d.Key).ToHashSet();
            foreach (var key in keys.Distinct().Where(k => PropertyLabels.LabelOf(k) is null && !visible.Contains(k)).ToList())
                marked.Add(key);
        }
        return marked;
    }

    /// <summary>Les propriétés de type lien : dans une vue, leur valeur passe par <see cref="DocumentLinks.ForView"/>.</summary>
    public static HashSet<string> LinkKeys(Metamodel m) => m.PropertyDefinitions.Where(d => d.DataType == PropertyTypes.Link).Select(d => d.Key).ToHashSet();

    /// <summary>
    /// Référentiel vu par une vue (029 §6, point 3) : on garde un objet s'il est d'un type du point de vue, hors
    /// infrastructure si le point de vue l'exclut, et dans le périmètre ; une relation si ses deux extrémités sont gardées ;
    /// on retire les propriétés que le point de vue exclut. Le « métier » de la 012 est le cas <see cref="ViewFilter.Business"/>.
    /// </summary>
    public static Repository Project(Repository source, ViewFilter filter)
    {
        var removedObjects = source.Objects.Values.Where(o =>
                (!filter.IncludeInfrastructure && IsInfrastructureType(source.Metamodel, o.TypeKey))
                || (filter.Types is { } types && !types.Contains(o.TypeKey))
                || (filter.Perimeter is { } perimeter && !perimeter.Contains(o.Id)))
            .Select(o => o.Id).ToHashSet();
        // Un point d'accès (une interface applicative qui porte une adresse) suit son application (023, point 4) : l'adresse se lit sur la fiche de toute application gardée,
        // quels que soient les types ou le périmètre du point de vue.
        foreach (var r in source.Relationships.Values.Where(r => r.TypeKey == "composition" && !removedObjects.Contains(r.SourceId)
                     && source.Objects.TryGetValue(r.TargetId, out var t) && t.TypeKey == AccessPoints.TypeKey && t.Get(AccessPoints.Address) is not null))
            removedObjects.Remove(r.TargetId);
        // Une relation peut viser une autre relation (ArchiMate le permet) : on retire jusqu'à ce que plus rien ne change.
        var removedRelations = new HashSet<string>();
        bool changed;
        do
        {
            changed = false;
            foreach (var r in source.Relationships.Values)
                if (!removedRelations.Contains(r.Id) && (Gone(r.SourceId) || Gone(r.TargetId))) { removedRelations.Add(r.Id); changed = true; }
        } while (changed);
        bool Gone(string id) => removedObjects.Contains(id) || removedRelations.Contains(id);
        // Cadre d'une vue : forme sans objet, regroupement ou lieu ArchiMate, fond de carte. Vidé par le filtre, il disparaît.
        bool IsFrame(string? elementId) => elementId is null || source.Objects.TryGetValue(elementId, out var o)
            && (o.ArchimateType is "Grouping" or "Location" || source.Metamodel.Type(o.TypeKey)?.Roles.Contains(Roles.Backdrop) == true);

        var trim = new ScopeTrim();
        foreach (var r in source.Relationships.Values.Where(r => removedRelations.Contains(r.Id)))
            foreach (var end in new[] { r.SourceId, r.TargetId }.Where(e => !Gone(e))) trim.Objects.Add(end);

        var diagrams = new Dictionary<string, Diagram>();
        foreach (var d in source.Diagrams.Values)
        {
            var kept = Filter(d, Gone, IsFrame, out var lost);
            if (kept is null) continue; // vue entièrement technique : elle ne se liste pas
            if (lost) trim.Diagrams.Add(d.Id);
            diagrams[d.Id] = kept;
        }
        // Une forme qui renvoie vers une vue retirée garde sa place, sans le renvoi.
        foreach (var d in diagrams.Values)
            foreach (var n in d.AllNodes().Where(n => n.ViewRefId is not null && !diagrams.ContainsKey(n.ViewRefId))) n.ViewRefId = null;

        var keep = (string id) => !Gone(id) && (!source.Diagrams.ContainsKey(id) || diagrams.ContainsKey(id));
        // 024 : une valeur de propriété marquée « infrastructure » ne passe pas. L'objet ou la relation qui en porte une est
        // copié sans elle ; la source n'est jamais touchée, les autres restent partagés.
        // Un point de vue qui inclut l'infrastructure (sécurité, exploitation) garde les propriétés marquées (029 §6, point 6).
        var marked = RemovedKeys(source, filter, source.Objects.Values.SelectMany(o => o.Properties).Concat(source.Relationships.Values.SelectMany(r => r.Properties)).Select(p => p.Key));
        // 032 §1 point 4 : dans une vue, un lien ne reste que s'il est web et coché « visible dans les vues exportées » ;
        // un chemin local ou réseau ne sort jamais.
        var links = LinkKeys(source.Metamodel);
        // 025 point 2 bis : sans l'infrastructure, un point d'accès reçoit la valeur réduite « accès à distance » à la place
        // de l'état brut et de la solution, calculée sur la source ; rien s'il est exposé sur internet.
        var reduce = !filter.IncludeInfrastructure;
        bool IsAccessPoint(object item) => reduce && item is ArchObject { TypeKey: AccessPoints.TypeKey } o && o.Properties.Any(p => p.Key == AccessPoints.Exposure);
        // EV-22, 025 §2 et §3 : sans l'infrastructure, une application reçoit son échéance réduite (état, date), calculée sur
        // la source complète puis réduite ; aucun socle ne sort, ni son nom, ni son nombre, ni sa source.
        var applications = source.Metamodel.TypeKeysWith(Roles.Application);
        var deadlines = new Lazy<Dictionary<string, Deadline>>(() => Obsolescence.Of(source, DateOnly.FromDateTime(DateTime.Today)));
        bool IsApplication(object item) => reduce && item is ArchObject a && applications.Contains(a.TypeKey) && !a.Archived;
        T Clean<T>(T item, List<PropertyValue> props) where T : class
        {
            var access = IsAccessPoint(item);
            var application = IsApplication(item);
            if (!access && !application && !props.Any(p => marked.Contains(p.Key) || links.Contains(p.Key) || p.Key is AccessPoints.Distance or Obsolescence.ReducedState or Obsolescence.ReducedDate)) return item;
            var copy = System.Text.Json.JsonSerializer.Deserialize<T>(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(item))!;
            var list = copy switch { ArchObject o => o.Properties, Relationship r => r.Properties, _ => new List<PropertyValue>() };
            list.RemoveAll(p => marked.Contains(p.Key));
            foreach (var p in list.Where(p => links.Contains(p.Key))) p.Value = DocumentLinks.ForView(p.Value);
            list.RemoveAll(p => links.Contains(p.Key) && p.Value is null);
            // Les valeurs réduites ne sont jamais lues dans la source : seule la projection les pose.
            list.RemoveAll(p => p.Key is AccessPoints.Distance or Obsolescence.ReducedState or Obsolescence.ReducedDate);
            if (application && item is ArchObject app && deadlines.Value.TryGetValue(app.Id, out var deadline))
            {
                var r = Obsolescence.Reduce(deadline);
                list.Add(new PropertyValue { Key = Obsolescence.ReducedState, Value = r.State });
                if (r.Date is not null) list.Add(new PropertyValue { Key = Obsolescence.ReducedDate, Value = r.Date });
            }
            if (access && item is ArchObject src && AccessPoints.Reduced(src.Get(AccessPoints.Exposure), src.Get(AccessPoints.PrivateAccess)) is { } reduced)
            {
                list.Add(new PropertyValue { Key = AccessPoints.Distance, Value = reduced });
                // Décision 988234c (review-029) : dans un fichier exporté, une adresse interne ne sort pas ; l'application et
                // l'aperçu la gardent. Le nom proposé peut citer l'hôte : il est remplacé.
                if (filter.ForFile && copy is ArchObject point && src.Get(AccessPoints.Address) is { } address)
                {
                    list.RemoveAll(p => p.Key is AccessPoints.Address or AccessPoints.Protocol or AccessPoints.For);
                    point.Name = point.Name.Replace(AccessPoints.HostOf(address), "adresse interne", StringComparison.OrdinalIgnoreCase);
                }
            }
            return copy;
        }
        return new Repository
        {
            Reduced = !filter.IncludeInfrastructure,
            SchemaVersion = source.SchemaVersion, ModelId = source.ModelId, ModelName = source.ModelName, Language = source.Language,
            SchemaLocation = source.SchemaLocation, Metamodel = reduce ? WithoutSiteVocabulary(source.Metamodel) : source.Metamodel,
            Objects = source.Objects.Where(kv => !removedObjects.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => Clean(kv.Value, kv.Value.Properties)),
            Relationships = source.Relationships.Where(kv => !removedRelations.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => Clean(kv.Value, kv.Value.Properties)),
            Diagrams = diagrams,
            Folders = source.Folders.Select(f => Filter(f, keep)).ToList(),
            Impacts = source.Impacts.Where(i => keep(i.ObjectId) && keep(i.ProjectId))
                .Select(i => new ProjectImpact { ProjectId = i.ProjectId, ObjectId = i.ObjectId, Nature = i.Nature, Origin = i.Origin,
                    DiagramIds = i.DiagramIds.Where(keep).ToList(), Comment = i.Comment }).ToList(),
            Assessments = source.Assessments.Where(kv => keep(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value),
            DataAttributes = source.DataAttributes.Where(kv => keep(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value),
            CatalogueLists = source.CatalogueLists,
            Projection = source.Projection?.Where(kv => keep(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value),
            Replacements = source.Replacements?.Where(kv => keep(kv.Key) && keep(kv.Value)).ToDictionary(kv => kv.Key, kv => kv.Value),
            Scope = trim,
        };
    }

    /// <summary>
    /// Les solutions d'accès privé sont propres au site et décrivent son périmètre de sécurité (023, point 11) : sans
    /// l'infrastructure, le métamodèle est servi sans leur liste. Copie seulement s'il y a quelque chose à retirer.
    /// </summary>
    private static Metamodel WithoutSiteVocabulary(Metamodel m)
    {
        if (m.Property(AccessPoints.Solution) is not { AllowedValues.Count: > 0 }) return m;
        var copy = System.Text.Json.JsonSerializer.Deserialize<Metamodel>(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(m))!;
        copy.Property(AccessPoints.Solution)!.AllowedValues.Clear();
        return copy;
    }

    /// <summary>Copie d'une vue sans les formes d'infrastructure ni les traits qui y aboutissent ; null si rien n'en reste.</summary>
    private static Diagram? Filter(Diagram d, Func<string, bool> gone, Func<string?, bool> isFrame, out bool lost)
    {
        var removedNodes = new HashSet<string>();
        var anyLost = false;
        List<DiagramNode> Nodes(IEnumerable<DiagramNode> nodes)
        {
            var list = new List<DiagramNode>();
            foreach (var n in nodes)
            {
                if (n.ElementId is { } e && gone(e)) { Remove(n); anyLost = true; continue; }
                var children = Nodes(n.Children);
                // Une zone qui ne contient plus rien après le filtre disparaît : un cadre « Socle » vide trahit ce qu'on retire.
                if (n.Children.Count > 0 && children.Count == 0 && (n.Kind == "Container" || isFrame(n.ElementId))) { Remove(n); continue; }
                list.Add(new DiagramNode
                {
                    Shape = n.Shape, Id = n.Id, Kind = n.Kind, ElementId = n.ElementId, Label = n.Label, ViewRefId = n.ViewRefId,
                    X = n.X, Y = n.Y, W = n.W, H = n.H, Style = n.Style, Children = children,
                });
            }
            return list;
        }
        void Remove(DiagramNode n) { removedNodes.Add(n.Id); foreach (var c in n.Children) Remove(c); }

        var nodes = Nodes(d.Nodes);
        var connections = d.Connections.Where(c => !removedNodes.Contains(c.SourceNodeId) && !removedNodes.Contains(c.TargetNodeId)
                                                   && (c.RelationshipId is null || !gone(c.RelationshipId))).ToList();
        if (connections.Count < d.Connections.Count) anyLost = true;
        lost = anyLost;
        var hadContent = d.Nodes.Count > 0;
        // Une vue dessinée ici puis vidée garde un nom qui peut citer ce que le périmètre retire.
        if (nodes.Count == 0 && (hadContent || d.Source == Diagram.DrawnHere)) return null;
        return new Diagram
        {
            Id = d.Id, Name = d.Name, Documentation = d.Documentation, Viewpoint = d.Viewpoint, Properties = d.Properties,
            Nodes = nodes, Connections = connections, Source = d.Source, Archived = d.Archived,
            Layout = d.Layout?.Where(kv => !removedNodes.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value),
            LayoutBy = d.LayoutBy, LayoutAt = d.LayoutAt,
        };
    }

    private static Folder Filter(Folder f, Func<string, bool> keep) => new()
    {
        Label = f.Label, Documentation = f.Documentation, Source = f.Source,
        Entries = f.Entries.Where(keep).ToList(),
        Children = f.Children.Select(c => Filter(c, keep)).ToList(),
    };
}

/// <summary>
/// Ce que le périmètre a retiré, sans rien en dire : seulement quelles vues et quels objets ont perdu quelque chose, pour
/// que l'écran l'annonce (« des éléments d'infrastructure ne sont pas affichés »). Jamais de nombre ni d'identifiant retiré.
/// </summary>
public sealed class ScopeTrim
{
    /// <summary>Vues qui ont perdu au moins une forme ou un trait.</summary>
    public HashSet<string> Diagrams { get; } = new();
    /// <summary>Objets gardés qui ont perdu au moins une relation.</summary>
    public HashSet<string> Objects { get; } = new();
}
