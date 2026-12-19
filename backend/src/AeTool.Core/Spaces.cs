namespace AeTool.Core;

// Espaces de lecture par couche (capacités, applications, flux, données, infrastructure).
// Chaque espace est une projection du graphe, calculée à la demande : rien n'est stocké en plus.

public sealed record LinkedApplication(string Id, string Name, string Via);
public sealed record CapabilityNode(string Id, string Name, List<CapabilityNode> Children, List<LinkedApplication> Applications);
public sealed record ApplicationRow(string Id, string Name, string Source, int Relations, int Flows, int Technical, int Data,
    int Capabilities, int Projects, int? Cm, string? Decision, bool ScopeTrimmed = false, string? Deadline = null, string? DeadlineDate = null,
    string? Time = null, string? Exposure = null, List<string>? Directory = null, string? ReferentLeaving = null);
public sealed record FlowRow(string Id, string? Name, string SourceId, string SourceName, string TargetId, string TargetName,
    string? Protocol, string? Encryption, List<string> Carried, bool ProtocolExpected, string Kind, string SourceType, string TargetType, string? ListeningPorts, string? DestinationPort);
/// <remarks>ScopeTrimmed : au périmètre « métier », l'objet a perdu au moins une relation (décision 012) ; un zéro n'y prouve rien.</remarks>
public sealed record DataRow(string Id, string Name, string TypeLabel, int Applications, int Artifacts, bool ScopeTrimmed = false);
/// <remarks>EndOfSupport : la fin de support propre d'un serveur (nœud, équipement), null pour un autre objet (EV-22, I1).</remarks>
public sealed record InfrastructureRow(string Id, string Name, string TypeLabel, int Applications, int Relations, string? EndOfSupport = null, string? EndDate = null);

public sealed class SpaceReader
{
    private const string Related = "relation";
    private const string Nested = "vue";

    private readonly Repository _repo;
    private readonly Analyzer _an;
    private readonly HashSet<string> _appTypes;
    private readonly HashSet<string> _capabilityTypes;
    private readonly HashSet<string> _infrastructureTypes;
    private readonly HashSet<string> _dataTypes;
    private readonly HashSet<string> _carrierTypes;
    private readonly HashSet<string> _flowTypes;

    public SpaceReader(Repository repo, Analyzer analyzer)
    {
        _repo = repo;
        _an = analyzer;
        var meta = repo.Metamodel;
        _appTypes = meta.TypeKeysWith(Roles.Application);
        _capabilityTypes = meta.TypeKeysWith(Roles.Capability);
        _infrastructureTypes = meta.TypeKeysWith(Roles.Infrastructure);
        _dataTypes = meta.TypeKeysWith(Roles.Data);
        _carrierTypes = meta.TypeKeysWith(Roles.DataCarrier);
        _flowTypes = meta.RelTypeKeysWith(Roles.Flow);
    }

    private bool IsApplication(string id) => _repo.Objects.TryGetValue(id, out var o) && !o.Archived && _appTypes.Contains(o.TypeKey);
    private bool IsCapability(string id) => _repo.Objects.TryGetValue(id, out var o) && !o.Archived && _capabilityTypes.Contains(o.TypeKey);
    private string TypeOf(string id) => _repo.Objects[id].TypeKey;
    private IEnumerable<string> Neighbours(string id) =>
        _an.Outgoing(id).Select(r => r.TargetId).Concat(_an.Incoming(id).Select(r => r.SourceId)).Distinct();

    /// <summary>
    /// Applications rattachées à chaque capacité : par une relation directe, ou parce qu'une vue les y imbrique.
    /// Une application imbriquée dans une sous-capacité n'est pas répétée sur les capacités qui englobent celle-ci.
    /// </summary>
    public Dictionary<string, List<LinkedApplication>> ApplicationsByCapability()
    {
        var via = new Dictionary<(string Capability, string Application), string>();
        foreach (var capability in _repo.ActiveObjects.Where(o => IsCapability(o.Id)))
            foreach (var other in Neighbours(capability.Id).Where(IsApplication))
                via[(capability.Id, other)] = Related;

        var pairs = _an.NestingPairs().ToList();
        var capabilityInside = pairs.Where(p => IsCapability(p.Ancestor) && IsCapability(p.Descendant)).ToLookup(p => p.Ancestor, p => p.Descendant);
        var nestedApps = pairs.Where(p => IsCapability(p.Ancestor) && IsApplication(p.Descendant)).ToHashSet();
        foreach (var (capability, application) in nestedApps)
        {
            if (capabilityInside[capability].Any(inner => nestedApps.Contains((inner, application)))) continue;
            via[(capability, application)] = via.ContainsKey((capability, application)) ? $"{Related} et {Nested}" : Nested;
        }
        return via.GroupBy(kv => kv.Key.Capability).ToDictionary(g => g.Key,
            g => g.Select(kv => new LinkedApplication(kv.Key.Application, _repo.Objects[kv.Key.Application].Name, kv.Value)).OrderBy(a => a.Name).ToList());
    }

    /// <summary>Arbre des capacités : une capacité est fille de celle qui la compose ou l'agrège. Les racines n'ont pas de parent.</summary>
    public List<CapabilityNode> CapabilityMap()
    {
        var capabilities = _repo.ActiveObjects.Where(o => IsCapability(o.Id)).ToDictionary(o => o.Id);
        var children = new Dictionary<string, List<string>>();
        var hasParent = new HashSet<string>();
        var decomposition = _repo.Metamodel.RelTypeKeysWith(Roles.Decomposition);
        foreach (var r in _repo.ActiveRelationships)
        {
            if (!decomposition.Contains(r.TypeKey)) continue;
            if (!capabilities.ContainsKey(r.SourceId) || !capabilities.ContainsKey(r.TargetId) || r.SourceId == r.TargetId) continue;
            if (!hasParent.Add(r.TargetId)) continue; // une capacité déjà rattachée garde son premier parent
            if (!children.TryGetValue(r.SourceId, out var list)) children[r.SourceId] = list = new List<string>();
            list.Add(r.TargetId);
        }
        var apps = ApplicationsByCapability();
        var visited = new HashSet<string>();
        CapabilityNode Build(string id)
        {
            visited.Add(id);
            var kids = children.GetValueOrDefault(id, new List<string>()).Where(k => !visited.Contains(k)) // garde-fou contre un cycle
                .Select(Build).OrderBy(n => n.Name, Text.Order).ToList();
            return new CapabilityNode(id, capabilities[id].Name, kids, apps.GetValueOrDefault(id, new List<LinkedApplication>()));
        }
        return capabilities.Keys.Where(id => !hasParent.Contains(id)).Select(Build).OrderBy(n => n.Name, Text.Order).ToList();
    }

    public List<ApplicationRow> Applications()
    {
        var capabilityCount = ApplicationsByCapability().SelectMany(kv => kv.Value).GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.Count());
        var projectCount = _an.Projects().SelectMany(p => _an.ImpactsOf(p.Id)).GroupBy(i => i.ObjectId).ToDictionary(g => g.Key, g => g.Count());
        // EV-22 : l'échéance réduite dans une vue sans l'infrastructure (décidé par la vue), sinon calculée sur ce que la lecture voit.
        var exposure = Exposures();
        var directory = DirectoryUses();
        var deadlines = new Lazy<Dictionary<string, Deadline>>(() => Obsolescence.Of(_repo, DateOnly.FromDateTime(DateTime.Today)));
        ReducedDeadline DeadlineOf(ArchObject o) => Obsolescence.ReducedOf(_repo, o)
            ?? Obsolescence.Reduce(deadlines.Value.TryGetValue(o.Id, out var d) ? d : new Deadline(Obsolescence.Unknown, null, new()));
        return _repo.ActiveObjects.Where(o => _appTypes.Contains(o.TypeKey)).OrderBy(o => o.Name).Select(o =>
        {
            var relations = _an.Outgoing(o.Id).Concat(_an.Incoming(o.Id)).ToList();
            var neighbours = Neighbours(o.Id).ToList();
            _repo.Assessments.TryGetValue(o.Id, out var a);
            // Une seule évaluation par application : la décision et la position TIME (Colbert, contrôle d'U21).
            var scored = a is null ? null : ScoringEngine.Evaluate(_repo.Metamodel.Scoring, a, _an.IsRetired(o));
            var decision = a is null ? null : a.RetainedDecision ?? scored!.ComputedDecision;
            var deadline = DeadlineOf(o);
            var time = scored?.Quadrant;
            return new ApplicationRow(o.Id, o.Name, o.Source, relations.Count,
                relations.Count(r => _flowTypes.Contains(r.TypeKey)),
                neighbours.Count(n => _infrastructureTypes.Contains(TypeOf(n))),
                neighbours.Count(n => _dataTypes.Contains(TypeOf(n)) || _carrierTypes.Contains(TypeOf(n))),
                capabilityCount.GetValueOrDefault(o.Id), projectCount.GetValueOrDefault(o.Id), a?.Cm, decision, _repo.Scope?.Objects.Contains(o.Id) == true,
                deadline.State, deadline.Date, time ?? Dashboards.NotRated, exposure.GetValueOrDefault(o.Id) ?? Dashboards.NotFilled,
                directory.GetValueOrDefault(o.Id), o.Get(Worklist.ReferentLeaving));
        }).ToList();
    }

    /// <summary>
    /// Flux de données (<see cref="DataFlowRule"/>), avec protocole, chiffrement et objets rattachés au flux (les données qu'il
    /// transporte). Un flux entre deux étapes de chaîne ou de processus n'y figure pas. Chaque ligne dit si un protocole est
    /// attendu : l'interface ne recopie pas la règle.
    /// </summary>
    public List<FlowRow> Flows(bool includeServers = false)
    {
        var settings = _repo.Metamodel.Settings;
        var rule = new DataFlowRule(_repo);
        var flows = rule.DataFlows.ToList();
        var meta = _repo.Metamodel;
        bool Server(string id) => IsActive(id) && meta.ConceptOf(TypeOf(id)) == "Node" && !meta.IsA(TypeOf(id), Roles.FileShare);
        string Label(string id) => meta.Type(TypeOf(id))?.Label ?? TypeOf(id);
        if (includeServers)
        {
            var kinds = meta.RelTypeKeysWith(Roles.Flow);
            flows.AddRange(_repo.ActiveRelationships.Where(r => kinds.Contains(r.TypeKey)
                && Server(r.SourceId) && Server(r.TargetId) && !rule.IsDataFlow(r)));
        }
        string Kind(Relationship f) => !rule.IsDataFlow(f) ? "Serveurs"
            : rule.IsApplicative(f.SourceId) && rule.IsApplicative(f.TargetId) ? "Applicatif" : "Mixte";
        var portDef = meta.Property(settings.ListeningPortsKey);
        string? Ports(string target) => portDef is { EffectiveInfrastructure: true, DataType: PropertyTypes.Text }
            && portDef.AppliesToType(TypeOf(target)) ? _repo.Objects[target].Get(portDef.Key) : null;
        var ids = flows.Select(f => f.Id).ToHashSet();
        var carried = new Dictionary<string, List<string>>();
        foreach (var r in _repo.ActiveRelationships)
        {
            var (flowId, objectId) = ids.Contains(r.TargetId) ? (r.TargetId, r.SourceId) : ids.Contains(r.SourceId) ? (r.SourceId, r.TargetId) : (null, null);
            if (flowId is null || !IsActive(objectId!)) continue;
            // Une étape technique (catalogue) réalise le flux, elle n'est pas transportée par lui.
            if (_repo.Metamodel.IsA(TypeOf(objectId!), Roles.TechnicalFlow)) continue;
            if (!carried.TryGetValue(flowId, out var list)) carried[flowId] = list = new List<string>();
            list.Add(_repo.Objects[objectId!].Name);
        }
        string? Property(Relationship r, string key) => r.Properties.FirstOrDefault(p => p.Key == key)?.Value is { Length: > 0 } v ? v : null;
        return flows.Select(f => new FlowRow(f.Id, f.Name, f.SourceId, _repo.Objects[f.SourceId].Name, f.TargetId, _repo.Objects[f.TargetId].Name,
                Property(f, settings.FlowProtocolKey), Property(f, settings.FlowEncryptionKey), carried.GetValueOrDefault(f.Id, new List<string>()), rule.ExpectsProtocol(f) || Kind(f) == "Serveurs",
                Kind(f), Label(f.SourceId), Label(f.TargetId), Ports(f.TargetId), meta.DestinationPort(f)))
            .OrderBy(f => f.SourceName).ThenBy(f => f.TargetName).ToList();
    }

    private bool IsActive(string id) => _repo.Objects.TryGetValue(id, out var o) && !o.Archived;

    /// <summary>Objets de la couche données, avec les applications qui y accèdent directement ou par un artefact qui les réalise.</summary>
    public List<DataRow> Data() =>
        _repo.ActiveObjects.Where(o => _dataTypes.Contains(o.TypeKey)).OrderBy(o => o.Name).Select(o =>
        {
            var neighbours = Neighbours(o.Id).ToList();
            var artifacts = neighbours.Where(n => _carrierTypes.Contains(TypeOf(n))).ToList();
            var applications = neighbours.Concat(artifacts.SelectMany(Neighbours)).Where(IsApplication).Distinct().Count();
            return new DataRow(o.Id, o.Name, _repo.Metamodel.Type(o.TypeKey)?.Label ?? o.TypeKey, applications, artifacts.Count, _repo.Scope?.Objects.Contains(o.Id) == true);
        }).ToList();

    /// <summary>Objets techniques, avec le nombre d'applications qu'ils portent en aval, jusqu'à trois relations de distance.</summary>
    public List<InfrastructureRow> Infrastructure()
    {
        var servers = Obsolescence.ServerTypes(_repo.Metamodel);
        var today = DateOnly.FromDateTime(DateTime.Today);
        return _repo.ActiveObjects.Where(o => _infrastructureTypes.Contains(o.TypeKey)).OrderBy(o => o.Name).Select(o =>
        {
            var end = Obsolescence.DateOf(o.Get(Obsolescence.EndOfSupport));
            var isServer = servers.Contains(o.TypeKey);
            return new InfrastructureRow(o.Id, o.Name, _repo.Metamodel.Type(o.TypeKey)?.Label ?? o.TypeKey,
                _an.Impact(o.Id, 3, "aval").Count(r => _appTypes.Contains(r.TypeKey)),
                _an.Outgoing(o.Id).Count() + _an.Incoming(o.Id).Count(),
                isServer ? Obsolescence.StateOf(end, today) : null, isServer ? end?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : null);
        }).ToList();
    }

    /// <summary>
    /// I3 (Colbert, 11/12) : l'état le plus exposé des points d'accès de chaque application. Au « tout » : internet, accès
    /// privé publié, à publier, non concerné, non renseigné. Dans une vue sans l'infrastructure, l'accès privé n'est connu
    /// que par la valeur réduite (025) : internet, accès privé publié, non accessible à distance.
    /// </summary>
    private Dictionary<string, string> Exposures()
    {
        string Of(AccessPoint p) =>
            AccessPoints.Same(p.Exposure, AccessPoints.Internet) ? AccessPoints.Internet
            : _repo.Reduced ? (p.Distance == AccessPoints.ByPrivateAccess ? "accès privé publié" : p.Distance == AccessPoints.NotRemote ? AccessPoints.NotRemote : Dashboards.NotFilled)
            : AccessPoints.Same(p.PrivateAccess, AccessPoints.Published) ? "accès privé publié"
            : AccessPoints.Same(p.PrivateAccess, AccessPoints.ToPublish) ? AccessPoints.ToPublish
            : AccessPoints.Same(p.PrivateAccess, AccessPoints.NotConcerned) ? AccessPoints.NotConcerned
            : Dashboards.NotFilled;
        return AccessPoints.Of(_repo).GroupBy(p => p.ApplicationId)
            .ToDictionary(g => g.Key, g => g.Select(Of).OrderBy(s => Array.IndexOf(Dashboards.ExposureOrder, s)).First());
    }

    /// <summary>
    /// I4 (Colbert, 11/12) : un usage est une paire distincte (application, protocole) avec une application marquée
    /// annuaire, dans un sens ou dans l'autre. Un protocole hors de la liste est « autre » ; un flux sans protocole, « non renseigné ».
    /// </summary>
    private Dictionary<string, List<string>> DirectoryUses()
    {
        var m = _repo.Metamodel;
        var directories = _repo.ActiveObjects.Where(o => _appTypes.Contains(o.TypeKey)
            && string.Equals(o.Get(ShippedProperties.Directory)?.Trim(), "oui", StringComparison.OrdinalIgnoreCase)).Select(o => o.Id).ToHashSet();
        var result = new Dictionary<string, List<string>>();
        if (directories.Count == 0) return result;
        var key = m.Settings.FlowProtocolKey;
        var known = m.Property(key)?.AllowedValues ?? new List<string>();
        foreach (var f in new DataFlowRule(_repo).DataFlows)
        {
            var other = directories.Contains(f.TargetId) ? f.SourceId : directories.Contains(f.SourceId) ? f.TargetId : null;
            if (other is null || directories.Contains(other) || !_repo.Objects.TryGetValue(other, out var app) || app.Archived || !_appTypes.Contains(app.TypeKey)) continue;
            var raw = f.Properties.FirstOrDefault(p => p.Key == key)?.Value?.Trim();
            var protocol = string.IsNullOrEmpty(raw) ? Dashboards.NotFilled
                : known.FirstOrDefault(k => string.Equals(k, raw, StringComparison.OrdinalIgnoreCase)) ?? (known.Count == 0 ? raw : Dashboards.Other);
            var list = result.TryGetValue(other, out var l) ? l : result[other] = new();
            if (!list.Contains(protocol)) list.Add(protocol);
        }
        foreach (var l in result.Values) l.Sort(StringComparer.Ordinal);
        return result;
    }
}
