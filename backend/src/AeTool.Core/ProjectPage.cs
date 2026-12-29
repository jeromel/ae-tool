namespace AeTool.Core;

/// <summary>Rôle d'un scénario retenu (031 §1), déduit, jamais saisi.</summary>
public sealed record ScenarioRole(string Kind, string? UntilScenarioId, string? UntilStepId)
{
    public const string Provisional = "provisoire", Target = "cible";
}

/// <summary>
/// 031 §1 : un scénario retenu dont une variante retenue part d'une de ses étapes est « retenu provisoire » jusqu'à la
/// première étape de cette variante ; sans variante retenue, il est « retenu cible ».
/// </summary>
public static class ScenarioRoles
{
    public static ScenarioRole? Of(Repository repo, Scenario s)
    {
        if (s.Status != ScenarioStatus.Retained) return null;
        var variant = repo.Scenarios.Values
            .Where(v => v.Status == ScenarioStatus.Retained && v.StartScenarioId == s.Id && v.Id != s.Id)
            .OrderBy(v => v.Steps.Count == 0 ? int.MaxValue : v.Steps.Min(x => x.Order)).ThenBy(v => v.Name, StringComparer.Ordinal)
            .FirstOrDefault();
        if (variant is null) return new ScenarioRole(ScenarioRole.Target, null, null);
        var first = variant.Steps.OrderBy(x => x.Order).FirstOrDefault();
        return new ScenarioRole(ScenarioRole.Provisional, variant.Id, first?.Id);
    }
}

/// <summary>Un jalon d'un scénario retenu : l'étape, le scénario qui la porte, sa date (propre, ou lue sur l'autre projet).</summary>
public sealed record Milestone(Scenario Scenario, TrajectoryStep Step, DateOnly? Date, string? AfterLabel);

public static class Milestones
{
    /// <summary>031 §2 : la date d'un jalon `After` se lit sur l'étape de l'autre projet ; sinon, sa date propre.</summary>
    public static (DateOnly? Date, string? AfterLabel) DateOf(Repository repo, TrajectoryStep step)
    {
        if (step.After is { } a && repo.Scenarios.TryGetValue(a.ScenarioId, out var other) && other.Steps.FirstOrDefault(x => x.Id == a.StepId) is { } t)
        {
            var project = repo.Objects.GetValueOrDefault(other.ProjectId)?.Name ?? other.ProjectId;
            return (t.Date, $"après « {t.Name} » de « {project} »");
        }
        return (step.Date, null);
    }

    /// <summary>
    /// Les jalons des scénarios retenus d'un projet, dans l'ordre de la frise : pour chaque scénario cible, les étapes de
    /// ses scénarios de départ jusqu'au branchement, puis les siennes. Une étape annulée n'est pas un jalon.
    /// </summary>
    public static List<Milestone> Retained(Repository repo, string projectId)
    {
        var list = new List<Milestone>();
        var seen = new HashSet<string>();
        var targets = repo.Scenarios.Values.Where(s => s.ProjectId == projectId && ScenarioRoles.Of(repo, s)?.Kind == ScenarioRole.Target)
            .OrderBy(s => s.Name, StringComparer.Ordinal);
        foreach (var target in targets)
        {
            var last = target.Steps.OrderBy(x => x.Order).LastOrDefault();
            if (last is null) continue;
            foreach (var (s, step) in ChainWithOwner(repo, target, last))
            {
                if (step.Status == "Annulée" || !seen.Add(step.Id)) continue;
                var (date, after) = DateOf(repo, step);
                list.Add(new Milestone(s, step, date, after));
            }
        }
        return list;
    }

    /// <summary>Comme <see cref="Projection.Chain"/>, avec le scénario de chaque étape, et sans écarter les étapes livrées.</summary>
    public static List<(Scenario Scenario, TrajectoryStep Step)> ChainWithOwner(Repository repo, Scenario scenario, TrajectoryStep upTo)
    {
        var parts = new List<List<(Scenario, TrajectoryStep)>>();
        var seen = new HashSet<string>();
        Scenario? current = scenario;
        var limit = upTo;
        while (current is not null && seen.Add(current.Id))
        {
            var c = current;
            parts.Add(c.Steps.Where(s => s.Order <= limit.Order).OrderBy(s => s.Order).Select(s => (c, s)).ToList());
            if (c.StartScenarioId is null || !repo.Scenarios.TryGetValue(c.StartScenarioId, out var parent)) break;
            var start = parent.Steps.FirstOrDefault(s => s.Id == c.StartStepId);
            if (start is null) break;
            current = parent; limit = start;
        }
        parts.Reverse();
        return parts.SelectMany(x => x).ToList();
    }

    /// <summary>
    /// 031 §2 : un jalon qui dépend d'une autre étape et dont la date tombe avant celle d'un jalon antérieur du même
    /// scénario (chaîne comprise) est signalé. Les dates ne sont pas recalées.
    /// </summary>
    public static List<ProjectionIssue> DateIssues(Repository repo, Scenario scenario)
    {
        var issues = new List<ProjectionIssue>();
        var last = scenario.Steps.OrderBy(x => x.Order).LastOrDefault();
        if (last is null) return issues;
        var chain = ChainWithOwner(repo, scenario, last).Where(x => x.Step.Status != "Annulée").ToList();
        for (var i = 0; i < chain.Count; i++)
        {
            var step = chain[i].Step;
            if (step.After is null || chain[i].Scenario.Id != scenario.Id) continue;
            var (date, after) = DateOf(repo, step);
            if (date is not { } d) continue;
            var earlier = chain.Take(i).Select(x => (x.Step, Date: DateOf(repo, x.Step).Date)).Where(x => x.Date is { } e && e > d)
                .OrderByDescending(x => x.Date).FirstOrDefault();
            if (earlier.Step is null) continue;
            issues.Add(new ProjectionIssue("avertissement", "jalon-avant-anterieur",
                $"« {step.Name} » a lieu {after}, le {d:dd/MM/yyyy} : avant « {earlier.Step.Name} » ({earlier.Date:dd/MM/yyyy}). Les dates ne sont pas recalées.",
                step.Id, null));
        }
        return issues;
    }
}

/// <summary>
/// 031, précision 5 : les zones de P4 et d'A2 se lisent sur l'origine de l'application (`asset.origin`). Une seule
/// fonction, pour que la carte et les points d'attention ne puissent pas se contredire.
/// </summary>
public static class Zones
{
    public const string Ours = "notre SI";
    /// <summary>Une application dont l'origine est inconnue : sa zone de P4 (A2 la dit « traversée inconnue »).</summary>
    public const string Unknown = "";
    public const string VendorPrefix = "hébergement de ", NoVendorPrefix = "SaaS, éditeur non renseigné : ";
    /// <summary>L'éditeur d'une application : deux applications SaaS du même éditeur ne traversent pas internet entre elles.</summary>
    public const string VendorProperty = "vendor.name";

    private static readonly HashSet<string> Internal = new(StringComparer.OrdinalIgnoreCase)
        { "PurchasedSoftware", "DevelopedInHouse", ShippedProperties.BusinessDeveloped, ShippedProperties.Script };

    /// <summary>
    /// La zone d'une application, ou null si son origine est vide ou inconnue (jamais « notre SI » par défaut). 0.23.1 (S1) :
    /// une zone par hébergeur. Un SaaS est chez son éditeur (« hébergement de Novadesk ») ; sans éditeur renseigné, il a sa
    /// propre zone : deux SaaS sans éditeur ne se fondent jamais dans une même zone.
    /// </summary>
    public static string? Of(ArchObject o)
    {
        var origin = o.Get(StepGrid.OriginProperty)?.Trim();
        if (string.IsNullOrEmpty(origin)) return null;
        if (string.Equals(origin, "SaaS", StringComparison.OrdinalIgnoreCase))
            return o.Get(VendorProperty)?.Trim() is { Length: > 0 } v ? VendorPrefix + v : NoVendorPrefix + o.Name;
        return Internal.Contains(origin) ? Ours : null;
    }

    /// <summary>Vrai pour une zone d'hébergement d'un éditeur (avec ou sans éditeur renseigné).</summary>
    public static bool IsSaaS(string? zone) => zone is not null && (zone.StartsWith(VendorPrefix, StringComparison.Ordinal) || zone.StartsWith(NoVendorPrefix, StringComparison.Ordinal));
}

/// <summary>
/// 031, précision 4 : le périmètre d'un projet. Les objets touchés par ses scénarios retenus, leurs voisins immédiats dans
/// l'existant et au SI projeté de chaque jalon ; les objets touchés par un scénario écarté, nommés seulement ; les étapes
/// des autres projets dont dépend un jalon, sans leurs objets.
/// </summary>
public sealed class ProjectScope
{
    public required string ProjectId { get; init; }
    /// <summary>Objets et relations touchés par les scénarios retenus (identifiant de changement pour une relation ajoutée).</summary>
    public required HashSet<string> Touched { get; init; }
    /// <summary>Touchés, voisins immédiats, et les relations qui les relient (une relation vers une relation comprise).</summary>
    public required HashSet<string> Ids { get; init; }
    /// <summary>Objets touchés par un scénario écarté seulement : nommés dans P2, sans leurs voisins.</summary>
    public required HashSet<string> RejectedOnly { get; init; }
    public required List<Milestone> Milestones { get; init; }

    public bool Contains(string id) => Ids.Contains(id);

    public static ProjectScope Build(Repository repo, string projectId)
    {
        var scenarios = repo.Scenarios.Values.Where(s => s.ProjectId == projectId).ToList();
        var retained = scenarios.Where(s => s.Status == ScenarioStatus.Retained).ToList();
        var milestones = AeTool.Core.Milestones.Retained(repo, projectId);
        var projections = milestones.Select(m => Projection.Build(repo, m.Scenario.Id, m.Step.Id).Repo).ToList();
        var states = new List<Repository> { repo };
        states.AddRange(projections);

        var touched = new HashSet<string>();
        foreach (var s in retained) touched.UnionWith(TouchedBy(s));
        var rejected = new HashSet<string>();
        foreach (var s in scenarios.Where(s => s.Status == ScenarioStatus.Rejected)) rejected.UnionWith(TouchedBy(s));
        rejected.ExceptWith(touched);

        var ids = new HashSet<string>(touched);
        foreach (var state in states)
            foreach (var r in state.Relationships.Values)
            {
                // Une relation qui touche un élément touché fait entrer l'élément d'en face : c'est le voisin immédiat.
                if (!touched.Contains(r.SourceId) && !touched.Contains(r.TargetId) && !touched.Contains(r.Id)) continue;
                if (r.Archived && state.Projection?.ContainsKey(r.Id) != true) continue;
                ids.Add(r.Id); ids.Add(r.SourceId); ids.Add(r.TargetId);
            }
        // Les relations qui en visent une du périmètre (un flux « passe par » un chemin) : la relation et son autre extrémité.
        foreach (var state in states)
            foreach (var r in state.Relationships.Values.Where(r => !r.Archived || state.Projection?.ContainsKey(r.Id) == true))
                if (touched.Contains(r.SourceId) || touched.Contains(r.TargetId)
                    || (ids.Contains(r.SourceId) && state.Relationships.ContainsKey(r.SourceId))
                    || (ids.Contains(r.TargetId) && state.Relationships.ContainsKey(r.TargetId)))
                { ids.Add(r.Id); ids.Add(r.SourceId); ids.Add(r.TargetId); }
        // 031b : le projet est de son périmètre (sa fiche, la liste « Projets » et le nom de l'export d'une vue sur lui).
        ids.Add(projectId);
        return new ProjectScope { ProjectId = projectId, Touched = touched, Ids = ids, RejectedOnly = rejected, Milestones = milestones };
    }

    /// <summary>
    /// Ce qu'un scénario touche : les objets et relations que ses changements ajoutent, modifient, retirent ou remplacent.
    /// Les extrémités d'une relation touchée n'en font pas partie : ce sont ses voisins immédiats.
    /// </summary>
    public static HashSet<string> TouchedBy(Scenario s)
    {
        var set = new HashSet<string>();
        foreach (var c in s.Steps.SelectMany(x => x.Changes))
        {
            if (c.ElementId is { } e) set.Add(e);
            if (c.ReplacementId is { } rep) set.Add(rep);
            if (c.Relation is not null) set.Add(c.Id);
        }
        // 042 : un élément du plan reconnu dans l'existant y porte un autre identifiant.
        foreach (var p in s.Steps.Select(x => x.Publication).OfType<StepPublication>()) set.UnionWith(p.Aliases.Values);
        return set;
    }

    /// <summary>Le référentiel réduit au périmètre : objets et relations du périmètre seulement (pour une vue, après la projection).</summary>
    public Repository Restrict(Repository r) => new()
    {
        ModelId = r.ModelId, ModelName = r.ModelName, Language = r.Language, SchemaLocation = r.SchemaLocation, Metamodel = r.Metamodel,
        Objects = r.Objects.Where(kv => Ids.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value),
        Relationships = r.Relationships.Where(kv => Ids.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value),
        Scenarios = r.Scenarios, Projection = r.Projection, Replacements = r.Replacements,
    };
}

/// <summary>Un point d'attention de P6, calculé sur le SI projeté à un jalon (031 §4). Rien n'y est saisi.</summary>
/// <param name="Subject">Ce dont parle le point (le chemin d'A1, l'application d'E2), pour regrouper les jalons ; <paramref name="Count"/> : son nombre.</param>
public sealed record AttentionPoint(string Code, string StepId, string Message, List<string> Ids, string? Subject = null, int? Count = null);

public static class Attention
{
    public const string UnknownCrossing = "traversée inconnue : origine non renseignée";

    /// <summary>
    /// Tous les points d'attention du projet, jalon par jalon. Chaque jalon est projeté sur le SI entier, puis les règles
    /// ne retiennent que ce qui touche le périmètre : projeté puis filtré, jamais l'inverse (012 point 3). Filtrer d'abord
    /// ferait perdre ce qui est hors du périmètre mais compte pour une règle (le socle d'un voisin, le maître d'une donnée).
    /// </summary>
    public static List<AttentionPoint> Of(Repository repo, ProjectScope scope, DateOnly today)
    {
        var points = new List<AttentionPoint>();
        foreach (var m in scope.Milestones)
        {
            var p = Projection.Build(repo, m.Scenario.Id, m.Step.Id);
            var explicitRemovals = Milestones.ChainWithOwner(repo, m.Scenario, m.Step)
                .SelectMany(x => x.Step.Changes).Where(c => c.Op == ChangeOps.Remove && c.ElementId is not null).Select(c => c.ElementId!).ToHashSet();
            points.AddRange(Evaluate(p.Repo, p.Marks, ProjectPage.WithReused(p.Repo, p.Marks).Keys.ToHashSet(), explicitRemovals, scope, m.Step.Id, today));
        }
        return points;
    }

    /// <param name="touched">Ce que le projet a marqué (+, ~, −) jusqu'à ce jalon : les écarts aux principes (E1 à E3) ne visent
    /// que cela, les voisins restent sans écart (0.23.1, S3).</param>
    private static List<AttentionPoint> Evaluate(Repository r, Dictionary<string, string> marks, HashSet<string> touched, HashSet<string> explicitRemovals,
                                                 ProjectScope scope, string stepId, DateOnly today)
    {
        var meta = r.Metamodel;
        var flowTypes = meta.RelTypeKeysWith(Roles.Flow);
        var pathTypes = meta.Transcoding.Elements.Where(e => e.ArchimateType == "Path").Select(e => e.TypeKey).ToHashSet();
        var apps = meta.TypeKeysWith(Roles.Application);
        var dataTypes = meta.TypeKeysWith(Roles.Data);
        bool Active(string id) => r.Objects.TryGetValue(id, out var o) ? !o.Archived : r.Relationships.TryGetValue(id, out var x) && !x.Archived;
        string Name(string id) => r.Objects.TryGetValue(id, out var o) ? o.Name : r.Relationships.TryGetValue(id, out var x) ? FlowName(x) : id;
        string FlowName(Relationship f) =>
            $"{(r.Objects.TryGetValue(f.SourceId, out var s) ? s.Name : f.SourceId)} → {(r.Objects.TryGetValue(f.TargetId, out var t) ? t.Name : f.TargetId)}"
            + (f.Name is { Length: > 0 } n ? $" ({n})" : "");

        var flows = r.Relationships.Values.Where(x => !x.Archived && flowTypes.Contains(x.TypeKey)).ToList();
        var flowIds = flows.Select(f => f.Id).ToHashSet();
        // Ce qui est relié à un flux, quel que soit le sens : chemins par lesquels il passe, données qu'il porte.
        var linked = new Dictionary<string, List<string>>();
        foreach (var x in r.Relationships.Values.Where(x => !x.Archived))
        {
            var (flowId, other) = flowIds.Contains(x.SourceId) ? (x.SourceId, x.TargetId) : flowIds.Contains(x.TargetId) ? (x.TargetId, x.SourceId) : (null, null);
            if (flowId is null || !Active(other!)) continue;
            if (!linked.TryGetValue(flowId, out var l)) linked[flowId] = l = new();
            l.Add(other!);
        }
        bool IsPath(string id) => r.Objects.TryGetValue(id, out var o) && pathTypes.Contains(o.TypeKey);
        bool IsData(string id) => r.Objects.TryGetValue(id, out var o) && dataTypes.Contains(o.TypeKey);
        List<string> PathsOf(string flowId) => linked.GetValueOrDefault(flowId)?.Where(IsPath).ToList() ?? new();
        List<string> DataOf(string flowId) => linked.GetValueOrDefault(flowId)?.Where(IsData).ToList() ?? new();

        var points = new List<AttentionPoint>();
        void Add(string code, string message, params string[] ids) => points.Add(new AttentionPoint(code, stepId, message, ids.ToList()));
        void AddCounted(string code, string message, string subject, int count, params string[] ids) =>
            points.Add(new AttentionPoint(code, stepId, message, ids.ToList(), subject, count));
        var inScopeFlows = flows.Where(f => scope.Contains(f.Id)).OrderBy(FlowName, StringComparer.CurrentCulture).ToList();

        // A1 et A3 : les flux qui traversent chaque chemin du périmètre ; un chemin sans flux, « à retirer ? ».
        foreach (var path in r.Objects.Values.Where(o => !o.Archived && pathTypes.Contains(o.TypeKey) && scope.Contains(o.Id)).OrderBy(o => o.Name))
        {
            var crossing = flows.Where(f => PathsOf(f.Id).Contains(path.Id)).ToList();
            if (crossing.Count > 0)
                AddCounted("A1", $"{path.Name} : {crossing.Count} flux le traversent.", path.Name, crossing.Count, crossing.Select(f => f.Id).Prepend(path.Id).ToArray());
            else
                Add("A3", $"{path.Name} ne porte plus aucun flux : à retirer ?", path.Id);
        }

        // A2 : un flux entre l'hébergement d'un éditeur et notre SI, sans chemin, traverse internet. L'inconnu se dit.
        foreach (var f in inScopeFlows)
        {
            if (!r.Objects.TryGetValue(f.SourceId, out var a) || !r.Objects.TryGetValue(f.TargetId, out var b)) continue;
            if (!apps.Contains(a.TypeKey) || !apps.Contains(b.TypeKey) || PathsOf(f.Id).Count > 0) continue;
            var (za, zb) = (Zones.Of(a), Zones.Of(b));
            if (za is null || zb is null)
            {
                // L'inconnu ne se tait pas, même aux deux bouts (contrôle de Colbert, 031a).
                var unknown = string.Join(", ", new[] { a, b }.Where(o => Zones.Of(o) is null).Select(o => o.Name));
                Add("A2", $"{FlowName(f)} : {UnknownCrossing} ({unknown}).", f.Id);
                continue;
            }
            if (za == zb) continue;
            if (!Zones.IsSaaS(za) || !Zones.IsSaaS(zb)) Add("A2", $"{FlowName(f)} : traverse internet, sans chemin. À faire passer par un chemin, ou à justifier.", f.Id);
            else
            {
                // Deux applications SaaS, chez deux hébergeurs : le même éditeur seul garde le flux chez lui (même zone).
                var missing = string.Join(", ", new[] { a, b }.Where(o => string.IsNullOrWhiteSpace(o.Get(Zones.VendorProperty))).Select(o => o.Name));
                Add("A2", $"{FlowName(f)} : traverse internet d'un éditeur à l'autre, sans chemin{(missing.Length > 0 ? $" (éditeur non renseigné : {missing})" : "")}. À faire passer par un chemin, ou à justifier.", f.Id);
            }
        }

        // A4 et E1 : les données portées par les flux du périmètre.
        var withoutData = new List<string>();
        foreach (var f in inScopeFlows)
        {
            var data = DataOf(f.Id);
            if (data.Count == 0) { withoutData.Add(f.Id); continue; }
            foreach (var d in data)
            {
                var o = r.Objects[d];
                if (string.Equals(o.Get(CatalogueModel.DataPersonal)?.Trim(), "Oui", StringComparison.OrdinalIgnoreCase))
                    Add("A4", $"{FlowName(f)} porte une donnée personnelle : {o.Name}.", f.Id, d);
                if (touched.Contains(f.Id) && DataMasters.Masters(r, d).Count == 0)
                    Add("E1", $"{FlowName(f)} porte « {o.Name} », donnée sans maître.", f.Id, d);
            }
        }
        // Le risque de la 031 : un flux sans donnée associée ne déclenche ni A4 ni E1. La page le dit plutôt que de se taire.
        if (withoutData.Count > 0)
            AddCounted("sans-donnee", $"{withoutData.Count} flux sans donnée associée : A4 et E1 ne peuvent rien en dire.", "flux", withoutData.Count, withoutData.ToArray());

        // A5 : une application ou un hébergement retirés dont des relations ne tombent que par ce retrait (non retirées pour elles-mêmes).
        foreach (var gone in r.Objects.Values.Where(o => o.Archived && explicitRemovals.Contains(o.Id) && scope.Contains(o.Id)))
        {
            var still = r.Relationships.Values.Where(x => (x.SourceId == gone.Id || x.TargetId == gone.Id) && marks.GetValueOrDefault(x.Id) == ProjectionMarks.Removed
                                                         && !explicitRemovals.Contains(x.Id) && Active(x.SourceId == gone.Id ? x.TargetId : x.SourceId)).ToList();
            if (still.Count > 0)
                Add("A5", $"{gone.Name} est retiré alors qu'il a encore {still.Count} relation(s) active(s) : {string.Join(", ", still.Select(x => Name(x.SourceId == gone.Id ? x.TargetId : x.SourceId)).Distinct())}.",
                    still.Select(x => x.Id).Prepend(gone.Id).ToArray());
        }

        // E2 et E3 : les applications que le projet touche (S3) ; ses voisins n'ont pas d'écart.
        var socles = Obsolescence.Socles(r);
        foreach (var app in r.Objects.Values.Where(o => !o.Archived && apps.Contains(o.TypeKey) && scope.Contains(o.Id) && touched.Contains(o.Id)).OrderBy(o => o.Name, StringComparer.CurrentCulture))
        {
            // Une application SaaS n'a pas de socle à nous : la règle ne s'y applique pas (031 §4).
            if (!Zones.IsSaaS(Zones.Of(app)) && Obsolescence.For(r, socles.GetValueOrDefault(app.Id) ?? new(), today).State == Obsolescence.Unknown)
                AddCounted("E2", $"{app.Name} n'a pas d'échéance de socle connue.", app.Name, 1, app.Id);
            foreach (var ap in AccessPoints.Of(r, app.Id).Where(a => AccessPoints.Same(a.Exposure, AccessPoints.Internet) && string.IsNullOrWhiteSpace(a.PrivateAccess)))
                Add("E3", $"{app.Name} est exposée à internet ({ap.Name}) sans accès privé décidé.", app.Id, ap.Id);
        }
        return points;
    }
}

/// <summary>
/// 031a : les données de la page d'un projet (P1 à P6), sans dessin. P4 reçoit, par jalon, les éléments du périmètre avec
/// leur couche et leur marque : 031b les dessine.
/// </summary>
public static class ProjectPage
{
    public sealed record Header(string Id, string Name, string? Code, string? Status, string? Documentation, string Retained, string? Owner = null);
    public sealed record Until(string ScenarioName, string? StepName, DateOnly? Date);
    public sealed record ScenarioLine(string Id, string Name, string Status, string? Description, string? Motif, string? Role, Until? Until,
                                      string? StartLabel, List<string> TouchedNames, string Verdict = "");

    /// <summary>
    /// Arbitrage du 12/12 (voie (a) de Colbert) : la cible est déduite, faute d'intention saisie ; la page le dit. L'intention
    /// explicite viendra avec le registre des décisions (lot 2).
    /// </summary>
    public const string DeducedTarget = "cible déduite, à confirmer";

    public static string VerdictOf(string status, string? role) => role switch
    {
        ScenarioRole.Target => $"retenu, {DeducedTarget}",
        ScenarioRole.Provisional => "retenu provisoire",
        _ => status == ScenarioStatus.Rejected ? "écarté" : status.ToLowerInvariant(),
    };
    public sealed record MilestoneLine(string ScenarioId, string ScenarioName, string StepId, string StepName, string? Status, DateOnly? Date, string? AfterLabel);
    /// <param name="ElementId">L'objet existant que le changement vise, pour le lien vers sa fiche ; null pour une relation ou un objet envisagé.</param>
    /// <param name="What">Pour une modification : ce qui change, par les libellés des propriétés, sans leurs valeurs (« éditeur et contrat »).</param>
    /// <param name="Common">Vrai si chaque scénario compté du projet porte ce changement (0.23.1, S2) : P5 écrit « commun ».</param>
    public sealed record ChangeLine(string ChangeId, string Sign, string Action, string Element, string StepId, string StepName, string ScenarioName,
                                    string? ElementId = null, string? What = null, bool Common = false, string? TypeLabel = null, string? Concept = null);
    /// <param name="Since">Sans marque à ce jalon, le nom du jalon qui a marqué l'élément plus tôt (« (J1) ») ; null sinon.</param>
    /// <param name="Band">La bande de P4 (031 §5) : « metier », « applications » ou « infrastructure » ; null hors des trois couches.</param>
    public sealed record Item(string Id, string Kind, string Name, string TypeKey, string Layer, string? Mark, bool Touched,
                              string? SourceId = null, string? TargetId = null, string? Zone = null, string? Band = null, string? Since = null);

    public const string BandBusiness = "metier", BandApplications = "applications", BandInfrastructure = "infrastructure";

    /// <summary>La bande d'un type : l'infrastructure (024) d'abord, puis la couche du métamodèle. Rien ne se saisit.</summary>
    public static string? BandOf(Metamodel m, string typeKey) =>
        ReadScope.IsInfrastructureType(m, typeKey) ? BandInfrastructure
        : m.LayerOf(typeKey) switch { "metier" or "strategie" => BandBusiness, "applicative" or "fonctionnelle" or "donnees" => BandApplications, _ => null };
    public sealed record State(string StepId, string StepName, List<Item> Items, Dictionary<string, int> ChangesByLayer, List<ProjectionIssue> Issues);
    public sealed record Page(Header Project, List<ScenarioLine> Scenarios, List<MilestoneLine> Milestones, List<ProjectionIssue> DateIssues,
                              List<ChangeLine> Changes, List<AttentionPoint> Attention, List<State> States, List<string>? FlowTypes = null);

    private static string Sign(string op) => op switch { ChangeOps.Add => "+", ChangeOps.Remove => "−", _ => "~" };

    /// <summary>Le texte de remplacement d'une modification dont aucune propriété ne passe par la vue.</summary>
    public const string HiddenProperties = "propriétés hors de cette vue";

    /// <param name="view">Le filtre de la vue de la requête, ou null au « tout ». Les règles se calculent sur le SI entier ;
    /// ce que la page écrit d'une propriété passe par la vue (contrôle de Colbert, 031a) : une clé retirée ne s'écrit pas.</param>
    public static Page? Build(Repository repo, string projectId, DateOnly today, ViewFilter? view = null)
    {
        if (!repo.Objects.TryGetValue(projectId, out var project) || project.Archived || !repo.Metamodel.IsA(project.TypeKey, Roles.Project)) return null;
        var scenarios = repo.Scenarios.Values.Where(s => s.ProjectId == projectId && s.Status != ScenarioStatus.Draft)
            .OrderBy(s => s.Name, StringComparer.CurrentCulture).ToList();
        var scope = ProjectScope.Build(repo, projectId);
        var allKeys = scenarios.SelectMany(s => s.Steps).SelectMany(s => s.Changes).SelectMany(c => c.Set ?? new()).Select(v => v.Key).ToList();
        var hidden = view is null ? new HashSet<string>() : ReadScope.RemovedKeys(repo, view, allKeys);
        // Un lien ne sort d'une vue que web et coché : la page n'écrit pas sa valeur.
        if (view is not null) hidden.UnionWith(ReadScope.LinkKeys(repo.Metamodel));
        var names = new Names(repo, scenarios, hidden);

        ScenarioLine Line(Scenario s)
        {
            var role = ScenarioRoles.Of(repo, s);
            Until? until = null;
            if (role?.UntilScenarioId is { } us && repo.Scenarios.TryGetValue(us, out var v))
            {
                var step = v.Steps.FirstOrDefault(x => x.Id == role.UntilStepId);
                until = new Until(v.Name, step?.Name, step is null ? null : Milestones.DateOf(repo, step).Date);
            }
            var start = s.StartScenarioId is { } sid && repo.Scenarios.TryGetValue(sid, out var parent)
                ? $"part de « {parent.Name} › {parent.Steps.FirstOrDefault(x => x.Id == s.StartStepId)?.Name} »" : null;
            // Un scénario écarté nomme ce qu'il touchait, sans ses voisins (031, précision 4).
            var touched = s.Status == ScenarioStatus.Rejected
                ? ProjectScope.TouchedBy(s).Select(names.Of).Distinct().OrderBy(n => n, StringComparer.CurrentCulture).ToList() : new List<string>();
            return new ScenarioLine(s.Id, s.Name, s.Status, s.Description, s.Motif, role?.Kind, until, start, touched, VerdictOf(s.Status, role?.Kind));
        }
        var lines = scenarios.Select(Line).ToList();

        var milestones = scope.Milestones.Select(m => new MilestoneLine(m.Scenario.Id, m.Scenario.Name, m.Step.Id, m.Step.Name, m.Step.Status, m.Date, m.AfterLabel)).ToList();
        var retained = RetainedSentence(repo, scenarios);

        // P5 : les changements des scénarios retenus, dans l'ordre des jalons. 0.23.1 (R1, revue de Camille) : une ligne par
        // flux ; le chemin par lequel il passe et les données qu'il porte s'y écrivent, au lieu de lignes « passe par » et
        // « est associé à » imbriquées.
        var common = Common.Of(repo, projectId);
        var flowKinds = repo.Metamodel.RelTypeKeysWith(Roles.Flow);
        var pathKinds = repo.Metamodel.Transcoding.Elements.Where(e => e.ArchimateType == "Path").Select(e => e.TypeKey).ToHashSet();
        var dataKinds = repo.Metamodel.TypeKeysWith(Roles.Data);
        var envisionedAll = scenarios.SelectMany(s => Projection.ScenariosOf(repo, s)).SelectMany(s => s.Envisioned)
            .GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.First().Value);
        var plannedAll = scenarios.SelectMany(s => Projection.ScenariosOf(repo, s)).SelectMany(s => s.Steps).SelectMany(s => s.Changes)
            .Where(c => c.Relation is not null).GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());
        string? TypeOf(string id) => repo.Objects.TryGetValue(id, out var o) ? o.TypeKey : envisionedAll.TryGetValue(id, out var e) ? e.TypeKey : null;
        bool IsFlow(string id) => repo.Relationships.TryGetValue(id, out var x) ? flowKinds.Contains(x.TypeKey)
            : plannedAll.TryGetValue(id, out var c) && flowKinds.Contains(c.Relation!.TypeKey);
        var changes = new List<ChangeLine>();
        foreach (var m in scope.Milestones.Where(m => m.Scenario.ProjectId == projectId))
        {
            // Les associations d'un flux à un chemin ou à une donnée : rangées sous leur flux.
            var folded = new Dictionary<string, (List<string> Paths, List<string> Data, List<TrajectoryChange> Changes)>();
            var kept = new List<TrajectoryChange>();
            foreach (var c in m.Step.Changes)
            {
                if (c.Relation is { } rel && c.Op is ChangeOps.Add && !flowKinds.Contains(rel.TypeKey))
                {
                    var (flow, other) = IsFlow(rel.SourceId) ? (rel.SourceId, rel.TargetId) : IsFlow(rel.TargetId) ? (rel.TargetId, rel.SourceId) : (null, null);
                    var t = other is null ? null : TypeOf(other);
                    if (flow is not null && t is not null && (pathKinds.Contains(t) || dataKinds.Contains(t)))
                    {
                        if (!folded.TryGetValue(flow, out var f)) folded[flow] = f = (new(), new(), new());
                        (pathKinds.Contains(t) ? f.Paths : f.Data).Add(names.Of(other!));
                        f.Changes.Add(c);
                        continue;
                    }
                }
                kept.Add(c);
            }
            string Suffix(string flow) => folded.TryGetValue(flow, out var f)
                ? (f.Paths.Count > 0 ? $", par {string.Join(", ", f.Paths)}" : "") + (f.Data.Count > 0 ? $" · données : {string.Join(", ", f.Data)}" : "") : "";
            var used = new HashSet<string>();
            foreach (var c in kept)
            {
                var flow = c.Op == ChangeOps.Add && c.Relation is not null ? c.Id : c.ElementId;
                var suffix = flow is not null && c.Op == ChangeOps.Add ? Suffix(flow) : "";
                if (flow is not null && suffix.Length > 0) used.Add(flow);
                var isCommon = common.Contains(c) && (flow is null || !folded.TryGetValue(flow, out var ff) || ff.Changes.All(common.Contains));
                var key = c.ElementId is { } id ? TypeOf(id) : null;
                var relation = c.Relation?.TypeKey ?? (flow is null ? null :
                    repo.Relationships.GetValueOrDefault(flow)?.TypeKey ?? plannedAll.GetValueOrDefault(flow)?.Relation?.TypeKey);
                var meta = repo.Metamodel;
                var label = key is not null ? meta.Type(key)?.Label ?? key
                    : relation is not null ? meta.RelType(relation)?.Label ?? relation : "Type inconnu";
                var concept = key is not null ? meta.ConceptOf(key) : relation is not null && flowKinds.Contains(relation) ? "Flow" : "Relationship";
                if (relation is not null) label = (concept == "Flow" ? "Flux" : "Relation") + " · " + label;
                changes.Add(new ChangeLine(c.Id, Sign(c.Op), c.Op, names.OfChange(c) + suffix, m.Step.Id, m.Step.Name, m.Scenario.Name,
                    c.ElementId is { } e && repo.Objects.ContainsKey(e) ? e : null, c.Op == ChangeOps.Modify ? names.What(c.Set) : null, isCommon, label, concept));
            }
            // Un flux existant que le projet fait passer par un chemin (ou associe à une donnée) : sa ligne, « ~ ».
            foreach (var (flow, f) in folded.Where(kv => !used.Contains(kv.Key)))
                changes.Add(new ChangeLine(f.Changes[0].Id, "~", ChangeOps.Modify, names.Of(flow) + Suffix(flow), m.Step.Id, m.Step.Name, m.Scenario.Name,
                    null, null, f.Changes.All(common.Contains), "Flux", "Flow"));
        }

        var dateIssues = scenarios.Where(s => s.Status == ScenarioStatus.Retained).SelectMany(s => Milestones.DateIssues(repo, s)).ToList();
        var attention = Attention.Of(repo, scope, today);

        // P4, jalon par jalon (contrôle de Colbert, 031 Précisions point 8) : la marque d'un élément dit ce que CE jalon change,
        // par rapport au jalon précédent de sa chaîne (à l'existant pour le premier). Une marque posée plus tôt donne
        // « Since » (le jalon qui l'a posée). Les voisins sont ceux de ce jalon, sur le SI projeté à ce jalon.
        var states = new List<State>();
        var cumulative = new Dictionary<string, Dictionary<string, string>>();
        var since = new Dictionary<string, Dictionary<string, string>>();
        foreach (var m in scope.Milestones)
        {
            var p = Projection.Build(repo, m.Scenario.Id, m.Step.Id);
            var r = p.Repo;
            var marks = WithReused(r, p.Marks);
            var previous = Milestones.ChainWithOwner(repo, m.Scenario, m.Step).Select(x => x.Step.Id)
                .TakeWhile(id => id != m.Step.Id).LastOrDefault(cumulative.ContainsKey);
            var before = previous is null ? new Dictionary<string, string>() : cumulative[previous];
            var origin = previous is null ? new Dictionary<string, string>() : new Dictionary<string, string>(since[previous]);
            // Ce que ce jalon vise lui-même : un objet modifié à J1 puis à J2 porte « ~ » aux deux.
            var aimed = new HashSet<string>();
            foreach (var c in m.Step.Changes)
            {
                if (c.ElementId is { } e) aimed.Add(e);
                // Une relation ajoutée vise aussi la relation qu'elle cite (le flux « passe par » le VPN), jamais l'objet à son bout.
                if (c.Relation is { } rel) { aimed.Add(c.Id); foreach (var end in new[] { rel.SourceId, rel.TargetId }) if (r.Relationships.ContainsKey(end)) aimed.Add(end); }
            }
            string? StepMark(string id)
            {
                var now = marks.GetValueOrDefault(id);
                if (now is null) return null;
                if (before.GetValueOrDefault(id) != now) return now;
                return now == ProjectionMarks.Modified && aimed.Contains(id) ? now : null;
            }
            foreach (var (id, mark) in marks)
                if (before.GetValueOrDefault(id) != mark || !origin.ContainsKey(id)) origin[id] = m.Step.Name;

            bool Present(string id) => r.Objects.TryGetValue(id, out var o) ? !o.Archived : r.Relationships.TryGetValue(id, out var x) && !x.Archived;
            bool Gone(string id) => marks.GetValueOrDefault(id) == ProjectionMarks.Removed && before.GetValueOrDefault(id) == ProjectionMarks.Removed;
            var core = scope.Ids.Where(id => !Gone(id) && (Present(id) ? scope.Touched.Contains(id) || marks.ContainsKey(id) : StepMark(id) is not null)).ToHashSet();
            var shown = new HashSet<string>(core);
            // Une relation retirée à ce jalon garde ses extrémités : l'envoi retiré vers le relais se dessine barré.
            foreach (var id in core) if (r.Relationships.TryGetValue(id, out var gone) && gone.Archived)
                foreach (var end in new[] { gone.SourceId, gone.TargetId }) if (scope.Ids.Contains(end) && !Gone(end)) shown.Add(end);
            var active = r.Relationships.Values.Where(x => !x.Archived && scope.Ids.Contains(x.Id)).ToList();
            foreach (var x in active.Where(x => core.Contains(x.SourceId) || core.Contains(x.TargetId)))
                foreach (var id in new[] { x.Id, x.SourceId, x.TargetId }) if (scope.Ids.Contains(id) && !Gone(id)) shown.Add(id);
            // Les relations qui en visent une montrée (un flux « passe par » un chemin, une donnée portée par un flux).
            foreach (var x in active.Where(x => (shown.Contains(x.SourceId) && r.Relationships.ContainsKey(x.SourceId)) || (shown.Contains(x.TargetId) && r.Relationships.ContainsKey(x.TargetId))))
                foreach (var id in new[] { x.Id, x.SourceId, x.TargetId }) if (scope.Ids.Contains(id) && !Gone(id)) shown.Add(id);

            var items = new List<Item>();
            foreach (var id in shown)
            {
                var mark = StepMark(id);
                var earlier = mark is null && marks.ContainsKey(id) ? origin.GetValueOrDefault(id) : null;
                if (r.Objects.TryGetValue(id, out var o))
                {
                    if (o.Archived && mark is null) continue;
                    items.Add(new Item(id, "objet", o.Name, o.TypeKey, r.Metamodel.LayerOf(o.TypeKey), mark, scope.Touched.Contains(id),
                        Zone: r.Metamodel.IsA(o.TypeKey, Roles.Application) ? Zones.Of(o) ?? Zones.Unknown : null, Band: BandOf(r.Metamodel, o.TypeKey), Since: earlier));
                }
                else if (r.Relationships.TryGetValue(id, out var x))
                {
                    if (x.Archived && mark is null) continue;
                    items.Add(new Item(id, "relation", x.Name ?? "", x.TypeKey, "relation", mark, scope.Touched.Contains(id), x.SourceId, x.TargetId, Since: earlier));
                }
            }
            items = items.OrderBy(i => i.Kind).ThenBy(i => i.Name, StringComparer.CurrentCulture).ToList();
            // Chaque couche dit son nombre de changements à CE jalon, pour qu'une couche non cochée ne cache rien en silence
            // (maquette §4). Les objets par leur bande, les flux dans « Applications et données » ; une association ne compte pas.
            var flowTypes = r.Metamodel.RelTypeKeysWith(Roles.Flow);
            var byLayer = items.Where(i => i.Mark is not null)
                .Select(i => i.Kind == "objet" ? i.Band : flowTypes.Contains(i.TypeKey) ? BandApplications : null)
                .Where(b => b is not null).GroupBy(b => b!).ToDictionary(g => g.Key, g => g.Count());
            foreach (var band in new[] { BandBusiness, BandApplications, BandInfrastructure }) byLayer.TryAdd(band, 0);
            states.Add(new State(m.Step.Id, m.Step.Name, items, byLayer, p.Issues));
            cumulative[m.Step.Id] = marks;
            since[m.Step.Id] = origin;
        }
        var header = new Header(project.Id, project.Name, project.Get("project.id"), project.Get("project.status"), project.Documentation, retained, project.Owner);
        return new Page(header, lines, milestones, dateIssues, changes, attention, states, repo.Metamodel.RelTypeKeysWith(Roles.Flow).OrderBy(k => k, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// 031 §1 : une relation existante que le projet réutilise (un flux associé au VPN) est « modifiée ». La projection ne
    /// la marque pas, puisqu'aucun changement ne la vise : elle gagne, ou perd, une relation qui la cite.
    /// </summary>
    public static Dictionary<string, string> WithReused(Repository r, Dictionary<string, string> marks)
    {
        var result = new Dictionary<string, string>(marks);
        foreach (var (id, mark) in marks)
        {
            if (mark is not (ProjectionMarks.Added or ProjectionMarks.Removed) || !r.Relationships.TryGetValue(id, out var x)) continue;
            foreach (var end in new[] { x.SourceId, x.TargetId })
                if (!result.ContainsKey(end) && r.Relationships.TryGetValue(end, out var e) && !e.Archived)
                    result[end] = ProjectionMarks.Modified;
        }
        return result;
    }

    /// <summary>« Retenu : S2 jusqu'à « J2 », puis S3 », lu sur les rôles déduits.</summary>
    private static string RetainedSentence(Repository repo, List<Scenario> scenarios)
    {
        var retained = scenarios.Where(s => s.Status == ScenarioStatus.Retained).ToList();
        if (retained.Count == 0) return "Aucun scénario retenu.";
        var parts = new List<string>();
        foreach (var s in retained.OrderBy(s => ScenarioRoles.Of(repo, s)?.Kind == ScenarioRole.Target ? 1 : 0).ThenBy(s => s.Name, StringComparer.CurrentCulture))
        {
            var role = ScenarioRoles.Of(repo, s)!;
            if (role.Kind == ScenarioRole.Target) { parts.Add($"{(parts.Count == 0 ? "" : "puis ")}{s.Name} ({DeducedTarget})"); continue; }
            var until = role.UntilScenarioId is { } u && repo.Scenarios.TryGetValue(u, out var v) ? v.Steps.FirstOrDefault(x => x.Id == role.UntilStepId) : null;
            parts.Add(until is null ? s.Name : $"{s.Name} jusqu'à « {until.Name} »");
        }
        return "Retenu : " + string.Join(", ", parts);
    }

    /// <summary>Les noms d'un objet, d'une relation ou d'une relation ajoutée par un scénario (désignée par son changement).</summary>
    private sealed class Names(Repository repo, List<Scenario> scenarios, HashSet<string> hidden)
    {
        private readonly Dictionary<string, ArchObject> _envisioned = scenarios.SelectMany(s => Projection.ScenariosOf(repo, s))
            .SelectMany(s => s.Envisioned).GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.First().Value);
        private readonly Dictionary<string, TrajectoryChange> _planned = scenarios.SelectMany(s => Projection.ScenariosOf(repo, s))
            .SelectMany(s => s.Steps).SelectMany(s => s.Changes).Where(c => c.Relation is not null).GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());

        public string Of(string id) =>
            repo.Objects.TryGetValue(id, out var o) ? o.Name
            : _envisioned.TryGetValue(id, out var e) ? e.Name
            : repo.Relationships.TryGetValue(id, out var r) ? Relation(r.TypeKey, r.SourceId, r.TargetId, r.Name)
            : _planned.TryGetValue(id, out var c) ? Relation(c.Relation!.TypeKey, c.Relation.SourceId, c.Relation.TargetId, c.Relation.Name)
            : id;

        private string Relation(string type, string source, string target, string? name)
        {
            var label = $"{Of(source)} → {Of(target)}";
            var typeLabel = repo.Metamodel.RelType(type)?.Label ?? type;
            return name is { Length: > 0 } n ? $"{n} ({label})" : $"{typeLabel} : {label}";
        }

        /// <summary>« (Éditeur = …, …) » : les clés gardées par la vue, sous leur libellé ; aucune gardée, « (propriétés hors de cette vue) ».</summary>
        private string Values(List<PropertyValue>? set)
        {
            if (set is not { Count: > 0 }) return "";
            var shown = set.Where(v => !hidden.Contains(v.Key)).ToList();
            if (shown.Count == 0) return $" ({HiddenProperties})";
            return $" ({string.Join(", ", shown.Select(v => $"{Label(v.Key)} = {v.Value}"))})";
        }

        /// <summary>
        /// R2 (revue de Camille) : ce qu'une modification change, par les libellés des propriétés, sans leurs valeurs, derrière
        /// le filtre de la vue : « éditeur », « éditeur et contrat », « éditeur, contrat et 2 autres ».
        /// </summary>
        public string? What(List<PropertyValue>? set)
        {
            if (set is not { Count: > 0 }) return null;
            var shown = set.Where(v => !hidden.Contains(v.Key)).Select(v => Lower(Label(v.Key))).Distinct().ToList();
            return shown.Count switch
            {
                0 => HiddenProperties,
                1 => shown[0],
                2 => $"{shown[0]} et {shown[1]}",
                _ => $"{shown[0]}, {shown[1]} et {shown.Count - 2} autre{(shown.Count > 3 ? "s" : "")}",
            };
            static string Lower(string s) => s.Length > 0 && !(s.Length > 1 && char.IsUpper(s[1])) ? char.ToLowerInvariant(s[0]) + s[1..] : s;
        }

        /// <summary>Le libellé du métamodèle, sauf s'il n'est que la clé venue d'Archi : alors celui des propriétés connues (N9).</summary>
        private string Label(string k) => repo.Metamodel.Property(k)?.Label is { Length: > 0 } l && l != k ? l : PropertyLabels.LabelOf(k) ?? k;

        public string OfChange(TrajectoryChange c) => c.Op switch
        {
            ChangeOps.Add when c.Relation is not null => Of(c.Id),
            ChangeOps.Replace => $"{Of(c.ElementId ?? "")} par {Of(c.ReplacementId ?? "")}",
            ChangeOps.Modify => Of(c.ElementId ?? "") + Values(c.Set),
            _ => Of(c.ElementId ?? ""),
        };
    }
}

/// <summary>
/// 0.23.1 (S2, 031 Précisions point 8) : « commun » dans P5. Comptent les scénarios du projet ni écartés ni brouillons (au
/// moins deux). Un scénario porte ses changements et ceux de la chaîne d'où il part. Un changement est commun si chacun
/// porte la même action (opération, et remplaçant pour un remplacement) sur le même objet ; pour une relation ajoutée, le
/// même type et les mêmes extrémités, résolues jusqu'aux éléments. Les valeurs posées ne comptent pas.
/// </summary>
public static class Common
{
    public sealed class Set(HashSet<string> keys, Func<TrajectoryChange, string> key)
    {
        public bool Contains(TrajectoryChange c) => keys.Contains(key(c));
    }

    public static Set Of(Repository repo, string projectId)
    {
        var counted = repo.Scenarios.Values.Where(s => s.ProjectId == projectId && s.Status != ScenarioStatus.Rejected && s.Status != ScenarioStatus.Draft).ToList();
        var planned = counted.SelectMany(s => Projection.ScenariosOf(repo, s)).SelectMany(s => s.Steps).SelectMany(s => s.Changes)
            .Where(c => c.Relation is not null).GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());
        string Resolve(string id, int depth = 0) =>
            depth < 8 && planned.TryGetValue(id, out var c) ? $"[{c.Relation!.TypeKey}:{Resolve(c.Relation.SourceId, depth + 1)}>{Resolve(c.Relation.TargetId, depth + 1)}]" : id;
        string Key(TrajectoryChange c) =>
            $"{c.Op}|{(c.Op == ChangeOps.Replace ? c.ReplacementId : "")}|{(c.Op == ChangeOps.Add && c.Relation is not null ? Resolve(c.Id) : Resolve(c.ElementId ?? ""))}";
        if (counted.Count < 2) return new Set(new HashSet<string>(), Key);
        HashSet<string>? all = null;
        foreach (var s in counted)
        {
            var carried = Carried(repo, s).Select(Key).ToHashSet();
            all = all is null ? carried : all.Intersect(carried).ToHashSet();
        }
        return new Set(all ?? new HashSet<string>(), Key);
    }

    /// <summary>Les changements que porte un scénario : les siens, et ceux de sa chaîne de départ jusqu'au branchement.</summary>
    private static IEnumerable<TrajectoryChange> Carried(Repository repo, Scenario s)
    {
        if (s.Steps.OrderBy(x => x.Order).LastOrDefault() is { } last)
            return Milestones.ChainWithOwner(repo, s, last).SelectMany(x => x.Step.Changes);
        if (s.StartScenarioId is { } p && repo.Scenarios.TryGetValue(p, out var parent) && parent.Steps.FirstOrDefault(x => x.Id == s.StartStepId) is { } start)
            return Milestones.ChainWithOwner(repo, parent, start).SelectMany(x => x.Step.Changes);
        return Enumerable.Empty<TrajectoryChange>();
    }
}
