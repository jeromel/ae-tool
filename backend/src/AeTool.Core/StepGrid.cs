namespace AeTool.Core;

/// <summary>Un objet sous une étape, dans une couche. <c>Via</c> : par où il y arrive, avec la nature de ce maillon.</summary>
public sealed record StepItem(string Id, string Name, string TypeLabel, string? Via = null, string? ViaKind = null, string? ViaId = null)
{
    /// <summary>Capacité de l'étape par laquelle l'objet y arrive : l'écran groupe une cellule par capacité, sur la couleur de son domaine.</summary>
    public string? Capability { get; init; }
    /// <summary>
    /// EV-13, fidélité (décision de Colbert, note-structure-ev15 §1) : le libellé de la case dans la vue en couloirs, le nom
    /// de la relation entre l'étape et l'objet (« Agent de ligne », « Dossier qualifié ») ; null : le nom de l'objet.
    /// </summary>
    public string? Label { get; init; }
    /// <summary>Famille d'un outil (`outil.famille` du service, sinon de l'application) : bureau ou mobile ; null hors outil.</summary>
    public string? Family { get; init; }
    /// <summary>R4 (Camille, 02/12 ; M6) : l'objet est « Proposé », pas encore validé ; la vue en couloirs borde sa case en pointillé.</summary>
    public bool Proposed { get; init; }
}

/// <summary>Une colonne : une étape (chaîne ou processus), ou une capacité quand la chaîne n'a pas d'étapes.</summary>
public sealed record StepColumn(string Id, string Name, string Kind, List<StepItem> Capabilities, Dictionary<string, List<StepItem>> Layers)
{
    /// <summary>Tâches d'une étape de processus (`processus.taches`, une par ligne) ; vide sinon (EV-13).</summary>
    public List<string> Tasks { get; init; } = new();
    /// <summary>R4 : l'étape (ou la phase) est « Proposé », pas encore validée.</summary>
    public bool Proposed { get; init; }
    /// <summary>Rang de lecture après exclusion des retours.</summary>
    public int Rank { get; init; }
    public bool Branched { get; init; }
    public bool ObjectOnly { get; init; }
    public string? Gateway { get; init; }
    public List<StepPassage> Passages { get; init; } = new();
    // Compatibilité des vues et des éditions linéaires.
    public StepPassage? Next { get; init; }
    /// <summary>Phase (EV-13) : ses étapes, dans l'ordre ; la colonne elle-même agrège ce qu'elles portent. Vide pour une étape.</summary>
    public List<StepColumn> Steps { get; init; } = new();
    /// <summary>
    /// Reprise R1 (décision de Colbert) : étape déclarée automatique (`processus.automatique` = oui) et sans acteur ; elle se
    /// lit « Système (exécution automatique) », distincte d'un acteur non renseigné. Phase : au moins une de ses étapes l'est. Ce
    /// libellé n'est jamais compté comme un acteur. Une étape marquée qui a un acteur montre l'acteur (et un contrôle le dit).
    /// </summary>
    public bool Automatic { get; init; }
    /// <summary>
    /// Mot de la case Acteurs d'une étape automatique (`processus.automatique.libelle`, décision de Colbert du 01/12) ; null :
    /// le libellé par défaut. Phase : le mot commun à ses étapes automatiques, sinon null.
    /// </summary>
    public string? AutomaticLabel { get; init; }
    /// <summary>Pictogramme de l'étape (`processus.icone`), clé d'un jeu fermé ; null : aucun.</summary>
    public string? Icon { get; init; }
    /// <summary>
    /// Garde décidée par Haussman (03/12) : les processus de tête qui contiennent cette étape, en remontant la décomposition.
    /// Plus d'un : l'étape est partagée (venue d'Archi), et la modifier la change aussi dans les autres. Vide pour une phase.
    /// </summary>
    public List<StepItem> InProcesses { get; init; } = new();
}

/// <summary>
/// Passage d'une étape à la suivante (EV-13, structure de Colbert) : la relation d'enchaînement, et la rupture déclarée sur
/// elle (`rupture` : le nom court, `rupture.raison`). <c>Number</c> : rang de la rupture dans le processus, à partir de 1.
/// </summary>
public sealed record StepPassage(string RelationId, string To, string? Rupture, string? Reason, int? Number)
{
    public string TargetId => To;
    public string TargetName { get; init; } = "";
    public string? Condition { get; init; }
    public bool IsReturn { get; init; }
    /// <summary>Nature de la rupture (`rupture.nature`, Colbert) : ressaisie, changement d'outil, changement de main, contournement.</summary>
    public string? Nature { get; init; }
}

/// <summary>Une chaîne de valeur : ses colonnes dans l'ordre du modèle, et la colonne « Toute la chaîne » s'il y en a une.</summary>
public sealed record ChainView(string Id, string Name, bool HasSteps, bool Ordered, List<StepColumn> Columns, StepColumn? Whole);

/// <summary>Un processus découpé en étapes (niveau 2) : ses étapes en colonnes, lignes Qui, Données (avec le sens) et Applications.</summary>
public sealed record ProcessView(string Id, string Name, bool Ordered, List<StepColumn> Columns)
{
    /// <summary>Processus de tête : ni phase ni étape d'un autre processus. Seuls ceux-là sont listés (risque 5 de Colbert).</summary>
    public bool Top { get; init; } = true;
    /// <summary>Vrai si au moins une colonne est une phase (EV-13) : la vue en couloirs a alors une bande de phases.</summary>
    public bool HasPhases => Columns.Any(c => c.Steps.Count > 0);
}

/// <summary>
/// Où se place un processus : une étape de chaîne (<c>Via</c> : la sous-capacité par laquelle il y descend, null s'il y est
/// directement), ou l'étape d'un processus parent (<c>Kind</c> = « processus », <c>ColumnId</c> = le processus lui-même).
/// </summary>
public sealed record ProcessPlace(string Kind, string ParentId, string ParentName, string ColumnId, string ColumnName, string? Via);

/// <summary>
/// Un processus sur son propre écran (revue de Camille du 27/11, §4.5 ; maquette `maquette-processus-chaine-valeur` §4) :
/// ses étapes en colonnes, ou une seule colonne s'il n'est pas découpé ; où il se place ; hors chaîne et sa nature sinon.
/// En tête (seconde revue de Camille, E7 et E11) : les services qu'il rend (réalisation), les capacités qu'il sert avec
/// leur domaine (<c>Via</c> : la capacité de premier niveau, null si c'est elle), les événements qui le déclenchent
/// (<c>Via</c> : l'étape déclenchée, null si c'est le processus lui-même).
/// </summary>
public sealed record ProcessDetail(string Id, string Name, bool HasSteps, bool Ordered, List<StepColumn> Columns, List<ProcessPlace> Places, OffChainProcess? OffChain,
    List<StepItem> Services, List<StepItem> Capabilities, List<StepItem> Triggers)
{
    /// <summary>
    /// Contrôles de la vue (EV-13, Colbert) : étape déclarée automatique qui a pourtant un acteur ; rupture posée sur un
    /// enchaînement qui ne relie pas deux étapes consécutives (rien ne peut l'afficher).
    /// </summary>
    public List<string> Warnings { get; init; } = new();
    /// <summary>Cases dont le libellé, nom de la relation, diffère du nom de l'objet (contrôle de Colbert, EV-13 fidélité).</summary>
    public List<string> Relabels { get; init; } = new();
}

/// <summary>Processus hors de toute chaîne ; <c>Nature</c> : celle de sa capacité de premier niveau (`capacite.nature`).</summary>
public sealed record OffChainProcess(string Id, string Name, string? Nature, string? TopCapability)
{
    /// <summary>Le processus est découpé en étapes : son nom ouvre alors la vue en couloirs (demande du PO du 01/12, livraison 2 du lot 3).</summary>
    public bool HasSteps { get; init; }
}

/// <summary>
/// Un processus hors chaîne touché par l'objet désigné (revue de Camille du 28/11, E9) : l'étape qui s'arrête (absente si le
/// processus n'est pas découpé ou si l'application le sert en entier) et le chemin (les applications d'un serveur).
/// </summary>
public sealed record TouchedProcess(string ProcessId, string? StepId, string? StepName, List<StepItem> Via);

/// <summary>Une étape touchée par l'objet désigné, avec le chemin (les applications, serveurs ou capacités par où).</summary>
public sealed record TouchedStep(string ChainId, string ColumnId, List<StepItem> Via);

/// <summary>
/// Grille « étape × couche » d'EV-06 (besoin `feature-vue-chaine-valeur-processus`, maquette `maquette-chaines-couches-impact`,
/// revue de coût de Colbert, ratifiée le 27/11). Lecteur pur, branché sur les rôles, jamais sur la clé d'un type.
/// <list type="bullet">
/// <item>Étapes d'une chaîne : les objets de rôle chaîne de valeur qu'elle compose (rôle de relation décomposition) ; ordre par
/// le rôle enchaînement. Sans étapes, les colonnes sont les capacités qui servent la chaîne, sans ordre.</item>
/// <item>Capacités : celles reliées à l'étape. Une capacité reliée à la chaîne elle-même la sert entière (« Toute la chaîne »).</item>
/// <item>Processus : ceux reliés à une capacité de l'étape ou à une de ses sous-capacités (descente) ; « via » la sous-capacité.</item>
/// <item>Applications : reliées à une capacité de l'étape (ou sous-capacité), ou à un processus de l'étape (« via » le processus).</item>
/// <item>Serveurs : ceux qui hébergent une application de l'étape, par la règle unique `HostedApplications` (« via » l'application).</item>
/// <item>Projets : associés à une capacité de l'étape (impact qualifié ou relation), « via » la capacité.</item>
/// </list>
/// L'impact d'un objet est l'index inverse de cette grille : aucun second parcours du graphe (revue de Colbert §3).
/// </summary>
public sealed class StepGrid
{
    public const string Capacities = "capacites", Processes = "processus", Applications = "applications", Servers = "serveurs", Projects = "projets";
    public const string Who = "qui", Data = "donnees";
    public const string NatureProperty = "capacite.nature";
    /// <summary>EV-13 : tâches d'une étape (une par ligne), rupture déclarée sur un enchaînement et sa raison.</summary>
    public const string TasksProperty = "processus.taches", RuptureProperty = "rupture", RuptureReasonProperty = "rupture.raison", RuptureNatureProperty = "rupture.nature";
    /// <summary>EV-13, fidélité : pictogramme d'une étape (clé d'un jeu fermé, dessiné par l'interface) ; famille d'un outil.</summary>
    public const string IconProperty = "processus.icone", ToolFamilyProperty = "outil.famille";
    public const string FamilyOffice = "bureau", FamilyMobile = "mobile";
    /// <summary>Reprise R1 : étape automatique, propriété oui/non (une valeur absente vaut non).</summary>
    public const string AutomaticProperty = "processus.automatique";
    /// <summary>Mot propre d'une étape automatique (« Traitements automatiques ») ; sans lui, le libellé par défaut.</summary>
    public const string AutomaticLabelProperty = "processus.automatique.libelle";
    /// <summary>Mot par défaut d'une étape automatique (les mots de l'image du PO) ; l'interface affiche le même.</summary>
    public const string DefaultAutomaticLabel = "Système (exécution automatique)";
    /// <summary>Origine d'une application (`asset.origin`) ; « SaaS » : elle tourne chez son éditeur.</summary>
    public const string OriginProperty = "asset.origin";
    /// <summary>Ligne Serveurs d'un processus : <c>ViaKind</c> d'une application hébergée chez son éditeur, ou sans hébergement connu.</summary>
    public const string HostedByVendor = "editeur", HostingUnknown = "inconnu";
    public static readonly string[] LayerKeys = { Capacities, Processes, Applications, Servers, Projects };

    private readonly Repository _repo;
    private readonly Metamodel _m;
    private readonly ILookup<string, Relationship> _from, _to;
    private readonly HashSet<string> _chains, _processes, _capabilities, _apps, _projects, _who, _data, _decomposition, _sequence;
    private readonly Dictionary<string, List<string>> _hostsOfApp = new();
    private HostedApplications? _hosting;
    private readonly Dictionary<string, StepColumn> _processColumns = new();
    private readonly Dictionary<string, string> _parentCapability = new();

    public bool ServersAvailable { get; }
    public List<ChainView> Chains { get; } = new();
    public List<OffChainProcess> OffChain { get; } = new();
    public List<ProcessView> ProcessViews { get; } = new();
    /// <summary>Vrai si `capacite.nature` est posée sur au moins une capacité : le bloc hors chaîne se découpe alors.</summary>
    public bool NatureKnown { get; }

    public StepGrid(Repository repo)
    {
        _repo = repo;
        _m = repo.Metamodel;
        var active = repo.ActiveRelationships.Where(r => Active(r.SourceId) && Active(r.TargetId)).ToList();
        _from = active.ToLookup(r => r.SourceId);
        _to = active.ToLookup(r => r.TargetId);
        _chains = _m.TypeKeysWith(Roles.ValueStream);
        _processes = _m.TypeKeysWith(Roles.Process);
        _capabilities = _m.TypeKeysWith(Roles.Capability);
        _apps = _m.TypeKeysWith(Roles.Application);
        _projects = _m.TypeKeysWith(Roles.Project);
        _who = _m.TypeKeysWith(Roles.Who);
        _data = _m.TypeKeysWith(Roles.Data);
        _decomposition = _m.RelTypeKeysWith(Roles.Decomposition);
        _sequence = _m.RelTypeKeysWith(Roles.Sequence);
        // Périmètre « métier » (décision 012) : la couche serveurs n'existe pas, et rien ne la laisse deviner (C9).
        ServersAvailable = repo.Scope is null;
        if (ServersAvailable)
        {
            var hosting = _hosting = new HostedApplications(repo);
            foreach (var host in repo.ActiveObjects.Where(o => hosting.IsHost(o.Id) && _m.ConceptOf(o.TypeKey) is "Node" or "Device"))
                foreach (var app in hosting.Of(host.Id))
                    (_hostsOfApp.TryGetValue(app, out var l) ? l : _hostsOfApp[app] = new List<string>()).Add(host.Id);
        }
        foreach (var r in active.Where(r => _decomposition.Contains(r.TypeKey) && Is(r.SourceId, _capabilities) && Is(r.TargetId, _capabilities)))
            _parentCapability.TryAdd(r.TargetId, r.SourceId);
        NatureKnown = repo.ActiveObjects.Any(o => Is(o.Id, _capabilities) && !string.IsNullOrWhiteSpace(o.Get(NatureProperty)));
        Build();
    }

    private bool Active(string id) =>
        (_repo.Objects.TryGetValue(id, out var o) && !o.Archived) || (_repo.Relationships.TryGetValue(id, out var r) && !r.Archived);
    private bool Is(string id, HashSet<string> types) => _repo.Objects.TryGetValue(id, out var o) && !o.Archived && types.Contains(o.TypeKey);
    private ArchObject Obj(string id) => _repo.Objects[id];
    private string Label(ArchObject o) => _m.Type(o.TypeKey)?.Label ?? o.TypeKey;
    private StepItem Item(string id, string? via = null, string? viaKind = null, string? viaId = null) =>
        new(id, Obj(id).Name, Label(Obj(id)), via, viaKind, viaId) { Proposed = Obj(id).ValidationStatus == Validation.Proposed };

    /// <summary>Voisins reliés par une relation qui n'est ni une décomposition ni un enchaînement.</summary>
    private IEnumerable<string> Linked(string id) =>
        _from[id].Where(r => !_decomposition.Contains(r.TypeKey) && !_sequence.Contains(r.TypeKey)).Select(r => r.TargetId)
            .Concat(_to[id].Where(r => !_decomposition.Contains(r.TypeKey) && !_sequence.Contains(r.TypeKey)).Select(r => r.SourceId))
            .Where(x => _repo.Objects.ContainsKey(x)).Distinct();

    private IEnumerable<string> Children(string id, HashSet<string> types) =>
        _from[id].Where(r => _decomposition.Contains(r.TypeKey) && Is(r.TargetId, types)).Select(r => r.TargetId).Distinct();

    /// <summary>La capacité et ses sous-capacités, chacune avec la sous-capacité par laquelle on y arrive (null : la capacité elle-même).</summary>
    private IEnumerable<(string Id, string? Sub)> Descent(string capability)
    {
        var seen = new HashSet<string> { capability };
        var queue = new Queue<string>(new[] { capability });
        yield return (capability, null);
        while (queue.Count > 0)
            foreach (var c in Children(queue.Dequeue(), _capabilities))
                if (seen.Add(c)) { queue.Enqueue(c); yield return (c, c); }
    }

    private void Build()
    {
        var reached = new HashSet<string>();
        foreach (var chain in _repo.ActiveObjects.Where(o => Is(o.Id, _chains)).ToList())
        {
            // Une étape d'une autre chaîne n'est pas une chaîne à part entière.
            if (_to[chain.Id].Any(r => _decomposition.Contains(r.TypeKey) && Is(r.SourceId, _chains))) continue;
            var steps = Children(chain.Id, _chains).ToList();
            var whole = Linked(chain.Id).Where(id => Is(id, _capabilities)).ToList();
            List<StepColumn> columns;
            bool ordered;
            if (steps.Count > 0)
            {
                (steps, ordered) = Order(steps);
                columns = steps.Select(s => Column(s, Obj(s).Name, "etape", Linked(s).Where(id => Is(id, _capabilities)).ToList(), reached)).ToList();
            }
            else
            {
                // Sans étapes : les capacités qui servent la chaîne, côte à côte, sans ordre (C2).
                ordered = false;
                columns = whole.OrderBy(c => Obj(c).Name, Text.Order)
                    .Select(c => Column(c, Obj(c).Name, "capacite", new List<string> { c }, reached)).ToList();
                whole = new List<string>();
            }
            var wholeColumn = whole.Count > 0 ? Column(chain.Id + ":toute", "Toute la chaîne", "toute", whole, reached) : null;
            Chains.Add(new ChainView(chain.Id, chain.Name, steps.Count > 0, ordered, columns, wholeColumn));
        }
        // Les chaînes renseignées d'abord : ce sont elles que le comité lit ; puis par nom.
        Chains.Sort((a, b) => a.HasSteps != b.HasSteps ? (a.HasSteps ? -1 : 1) : Text.Order.Compare(a.Name, b.Name));

        // Niveau 2 : les processus découpés en étapes (sous-processus composés, ordre par déclenchement).
        // EV-13 (structure de Colbert) : un enfant qui a lui-même des étapes est une phase. L'ordre est celui des étapes de
        // toutes les phases ; une phase vient à la place de sa première étape (les enchaînements relient les étapes, jamais
        // les phases). L'ordre n'est complet que si les étapes s'enchaînent et que chaque phase en couvre une suite continue.
        var stepTypes = _m.ObjectTypes.Where(t => _processes.Contains(t.Key) ||
            _m.ConceptOf(t.Key) is "AndJunction" or "OrJunction" or "BusinessEvent" or "BusinessFunction" or "BusinessInteraction")
            .Select(t => t.Key).ToHashSet();
        ProcessRoute Route(IEnumerable<string> ids) => new(ids, id => _from[id].Where(r => _sequence.Contains(r.TypeKey)), id => Obj(id).Name);
        foreach (var p in _repo.ActiveObjects.Where(o => Is(o.Id, _processes)).OrderBy(o => o.Name, Text.Order))
        {
            var children = Children(p.Id, stepTypes).ToList();
            if (children.Count == 0) continue;
            var top = !_to[p.Id].Any(r => _decomposition.Contains(r.TypeKey) && Is(r.SourceId, _processes));
            var stepsOf = children.ToDictionary(c => c, c => Children(c, stepTypes).ToList());
            if (stepsOf.Values.All(s => s.Count == 0))
            {
                var route = Route(children);
                ProcessViews.Add(new ProcessView(p.Id, p.Name, route.Ordered, Passages(route).ToList()) { Top = top });
                continue;
            }
            List<string> LeavesOf(string c) => stepsOf[c].Count > 0 ? stepsOf[c] : new List<string> { c };
            var graph = Route(children.SelectMany(LeavesOf));
            var order = graph.Steps;
            var rank = order.Select((s, i) => (s, i)).ToDictionary(x => x.s, x => x.i);
            var phases = children.OrderBy(c => LeavesOf(c).Min(s => rank[s])).ThenBy(c => Obj(c).Name, Text.Order).ToList();
            var contiguous = phases.SelectMany(c => LeavesOf(c).OrderBy(s => rank[s])).SequenceEqual(order);
            var steps = Passages(graph).ToDictionary(c => c.Id);
            var columns = phases.Select(c => stepsOf[c].Count == 0 ? steps[c] : PhaseColumn(c, stepsOf[c].OrderBy(s => rank[s]).Select(s => steps[s]).ToList())).ToList();
            ProcessViews.Add(new ProcessView(p.Id, p.Name, graph.Ordered && (graph.Branched || contiguous), columns) { Top = top });
        }

        // Processus hors de toute chaîne : ni atteint par une chaîne, ni étape d'un autre processus.
        foreach (var p in _repo.ActiveObjects.Where(o => Is(o.Id, _processes) && !reached.Contains(o.Id)).OrderBy(o => o.Name, Text.Order))
        {
            if (_to[p.Id].Any(r => _decomposition.Contains(r.TypeKey) && Is(r.SourceId, _processes))) continue;
            var top = Linked(p.Id).Where(id => Is(id, _capabilities)).Select(Top).FirstOrDefault();
            var nature = top is null ? null : Obj(top).Get(NatureProperty);
            OffChain.Add(new OffChainProcess(p.Id, p.Name, string.IsNullOrWhiteSpace(nature) ? null : nature.Trim(), top is null ? null : Obj(top).Name)
                { HasSteps = ProcessViews.Any(v => v.Id == p.Id) });
        }
    }

    /// <summary>Capacité de premier niveau (racine de l'arbre des capacités) : le domaine, pour la couleur (charte §9).</summary>
    public string Top(string capability)
    {
        var seen = new HashSet<string>();
        while (_parentCapability.TryGetValue(capability, out var parent) && seen.Add(capability)) capability = parent;
        return capability;
    }

    /// <summary>
    /// Tri topologique par l'enchaînement. L'ordre n'est complet que si chaque étape enchaîne sur la suivante : une boucle,
    /// une étape sans lien d'ordre ou une bifurcation donnent « ordre incomplet » (revue de Colbert §1).
    /// </summary>
    private (List<string> Steps, bool Ordered) Order(List<string> steps)
    {
        var set = steps.ToHashSet();
        var next = steps.ToDictionary(s => s, s => _from[s].Where(r => _sequence.Contains(r.TypeKey) && set.Contains(r.TargetId)).Select(r => r.TargetId).Distinct().ToList());
        var indegree = steps.ToDictionary(s => s, _ => 0);
        foreach (var t in next.Values.SelectMany(x => x)) indegree[t]++;
        var byName = Comparer<string>.Create((a, b) => Text.Order.Compare(Obj(a).Name, Obj(b).Name));
        var ready = new SortedSet<string>(steps.Where(s => indegree[s] == 0), byName);
        var result = new List<string>();
        while (ready.Count > 0)
        {
            var s = ready.Min!;
            ready.Remove(s);
            result.Add(s);
            foreach (var t in next[s]) if (--indegree[t] == 0) ready.Add(t);
        }
        result.AddRange(steps.Where(s => !result.Contains(s)).OrderBy(s => Obj(s).Name, Text.Order)); // boucle
        var ordered = result.Zip(result.Skip(1)).All(p => next[p.First].Contains(p.Second));
        return (result, ordered);
    }

    private StepColumn Column(string id, string name, string kind, List<string> capabilities, HashSet<string> reached)
    {
        var caps = capabilities.Distinct().ToList();
        var layers = LayerKeys.Where(k => k != Servers || ServersAvailable).ToDictionary(k => k, _ => new List<StepItem>());
        layers[Capacities].AddRange(caps.Select(c => Item(c) with { Capability = c }));

        var processes = new Dictionary<string, StepItem>();
        var apps = new Dictionary<string, StepItem>();
        var projects = new Dictionary<string, StepItem>();
        foreach (var cap in caps)
            foreach (var (c, sub) in Descent(cap))
            {
                foreach (var n in Linked(c))
                {
                    if (Is(n, _processes)) processes.TryAdd(n, Item(n, sub is null ? null : Obj(sub).Name, sub is null ? null : "capacite", sub) with { Capability = cap });
                    else if (Is(n, _apps)) apps.TryAdd(n, Item(n, sub is null ? null : Obj(sub).Name, sub is null ? null : "capacite", sub) with { Capability = cap });
                    else if (Is(n, _projects) && sub is null) projects.TryAdd(n, Item(n, Obj(c).Name, "capacite", c) with { Capability = cap });
                }
                if (sub is null)
                    foreach (var i in _repo.Impacts.Where(i => i.ObjectId == c && i.Nature != "Hors périmètre" && Is(i.ProjectId, _projects)))
                        projects.TryAdd(i.ProjectId, Item(i.ProjectId, Obj(c).Name, "capacite", c) with { Capability = cap });
            }
        foreach (var p in processes.Keys.ToList())
        {
            reached.Add(p);
            foreach (var a in Linked(p).Where(x => Is(x, _apps)))
                apps.TryAdd(a, Item(a, Obj(p).Name, "processus", p) with { Capability = processes[p].Capability });
        }
        layers[Processes].AddRange(Sorted(processes.Values));
        layers[Applications].AddRange(Sorted(apps.Values));
        layers[Projects].AddRange(Sorted(projects.Values));
        if (ServersAvailable)
        {
            var servers = new List<StepItem>();
            foreach (var a in apps.Keys)
                foreach (var h in _hostsOfApp.GetValueOrDefault(a) ?? new List<string>())
                    servers.Add(Item(h, Obj(a).Name, "application", a) with { Capability = apps[a].Capability });
            layers[Servers].AddRange(servers.OrderBy(s => s.Name, Text.Order).ThenBy(s => s.Via, Text.Order));
        }
        return new StepColumn(id, name, kind, layers[Capacities], layers);
    }

    /// <summary>
    /// Colonne d'une étape de processus (grille ratifiée du 26/11, C7) : qui la porte, quelles données elle lit ou écrit (le
    /// sens toujours dit), quelles applications la servent (directement, ou par un service applicatif, « via » le service).
    /// </summary>
    private StepColumn ProcessColumn(string step) =>
        _processColumns.TryGetValue(step, out var c) ? c : _processColumns[step] = BuildProcessColumn(step);

    private IEnumerable<StepColumn> Passages(ProcessRoute route)
    {
        var number = 0;
        var complex = route.Branched || route.Steps.Any(id => _m.ConceptOf(Obj(id).TypeKey) is "AndJunction" or "OrJunction" or "BusinessEvent");
        foreach (var id in route.Steps)
        {
            var obj = Obj(id);
            var gateway = _m.ConceptOf(obj.TypeKey) switch
            {
                "AndJunction" => "parallèle",
                "OrJunction" => obj.Get(ShippedProperties.GatewayNature) ?? "indéterminée",
                _ => null,
            };
            var passages = new List<StepPassage>();
            foreach (var link in route.Links[id])
            {
                var rupture = Value(link, RuptureProperty);
                passages.Add(new StepPassage(link.Id, link.TargetId, rupture, Value(link, RuptureReasonProperty), rupture is null ? null : ++number)
                {
                    Nature = rupture is null ? null : Value(link, RuptureNatureProperty),
                    TargetName = Obj(link.TargetId).Name, Condition = Value(link, ShippedProperties.Condition),
                    IsReturn = route.Returns.Contains(link.Id),
                });
            }
            yield return ProcessColumn(id) with { Rank = route.Rank[id], Gateway = gateway, Branched = complex, ObjectOnly = !Is(id, _processes),
                Passages = passages, Next = complex ? null : passages.FirstOrDefault() };
        }
    }

    private static string? Value(Relationship r, string key) =>
        r.Properties.FirstOrDefault(p => p.Key == key)?.Value is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    /// <summary>
    /// Colonne d'une phase (EV-13, risques 1 et 2 de Colbert) : ce que portent ses étapes. Qui, applications et serveurs : leur
    /// réunion. Données : « entre » ce qui est lu sans être produit dans la phase, « sort » ce qui y est produit sans y être
    /// lu ; ce qui passe d'une étape à l'autre de la phase reste interne et n'est pas redit.
    /// </summary>
    private StepColumn PhaseColumn(string phase, List<StepColumn> steps)
    {
        static bool Reads(StepItem d) => d.Via is "lu" or "lu et écrit";
        static bool Writes(StepItem d) => d.Via is "écrit" or "lu et écrit";
        var data = steps.SelectMany(s => s.Layers[Data]).ToList();
        var produced = data.Where(Writes).Select(d => d.Id).ToHashSet();
        var consumed = data.Where(Reads).Select(d => d.Id).ToHashSet();
        var entering = data.Where(d => Reads(d) && !produced.Contains(d.Id)).Select(d => d.Id).ToHashSet();
        var leaving = data.Where(d => Writes(d) && !consumed.Contains(d.Id)).Select(d => d.Id).ToHashSet();
        // Mot d'une case de phase (Colbert, 62727bf) : celui de la relation s'il est le seul employé dans la phase pour cet objet,
        // sinon le nom de l'objet (« Dossier validé » sort d'une seule étape ; « Mesure process » écrite par trois, sous trois mots, non).
        static string? Unique(IEnumerable<StepItem> items) { var l = items.Select(i => i.Label).Where(x => x is not null).Distinct().ToList(); return l.Count == 1 ? l[0] : null; }
        var phaseData = entering.Union(leaving)
            .Select(id => Item(id, AccessWord(entering.Contains(id) && leaving.Contains(id) ? "ReadWrite" : entering.Contains(id) ? "Read" : "Write"), "acces")
                with { Label = Unique(data.Where(d => d.Id == id)) })
            .Concat(data.Where(d => !Reads(d) && !Writes(d)).DistinctBy(d => d.Id))
            .OrderBy(d => d.Name, Text.Order).ToList();
        var apps = steps.SelectMany(s => s.Layers[Applications]).DistinctBy(a => a.Id + "|" + a.ViaId).ToList();
        var layers = new Dictionary<string, List<StepItem>>
        {
            [Who] = steps.SelectMany(s => s.Layers[Who]).GroupBy(w => w.Id).Select(g => g.First() with { Label = Unique(g) })
                .OrderBy(w => w.Name, Text.Order).ToList(),
            [Data] = phaseData,
            [Applications] = Sorted(apps).ToList(),
        };
        if (ServersAvailable) layers[Servers] = ProcessServers(apps.Select(a => a.Id).Distinct());
        return new StepColumn(phase, Obj(phase).Name, "phase", new List<StepItem>(), layers) { Steps = steps, Proposed = Obj(phase).ValidationStatus == Validation.Proposed, Automatic = steps.Any(s => s.Automatic),
            // Règle des cartes : le mot s'il est le seul des étapes automatiques de la phase, sinon le défaut.
            AutomaticLabel = steps.Where(s => s.Automatic).Select(s => s.AutomaticLabel ?? "").Distinct().ToList() is [var only] && only != "" ? only : null };
    }

    /// <summary>Applications d'une colonne de processus, telles que l'écran les montre : directes et par un service applicatif.</summary>
    private IEnumerable<string> AppsAt(string step) => ProcessColumn(step).Layers[Applications].Select(i => i.Id);

    /// <summary>Nom de la relation (hors décomposition et enchaînement) qui relie l'étape à l'objet, s'il en a un.</summary>
    private string? RelLabel(string step, string other) =>
        _from[step].Where(r => r.TargetId == other).Concat(_to[step].Where(r => r.SourceId == other))
            .Where(r => !_decomposition.Contains(r.TypeKey) && !_sequence.Contains(r.TypeKey))
            .Select(r => r.Name?.Trim()).FirstOrDefault(n => !string.IsNullOrEmpty(n));

    /// <summary>Famille d'outil : celle du service s'il la dit, sinon celle de l'application ; bureau par défaut.</summary>
    private string FamilyOf(string app, string? service)
    {
        var v = (service is null ? null : Obj(service).Get(ToolFamilyProperty)) ?? Obj(app).Get(ToolFamilyProperty);
        return string.Equals(v?.Trim(), FamilyMobile, StringComparison.OrdinalIgnoreCase) ? FamilyMobile : FamilyOffice;
    }

    /// <summary>Processus de tête qui contiennent l'objet : on remonte la décomposition entre processus jusqu'aux sans-parent.</summary>
    private List<string> TopsOf(string id)
    {
        var tops = new List<string>();
        var seen = new HashSet<string>();
        var todo = new Stack<string>(new[] { id });
        while (todo.TryPop(out var x))
        {
            if (!seen.Add(x)) continue;
            var parents = _to[x].Where(r => _decomposition.Contains(r.TypeKey) && Is(r.SourceId, _processes)).Select(r => r.SourceId).ToList();
            if (parents.Count == 0 && x != id) tops.Add(x);
            foreach (var p in parents) todo.Push(p);
        }
        return tops.Distinct().ToList();
    }

    private StepColumn BuildProcessColumn(string step)
    {
        var who = Linked(step).Where(x => Is(x, _who)).Select(x => Item(x) with { Label = RelLabel(step, x) });
        var data = new List<StepItem>();
        foreach (var r in _from[step].Concat(_to[step]).Where(r => r.AccessType is not null || IsAccess(r)))
        {
            var other = r.SourceId == step ? r.TargetId : r.SourceId;
            if (Is(other, _data)) data.Add(Item(other, AccessWord(r.AccessType), "acces") with { Label = string.IsNullOrWhiteSpace(r.Name) ? null : r.Name.Trim() });
        }
        var apps = new Dictionary<string, StepItem>();
        foreach (var n in Linked(step))
        {
            if (Is(n, _apps)) apps.TryAdd(n, Item(n) with { Label = RelLabel(step, n), Family = FamilyOf(n, null) });
            else if (_repo.Objects.TryGetValue(n, out var svc) && _m.ConceptOf(svc.TypeKey) == "ApplicationService")
                foreach (var a in Linked(n).Where(x => Is(x, _apps)))
                    apps.TryAdd(a, Item(a, svc.Name, "service", n) with { Label = RelLabel(step, n), Family = FamilyOf(a, n) });
        }
        var layers = new Dictionary<string, List<StepItem>>
        {
            [Who] = who.OrderBy(i => i.Name, Text.Order).ToList(),
            [Data] = data.DistinctBy(d => d.Id + d.Via).OrderBy(d => d.Name, Text.Order).ToList(),
            [Applications] = Sorted(apps.Values).ToList(),
        };
        if (ServersAvailable) layers[Servers] = ProcessServers(apps.Keys);
        var tasks = (Obj(step).Get(TasksProperty) ?? "").Split('\n').Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
        var automatic = string.Equals(Obj(step).Get(AutomaticProperty)?.Trim(), "oui", StringComparison.OrdinalIgnoreCase);
        var icon = Obj(step).Get(IconProperty)?.Trim();
        return new StepColumn(step, Obj(step).Name, "etape", new List<StepItem>(), layers)
            { Tasks = tasks, InProcesses = TopsOf(step).Select(p => Item(p)).OrderBy(i => i.Name, Text.Order).ToList(), Proposed = Obj(step).ValidationStatus == Validation.Proposed, Automatic = automatic && layers[Who].Count == 0, Icon = string.IsNullOrEmpty(icon) ? null : icon,
              AutomaticLabel = automatic && layers[Who].Count == 0 && Obj(step).Get(AutomaticLabelProperty)?.Trim() is { Length: > 0 } word ? word : null };
    }

    /// <summary>
    /// Ligne Serveurs d'une étape (EV-06 point 3, note de Haussman du 28/11, règle validée) : les serveurs qui portent ses
    /// applications (règle `HostedApplications`), « via » l'application. Une application SaaS (`asset.origin`) est
    /// « hébergée chez l'éditeur », ce qui prime sur un nœud modélisé ; <c>Id</c> est alors ce nœud s'il existe, sinon vide.
    /// Une application sans hébergement connu donne une entrée « inconnu » : l'écran dit « Non renseigné ». Un tiers qui
    /// n'est pas l'éditeur (infogérance, cloud loué) passe par ses serveurs modélisés.
    /// </summary>
    private List<StepItem> ProcessServers(IEnumerable<string> apps)
    {
        var servers = new List<StepItem>();
        foreach (var a in apps)
        {
            var all = _hostsOfApp.GetValueOrDefault(a) ?? new List<string>();
            // Le serveur le plus proche : une grappe qui agrège la machine virtuelle de l'application n'est pas redite (C16).
            var hosts = all.Where(h => !all.Any(o => o != h && _hosting!.Scope(h).Contains(o))).ToList();
            if (string.Equals(Obj(a).Get(OriginProperty)?.Trim(), "SaaS", StringComparison.OrdinalIgnoreCase))
                servers.Add(new StepItem(hosts.FirstOrDefault() ?? "", "hébergé chez l'éditeur", "", Obj(a).Name, HostedByVendor, a));
            else if (hosts.Count == 0)
                servers.Add(new StepItem("", "", "", Obj(a).Name, HostingUnknown, a));
            else
                servers.AddRange(hosts.Select(h => Item(h, Obj(a).Name, "application", a)));
        }
        // Serveurs nommés d'abord, puis chez l'éditeur, puis les inconnus.
        return servers.OrderBy(i => i.ViaKind == HostedByVendor ? 1 : i.ViaKind == HostingUnknown ? 2 : 0)
            .ThenBy(i => i.Name, Text.Order).ThenBy(i => i.Via, Text.Order).ToList();
    }

    /// <summary>Un processus seul (§4.5) ; null si l'identifiant n'est pas un processus actif.</summary>
    public ProcessDetail? Process(string id)
    {
        if (!Is(id, _processes)) return null;
        var view = ProcessViews.SingleOrDefault(p => p.Id == id);
        var columns = view?.Columns ?? new List<StepColumn> { ProcessColumn(id) };
        var places = new List<ProcessPlace>();
        foreach (var chain in Chains)
            foreach (var col in chain.Whole is null ? chain.Columns : chain.Columns.Append(chain.Whole))
                if (col.Layers[Processes].FirstOrDefault(i => i.Id == id) is { } hit)
                    places.Add(new ProcessPlace("chaine", chain.Id, chain.Name, col.Id, col.Name, hit.Via));
        foreach (var parent in ProcessViews.Where(p => p.Columns.Any(c => c.Id == id)))
            places.Add(new ProcessPlace(Processes, parent.Id, parent.Name, id, Obj(id).Name, null));
        var services = _from[id].Where(r => RelConcept(r) == "Realization" && _m.ConceptOf(Obj(r.TargetId).TypeKey) is { } c && c.EndsWith("Service"))
            .Select(r => Item(r.TargetId)).DistinctBy(i => i.Id).OrderBy(i => i.Name, Text.Order).ToList();
        var capabilities = Linked(id).Where(c => Is(c, _capabilities))
            .Select(c => Top(c) is var top && top != c ? Item(c, Obj(top).Name, "domaine", top) : Item(c)).OrderBy(i => i.Name, Text.Order).ToList();
        // L'événement déclenche le processus ou l'une de ses étapes (la première, le plus souvent) : on le dit en tête.
        var triggers = new[] { id }.Concat(view?.Columns.SelectMany(Leaves).Select(c => c.Id) ?? Enumerable.Empty<string>())
            .SelectMany(x => _to[x].Where(r => RelConcept(r) == "Triggering" && _m.ConceptOf(Obj(r.SourceId).TypeKey) == "BusinessEvent")
                .Select(r => x == id ? Item(r.SourceId) : Item(r.SourceId, Obj(x).Name, "etape", x)))
            .DistinctBy(i => i.Id).ToList();
        var leaves = columns.SelectMany(Leaves).ToList();
        var warnings = new List<string>();
        foreach (var c in leaves.Where(c => c.Layers[Who].Count > 0 && string.Equals(Obj(c.Id).Get(AutomaticProperty)?.Trim(), "oui", StringComparison.OrdinalIgnoreCase)))
            warnings.Add($"« {c.Name} » est déclarée automatique mais a un acteur ({string.Join(", ", c.Layers[Who].Select(w => w.Name))}) : l'acteur est affiché.");
        // Complétude (Colbert, 01/12) : ni acteur ni « automatique », la case reste vide comme sur l'image ; le contrôle le dit.
        foreach (var c in leaves.Where(c => Obj(c.Id).Get(AutomaticLabelProperty)?.Trim() is { Length: > 0 }
                     && !string.Equals(Obj(c.Id).Get(AutomaticProperty)?.Trim(), "oui", StringComparison.OrdinalIgnoreCase)))
            warnings.Add($"« {c.Name} » porte le mot « {Obj(c.Id).Get(AutomaticLabelProperty)!.Trim()} » sans être déclarée automatique : le mot n'est pas affiché.");
        foreach (var c in leaves.Where(c => c.Layers[Who].Count == 0 && !c.Automatic && c.Gateway is null && _m.ConceptOf(Obj(c.Id).TypeKey) != "BusinessEvent"))
            warnings.Add($"« {c.Name} » n'a pas d'acteur : la case reste vide. Liez un acteur, ou déclarez l'étape automatique.");
        var shown = leaves.SelectMany(c => c.Passages).Select(r => r.RelationId).ToHashSet();
        var leafIds = leaves.Select(c => c.Id).ToHashSet();
        // Vers une étape hors de la vue (la phase suivante, quand une phase s'ouvre seule) : ce n'est pas un défaut.
        foreach (var r in leaves.SelectMany(c => _from[c.Id]).Where(r => _sequence.Contains(r.TypeKey) && leafIds.Contains(r.TargetId)
                     && Value(r, RuptureProperty) is not null && !shown.Contains(r.Id)))
            warnings.Add($"Rupture « {Value(r, RuptureProperty)} » entre « {Obj(r.SourceId).Name} » et « {Obj(r.TargetId).Name} » : ces étapes ne se suivent pas dans l'ordre affiché, elle n'est pas affichée.");
        // Contrôle de Colbert : les cases dont le libellé (nom de la relation) diffère du nom de l'objet, pour que l'architecte le sache.
        var relabels = leaves.SelectMany(c => c.Layers.Where(l => l.Key is Who or Data or Applications).SelectMany(l => l.Value)
                .Where(i => i.Label is not null && i.Label != (i.ViaKind == "service" ? i.Via : i.Name))
                .Select(i => $"{c.Name} : « {i.Label} » pour {(i.ViaKind == "service" ? i.Via : i.Name)}"))
            .Distinct().ToList();
        return new ProcessDetail(id, Obj(id).Name, view is not null, view?.Ordered ?? true, columns, places, OffChain.SingleOrDefault(p => p.Id == id),
            services, capabilities, triggers) { Warnings = warnings, Relabels = relabels };
    }

    /// <summary>Une colonne d'étape, ou les étapes d'une phase.</summary>
    private static IEnumerable<StepColumn> Leaves(StepColumn c) => c.Steps.Count > 0 ? c.Steps : new[] { c };

    private string? RelConcept(Relationship r) => _m.Transcoding.Relations.FirstOrDefault(t => t.TypeKey == r.TypeKey)?.ArchimateType;

    private bool IsAccess(Relationship r) => RelConcept(r) == "Access";

    /// <summary>Le sens d'un accès, en mots : écrit, lu, lu et écrit, ou utilisé quand le modèle ne le dit pas.</summary>
    public static string AccessWord(string? accessType) => accessType switch
    {
        "Write" => "écrit", "Read" => "lu", "ReadWrite" => "lu et écrit", _ => "utilisé",
    };

    /// <summary>Directs d'abord, puis « via », par ordre alphabétique dans chaque groupe (maquette §2).</summary>
    private static IEnumerable<StepItem> Sorted(IEnumerable<StepItem> items) =>
        items.OrderBy(i => i.Via is null ? 0 : 1).ThenBy(i => i.Name, Text.Order);

    /// <summary>Couche où se lit l'impact d'un objet : serveur, application ou projet ; null pour un autre objet (maquette §7).</summary>
    public string? ImpactLayer(string objectId)
    {
        if (Is(objectId, _apps)) return Applications;
        if (Is(objectId, _projects)) return Projects;
        if (ServersAvailable && _hostsOfApp.Values.Any(l => l.Contains(objectId))) return Servers;
        if (ServersAvailable && _repo.Objects.TryGetValue(objectId, out var o) && _m.ConceptOf(o.TypeKey) is "Node" or "Device") return Servers;
        return null;
    }

    /// <summary>
    /// Index inverse : les étapes (et la colonne « Toute la chaîne ») où figure l'objet, avec le chemin. Pour un serveur, les
    /// applications par lesquelles il touche l'étape ; pour un projet, les capacités ; pour une application, le processus ou
    /// la sous-capacité quand elle n'est pas directe.
    /// </summary>
    public List<TouchedStep> Touched(string objectId)
    {
        var layer = ImpactLayer(objectId);
        var result = new List<TouchedStep>();
        if (layer is null) return result;
        foreach (var chain in Chains)
            foreach (var column in chain.Columns.Concat(chain.Whole is null ? Array.Empty<StepColumn>() : new[] { chain.Whole }))
            {
                var hits = column.Layers[layer].Where(i => i.Id == objectId).ToList();
                if (hits.Count == 0) continue;
                var via = layer == Applications
                    ? hits.Where(h => h.ViaId is not null).Select(h => Item(h.ViaId!)).ToList()
                    : hits.Where(h => h.ViaId is not null).Select(h => Item(h.ViaId!)).DistinctBy(i => i.Id).OrderBy(i => i.Name, Text.Order).ToList();
                result.Add(new TouchedStep(chain.Id, column.Id, via));
            }
        return result;
    }

    /// <summary>Processus hors chaîne touchés par l'objet : une application qui le sert, ou un serveur d'une telle application.</summary>
    public List<string> TouchedOffChain(string objectId) =>
        TouchedOffChainSteps(objectId).Select(t => t.ProcessId).Distinct().ToList();

    /// <summary>
    /// Détail de <see cref="TouchedOffChain"/> (E9) : pour chaque processus touché, les étapes où l'objet arrive, sinon le
    /// processus entier ; « via » les applications quand l'objet est un serveur. Une question de la présentation DICT : « si
    /// VM-SIG-01 tombe, quelle étape s'arrête ? ».
    /// </summary>
    public List<TouchedProcess> TouchedOffChainSteps(string objectId)
    {
        var layer = ImpactLayer(objectId);
        var result = new List<TouchedProcess>();
        if (layer is not (Applications or Servers)) return result;
        var apps = layer == Applications ? new HashSet<string> { objectId }
            : _hostsOfApp.Where(kv => kv.Value.Contains(objectId)).Select(kv => kv.Key).ToHashSet();
        // Lu dans les colonnes déjà calculées, comme Touched côté chaîne : une application venue d'un service applicatif
        // compte, puisque l'écran du processus la montre (constat de Colbert, demande de Haussman du 28/11, I1 et I2).
        List<StepItem> Via(string column) => layer == Servers
            ? AppsAt(column).Where(apps.Contains).Distinct().Select(id => Item(id)).OrderBy(i => i.Name, Text.Order).ToList()
            : new List<StepItem>();
        foreach (var p in OffChain)
        {
            // Une phase n'est pas une étape : on descend à ses étapes (« quelle étape s'arrête ? », EV-13).
            var steps = ProcessViews.SingleOrDefault(v => v.Id == p.Id)?.Columns.SelectMany(Leaves).Where(c => AppsAt(c.Id).Any(apps.Contains)).ToList() ?? new();
            foreach (var c in steps) result.Add(new TouchedProcess(p.Id, c.Id, c.Name, Via(c.Id)));
            if (steps.Count == 0 && AppsAt(p.Id).Any(apps.Contains)) result.Add(new TouchedProcess(p.Id, null, null, Via(p.Id)));
        }
        return result;
    }
}
