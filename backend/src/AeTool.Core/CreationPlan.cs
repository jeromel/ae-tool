namespace AeTool.Core;

/// <summary>États d'une ligne du plan de création (note EV-14 de Colbert, lot 3).</summary>
public static class PlanStates
{
    public const string Recognized = "reconnu";
    public const string Choose = "a-choisir";
    public const string New = "nouveau";
    /// <summary>« Système (exécution automatique) » tapé en acteur : pose la propriété, ne crée aucun objet.</summary>
    public const string Automatic = "automatique";
    /// <summary>E4 (§4.3) : réponse à la question du nom proche, « remplacer pour cette étape » ou « renommer partout ».</summary>
    public const string Replace = "remplacer";
    public const string Rename = "renommer";
}

/// <summary>Une étape à ajouter (StepId absent) ou à modifier, telle que le formulaire la décrit.</summary>
public sealed class PlanStepInput
{
    public string? StepId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Nom de la phase : reconnue parmi celles du processus, sinon nouvelle. Obligatoire si le processus a des phases.</summary>
    public string? Phase { get; set; }
    /// <summary>Insérer après cette étape ; absent : à la fin ; « debut » : en tête. Ignoré pour une étape existante.</summary>
    public string? AfterStepId { get; set; }
    public List<string> Roles { get; set; } = new();
    public string? Tool { get; set; }
    /// <summary>Plusieurs outils (une étape existante peut en porter plusieurs : les modifier ne doit pas en perdre un) ; s'ajoute à <see cref="Tool"/>.</summary>
    public List<string> Tools { get; set; } = new();
    public List<string> Reads { get; set; } = new();
    public List<string> Writes { get; set; } = new();
    public List<string> Tasks { get; set; } = new();
    public bool Automatic { get; set; }
    public string? AutomaticLabel { get; set; }
    /// <summary>Le passage où l'on insère porte une rupture : « avant » (elle reste entre l'étape d'avant et la nouvelle) ou « apres ».</summary>
    public string? RuptureGoes { get; set; }
}

public sealed class PlanInput
{
    /// <summary>Processus existant ; sinon <see cref="NewProcessName"/>.</summary>
    public string? ProcessId { get; set; }
    public string? NewProcessName { get; set; }
    public string? Capability { get; set; }
    public PlanStepInput? Step { get; set; }
    /// <summary>Réponse aux lignes « à choisir » : clé de ligne → identifiant choisi, ou « nouveau ».</summary>
    public Dictionary<string, string> Choices { get; set; } = new();
    /// <summary>Ce que « Défaire » dira, quand l'interface le sait mieux que le plan (« outils de l'étape 6 vidés », Camille).</summary>
    public string? UndoLabel { get; set; }
}

/// <summary>Un objet candidat ; <c>Where</c> dit où il sert (les étapes qui l'emploient), pour choisir entre homonymes.</summary>
/// <summary>Retrait d'une étape (E3) : <c>Rupture</c> répond à la question, s'il y en a une (« garder », « entree », « sortie », « retirer »).</summary>
public sealed class RemovalInput
{
    public string? ProcessId { get; set; }
    public string? StepId { get; set; }
    public string? Rupture { get; set; }
}

/// <summary>Une réponse ; <c>Hint</c>, ligne grise dessous (Camille, rendu d'E3).</summary>
/// <summary>Renommer partout (E4) : l'objet et son nouveau nom.</summary>
public sealed class RenameInput
{
    public string? ObjectId { get; set; }
    public string? Name { get; set; }
}

/// <summary>Ce que touche le renommage, dit avant : nombre d'étapes et processus.</summary>
public sealed record RenameResult(string? OldName, string? Name, string? TypeLabel, int Steps, List<string> Processes, List<string> Problems, bool Applied)
{
    public static RenameResult Refused(string problem) => new(null, null, null, 0, new(), new() { problem }, false);
}

public sealed record RemovalOption(string Value, string Label, string? Hint = null);

/// <summary>Ce que le retrait fera, dit avant (<c>Effects</c>), et la question de la rupture, sans réponse d'avance.</summary>
public sealed record RemovalResult(string? StepName, int? Number, List<string> Effects, string? Question, List<RemovalOption> Options, List<string> Problems, bool Applied, bool Shared)
{
    public static RemovalResult Refused(string problem) => new(null, null, new(), null, new(), new() { problem }, false, false);
}

public sealed record PlanCandidate(string Id, string Name, string TypeKey, string? Where = null);
/// <summary>Une ligne du plan. <c>By</c> : comment la valeur a été reconnue (« nom », « autre-nom », « mot » d'une case).</summary>
public sealed record PlanLine(string Key, string Field, string Typed, string State, string? ObjectId, string? TypeKey, List<PlanCandidate> Candidates, string? By = null);
public sealed record PlanResult(List<PlanLine> Lines, List<string> Problems, bool Applied, string? ProcessId, string? StepId)
{
    public int Recognized => Lines.Count(l => l.State == PlanStates.Recognized);
    public int New => Lines.Count(l => l.State == PlanStates.New);
    public int ToChoose => Lines.Count(l => l.State == PlanStates.Choose);
}

/// <summary>
/// Plan de création (EV-14, note de Colbert) : des noms tapés à leur place (étape, acteur, outil, donnée lue ou écrite,
/// phase, processus, capacité). L'outil reconnaît ce qui existe — par le nom normalisé, puis par les autres noms
/// (`ae.alias`, décision 010) —, puis crée le reste et les relations que la place implique, en une seule écriture.
/// Rien n'est écrit tant qu'une ligne reste « à choisir » ou qu'un problème demeure. Le type d'un objet nouveau vient de
/// sa place, par une table fixe ; il est fixé (`TypeOrigin = saisie`), et l'objet entre « Proposé ».
/// </summary>
public sealed class CreationPlan
{
    public const string AliasProperty = "ae.alias";

    private readonly Repository _repo;
    private readonly Metamodel _m;
    private readonly string _user;
    private readonly DateTime _now;
    /// <summary>L'auteur est valideur : ses modifications d'un objet validé ne le renvoient pas à la validation (M6).</summary>
    private readonly bool _validator;

    public CreationPlan(Repository repo, string user = "saisie", DateTime? now = null, bool validator = false)
    {
        _repo = repo;
        _m = repo.Metamodel;
        _user = user;
        _now = now ?? DateTime.UtcNow;
        _validator = validator;
    }

    /// <summary>
    /// M6 (revue de Colbert) : la même règle que la fiche. Un non-valideur qui modifie le fond d'un objet validé le renvoie
    /// à « Proposé » ; la mention du journal est la même que celle de la fiche.
    /// </summary>
    private string Revalidate(ArchObject o, ObjectState before) =>
        Validation.AfterChange(o, before, _validator, _user, _now) ? " ; repassé à l'état proposé" : "";

    // ------------------------------------------------------------ Table place → type et relation

    private string? TypeFor(string concept) =>
        (_m.Transcoding.Elements.FirstOrDefault(r => r.ArchimateType == concept && r.Principal && !r.Conditional)
         ?? _m.Transcoding.Elements.FirstOrDefault(r => r.ArchimateType == concept && !r.Conditional))?.TypeKey;

    private string? RelFor(string concept) =>
        (_m.Transcoding.Relations.FirstOrDefault(r => r.ArchimateType == concept && r.Principal)
         ?? _m.Transcoding.Relations.FirstOrDefault(r => r.ArchimateType == concept))?.TypeKey;

    private static readonly Dictionary<string, string> ConceptOfField = new()
    {
        ["processus"] = "BusinessProcess", ["phase"] = "BusinessProcess", ["etape"] = "BusinessProcess",
        ["capacite"] = "Capability", ["role"] = "BusinessRole", ["outil"] = "ApplicationComponent",
        ["lu"] = "BusinessObject", ["ecrit"] = "BusinessObject",
    };

    private bool Fits(ArchObject o, string field) => field switch
    {
        // M9 : un nouveau processus ne se confond qu'avec un processus de tête, jamais avec une phase ou une étape.
        "processus" => _m.IsA(o.TypeKey, Roles.Process) && !HasParent(o.Id),
        "phase" or "etape" => _m.IsA(o.TypeKey, Roles.Process),
        "capacite" => _m.IsA(o.TypeKey, Roles.Capability),
        "role" => _m.IsA(o.TypeKey, Roles.Who),
        "outil" => _m.IsA(o.TypeKey, Roles.Application) || _m.ConceptOf(o.TypeKey) == "ApplicationService",
        "lu" or "ecrit" => _m.IsA(o.TypeKey, Roles.Data),
        _ => false,
    };

    // ------------------------------------------------------------ Reconnaissance

    private bool HasParent(string id) =>
        _repo.ActiveRelationships.Any(r => r.TargetId == id && IsRel(r.TypeKey, Roles.Decomposition)
                                           && _repo.Objects.TryGetValue(r.SourceId, out var s) && !s.Archived && _m.IsA(s.TypeKey, Roles.Process));

    /// <summary>Les processus de tête qui contiennent cet objet, en remontant la décomposition (lui-même s'il n'a pas de parent).</summary>
    private HashSet<string> TopsOf(string id)
    {
        var tops = new HashSet<string>();
        var seen = new HashSet<string>();
        var todo = new Stack<string>(new[] { id });
        while (todo.TryPop(out var x))
        {
            if (!seen.Add(x)) continue;
            var parents = _repo.ActiveRelationships.Where(r => r.TargetId == x && IsRel(r.TypeKey, Roles.Decomposition)
                                                              && _repo.Objects.TryGetValue(r.SourceId, out var s) && !s.Archived && _m.IsA(s.TypeKey, Roles.Process))
                .Select(r => r.SourceId).ToList();
            if (parents.Count == 0) tops.Add(x);
            foreach (var p in parents) todo.Push(p);
        }
        return tops;
    }

    /// <summary>
    /// EV-18 M9, seconde partie (Colbert, ratifié par Haussman le 03/12) : une étape collée est toujours neuve. Les processus
    /// de tête où une étape de ce nom, ou de cet autre nom, existe déjà, hors celui où l'on colle ; vide sinon. Jamais par le
    /// mot d'une case. L'écran en fait sa forme courte (Y1 de Camille) : « même nom dans 2 autres processus · ce sera une étape
    /// à part », les noms dans l'infobulle.
    /// </summary>
    public List<string> Homonyms(string stepName, string? processId)
    {
        var k = Text.Key(stepName);
        var where = _repo.ActiveObjects
            .Where(o => _m.IsA(o.TypeKey, Roles.Process) && HasParent(o.Id) && (Text.Key(o.Name) == k || Aliases(o).Any(a => Text.Key(a) == k)))
            .SelectMany(o => TopsOf(o.Id)).Where(t => t != processId).Distinct()
            .Select(t => _repo.Objects[t].Name).Order(Text.Order).ToList();
        return where;
    }

    /// <summary>Autres noms d'un objet (<c>ae.alias</c>, décision 010), dans l'ordre où ils ont été retenus.</summary>
    public static IEnumerable<string> Aliases(ArchObject o) =>
        (o.Get(AliasProperty) ?? "").Split(';').Select(a => a.Trim()).Where(a => a.Length > 0);

    /// <summary>
    /// EV-05 R4 : retient <paramref name="alias"/> comme autre nom de l'objet ; rien s'il est déjà son nom ou un autre nom.
    /// Rend vrai si l'objet a changé.
    /// </summary>
    public static bool AddAlias(ArchObject o, string alias, Metamodel m)
    {
        alias = alias.Trim();
        var k = Text.Key(alias);
        if (k.Length == 0 || Text.Key(o.Name) == k || Aliases(o).Any(a => Text.Key(a) == k)) return false;
        SetAliases(o, m, Aliases(o).Append(alias));
        return true;
    }

    /// <summary>EV-05 R4 : retire un autre nom (depuis la fiche). Rend vrai si l'objet a changé.</summary>
    public static bool RemoveAlias(ArchObject o, string alias, Metamodel m)
    {
        var k = Text.Key(alias);
        var kept = Aliases(o).Where(a => Text.Key(a) != k).ToList();
        if (kept.Count == Aliases(o).Count()) return false;
        SetAliases(o, m, kept);
        return true;
    }

    private static void SetAliases(ArchObject o, Metamodel m, IEnumerable<string> aliases)
    {
        var value = string.Join(";", aliases);
        if (value.Length == 0) { o.Properties.RemoveAll(p => p.Key == AliasProperty); return; }
        if (m.Property(AliasProperty) is null)
            m.PropertyDefinitions.Add(new PropertyDefinition { Key = AliasProperty, Label = PropertyLabels.LabelOf(AliasProperty) ?? AliasProperty, Source = "saisie" });
        o.Set(AliasProperty, value);
    }

    /// <summary>
    /// Mots d'un objet dans les cases d'une vue (R1, recette de Haussman du 02/12) : les noms des relations qui le lient à une
    /// étape (« Gestionnaire » pour « Gestionnaire des déclarations » sur le DICT). Le mot affiché reconnaît l'objet.
    /// </summary>
    private IEnumerable<string> Words(ArchObject o) =>
        _repo.ActiveRelationships.Where(r => (r.SourceId == o.Id || r.TargetId == o.Id) && !string.IsNullOrWhiteSpace(r.Name)
                                             && !IsRel(r.TypeKey, Roles.Decomposition) && !IsRel(r.TypeKey, Roles.Sequence)
                                             && _repo.Objects.TryGetValue(r.SourceId == o.Id ? r.TargetId : r.SourceId, out var other) && _m.IsA(other.TypeKey, Roles.Process))
            .Select(r => r.Name!.Trim());

    /// <summary>Où sert un objet (R5) : son type en mots, les étapes qui l'emploient (trois au plus), ses autres noms ; jamais d'identifiant.</summary>
    private string Where(ArchObject o)
    {
        var steps = _repo.ActiveRelationships.Where(r => r.SourceId == o.Id || r.TargetId == o.Id)
            .Select(r => r.SourceId == o.Id ? r.TargetId : r.SourceId)
            .Where(id => _repo.Objects.TryGetValue(id, out var x) && !x.Archived && _m.IsA(x.TypeKey, Roles.Process))
            .Select(id => _repo.Objects[id].Name).Distinct().OrderBy(n => n, Text.Order).ToList();
        var type = _m.Type(o.TypeKey)?.Label ?? o.TypeKey;
        var where = steps.Count == 0 ? "employé nulle part"
            : "sert à " + string.Join(", ", steps.Take(3)) + (steps.Count > 3 ? $" et {steps.Count - 3} autre(s)" : "");
        var aliases = Aliases(o).ToList();
        return $"{type} · {where}" + (aliases.Count > 0 ? " · autres noms : " + string.Join(", ", aliases) : "");
    }

    private PlanCandidate Candidate(ArchObject o) => new(o.Id, o.Name, o.TypeKey, Where(o));

    /// <summary>Une ligne : reconnue par le nom, puis par les autres noms, puis par le mot d'une case ; plusieurs candidats donnent « à choisir », jamais le premier.</summary>
    private PlanLine Recognize(string field, string typed, PlanInput input, IEnumerable<ArchObject>? among = null)
    {
        var key = $"{field}:{Text.Key(typed)}";
        var pool = (among ?? _repo.ActiveObjects).Where(o => Fits(o, field)).ToList();
        var by = "nom";
        var found = pool.Where(o => Text.Key(o.Name) == Text.Key(typed)).ToList();
        if (found.Count == 0) { by = "autre-nom"; found = pool.Where(o => Aliases(o).Any(a => Text.Key(a) == Text.Key(typed))).ToList(); }
        if (found.Count == 0) { by = "mot"; found = pool.Where(o => Words(o).Any(w => Text.Key(w) == Text.Key(typed))).ToList(); }
        var candidates = found.Select(Candidate).ToList();
        var newType = TypeFor(ConceptOfField[field]);
        if (input.Choices.TryGetValue(key, out var chosen))
        {
            if (chosen == PlanStates.New) return new PlanLine(key, field, typed, PlanStates.New, null, newType, candidates);
            if (found.FirstOrDefault(o => o.Id == chosen) is { } c) return new PlanLine(key, field, typed, PlanStates.Recognized, c.Id, c.TypeKey, candidates, by);
        }
        return found.Count switch
        {
            0 => new PlanLine(key, field, typed, PlanStates.New, null, newType, candidates),
            1 => new PlanLine(key, field, typed, PlanStates.Recognized, found[0].Id, found[0].TypeKey, candidates, by),
            _ => new PlanLine(key, field, typed, PlanStates.Choose, null, null, candidates),
        };
    }

    /// <summary>Le mot « automatique » : le défaut, ou un mot déjà employé sur une étape automatique du référentiel.</summary>
    private bool IsAutomaticWord(string typed)
    {
        var k = Text.Key(typed);
        if (k == Text.Key(StepGrid.DefaultAutomaticLabel)) return true;
        return _repo.ActiveObjects.Any(o => string.Equals(o.Get(StepGrid.AutomaticProperty)?.Trim(), "oui", StringComparison.OrdinalIgnoreCase)
                                            && Text.Key(o.Get(StepGrid.AutomaticLabelProperty)) == k);
    }

    // ------------------------------------------------------------ Lecture du processus

    private bool IsRel(string typeKey, string role) => _m.RelType(typeKey)?.Roles.Contains(role) == true;

    private static string? Prop(Relationship r, string key) => r.Properties.FirstOrDefault(p => p.Key == key)?.Value;

    private IEnumerable<string> Children(string id) =>
        _repo.ActiveRelationships.Where(r => r.SourceId == id && IsRel(r.TypeKey, Roles.Decomposition)
                                             && _repo.Objects.TryGetValue(r.TargetId, out var t) && !t.Archived && _m.IsA(t.TypeKey, Roles.Process))
            .Select(r => r.TargetId);

    /// <summary>Étapes du processus dans l'ordre affiché, et ses phases.</summary>
    private (List<string> Leaves, List<string> Phases, bool Branched) Shape(string processId)
    {
        var detail = new StepGrid(_repo).Process(processId);
        // Un processus sans étapes se montre comme sa propre colonne : ce n'est pas une étape (on enchaînerait le processus à sa première étape).
        if (detail is not { HasSteps: true }) detail = null;
        var leaves = detail?.Columns.SelectMany(c => c.Kind == "phase" ? c.Steps.Select(s => s.Id) : new[] { c.Id }).ToList() ?? new List<string>();
        var phases = detail?.Columns.Where(c => c.Kind == "phase").Select(c => c.Id).ToList() ?? new List<string>();
        // Une phase encore vide n'est pas une colonne : on la prend aussi parmi les enfants directs.
        foreach (var c in Children(processId).Where(c => !leaves.Contains(c) && !phases.Contains(c))) phases.Add(c);
        return (leaves, phases, detail?.Columns.Any(c => c.Branched || c.Steps.Any(s => s.Branched)) == true);
    }

    private Relationship? Sequence(string from, string to) =>
        _repo.ActiveRelationships.FirstOrDefault(r => r.SourceId == from && r.TargetId == to && IsRel(r.TypeKey, Roles.Sequence));

    // ------------------------------------------------------------ Complétion

    /// <summary>Complétion d'une case : les objets du bon rôle dont le nom ou un autre nom contient le texte tapé.</summary>
    public List<PlanCandidate> Suggest(string field, string? typed, int max = 12)
    {
        if (!ConceptOfField.ContainsKey(field)) return new();
        var k = Text.Key(typed);
        return _repo.ActiveObjects.Where(o => Fits(o, field))
            .Select(o => (o, rank: k.Length == 0 ? 2 : Text.Key(o.Name).StartsWith(k) ? 0 : Text.Key(o.Name).Contains(k) ? 1
                : Aliases(o).Any(a => Text.Key(a).Contains(k)) || Words(o).Any(w => Text.Key(w).Contains(k)) ? 2 : -1))
            .Where(x => x.rank >= 0).OrderBy(x => x.rank).ThenBy(x => x.o.Name, Text.Order).Take(max)
            .Select(x => Candidate(x.o)).ToList();
    }

    // ------------------------------------------------------------ Simulation et application

    public PlanResult Simulate(PlanInput input) => Run(input, apply: false);

    public PlanResult Apply(PlanInput input) => Run(input, apply: true);

    private PlanResult Run(PlanInput input, bool apply)
    {
        var lines = new List<PlanLine>();
        var problems = new List<string>();
        ArchObject? process = null;
        if (input.ProcessId is { } pid)
        {
            if (!_repo.Objects.TryGetValue(pid, out process) || process.Archived || !_m.IsA(process.TypeKey, Roles.Process)) problems.Add("Processus introuvable.");
        }
        else if (string.IsNullOrWhiteSpace(input.NewProcessName)) problems.Add("Nommez le processus.");
        else
        {
            // M9 (§14.2) : un processus de ce nom existe ; on ne le crée pas une deuxième fois, on l'ouvre.
            var head = Recognize("processus", input.NewProcessName.Trim(), input);
            lines.Add(head);
            if (head.State == PlanStates.Recognized)
                problems.Add($"« {_repo.Objects[head.ObjectId!].Name} » existe déjà : ouvrez ses couloirs pour y ajouter des étapes.");
        }
        if (!string.IsNullOrWhiteSpace(input.Capability)) lines.Add(Recognize("capacite", input.Capability.Trim(), input));

        var step = input.Step;
        ArchObject? existingStep = null;
        var automatic = step?.Automatic ?? false;
        var automaticLabel = string.IsNullOrWhiteSpace(step?.AutomaticLabel) ? null : step!.AutomaticLabel!.Trim();
        var (leaves, phases, branched) = process is null ? (new List<string>(), new List<string>(), false) : Shape(process.Id);
        if (branched && step is { StepId: null }) problems.Add("Insertion linéaire impossible sur ce parcours. Modifiez le dessin source.");
        if (step is not null)
        {
            if (step.StepId is { } sid && (!_repo.Objects.TryGetValue(sid, out existingStep) || !leaves.Contains(sid))) problems.Add("Étape introuvable dans ce processus.");
            if (string.IsNullOrWhiteSpace(step.Name)) problems.Add("Nommez l'étape.");
            if (existingStep is null)
            {
                if (!string.IsNullOrWhiteSpace(step.Phase)) lines.Add(Recognize("phase", step.Phase.Trim(), input, phases.Select(p => _repo.Objects[p])));
                else if (phases.Count > 0) problems.Add("Ce processus a des phases : choisissez celle de l'étape.");
                if (step.AfterStepId is { } after && after != "debut" && !leaves.Contains(after)) problems.Add("L'étape après laquelle insérer n'est pas dans ce processus.");
            }
            foreach (var r in step.Roles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                // Colbert : le libellé « automatique » tapé en acteur pose la propriété ; « Système » seul n'est jamais converti.
                if (IsAutomaticWord(r)) { automatic = true; automaticLabel ??= r; lines.Add(new PlanLine($"role:{Text.Key(r)}", "role", r, PlanStates.Automatic, null, null, new())); }
                else lines.Add(Recognize("role", r, input));
            }
            foreach (var t in step.Tools.Prepend(step.Tool ?? "").Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
                lines.Add(Recognize("outil", t, input));
            foreach (var d in step.Reads.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)) lines.Add(Recognize("lu", d, input));
            foreach (var d in step.Writes.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)) lines.Add(Recognize("ecrit", d, input));
            if (existingStep is null && process is not null)
            {
                var (prev, next) = Neighbours(leaves, step.AfterStepId);
                if (prev is not null && next is not null && Sequence(prev, next) is { } link && Prop(link, StepGrid.RuptureProperty) is not null
                    && step.RuptureGoes is not ("avant" or "apres"))
                    lines.Add(new PlanLine("rupture", "rupture", Prop(link, StepGrid.RuptureProperty)!, PlanStates.Choose, link.Id, null, new()));
            }
        }
        // Une même donnée lue et écrite : un seul accès, sans double ligne de création.
        foreach (var field in new[] { "processus", "capacite", "phase" })
            if (lines.Count(l => l.Field == field) > 1) problems.Add($"Un seul {field} à la fois.");
        foreach (var t in lines.Where(l => l.State == PlanStates.New && l.TypeKey is null).Select(l => l.Field).Distinct())
            problems.Add($"Le métamodèle n'a pas de type pour un « {t} » nouveau.");

        // E4 (§4.3) : une valeur nouvelle proche d'une valeur que l'étape perd pose la question, sans réponse d'avance.
        if (existingStep is not null) lines.AddRange(Renamings(existingStep, lines, input));
        var blocked = problems.Count > 0 || lines.Any(l => l.State == PlanStates.Choose);
        if (!apply || blocked) return new PlanResult(lines, problems, false, process?.Id, existingStep?.Id);
        return Write(input, lines, process, existingStep, leaves, phases, automatic, automaticLabel);
    }

    // ------------------------------------------------------------ Collage d'une liste (tranche 1b)

    /// <summary>Une étape collée et ses tâches (M10 : les lignes en retrait sous elle).</summary>
    public sealed record PastedStep(string Name, List<string> Tasks);

    /// <summary>Une liste collée, lue : les phases dans l'ordre (nom null : pas de phase), chacune avec ses étapes.</summary>
    public sealed record PastedList(List<(string? Phase, List<PastedStep> Steps)> Phases, List<string> Problems)
    {
        public int StepCount => Phases.Sum(p => p.Steps.Count);
        public int TaskCount => Phases.Sum(p => p.Steps.Sum(s => s.Tasks.Count));
        public List<(string? Phase, PastedStep Step)> Flat => Phases.SelectMany(p => p.Steps.Select(s => (p.Phase, s))).ToList();
    }

    /// <summary>Refus d'une étape au cours d'un collage, après la simulation : l'écriture entière est annulée et le message dit laquelle.</summary>
    public sealed class PasteRefusedException(string message) : InvalidOperationException(message);

    private static readonly System.Text.RegularExpressions.Regex StepBullet = new(@"^([-*•–◦·]|\d+[.)])\s*");
    /// <summary>Puces de Word en texte brut, niveaux 2 et 3 (« o », « § », suivis d'une tabulation ou d'espaces) : une tâche (Camille, §14.1).</summary>
    private static readonly System.Text.RegularExpressions.Regex WordSubBullet = new(@"^[o§▪][\t\u00a0]|^[o§▪] {2,}");
    private static readonly System.Text.RegularExpressions.Regex TaskBullet = new(@"^([-*•–◦·▪§]|\d+[.)]|[a-zA-Z][.)])\s+|^[-*•–◦·▪§]\s*");

    /// <summary>
    /// Lit une liste collée (tranche 1b, M10) : une ligne « # Phase » ouvre une phase ; une ligne sans retrait est une étape ;
    /// une ligne **en retrait** (tabulation, ou deux espaces et plus) est une tâche de l'étape au-dessus, comme une liste à
    /// puces imbriquées copiée de Word ou d'un courriel. Puces et numéros en tête de ligne et lignes vides sont ignorés. Si la
    /// liste a des phases, une étape avant la première est un problème ; une tâche sans étape au-dessus aussi, remède dit.
    /// <para>
    /// Cette syntaxe n'est documentée qu'à l'écran, en trois libellés à tenir d'accord avec elle (revue de Colbert, 03/12) :
    /// <c>EMPTY_HINT</c> (step-form.ts, les deux vues vides), l'aide du tiroir (step-drawer.ts, champ du nom) et celle du
    /// formulaire « Nouveau processus » (process-new.ts, sous le champ des étapes). La lecture du HTML collé (Word, OneNote)
    /// est côté interface : paste-reading.ts.
    /// </para>
    /// </summary>
    public static PastedList ReadList(string? text)
    {
        var phases = new List<(string? Phase, List<PastedStep> Steps)>();
        var problems = new List<string>();
        var raw = (text ?? "").Replace("\r", "").Split('\n');
        var hasPhases = raw.Any(l => l.Trim().StartsWith('#'));
        PastedStep? current = null;
        for (var n = 0; n < raw.Length; n++)
        {
            var line = raw[n].Trim();
            if (line.Length == 0) continue;
            var lead = raw[n].Length - raw[n].TrimStart().Length;
            var indented = raw[n][..lead].Contains('\t') || raw[n][..lead].Replace('\u00a0', ' ').Count(c => c == ' ') >= 2 || WordSubBullet.IsMatch(line);
            if (WordSubBullet.IsMatch(line)) line = line[1..].Trim();
            if (!indented && line.StartsWith('#'))
            {
                var name = line.TrimStart('#').Trim();
                current = null;
                if (name.Length == 0) { problems.Add("Une ligne « # » sans nom de phase."); continue; }
                if (phases.Any(p => Text.Key(p.Phase) == Text.Key(name))) problems.Add($"La phase « {name} » apparaît deux fois.");
                phases.Add((name, new List<PastedStep>()));
                continue;
            }
            if (indented)
            {
                var task = TaskBullet.Replace(line, "").Trim();
                if (task.Length == 0) continue;
                if (current is null) { problems.Add($"Ligne {n + 1}, « {task} » est en retrait, mais aucune étape ne la précède. Ôtez le retrait, ou ajoutez l'étape au-dessus."); continue; }
                current.Tasks.Add(task);
                continue;
            }
            var step = StepBullet.Replace(line, "").Trim();
            if (step.Length == 0) continue;
            if (hasPhases && phases.Count == 0) { problems.Add($"« {step} » vient avant la première phase : ouvrez une phase par « # Nom » avant."); continue; }
            if (phases.Count == 0) phases.Add((null, new List<PastedStep>()));
            current = new PastedStep(step, new List<string>());
            phases[^1].Steps.Add(current);
        }
        foreach (var p in phases.Where(p => p.Phase is not null && p.Steps.Count == 0)) problems.Add($"La phase « {p.Phase} » n'a pas d'étape.");
        if (phases.Sum(p => p.Steps.Count) == 0 && !problems.Any(p => p.StartsWith("Ligne "))) problems.Add("La liste n'a pas d'étape.");
        return new PastedList(phases, problems);
    }

    /// <summary>
    /// « Nouveau processus » par collage (tranche 1b) : le nom et la capacité passent par le plan comme d'habitude, puis
    /// chaque étape est ajoutée à la suite, dans sa phase. Rien n'est écrit si une ligne est à choisir, si la liste a un
    /// problème, ou si le nom désigne un processus existant (ses étapes s'ajoutent dans la vue, pas par collage).
    /// </summary>
    public (PlanResult Plan, PastedList List) PasteList(PlanInput input, string? text, bool apply)
    {
        var list = ReadList(text);
        // La simulation porte la première étape : les types d'étape et de phase sont vérifiés avant toute écriture.
        var flat = list.Flat;
        PlanInput First(bool withStep) => new()
        {
            NewProcessName = input.NewProcessName, Capability = input.Capability, Choices = input.Choices,
            Step = withStep && flat.Count > 0 ? new PlanStepInput { Name = flat[0].Step.Name, Phase = flat[0].Phase, Tasks = flat[0].Step.Tasks } : null,
        };
        var head = Run(First(true), apply: false);
        var problems = head.Problems.Concat(list.Problems).Distinct().ToList();
        var blocked = problems.Count > 0 || head.Lines.Any(l => l.State == PlanStates.Choose);
        if (!apply || blocked) return (head with { Problems = problems, Applied = false }, list);
        var created = Run(First(true), apply: true);
        foreach (var (phase, step) in flat.Skip(1))
        {
            var r = Run(new PlanInput { ProcessId = created.ProcessId, Step = new PlanStepInput { Name = step.Name, Phase = phase, Tasks = step.Tasks } }, apply: true);
            if (!r.Applied) throw new PasteRefusedException($"« {step.Name} » refusé : {string.Join(" ; ", r.Problems).TrimEnd('.')}. Rien n'a été créé.");
        }
        return (created with { Lines = head.Lines }, list);
    }

    /// <summary>
    /// EV-18 E5 (M1, maquette §5) : coller plusieurs étapes dans un processus existant, à l'endroit d'un « + » ou dans la
    /// première case. La première étape passe par le plan comme une insertion ordinaire (phase, passage, question de la
    /// rupture, sans réponse d'avance) ; les suivantes s'insèrent à sa suite, dans la même phase. Une rupture qui va
    /// « après » suit la dernière étape collée ; « avant », elle reste devant la première. Rien n'est écrit si la liste a un
    /// problème ou si une question attend sa réponse. Les phases (« # ») ne se collent pas ici : elles viennent avec le
    /// processus, ou une à une.
    /// </summary>
    public (PlanResult Plan, PastedList List) InsertList(PlanInput input, string? text, bool apply)
    {
        var list = ReadList(text);
        var problems = list.Problems.ToList();
        var empty = _repo.Objects.TryGetValue(input.ProcessId ?? "", out var process) && Shape(process.Id).Leaves.Count == 0;
        // W3 (Camille, Haussman) : dans un processus encore vide, une liste à phases se colle comme à la création (M1, le DICT
        // avec ses phases) ; dans un processus qui a des étapes, une phase collée au milieu dirait mal où elle commence.
        if (!empty && list.Phases.Any(p => p.Phase is not null))
            problems.Add("Ici, collez seulement des étapes : une ligne « # » ouvrirait une phase, ce qui ne se fait que dans un processus encore vide.");
        var flat = list.Flat;
        var at = input.Step ?? new PlanStepInput();
        PlanStepInput StepAt(int k, string? after) => new()
        {
            Name = flat[k].Step.Name, Tasks = flat[k].Step.Tasks, Phase = flat[k].Phase ?? at.Phase, AfterStepId = after, RuptureGoes = at.RuptureGoes,
        };
        var head = Run(new PlanInput { ProcessId = input.ProcessId, Step = flat.Count > 0 ? StepAt(0, at.AfterStepId) : new PlanStepInput { Phase = at.Phase, AfterStepId = at.AfterStepId }, Choices = input.Choices }, apply: false);
        problems = head.Problems.Where(p => flat.Count > 0 || p != "Nommez l'étape.").Concat(problems).Distinct().ToList();
        var blocked = problems.Count > 0 || head.Lines.Any(l => l.State == PlanStates.Choose);
        if (!apply || blocked) return (head with { Problems = problems, Applied = false }, list);
        var first = Run(new PlanInput { ProcessId = input.ProcessId, Step = StepAt(0, at.AfterStepId), Choices = input.Choices }, apply: true);
        var last = first.StepId;
        for (var k = 1; k < flat.Count; k++)
        {
            var r = Run(new PlanInput { ProcessId = input.ProcessId, Step = StepAt(k, last), Choices = input.Choices }, apply: true);
            if (!r.Applied) throw new PasteRefusedException($"« {flat[k].Step.Name} » refusé : {string.Join(" ; ", r.Problems).TrimEnd('.')}. Rien n'a été collé.");
            last = r.StepId;
        }
        return (first with { Lines = head.Lines }, list);
    }

    // ------------------------------------------------------------ Retrait d'une étape (EV-18 E3, M4)

    /// <summary>
    /// Retirer une étape d'un processus (maquette de Camille §4.5, règle C1 ratifiée par Haussman) : ce qui en dépend est dit
    /// avant, et l'on archive l'étape et ses liens, jamais l'objet partagé (acteur, outil, donnée). L'enchaînement est recousu
    /// quand l'étape était enchaînée des deux côtés. Une rupture portée par un passage de l'étape ne bouge jamais en silence :
    /// elle va sur le nouvel enchaînement ou elle est retirée, sur une réponse sans valeur cochée d'avance. Une étape qui sert
    /// aussi à un autre processus y reste : seul son lien avec celui-ci est archivé.
    /// </summary>
    public RemovalResult Remove(RemovalInput input, bool apply)
    {
        var problems = new List<string>();
        if (!_repo.Objects.TryGetValue(input.ProcessId ?? "", out var process) || process.Archived || !_m.IsA(process.TypeKey, Roles.Process))
            return RemovalResult.Refused("Processus introuvable.");
        var (leaves, phases, branched) = Shape(process.Id);
        var i = leaves.IndexOf(input.StepId ?? "");
        if (i < 0) return RemovalResult.Refused("Étape introuvable dans ce processus.");
        var step = _repo.Objects[leaves[i]];
        var columns = new StepGrid(_repo).Process(process.Id)!.Columns.SelectMany(c => c.Kind == "phase" ? c.Steps : new List<StepColumn> { c }).ToList();
        var prev = i > 0 ? leaves[i - 1] : null;
        var next = i + 1 < leaves.Count ? leaves[i + 1] : null;
        var inLink = prev is null ? null : Sequence(prev, step.Id);
        var outLink = next is null ? null : Sequence(step.Id, next);
        var direct = prev is not null && next is not null ? Sequence(prev, next) : null;
        // Un raccourci direct peut déjà exister. Ne recoudre que deux passages simples, sans condition.
        if (branched)
        {
            var adjacent = columns.SelectMany(c => c.Passages).Where(p => p.TargetId == step.Id)
                .Concat(columns[i].Passages).ToList();
            if (inLink is null || outLink is null || adjacent.Count != 2 || adjacent.Any(p => p.IsReturn || p.Condition != null)
                || columns[i].Gateway != null || !_m.IsA(step.TypeKey, Roles.Process)
                || columns[i - 1].Passages.Any(p => p.TargetId == next && p.Condition != null))
                return RemovalResult.Refused("Retrait linéaire impossible sur ce parcours. Modifiez le dessin source.");
        }
        var rejoin = inLink is not null && outLink is not null;
        var effects = new List<string>();
        if (rejoin && direct is null) effects.Add($"l'enchaînement {i} → {i + 2} sera créé, pour que le processus reste continu");

        // Ruptures des deux passages de l'étape, avec leur numéro dans la vue.
        string? Rupture(Relationship? r) => r is null ? null : Prop(r, StepGrid.RuptureProperty) is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        string Named(int? index, Relationship r) => (index is { } k && columns[k].Next?.Number is { } n ? $"n°{n} " : "") + $"« {Rupture(r)} »";
        var ruptures = new List<(string Side, Relationship Link, string Label)>();
        if (Rupture(inLink) is not null) ruptures.Add(("entree", inLink!, Named(i - 1, inLink!)));
        if (Rupture(outLink) is not null) ruptures.Add(("sortie", outLink!, Named(i, outLink!)));
        var movable = rejoin && Rupture(direct) is null;
        string TitleKept(Relationship r) => $"Son titre « {Rupture(r)} » ne change pas : vous pourrez le modifier dans le texte des ruptures.";
        string? question = null;
        var options = new List<RemovalOption>();
        if (ruptures.Count > 0 && !movable)
            foreach (var r in ruptures)
                effects.Add($"la rupture {r.Label} est retirée : le passage qui la porte disparaît, sans enchaînement pour la recevoir");
        else if (ruptures.Count == 1)
        {
            question = $"La rupture {ruptures[0].Label} est sur un passage de l'étape. Où va-t-elle ?";
            options.Add(new("garder", $"Sur le nouvel enchaînement {i} → {i + 2}", TitleKept(ruptures[0].Link)));
            options.Add(new("retirer", "Retirer aussi la rupture"));
        }
        else if (ruptures.Count == 2)
        {
            question = $"Les ruptures {ruptures[0].Label} et {ruptures[1].Label} sont sur les passages de l'étape ; le nouvel enchaînement {i} → {i + 2} n'en porte qu'une. Laquelle garder ?";
            options.Add(new("entree", $"Garder {ruptures[0].Label}", TitleKept(ruptures[0].Link)));
            options.Add(new("sortie", $"Garder {ruptures[1].Label}", TitleKept(ruptures[1].Link)));
            options.Add(new("retirer", "Retirer les deux"));
        }

        // L'étape sert-elle ailleurs ? Ses parents hors de ce processus (lui-même et ses phases) le disent.
        var here = phases.Append(process.Id).ToHashSet();
        var compositions = _repo.ActiveRelationships.Where(r => r.TargetId == step.Id && IsRel(r.TypeKey, Roles.Decomposition)).ToList();
        var elsewhere = compositions.Where(r => !here.Contains(r.SourceId) && _repo.Objects.TryGetValue(r.SourceId, out var p) && !p.Archived)
            .Select(r => _repo.Objects[r.SourceId].Name).Distinct().OrderBy(n => n, Text.Order).ToList();
        var shared = elsewhere.Count > 0;
        string Quote(IEnumerable<string> names) => string.Join(", ", names.Select(n => $"« {n} »"));
        string? Other(Relationship r) => r.SourceId == step.Id ? r.TargetId : r.TargetId == step.Id ? r.SourceId : null;
        var links = _repo.ActiveRelationships.Where(r => r.SourceId == step.Id || r.TargetId == step.Id).ToList();
        if (shared)
            effects.Add($"l'étape sert aussi à {Quote(elsewhere)} : elle y reste, avec ses acteurs, ses outils et ses données ; seul son lien avec ce processus est archivé");
        else
        {
            var kept = new List<string>();
            var orphan = new List<string>();
            var others = new List<string>();
            foreach (var r in links.Where(r => !IsRel(r.TypeKey, Roles.Decomposition) || !here.Contains(r.SourceId)))
            {
                if (r == inLink || r == outLink || !_repo.Objects.TryGetValue(Other(r)!, out var o)) continue;
                if (Fits(o, "lu"))
                {
                    var stillUsed = leaves.Where(l => l != step.Id).Any(l => _repo.ActiveRelationships.Any(x => (x.SourceId == l && x.TargetId == o.Id || x.TargetId == l && x.SourceId == o.Id)));
                    (stillUsed ? kept : orphan).Add(o.Name);
                }
                else if (Fits(o, "role") || Fits(o, "outil")) kept.Add(o.Name);
                else others.Add(o.Name);
            }
            foreach (var d in orphan.Distinct())
                effects.Add($"« {d} » n'est plus lu ni écrit par aucune étape de ce processus ; la donnée reste au référentiel");
            if (kept.Count > 0)
            {
                var k = kept.Distinct().ToList();
                effects.Add($"{Quote(k)} {(k.Count > 1 ? "restent" : "reste")} au référentiel : seuls leurs liens avec l'étape sont archivés");
            }
            if (others.Count > 0)
                effects.Add($"{others.Count} autre{(others.Count > 1 ? "s" : "")} lien{(others.Count > 1 ? "s" : "")} de l'étape, avec {Quote(others.Distinct())}, {(others.Count > 1 ? "sont archivés" : "est archivé")}");
        }
        var phase = compositions.FirstOrDefault(r => phases.Contains(r.SourceId))?.SourceId;
        if (phase is not null && !leaves.Any(l => l != step.Id && _repo.ActiveRelationships.Any(r => r.SourceId == phase && r.TargetId == l && IsRel(r.TypeKey, Roles.Decomposition))))
            effects.Add($"la phase « {_repo.Objects[phase].Name} » n'aura plus d'étape : elle n'est plus affichée, mais reste au référentiel");
        if (leaves.Count == 1) effects.Add("le processus n'aura plus d'étape");

        var result = new RemovalResult(step.Name, i + 1, effects, question, options, problems, false, shared);
        var choice = input.Rupture;
        if (!apply || (question is not null && !options.Any(o => o.Value == choice))) return result;

        // Écriture : les passages, puis l'étape (ou son seul lien avec ce processus).
        if (rejoin)
        {
            var keep = !movable ? null : choice switch
            {
                "garder" => ruptures[0].Link,
                "entree" => inLink,
                "sortie" => outLink,
                _ => null,
            };
            if (direct is null && keep == inLink) { inLink!.TargetId = next!; outLink!.Archived = true; }
            else if (direct is null && keep == outLink) { outLink!.SourceId = prev!; inLink!.Archived = true; }
            else
            {
                inLink!.Archived = true;
                outLink!.Archived = true;
                var target = direct ?? Link("Triggering", prev!, next!);
                if (keep is not null)
                {
                    // Revue de Colbert : remplacer, jamais ajouter. Toutes les rupture* du direct partent, même celles que la
                    // gardée ne porte pas, puis celles de la gardée sont copiées.
                    target.Properties.RemoveAll(x => x.Key.StartsWith(StepGrid.RuptureProperty));
                    foreach (var p in keep.Properties.Where(p => p.Key.StartsWith(StepGrid.RuptureProperty)).ToList())
                        target.Properties.Add(new PropertyValue { Key = p.Key, Value = p.Value });
                }
            }
        }
        else
        {
            if (inLink is not null) inLink.Archived = true;
            if (outLink is not null) outLink.Archived = true;
        }
        var before = ChangeSet.Capture(step);
        if (shared)
        {
            foreach (var r in compositions.Where(r => here.Contains(r.SourceId))) r.Archived = true;
            _repo.Log(_user, "Étape retirée du processus (vue en couloirs)", JournalKinds.Object, step.Id, null, $"{step.Name} : retirée de « {process.Name} », elle reste dans {Quote(elsewhere)}");
        }
        else
        {
            // Une relation recousue (la rupture gardée) ne touche plus l'étape : elle reste.
            foreach (var r in links.Where(r => r.SourceId == step.Id || r.TargetId == step.Id)) r.Archived = true;
            step.Archived = true;
            step.UpdatedAt = _now;
            step.UpdatedBy = _user;
            _repo.Log(_user, "Étape retirée (vue en couloirs)", JournalKinds.Object, step.Id, ChangeSet.Between(_m, before, ChangeSet.Capture(step)),
                $"{step.Name} : retirée de « {process.Name} »");
        }
        return result with { Applied = true };
    }

    // ------------------------------------------------------------ Remplacer ou renommer partout (EV-18 E4, M3)

    /// <summary>Lu et écrit désignent les mêmes objets : une seule question pour une donnée.</summary>
    private static string Group(string field) => field is "lu" or "ecrit" ? "donnee" : field;

    /// <summary>
    /// Nom proche (§4.3, seuil validé par Haussman) : au plus une lettre d'écart sous 8 caractères, deux au-delà, ou l'ancien
    /// nom suivi de mots ajoutés (« Gestion des dossiers » → « Gestion des dossiers DICT »). Casse et espaces ignorés.
    /// </summary>
    public static bool Near(string? old, string? typed, NearMode mode = NearMode.Rename) => Closeness(old, typed, mode) > 0;

    /// <summary>
    /// La seule mesure de proximité de deux noms (décision 010, point 4 ; condition de Colbert du 03/12), de 0 à 1.
    /// <list type="bullet">
    /// <item><see cref="NearMode.Rename"/> (E4) : 1 si <see cref="Near"/> au sens du renommage, 0 sinon. Un nom raccourci
    /// n'est pas proche : on protège l'objet existant.</item>
    /// <item><see cref="NearMode.Proposal"/> (EV-05 R1) : dans les deux sens, car un dessin abrège (« CRM » pour « CRM
    /// Usagers ») ou ajoute (« Ondine (à décommissionner) ») ; et, plus bas, la part des mots qui se retrouvent en tête d'un
    /// mot de l'autre nom (« Recouvrement » et « RECOUVR », « Paiement CB » et « Paiement en ligne »). Une proposition
    /// n'est jamais appliquée sans « Prendre » (Haussman).</item>
    /// </list>
    /// </summary>
    public static double Closeness(string? old, string? typed, NearMode mode = NearMode.Rename)
    {
        var a = Text.Key(old);
        var b = Text.Key(typed);
        if (a.Length == 0 || b.Length == 0 || a == b) return 0;
        if (b.StartsWith(a + " ")) return 1;
        if (mode == NearMode.Proposal && a.StartsWith(b + " ")) return 1;
        if (Spelled(a, b)) return 1;
        if (mode == NearMode.Rename) return 0;
        var x = Words(a); var y = Words(b);
        if (x.Count == 0 || y.Count == 0 || y.Count > MaxProposalWords) return 0;
        // Mots communs, des deux côtés (Dice) : un mot égal compte 1, un mot qui commence l'autre (4 lettres au moins) 0,8.
        static double Same(string w, string v) => w == v ? 1 : Math.Min(w.Length, v.Length) >= 4 && (w.StartsWith(v) || v.StartsWith(w)) ? 0.8 : 0;
        var shared = y.Sum(v => x.Max(w => Same(w, v))) + x.Sum(w => y.Max(v => Same(w, v)));
        return 0.9 * shared / (x.Count + y.Count);
    }

    /// <summary>EV-05 R1 : en dessous, deux noms ne sont pas proposés l'un pour l'autre (réglé sur le dessin de collègue d'Hydréane).</summary>
    public const double ProposalThreshold = 0.4;

    /// <summary>Un libellé de plus de mots est une note ou une phrase (« À confirmer : reprise de l'historique… ») : rien à proposer.</summary>
    private const int MaxProposalWords = 5;

    private static readonly HashSet<string> StopWords = new() { "de", "des", "du", "la", "le", "les", "et", "d", "l", "en", "au", "aux", "a", "par", "sur", "pour" };

    private static List<string> Words(string key) => key.Split(' ').Where(w => w.Length > 1 && !StopWords.Contains(w)).ToList();

    /// <summary>Au plus une lettre d'écart sous 8 caractères, deux au-delà (Levenshtein).</summary>
    private static bool Spelled(string a, string b)
    {
        var max = Math.Max(a.Length, b.Length) < 8 ? 1 : 2;
        if (Math.Abs(a.Length - b.Length) > max) return false;
        var d = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) d[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            var prev = d[0];
            d[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cur = d[j];
                d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prev + (a[i - 1] == b[j - 1] ? 0 : 1));
                prev = cur;
            }
        }
        return d[b.Length] <= max;
    }

    /// <summary>Étapes (processus feuilles) qui emploient l'objet, sauf <paramref name="except"/>, et leurs processus de tête.</summary>
    public (List<string> Steps, List<string> Processes) Uses(string objectId, string? except = null)
    {
        var steps = _repo.ActiveRelationships.Where(r => (r.SourceId == objectId || r.TargetId == objectId) && !IsRel(r.TypeKey, Roles.Decomposition))
            .Select(r => r.SourceId == objectId ? r.TargetId : r.SourceId)
            .Where(id => id != except && _repo.Objects.TryGetValue(id, out var x) && !x.Archived && _m.IsA(x.TypeKey, Roles.Process) && !Children(id).Any())
            .Distinct().ToList();
        string Top(string id)
        {
            var seen = new HashSet<string>();
            while (seen.Add(id) && _repo.ActiveRelationships.FirstOrDefault(r => r.TargetId == id && IsRel(r.TypeKey, Roles.Decomposition)
                       && _repo.Objects.TryGetValue(r.SourceId, out var p) && !p.Archived && _m.IsA(p.TypeKey, Roles.Process)) is { } up) id = up.SourceId;
            return id;
        }
        var processes = steps.Select(Top).Distinct().Select(id => _repo.Objects[id].Name).OrderBy(n => n, Text.Order).ToList();
        return (steps, processes);
    }

    /// <summary>« sert aussi à 5 autres étapes dans 3 processus : A, B, C » ; ou « ne sert à aucune autre étape ».</summary>
    private string UsesText(string objectId, string? except)
    {
        var (steps, processes) = Uses(objectId, except);
        if (steps.Count == 0) return except is null ? "ne sert à aucune étape" : "ne sert à aucune autre étape";
        var other = except is null ? "" : (steps.Count > 1 ? " autres" : " autre");
        return $"sert {(except is null ? "" : "aussi ")}à {steps.Count}{other} étape{(steps.Count > 1 ? "s" : "")} dans {processes.Count} processus : {string.Join(", ", processes)}";
    }

    private IEnumerable<PlanLine> Renamings(ArchObject step, List<PlanLine> lines, PlanInput input)
    {
        var linked = _repo.ActiveRelationships.Where(r => (r.SourceId == step.Id || r.TargetId == step.Id) && !IsRel(r.TypeKey, Roles.Decomposition) && !IsRel(r.TypeKey, Roles.Sequence))
            .Select(r => r.SourceId == step.Id ? r.TargetId : r.SourceId).Distinct()
            .Select(id => _repo.Objects.GetValueOrDefault(id)).OfType<ArchObject>().Where(o => !o.Archived).ToList();
        var kept = lines.Where(l => l.State == PlanStates.Recognized && l.ObjectId is not null).Select(l => l.ObjectId!).ToHashSet();
        var seen = new HashSet<string>();
        foreach (var l in lines.Where(l => l.State == PlanStates.New && l.Field is "role" or "outil" or "lu" or "ecrit").ToList())
        {
            var key = $"renommage:{Group(l.Field)}:{Text.Key(l.Typed)}";
            if (!seen.Add(key)) continue;
            var near = linked.Where(o => Fits(o, l.Field) && !kept.Contains(o.Id) && Near(o.Name, l.Typed)).ToList();
            if (near.Count == 0) continue;
            var candidates = near.Select(o => new PlanCandidate(o.Id, o.Name, o.TypeKey, UsesText(o.Id, step.Id))).ToList();
            input.Choices.TryGetValue(key, out var c);
            if (c == PlanStates.Replace) yield return new PlanLine(key, "renommage", l.Typed, PlanStates.Replace, null, null, candidates, l.Field);
            else if (near.FirstOrDefault(o => o.Id == c) is { } o) yield return new PlanLine(key, "renommage", l.Typed, PlanStates.Rename, o.Id, o.TypeKey, candidates, l.Field);
            else yield return new PlanLine(key, "renommage", l.Typed, PlanStates.Choose, null, null, candidates, l.Field);
        }
    }

    /// <summary>Renommer un objet : l'ancien nom devient un autre nom (<c>ae.alias</c>), que la reconnaissance retrouve.</summary>
    private void Rename(ArchObject o, string name)
    {
        name = name.Trim();
        var before = ChangeSet.Capture(o);
        var old = o.Name;
        var aliases = Aliases(o).Where(a => Text.Key(a) != Text.Key(name)).ToList();
        if (!aliases.Any(a => Text.Key(a) == Text.Key(old))) aliases.Add(old);
        o.Name = name;
        SetProperty(o, AliasProperty, string.Join(";", aliases));
        o.UpdatedAt = _now;
        o.UpdatedBy = _user;
        var proposed = Revalidate(o, before);
        _repo.Log(_user, "Objet renommé (vue en couloirs)", JournalKinds.Object, o.Id, ChangeSet.Between(_m, before, ChangeSet.Capture(o)),
            $"{old} → {name} ; l'ancien nom devient un autre nom{proposed}");
    }

    /// <summary>
    /// Renommer partout (§4.3, menu de la case) : ce qui sera touché est dit avant (étapes, processus). Refusé pour un nom vide,
    /// inchangé, ou déjà porté par un autre objet du même type (il ferait un homonyme).
    /// </summary>
    public RenameResult RenameEverywhere(RenameInput input, bool apply)
    {
        if (!_repo.Objects.TryGetValue(input.ObjectId ?? "", out var o) || o.Archived) return RenameResult.Refused("Objet introuvable.");
        var name = (input.Name ?? "").Trim();
        var (steps, processes) = Uses(o.Id);
        var type = _m.Type(o.TypeKey)?.Label ?? o.TypeKey;
        // V2 (Camille) : le mot de la ligne de la vue, pas le type ArchiMate ; le type exact reste sur la fiche.
        var word = Fits(o, "outil") ? "Un autre outil" : Fits(o, "role") ? "Un autre acteur" : Fits(o, "lu") ? "Une autre donnée" : "Un autre objet";
        var problems = new List<string>();
        if (name.Length == 0) problems.Add("Tapez le nouveau nom.");
        else if (name == o.Name) problems.Add("C'est déjà son nom.");
        else if (_repo.ActiveObjects.Any(x => x.Id != o.Id && x.TypeKey == o.TypeKey && Text.Key(x.Name) == Text.Key(name)))
            problems.Add($"{word} s'appelle déjà « {name} » : choisissez un autre nom.");
        var result = new RenameResult(o.Name, name, type, steps.Count, processes, problems, false);
        if (!apply || problems.Count > 0) return result;
        Rename(o, name);
        return result with { Applied = true };
    }

    private static (string? Prev, string? Next) Neighbours(List<string> leaves, string? after)
    {
        if (after == "debut") return (null, leaves.FirstOrDefault());
        if (after is null) return (leaves.LastOrDefault(), null);
        var i = leaves.IndexOf(after);
        return (after, i + 1 < leaves.Count ? leaves[i + 1] : null);
    }

    // ------------------------------------------------------------ Écriture

    private ArchObject Create(string typeKey, string name)
    {
        var o = new ArchObject
        {
            Id = StableIds.Object(_repo, "saisie", typeKey, name), TypeKey = typeKey, Name = name, Source = "saisie",
            TypeOrigin = TypeOrigins.Manual, UpdatedAt = _now, UpdatedBy = _user,
        };
        Validation.Enter(o, Validation.Proposed, _user, _now);
        _repo.Objects[o.Id] = o;
        _repo.Log(_user, "Objet créé (création rapide)", JournalKinds.Object, o.Id, null, o.Name);
        return o;
    }

    private Relationship Link(string concept, string source, string target, string? access = null)
    {
        var type = RelFor(concept) ?? throw new InvalidOperationException($"Pas de type de relation pour {concept}.");
        var r = new Relationship
        {
            Id = StableIds.Relation(_repo, type, source, target), TypeKey = type,
            SourceId = source, TargetId = target, AccessType = access, Source = "saisie", TypeOrigin = TypeOrigins.Manual,
        };
        _repo.Relationships[r.Id] = r;
        return r;
    }

    private string Resolve(PlanLine line) => line.State == PlanStates.Recognized ? line.ObjectId! : Create(line.TypeKey!, line.Typed).Id;

    private void EnsureDefinition(string key)
    {
        if (_m.Property(key) is null) _m.PropertyDefinitions.Add(new PropertyDefinition { Key = key, Label = PropertyLabels.LabelOf(key) ?? key, Source = "saisie" });
    }

    private void SetProperty(ArchObject o, string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) { o.Properties.RemoveAll(p => p.Key == key); return; }
        EnsureDefinition(key);
        o.Set(key, value);
    }

    private PlanResult Write(PlanInput input, List<PlanLine> lines, ArchObject? process, ArchObject? existingStep, List<string> leaves, List<string> phases,
        bool automatic, string? automaticLabel)
    {
        // E4 : « renommer partout » d'abord ; la valeur tapée désigne alors l'objet renommé, dont la relation est gardée.
        foreach (var ren in lines.Where(l => l.Field == "renommage" && l.State == PlanStates.Rename).ToList())
        {
            var o = _repo.Objects[ren.ObjectId!];
            Rename(o, ren.Typed);
            lines = lines.Select(l => l.State == PlanStates.New && Group(l.Field) == Group(ren.By!) && Text.Key(l.Typed) == Text.Key(ren.Typed)
                ? l with { State = PlanStates.Recognized, ObjectId = o.Id, TypeKey = o.TypeKey, By = "nom" } : l).ToList();
        }
        // Les relations de la phase et de la capacité ne sont créées qu'une fois : on regarde l'existant avant de lier.
        bool Linked(string a, string b) => _repo.ActiveRelationships.Any(r => r.SourceId == a && r.TargetId == b || r.SourceId == b && r.TargetId == a);
        if (process is null)
        {
            var line = lines.Single(l => l.Field == "processus");
            process = _repo.Objects[Resolve(line)];
        }
        if (lines.FirstOrDefault(l => l.Field == "capacite") is { } capLine)
        {
            var cap = Resolve(capLine);
            if (!Linked(process.Id, cap)) Link("Realization", process.Id, cap);
        }
        var step = input.Step;
        if (step is null) return new PlanResult(lines, new(), true, process.Id, null);

        ArchObject s;
        ObjectState? stepBefore = null;
        if (existingStep is not null)
        {
            s = existingStep;
            stepBefore = ChangeSet.Capture(s);
            if (s.Name != step.Name.Trim()) s.Name = step.Name.Trim();
        }
        else
        {
            s = Create(TypeFor("BusinessProcess")!, step.Name.Trim());
            var parent = process.Id;
            if (lines.FirstOrDefault(l => l.Field == "phase") is { } phaseLine)
            {
                parent = Resolve(phaseLine);
                if (!Children(process.Id).Contains(parent)) Link("Composition", process.Id, parent);
            }
            Link("Composition", parent, s.Id);
            var (prev, next) = Neighbours(leaves, step.AfterStepId);
            var link = prev is not null && next is not null ? Sequence(prev, next) : null;
            if (link is not null && step.RuptureGoes == "apres") { link.SourceId = s.Id; Link("Triggering", prev!, s.Id); }
            else if (link is not null) { link.TargetId = s.Id; Link("Triggering", s.Id, next!); }
            else
            {
                if (prev is not null) Link("Triggering", prev, s.Id);
                if (next is not null) Link("Triggering", s.Id, next);
            }
        }

        // Cases de l'étape : on ajoute ce qui manque, on retire (archive) ce qui n'est plus voulu, on garde les relations.
        var mine = _repo.ActiveRelationships.Where(r => (r.SourceId == s.Id || r.TargetId == s.Id)
                                                        && !IsRel(r.TypeKey, Roles.Decomposition) && !IsRel(r.TypeKey, Roles.Sequence)).ToList();
        string Other(Relationship r) => r.SourceId == s.Id ? r.TargetId : r.SourceId;
        ArchObject? O(string id) => _repo.Objects.GetValueOrDefault(id);

        // R1 : une valeur reconnue par le mot d'une case garde ce mot sur la relation créée, la case le redit.
        string? WordOf(string id) => lines.FirstOrDefault(l => l.ObjectId == id && l.By == "mot" && l.State == PlanStates.Recognized)?.Typed;
        Relationship Named(Relationship r, string id) { if (WordOf(id) is { } w) r.Name = w; return r; }
        var roles = lines.Where(l => l.Field == "role" && l.State != PlanStates.Automatic).Select(Resolve).ToHashSet();
        foreach (var r in mine.Where(r => O(Other(r)) is { } o && Fits(o, "role") && !roles.Contains(o.Id))) r.Archived = true;
        foreach (var id in roles.Where(id => !mine.Any(r => !r.Archived && Other(r) == id))) Named(Link("Assignment", id, s.Id), id);

        var tools = lines.Where(l => l.Field == "outil").Select(Resolve).ToHashSet();
        foreach (var r in mine.Where(r => O(Other(r)) is { } o && Fits(o, "outil") && !tools.Contains(o.Id))) r.Archived = true;
        foreach (var id in tools.Where(id => !mine.Any(r => !r.Archived && Other(r) == id))) Named(Link("Serving", id, s.Id), id);

        var reads = lines.Where(l => l.Field == "lu").Select(Resolve).ToHashSet();
        var writes = lines.Where(l => l.Field == "ecrit").Select(l => l.State == PlanStates.New && lines.FirstOrDefault(x => x.Field == "lu" && Text.Key(x.Typed) == Text.Key(l.Typed)) is { } same
            ? reads.First(id => Text.Key(O(id)!.Name) == Text.Key(same.Typed)) : Resolve(l)).ToHashSet();
        foreach (var d in reads.Union(writes))
        {
            var access = reads.Contains(d) && writes.Contains(d) ? "ReadWrite" : reads.Contains(d) ? "Read" : "Write";
            // Retirer « lu » d'un lu-et-écrit le ramène à Write : la relation est modifiée, pas recréée (aller-retour Archi).
            if (mine.FirstOrDefault(r => !r.Archived && Other(r) == d && (r.AccessType is not null || _m.RelConceptOf(r.TypeKey) == "Access")) is { } existing)
                existing.AccessType = access;
            else Named(Link("Access", s.Id, d, access), d);
        }
        foreach (var r in mine.Where(r => !r.Archived && O(Other(r)) is { } o && Fits(o, "lu") && !reads.Contains(o.Id) && !writes.Contains(o.Id))) r.Archived = true;

        SetProperty(s, StepGrid.TasksProperty, string.Join("\n", step.Tasks.Select(t => t.Trim()).Where(t => t.Length > 0)));
        SetProperty(s, StepGrid.AutomaticProperty, automatic ? "oui" : null);
        SetProperty(s, StepGrid.AutomaticLabelProperty, automatic ? automaticLabel : null);
        s.UpdatedAt = _now;
        s.UpdatedBy = _user;
        var stepProposed = stepBefore is null ? "" : Revalidate(s, stepBefore);
        _repo.Log(_user, existingStep is null ? "Étape ajoutée (création rapide)" : "Étape modifiée (création rapide)", JournalKinds.Object, s.Id, null,
            $"{s.Name} : {lines.Count(l => l.State == PlanStates.Recognized)} reconnu(s), {lines.Count(l => l.State == PlanStates.New)} nouveau(x){stepProposed}");
        return new PlanResult(lines, new(), true, process.Id, s.Id);
    }
}

/// <summary>Sens de <see cref="CreationPlan.Closeness"/> : renommage (E4, strict) ou proposition (EV-05 R1, dans les deux sens).</summary>
public enum NearMode { Rename, Proposal }
