namespace AeTool.Core;

/// <summary>Statuts d'un scénario. L'incrément 1 n'utilise que brouillon et proposé ; la décision du comité vient ensuite.</summary>
public static class ScenarioStatus
{
    public const string Draft = "Brouillon";
    public const string Proposed = "Proposé";
    public const string InReview = "En instruction";
    public const string Retained = "Retenu";
    public const string Rejected = "Écarté";
    public const string Done = "Réalisé";
    public static readonly string[] All = { Draft, Proposed, InReview, Retained, Rejected, Done };
}

public static class ChangeOps
{
    public const string Add = "ajout";
    public const string Remove = "retrait";
    public const string Modify = "modification";
    public const string Replace = "remplacement";
    public static readonly string[] All = { Add, Remove, Modify, Replace };
}

public static class StepStatus
{
    public const string Planned = "Prévue";
    public const string Delivered = "Livrée";
    public const string Cancelled = "Annulée";
}

public static class PublishVerdicts
{
    public const string AsPlanned = "conforme";
    public const string Different = "différent";
    public const string NotDone = "non réalisé";
    public static readonly string[] All = { AsPlanned, Different, NotDone };
}

public static class ProjectionMarks
{
    public const string Added = "ajouté";
    public const string Modified = "modifié";
    public const string Removed = "retiré";
}

/// <summary>
/// Proposition de trajectoire pour un projet, non validée tant que le comité ne l'a pas retenue. Elle part de l'existant
/// ou d'une étape d'un autre scénario, et décrit des étapes successives par leurs changements.
/// </summary>
public sealed class Scenario
{
    /// <summary>Attributions locales uniquement. Inconnues sur les historiques et imports.</summary>
    public ScenarioParticipants? Participants { get; set; }

    public string Id { get; set; } = "";
    /// <summary>Objet « projet » du référentiel (rôle projet).</summary>
    public string ProjectId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Status { get; set; } = ScenarioStatus.Draft;
    /// <summary>031 §1 : le motif du verdict (retenu ou écarté), en une ligne. Provisoire et cible se déduisent (<see cref="ScenarioRoles"/>).</summary>
    public string? Motif { get; set; }
    /// <summary>Point de départ : une étape d'un autre scénario (variante), ou l'existant si vide.</summary>
    public string? StartScenarioId { get; set; }
    public string? StartStepId { get; set; }
    /// <summary>046 : origine d'un constat de terrain. Distinct de l'héritage de variante ci-dessus.</summary>
    public FieldReturnProvenance? FieldReturn { get; set; }
    public List<TrajectoryStep> Steps { get; set; } = new();
    /// <summary>Objets qui n'existent que dans ce scénario (une offre à l'étude). Ils n'entrent au référentiel qu'à la bascule.</summary>
    public Dictionary<string, ArchObject> Envisioned { get; set; } = new();
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Les chaînes et valeurs sont immuables. Détacher chaque collection et chaque référence modifiable.
    internal Scenario Copy()
    {
        var copy = (Scenario)MemberwiseClone();
        copy.FieldReturn = FieldReturn?.Copy();
        copy.Steps = Steps.Select(step => step.Copy()).ToList();
        copy.Envisioned = Envisioned.ToDictionary(kv => kv.Key, kv => kv.Value.Copy());
        return copy;
    }
}

/// <summary>046 : lien durable entre un brouillon de constat et le dossier de terrain dont il vient.</summary>
public sealed class FieldReturnProvenance
{
    public string DraftScenarioId { get; set; } = "";
    public string OriginScenarioId { get; set; } = "";
    public string OriginStepId { get; set; } = "";
    public string ExportMark { get; set; } = "";
    public string ReturnFingerprint { get; set; } = "";
    public string Author { get; set; } = "";
    public DateOnly InterventionOn { get; set; }
    public DateTime ReturnedAt { get; set; }

    public FieldReturnProvenance Copy() => (FieldReturnProvenance)MemberwiseClone();
}

/// <summary>Un état du SI à atteindre, décrit par ses changements par rapport à l'étape précédente.</summary>
public sealed class TrajectoryStep
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Order { get; set; }
    /// <summary>Date prévue : facultative (étape conceptuelle sans date).</summary>
    public DateOnly? Date { get; set; }
    public string? Description { get; set; }
    /// <summary>Prévue, Livrée (ses changements sont dans l'existant) ou Annulée.</summary>
    public string Status { get; set; } = "Prévue";
    /// <summary>031 §2 : le jalon a lieu après une étape d'un autre projet ; sa date se lit alors sur celle-ci.</summary>
    public StepRef? After { get; set; }
    public List<TrajectoryChange> Changes { get; set; } = new();
    /// <summary>042 : ce qui a été constaté à la publication. Réservé aux valideurs, il ne sort ni dans une vue ni dans un export.</summary>
    public StepPublication? Publication { get; set; }

    internal TrajectoryStep Copy()
    {
        var copy = (TrajectoryStep)MemberwiseClone();
        copy.After = After?.Copy();
        copy.Changes = Changes.Select(change => change.Copy()).ToList();
        return copy;
    }
}

/// <summary>042 : le réalisé d'une étape. Le plan de l'étape ne change pas, l'existant reçoit les valeurs constatées.</summary>
public sealed class StepPublication
{
    public DateOnly On { get; set; }
    public string By { get; set; } = "";
    public DateTime At { get; set; }
    public List<PublishedLine> Lines { get; set; } = new();
    /// <summary>Flux constatés sans avoir été prévus : identifiant de la relation et note obligatoire.</summary>
    public Dictionary<string, string> Unplanned { get; set; } = new();
    /// <summary>Identifiant du plan (objet envisagé, relation ajoutée) → identifiant dans l'existant, le même sauf si l'élément y était déjà.</summary>
    public Dictionary<string, string> Aliases { get; set; } = new();
    /// <summary>Ce qui se corrige chez le maître de la donnée et non ici.</summary>
    public List<MasterRequest> Requests { get; set; } = new();
}

public sealed class PublishedLine
{
    public string ChangeId { get; set; } = "";
    public string Verdict { get; set; } = "";
    public string? Name { get; set; }
    public List<PropertyValue>? Values { get; set; }
    public string? Reason { get; set; }
}

/// <summary>Une correction à porter dans l'outil qui tient la donnée. Portée dès que l'existant la montre.</summary>
public sealed class MasterRequest
{
    public const string NameKey = "@name";
    public string ChangeId { get; set; } = "";
    public string ElementId { get; set; } = "";
    public string Label { get; set; } = "";
    public string Master { get; set; } = "";
    /// <summary>Champ à corriger, ou rien pour un retrait.</summary>
    public string? Key { get; set; }
    public string? Field { get; set; }
    public string? Current { get; set; }
    public string? Wanted { get; set; }
    /// <summary>Valeur du plan, que les étapes suivantes continuent de projeter. Nulle si ce champ n'était pas prévu.</summary>
    public string? Planned { get; set; }
    /// <summary>Valeur aussi écrite ici, faute de savoir si le maître porte ce champ. Elle ne se réclame que si un import l'a remplacée.</summary>
    public bool Here { get; set; }
    /// <summary>Une publication plus récente porte sur le même champ : c'est elle qui compte.</summary>
    public bool Superseded { get; set; }
    /// <summary>Valeur qu'un import a mise à la place de celle écrite ici (vide : il l'a effacée). Constaté par <see cref="Importing"/>.</summary>
    public string? Replaced { get; set; }

    public bool Done(Repository repo)
    {
        var o = repo.Objects.GetValueOrDefault(ElementId);
        var r = repo.Relationships.GetValueOrDefault(ElementId);
        if (Superseded || (o?.Archived ?? r?.Archived ?? true)) return true;
        if (Key is null) return false;
        // Écrite ici, elle n'est à porter que si l'existant montre encore ce qu'un import a mis à sa place : une saisie faite depuis l'emporte.
        return Now(repo) == (Wanted ?? "").Trim() || Here && Now(repo) != Replaced;
    }

    private string Now(Repository repo)
    {
        var o = repo.Objects.GetValueOrDefault(ElementId);
        var r = repo.Relationships.GetValueOrDefault(ElementId);
        return ((Key == NameKey ? o?.Name ?? r?.Name : (o?.Properties ?? r?.Properties)?.FirstOrDefault(p => p.Key == Key)?.Value) ?? "").Trim();
    }

    /// <summary>
    /// À tenir ouvert pendant un import (l'espace de travail s'en charge, pas chaque connecteur) : ce qu'il remplace parmi les valeurs publiées ici redevient à porter chez son maître.
    /// Comparer après coup ne suffirait pas, rien ne distinguerait un import d'une saisie.
    /// </summary>
    /// <param name="by">L'outil d'où vient la valeur : c'est là qu'elle est à corriger.</param>
    public static IDisposable Importing(Repository repo, string by = "Archi") => new Watch(repo, by, repo.Scenarios.Values.SelectMany(s => s.Steps)
        .SelectMany(s => s.Publication?.Requests ?? []).Where(r => r.Here && !r.Superseded).Select(r => (r, r.Now(repo))).ToList());

    private sealed class Watch(Repository repo, string by, List<(MasterRequest Request, string Before)> kept) : IDisposable
    {
        public void Dispose()
        {
            foreach (var (r, before) in kept)
            {
                var (now, wanted) = (r.Now(repo), (r.Wanted ?? "").Trim());
                if (now == before) continue;
                // Quelqu'un avait déjà saisi autre chose : cette publication n'a plus rien à réclamer.
                if (before != wanted && before != r.Replaced) r.Superseded = true;
                else { r.Replaced = now == wanted ? null : now; if (r.Replaced is not null) r.Master = by; }
            }
        }
    }
}

/// <summary>Une étape d'un scénario, désignée par les deux identifiants.</summary>
public sealed class StepRef
{
    public string ScenarioId { get; set; } = "";
    public string StepId { get; set; } = "";

    internal StepRef Copy() => (StepRef)MemberwiseClone();
}

/// <summary>
/// Un changement porté par une étape.
/// ajout : un objet envisagé (<see cref="ElementId"/>) ou une relation (<see cref="Relation"/>) ;
/// retrait : un objet ou une relation existants ;
/// modification : nouveau nom et propriétés d'un objet ou d'une relation, avec les valeurs d'avant pour détecter un existant qui a bougé ;
/// remplacement : <see cref="ElementId"/> remplacé par <see cref="ReplacementId"/>, ses relations reportées sur le remplaçant.
/// </summary>
public sealed class TrajectoryChange
{
    public string Id { get; set; } = "";
    public string Op { get; set; } = ChangeOps.Add;
    /// <summary>« objet » ou « relation ».</summary>
    public string Target { get; set; } = "objet";
    public string? ElementId { get; set; }
    public string? ReplacementId { get; set; }
    public PlannedRelation? Relation { get; set; }
    public PlannedView? View { get; set; }
    public string? NewName { get; set; }
    public string? Documentation { get; set; }
    public bool DocumentationSet { get; set; }
    public List<PropertyValue>? Set { get; set; }
    public string? BeforeName { get; set; }
    public string? BeforeDocumentation { get; set; }
    public List<PropertyValue>? Before { get; set; }
    public string? Note { get; set; }

    internal TrajectoryChange Copy()
    {
        var copy = (TrajectoryChange)MemberwiseClone();
        copy.Relation = Relation?.Copy();
        copy.View = View?.Copy();
        copy.Set = Set?.Select(p => p.Copy()).ToList();
        copy.Before = Before?.Select(p => p.Copy()).ToList();
        return copy;
    }
}

/// <summary>
/// Relation à ajouter. Une extrémité est un objet (existant ou envisagé), une relation existante, ou une relation ajoutée
/// plus tôt par le même scénario : elle est alors désignée par l'identifiant du changement qui l'ajoute (031 §3 : le flux
/// d'envoi, puis son passage par le VPN). La projection résout les extrémités dans l'ordre des changements.
/// </summary>
public sealed class PlannedRelation
{
    public string TypeKey { get; set; } = "";
    public string SourceId { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string? Name { get; set; }
    public List<PropertyValue> Properties { get; set; } = new();

    internal PlannedRelation Copy()
    {
        var copy = (PlannedRelation)MemberwiseClone();
        copy.Properties = Properties.Select(p => p.Copy()).ToList();
        return copy;
    }
}

public sealed record ProjectionIssue(string Severity, string Code, string Message, string? StepId, string? ChangeId);

/// <summary>Le SI à une étape : un référentiel projeté (lecture seule), ce qui a changé, et ce qui n'a pas pu s'appliquer.</summary>
public sealed class Projected
{
    public required Repository Repo { get; init; }
    public required Dictionary<string, string> Marks { get; init; }
    public required List<ProjectionIssue> Issues { get; init; }
    public required string Label { get; init; }
    public required Scenario Scenario { get; init; }
    public required TrajectoryStep Step { get; init; }
}

/// <summary>
/// Calcul du SI à une étape : l'existant, puis les changements des étapes non livrées de la chaîne (étapes du scénario de
/// départ jusqu'au point de branchement, puis celles du scénario jusqu'à l'étape choisie).
/// Le référentiel projeté partage les objets inchangés avec l'existant et clone ceux qu'il touche : l'existant n'est jamais
/// modifié. Un objet ou une relation retirés y restent, archivés, pour que les vues puissent encore les dessiner, barrés.
/// </summary>
public static class Projection
{
    public static Projected Build(Repository repo, string scenarioId, string stepId)
    {
        if (!repo.Scenarios.TryGetValue(scenarioId, out var scenario)) throw new KeyNotFoundException("Scénario introuvable.");
        var step = scenario.Steps.FirstOrDefault(s => s.Id == stepId) ?? throw new KeyNotFoundException("Étape introuvable.");
        var chain = Walk(repo, scenario, step).Select(s => s.Publication is null ? s : Remaining(repo, s))
            .Where(s => s.Publication is not null || s.Status is not (StepStatus.Delivered or StepStatus.Cancelled)).ToList();
        var aliases = Aliases(repo, scenario);
        var envisioned = new Dictionary<string, ArchObject>();
        foreach (var s in ScenariosOf(repo, scenario)) foreach (var (id, o) in s.Envisioned) envisioned.TryAdd(id, o);

        var p = new Repository
        {
            ModelId = repo.ModelId, ModelName = repo.ModelName, Language = repo.Language, SchemaLocation = repo.SchemaLocation,
            Metamodel = repo.Metamodel,
            Objects = new Dictionary<string, ArchObject>(repo.Objects),
            Relationships = new Dictionary<string, Relationship>(repo.Relationships),
            Diagrams = repo.Diagrams, Folders = repo.Folders, Impacts = repo.Impacts, Assessments = repo.Assessments,
            Scenarios = repo.Scenarios,
        };
        var marks = new Dictionary<string, string>();
        var issues = new List<ProjectionIssue>();
        p.Replacements = new Dictionary<string, string>();
        var applier = new Applier(repo, p, marks, issues, envisioned);
        foreach (var s in chain)
            foreach (var c in s.Changes) applier.Apply(s, aliases.Count == 0 ? c : Resolve(c, aliases));
        p.Projection = marks;
        var project = repo.Objects.TryGetValue(scenario.ProjectId, out var po) ? po.Name : scenario.ProjectId;
        return new Projected { Repo = p, Marks = marks, Issues = issues, Scenario = scenario, Step = step, Label = $"{project} › {scenario.Name} › {step.Name}" };
    }

    /// <summary>Étapes à appliquer, dans l'ordre : celles des scénarios de départ, puis celles du scénario jusqu'à l'étape choisie.</summary>
    public static List<TrajectoryStep> Chain(Repository repo, Scenario scenario, TrajectoryStep upTo) =>
        Walk(repo, scenario, upTo).Where(s => s.Status is not (StepStatus.Delivered or StepStatus.Cancelled)).ToList();

    /// <summary>042 : éléments du plan déjà présents dans l'existant sous un autre identifiant.</summary>
    public static Dictionary<string, string> Aliases(Repository repo, Scenario scenario)
    {
        var all = new Dictionary<string, string>();
        foreach (var p in ScenariosOf(repo, scenario).SelectMany(s => s.Steps).Select(s => s.Publication).OfType<StepPublication>())
            foreach (var (plan, real) in p.Aliases) all.TryAdd(plan, real);
        return all;
    }

    private static TrajectoryChange Resolve(TrajectoryChange c, Dictionary<string, string> aliases)
    {
        string? Map(string? id) => id is not null && aliases.TryGetValue(id, out var real) ? real : id;
        var copy = c.Copy();
        copy.ElementId = Map(c.ElementId); copy.ReplacementId = Map(c.ReplacementId);
        if (copy.Relation is { } r) { r.SourceId = Map(r.SourceId)!; r.TargetId = Map(r.TargetId)!; }
        return copy;
    }

    /// <summary>042 : d'une étape publiée, seul reste à projeter ce que le maître de la donnée n'a pas encore porté.</summary>
    private static TrajectoryStep Remaining(Repository repo, TrajectoryStep step) => new()
    {
        Id = step.Id, Name = step.Name, Order = step.Order, Status = step.Status, Publication = step.Publication,
        Changes = step.Publication!.Requests.Where(r => (r.Key is null || r.Planned is not null) && !r.Done(repo)).Select(r => new TrajectoryChange
        {
            Id = r.ChangeId, ElementId = r.ElementId, Op = r.Key is null ? ChangeOps.Remove : ChangeOps.Modify,
            Target = repo.Relationships.ContainsKey(r.ElementId) ? "relation" : "objet",
            NewName = r.Key == MasterRequest.NameKey ? r.Planned : null,
            Set = r.Key is null or MasterRequest.NameKey ? null : [new() { Key = r.Key, Value = r.Planned }],
        }).ToList(),
    };

    private static List<TrajectoryStep> Walk(Repository repo, Scenario scenario, TrajectoryStep upTo)
    {
        var parts = new List<List<TrajectoryStep>>();
        var seen = new HashSet<string>();
        var current = scenario;
        var limit = upTo;
        while (current is not null && seen.Add(current.Id))
        {
            parts.Add(current.Steps.Where(s => s.Order <= limit.Order).OrderBy(s => s.Order).ToList());
            if (current.StartScenarioId is null || !repo.Scenarios.TryGetValue(current.StartScenarioId, out var parent)) break;
            var start = parent.Steps.FirstOrDefault(s => s.Id == current.StartStepId);
            if (start is null) break;
            current = parent; limit = start;
        }
        parts.Reverse();
        return parts.SelectMany(x => x).ToList();
    }

    /// <summary>Le scénario et ceux dont il part, du plus proche au plus lointain.</summary>
    public static IEnumerable<Scenario> ScenariosOf(Repository repo, Scenario scenario)
    {
        var seen = new HashSet<string>();
        for (var s = scenario; s is not null && seen.Add(s.Id);
             s = s.StartScenarioId is not null && repo.Scenarios.TryGetValue(s.StartScenarioId, out var parent) ? parent : null)
            yield return s;
    }

    /// <summary>Copie d'un scénario avec de nouveaux identifiants (scénario, étapes, changements, objets envisagés).</summary>
    public static Scenario CloneScenario(Scenario s, Func<string, string> newId) => Clone(s, newId, false, null);

    /// <summary>046 : copie intégrale du plan pour un constat terrain, sans reprendre sa publication ni sa provenance.</summary>
    public static Scenario CloneFieldReturn(Scenario s, Func<string, string> newId, IDictionary<string, string> ids) => Clone(s, newId, true, ids);

    private static Scenario Clone(Scenario s, Func<string, string> newId, bool fieldReturn, IDictionary<string, string>? output)
    {
        var copy = s.Copy();
        copy.Participants = null;
        copy.FieldReturn = null;
        copy.Id = newId("scn");
        // Un nouveau plan ne porte pas le constat d'un autre.
        foreach (var step in copy.Steps) step.Publication = null;
        var ids = new Dictionary<string, string>();
        if (!fieldReturn)
            // 042 : ce qui est publié existe déjà. La copie y renvoie, et ne reprend d'une étape publiée que ce qui n'a pas été réalisé.
            foreach (var (step, p) in s.Steps.Where(x => x.Publication is not null).Select(x => (x, x.Publication!)))
            {
                foreach (var (plan, real) in p.Aliases) ids[plan] = real;
                var left = p.Lines.Where(l => l.Verdict == PublishVerdicts.NotDone).Select(l => l.ChangeId).ToHashSet();
                var twin = copy.Steps.First(x => x.Id == step.Id);
                twin.Status = StepStatus.Planned;
                twin.Changes.RemoveAll(c => !left.Contains(c.Id));
                if (twin.Changes.Count == 0) copy.Steps.Remove(twin);
            }
        if (copy.Steps.Count == 0) copy.Steps.Add(new TrajectoryStep { Name = "Étape 1", Order = 1 });
        foreach (var k in copy.Envisioned.Keys.Where(ids.ContainsKey).ToList()) copy.Envisioned.Remove(k);
        foreach (var k in copy.Envisioned.Keys) ids[k] = newId("env");
        string? Map(string? id) => id is not null && ids.TryGetValue(id, out var n) ? n : id;
        copy.Envisioned = copy.Envisioned.ToDictionary(kv => ids[kv.Key], kv => { kv.Value.Id = ids[kv.Key]; return kv.Value; });
        foreach (var step in copy.Steps)
        {
            var oldStep = step.Id;
            step.Id = newId("etp");
            if (oldStep.Length > 0) ids[oldStep] = step.Id;
            foreach (var c in step.Changes)
            {
                var oldChange = c.Id;
                c.Id = newId("chg");
                if (oldChange.Length > 0) ids[oldChange] = c.Id;
            }
        }
        // Après le renommage de tous les changements : une extrémité peut citer une relation ajoutée par le scénario.
        foreach (var c in copy.Steps.SelectMany(x => x.Changes))
        {
            c.ElementId = Map(c.ElementId); c.ReplacementId = Map(c.ReplacementId);
            if (c.Relation is not null) { c.Relation.SourceId = Map(c.Relation.SourceId)!; c.Relation.TargetId = Map(c.Relation.TargetId)!; }
            if (c.View is not null)
            {
                void MapNode(DiagramNode n) { n.ElementId = Map(n.ElementId); foreach (var child in n.Children) MapNode(child); }
                foreach (var n in c.View.Nodes) MapNode(n);
                foreach (var link in c.View.Connections) link.RelationshipId = Map(link.RelationshipId);
            }
        }
        if (output is not null) foreach (var (before, after) in ids) output[before] = after;
        return copy;
    }

    private sealed class Applier(Repository baseRepo, Repository p, Dictionary<string, string> marks, List<ProjectionIssue> issues,
                                 Dictionary<string, ArchObject> envisioned)
    {
        private void Issue(string severity, string code, string message, TrajectoryStep s, TrajectoryChange c) =>
            issues.Add(new ProjectionIssue(severity, code, message, s.Id, c.Id));

        private void Mark(string id, string mark)
        {
            // Ajouté puis modifié reste « ajouté » ; tout ce qui est retiré l'emporte.
            if (mark == ProjectionMarks.Modified && marks.TryGetValue(id, out var m) && m == ProjectionMarks.Added) return;
            marks[id] = mark;
        }

        private string NameOf(string id) =>
            p.Objects.TryGetValue(id, out var o) ? o.Name : envisioned.TryGetValue(id, out var e) ? e.Name
            : p.Relationships.TryGetValue(id, out var r) ? r.Name ?? id : id;

        private ArchObject? EditableObject(string id)
        {
            if (!p.Objects.TryGetValue(id, out var o)) return null;
            if (ReferenceEquals(o, baseRepo.Objects.GetValueOrDefault(id))) p.Objects[id] = o = o.Copy();
            return o;
        }

        private Relationship? EditableRelation(string id)
        {
            if (!p.Relationships.TryGetValue(id, out var r)) return null;
            if (ReferenceEquals(r, baseRepo.Relationships.GetValueOrDefault(id))) p.Relationships[id] = r = r.Copy();
            return r;
        }

        private bool Alive(string id) =>
            p.Objects.TryGetValue(id, out var o) ? !o.Archived : p.Relationships.TryGetValue(id, out var r) && !r.Archived;

        /// <summary>Fait entrer un objet envisagé dans l'état projeté (au premier changement qui le cite).</summary>
        private bool Bring(string id)
        {
            if (p.Objects.TryGetValue(id, out var existing)) return !existing.Archived;
            if (!envisioned.TryGetValue(id, out var e)) return false;
            var o = e.Copy();
            o.Archived = false;
            p.Objects[id] = o;
            Mark(id, ProjectionMarks.Added);
            return true;
        }

        public void Apply(TrajectoryStep s, TrajectoryChange c)
        {
            if (c.Target == "vue") { ModifyView(s, c); return; }
            switch (c.Op)
            {
                case ChangeOps.Add when c.Target == "relation": AddRelation(s, c); break;
                case ChangeOps.Add: AddObject(s, c); break;
                case ChangeOps.Remove: Remove(s, c); break;
                case ChangeOps.Modify: Modify(s, c); break;
                case ChangeOps.Replace: Replace(s, c); break;
                default: Issue("erreur", "operation-inconnue", $"Opération « {c.Op} » inconnue.", s, c); break;
            }
        }

        private void AddObject(TrajectoryStep s, TrajectoryChange c)
        {
            if (c.ElementId is null) { Issue("erreur", "ajout-vide", "Ajout sans objet.", s, c); return; }
            if (p.Objects.TryGetValue(c.ElementId, out var o) && !o.Archived && !envisioned.ContainsKey(c.ElementId))
            {
                Issue("avertissement", "sans-effet", $"« {o.Name} » existe déjà : l'ajout est sans effet.", s, c);
                return;
            }
            if (!Bring(c.ElementId)) Issue("erreur", "objet-introuvable", "L'objet à ajouter n'existe plus dans le scénario.", s, c);
        }

        private void AddRelation(TrajectoryStep s, TrajectoryChange c)
        {
            var spec = c.Relation;
            if (spec is null) { Issue("erreur", "ajout-vide", "Ajout de relation sans définition.", s, c); return; }
            Bring(spec.SourceId); Bring(spec.TargetId);
            if (!Alive(spec.SourceId) || !Alive(spec.TargetId))
            {
                Issue("erreur", "extremite-absente", $"La relation « {NameOf(spec.SourceId)} → {NameOf(spec.TargetId)} » relie un élément absent à cette étape.", s, c);
                return;
            }
            p.Relationships[c.Id] = new Relationship
            {
                Id = c.Id, TypeKey = spec.TypeKey, SourceId = spec.SourceId, TargetId = spec.TargetId, Name = spec.Name,
                Properties = spec.Properties.Select(x => new PropertyValue { Key = x.Key, Value = x.Value }).ToList(), Source = "scénario",
            };
            Mark(c.Id, ProjectionMarks.Added);
        }

        private void Remove(TrajectoryStep s, TrajectoryChange c)
        {
            if (c.ElementId is null || !Alive(c.ElementId))
            {
                Issue("avertissement", "sans-effet", $"« {NameOf(c.ElementId ?? "")} » est déjà absent : le retrait est sans effet.", s, c);
                return;
            }
            Retire(c.ElementId);
        }

        /// <summary>Retire un objet ou une relation, et les relations qui n'ont plus d'extrémité.</summary>
        private void Retire(string id)
        {
            if (p.Objects.ContainsKey(id)) EditableObject(id)!.Archived = true;
            else EditableRelation(id)!.Archived = true;
            Mark(id, ProjectionMarks.Removed);
            foreach (var r in p.Relationships.Values.Where(r => !r.Archived && (r.SourceId == id || r.TargetId == id)).Select(r => r.Id).ToList())
                Retire(r);
        }

        private void Modify(TrajectoryStep s, TrajectoryChange c)
        {
            if (c.ElementId is null || !Alive(c.ElementId))
            {
                Issue("avertissement", "sans-effet", $"« {NameOf(c.ElementId ?? "")} » est absent à cette étape : la modification est sans effet.", s, c);
                return;
            }
            var isObject = p.Objects.ContainsKey(c.ElementId);
            var props = isObject ? EditableObject(c.ElementId)!.Properties : EditableRelation(c.ElementId)!.Properties;
            var name = isObject ? p.Objects[c.ElementId].Name : p.Relationships[c.ElementId].Name;
            var documentation = isObject ? p.Objects[c.ElementId].Documentation : p.Relationships[c.ElementId].Documentation;
            // L'existant a-t-il bougé depuis la saisie du changement ?
            var drift = (c.BeforeName is not null && c.BeforeName != name)
                        || (c.DocumentationSet && c.BeforeDocumentation != documentation)
                        || (c.Before ?? new()).Any(b => (props.FirstOrDefault(x => x.Key == b.Key)?.Value ?? "") != (b.Value ?? ""));
            if (drift) Issue("avertissement", "a-revoir", $"« {name} » a changé depuis la saisie de cette modification : à revoir.", s, c);
            if (c.NewName is { Length: > 0 })
            {
                if (isObject) p.Objects[c.ElementId].Name = c.NewName; else p.Relationships[c.ElementId].Name = c.NewName;
            }
            if (c.DocumentationSet)
            {
                if (isObject) p.Objects[c.ElementId].Documentation = c.Documentation; else p.Relationships[c.ElementId].Documentation = c.Documentation;
            }
            foreach (var v in c.Set ?? new())
            {
                props.RemoveAll(x => x.Key == v.Key);
                if (!string.IsNullOrEmpty(v.Value)) props.Add(new PropertyValue { Key = v.Key, Value = v.Value });
            }
            Mark(c.ElementId, ProjectionMarks.Modified);
        }

        private void ModifyView(TrajectoryStep s, TrajectoryChange c)
        {
            if (c.ElementId is null || c.View is null || !p.Diagrams.TryGetValue(c.ElementId, out var current))
            {
                Issue("avertissement", "vue-absente", "La vue modifiée n'existe plus à cette étape.", s, c);
                return;
            }
            if (ReferenceEquals(p.Diagrams, baseRepo.Diagrams)) p.Diagrams = new Dictionary<string, Diagram>(p.Diagrams);
            var d = ReferenceEquals(current, baseRepo.Diagrams.GetValueOrDefault(c.ElementId)) ? current.Copy() : current;
            p.Diagrams[c.ElementId] = d;
            c.View.ApplyTo(d);
            Mark(c.ElementId, ProjectionMarks.Modified);
        }

        private void Replace(TrajectoryStep s, TrajectoryChange c)
        {
            if (c.ElementId is null || c.ReplacementId is null) { Issue("erreur", "remplacement-incomplet", "Remplacement sans objet remplacé ou remplaçant.", s, c); return; }
            if (!Alive(c.ElementId)) { Issue("avertissement", "sans-effet", $"« {NameOf(c.ElementId)} » est déjà absent : le remplacement est sans effet.", s, c); return; }
            if (!Bring(c.ReplacementId)) { Issue("erreur", "objet-introuvable", "Le remplaçant n'existe pas à cette étape.", s, c); return; }
            var from = c.ElementId; var to = c.ReplacementId;
            // Les relations de l'objet remplacé sont reportées sur le remplaçant, sauf celles qu'il porte déjà sous le même nom.
            foreach (var r in p.Relationships.Values.Where(r => !r.Archived && (r.SourceId == from || r.TargetId == from)).Select(r => r.Id).ToList())
            {
                var rel = p.Relationships[r];
                var src = rel.SourceId == from ? to : rel.SourceId;
                var tgt = rel.TargetId == from ? to : rel.TargetId;
                if (src == tgt) continue;
                var twin = p.Relationships.Values.Any(x => !x.Archived && x.Id != r && x.TypeKey == rel.TypeKey && x.SourceId == src && x.TargetId == tgt
                    && Text.Key(x.Name) == Text.Key(rel.Name));
                if (twin) { Retire(r); continue; }
                var e = EditableRelation(r)!;
                e.SourceId = src; e.TargetId = tgt;
                Mark(r, ProjectionMarks.Modified);
            }
            Retire(from);
            p.Replacements![from] = to;
        }
    }
}
