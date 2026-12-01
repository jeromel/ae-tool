namespace AeTool.Core;

/// <summary>États d'une ligne du plan de création (note EV-14 de Colbert, lot 3).</summary>
public static class PlanStates
{
    public const string Recognized = "reconnu";
    public const string Choose = "a-choisir";
    public const string New = "nouveau";
    /// <summary>« Système (exécution automatique) » tapé en acteur : pose la propriété, ne crée aucun objet.</summary>
    public const string Automatic = "automatique";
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
}

/// <summary>Un objet candidat ; <c>Where</c> dit où il sert (les étapes qui l'emploient), pour choisir entre homonymes.</summary>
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

    public CreationPlan(Repository repo, string user = "saisie", DateTime? now = null)
    {
        _repo = repo;
        _m = repo.Metamodel;
        _user = user;
        _now = now ?? DateTime.UtcNow;
    }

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
        "processus" or "phase" or "etape" => _m.IsA(o.TypeKey, Roles.Process),
        "capacite" => _m.IsA(o.TypeKey, Roles.Capability),
        "role" => _m.IsA(o.TypeKey, Roles.Who),
        "outil" => _m.IsA(o.TypeKey, Roles.Application) || _m.ConceptOf(o.TypeKey) == "ApplicationService",
        "lu" or "ecrit" => _m.IsA(o.TypeKey, Roles.Data),
        _ => false,
    };

    // ------------------------------------------------------------ Reconnaissance

    private static IEnumerable<string> Aliases(ArchObject o) =>
        (o.Get(AliasProperty) ?? "").Split(';').Select(a => a.Trim()).Where(a => a.Length > 0);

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
    private (List<string> Leaves, List<string> Phases) Shape(string processId)
    {
        var detail = new StepGrid(_repo).Process(processId);
        // Un processus sans étapes se montre comme sa propre colonne : ce n'est pas une étape (on enchaînerait le processus à sa première étape).
        if (detail is not { HasSteps: true }) detail = null;
        var leaves = detail?.Columns.SelectMany(c => c.Kind == "phase" ? c.Steps.Select(s => s.Id) : new[] { c.Id }).ToList() ?? new List<string>();
        var phases = detail?.Columns.Where(c => c.Kind == "phase").Select(c => c.Id).ToList() ?? new List<string>();
        // Une phase encore vide n'est pas une colonne : on la prend aussi parmi les enfants directs.
        foreach (var c in Children(processId).Where(c => !leaves.Contains(c) && !phases.Contains(c))) phases.Add(c);
        return (leaves, phases);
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
        else lines.Add(Recognize("processus", input.NewProcessName.Trim(), input));
        if (!string.IsNullOrWhiteSpace(input.Capability)) lines.Add(Recognize("capacite", input.Capability.Trim(), input));

        var step = input.Step;
        ArchObject? existingStep = null;
        var automatic = step?.Automatic ?? false;
        var automaticLabel = string.IsNullOrWhiteSpace(step?.AutomaticLabel) ? null : step!.AutomaticLabel!.Trim();
        var (leaves, phases) = process is null ? (new List<string>(), new List<string>()) : Shape(process.Id);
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

        var blocked = problems.Count > 0 || lines.Any(l => l.State == PlanStates.Choose);
        if (!apply || blocked) return new PlanResult(lines, problems, false, process?.Id, existingStep?.Id);
        return Write(input, lines, process, existingStep, leaves, phases, automatic, automaticLabel);
    }

    // ------------------------------------------------------------ Collage d'une liste (tranche 1b)

    /// <summary>Une liste collée, lue : les phases dans l'ordre (nom null : pas de phase), chacune avec ses étapes.</summary>
    public sealed record PastedList(List<(string? Phase, List<string> Steps)> Phases, List<string> Problems)
    {
        public int StepCount => Phases.Sum(p => p.Steps.Count);
    }

    /// <summary>
    /// Lit une liste collée (tranche 1b) : une ligne « # Phase » ouvre une phase, chaque ligne suivante est une étape. Les
    /// puces et numéros en tête de ligne (« - », « * », « • », « 1. », « 1) ») et les lignes vides sont ignorés. Si la
    /// liste a des phases, une étape avant la première est un problème : le processus aurait des étapes hors phase.
    /// </summary>
    public static PastedList ReadList(string? text)
    {
        var phases = new List<(string? Phase, List<string> Steps)>();
        var problems = new List<string>();
        var lines = (text ?? "").Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var hasPhases = lines.Any(l => l.StartsWith('#'));
        foreach (var line in lines)
        {
            if (line.StartsWith('#'))
            {
                var name = line.TrimStart('#').Trim();
                if (name.Length == 0) { problems.Add("Une ligne « # » sans nom de phase."); continue; }
                if (phases.Any(p => Text.Key(p.Phase) == Text.Key(name))) problems.Add($"La phase « {name} » apparaît deux fois.");
                phases.Add((name, new List<string>()));
                continue;
            }
            var step = System.Text.RegularExpressions.Regex.Replace(line, @"^([-*•–]|\d+[.)])\s*", "").Trim();
            if (step.Length == 0) continue;
            if (hasPhases && phases.Count == 0) { problems.Add($"« {step} » vient avant la première phase : ouvrez une phase par « # Nom » avant."); continue; }
            if (phases.Count == 0) phases.Add((null, new List<string>()));
            phases[^1].Steps.Add(step);
        }
        foreach (var p in phases.Where(p => p.Phase is not null && p.Steps.Count == 0)) problems.Add($"La phase « {p.Phase} » n'a pas d'étape.");
        if (phases.Sum(p => p.Steps.Count) == 0) problems.Add("La liste n'a pas d'étape.");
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
        var flat = list.Phases.SelectMany(p => p.Steps.Select(s => (p.Phase, Step: s))).ToList();
        PlanInput First(bool withStep) => new()
        {
            NewProcessName = input.NewProcessName, Capability = input.Capability, Choices = input.Choices,
            Step = withStep && flat.Count > 0 ? new PlanStepInput { Name = flat[0].Step, Phase = flat[0].Phase } : null,
        };
        var head = Run(First(true), apply: false);
        var problems = head.Problems.Concat(list.Problems).Distinct().ToList();
        if (head.Lines.FirstOrDefault(l => l.Field == "processus") is { State: PlanStates.Recognized })
            problems.Add("Ce processus existe déjà : ajoutez ses étapes dans la vue en couloirs.");
        var blocked = problems.Count > 0 || head.Lines.Any(l => l.State == PlanStates.Choose);
        if (!apply || blocked) return (head with { Problems = problems, Applied = false }, list);
        var created = Run(First(true), apply: true);
        foreach (var (phase, step) in flat.Skip(1))
        {
            var r = Run(new PlanInput { ProcessId = created.ProcessId, Step = new PlanStepInput { Name = step, Phase = phase } }, apply: true);
            if (!r.Applied) throw new InvalidOperationException($"Collage : « {step} » refusé ({string.Join(" ; ", r.Problems)}).");
        }
        return (created with { Lines = head.Lines }, list);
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
            Id = "id-" + Guid.NewGuid().ToString("N"), TypeKey = typeKey, Name = name, Source = "saisie",
            TypeOrigin = TypeOrigins.Manual, UpdatedAt = _now, UpdatedBy = _user,
        };
        Validation.Enter(o, Validation.Proposed, _user, _now);
        _repo.Objects[o.Id] = o;
        _repo.Log(_user, "Objet créé (création rapide)", JournalKinds.Object, o.Id, null, o.Name);
        return o;
    }

    private Relationship Link(string concept, string source, string target, string? access = null)
    {
        var r = new Relationship
        {
            Id = "id-" + Guid.NewGuid().ToString("N"), TypeKey = RelFor(concept) ?? throw new InvalidOperationException($"Pas de type de relation pour {concept}."),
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
        if (existingStep is not null)
        {
            s = existingStep;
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
        _repo.Log(_user, existingStep is null ? "Étape ajoutée (création rapide)" : "Étape modifiée (création rapide)", JournalKinds.Object, s.Id, null,
            $"{s.Name} : {lines.Count(l => l.State == PlanStates.Recognized)} reconnu(s), {lines.Count(l => l.State == PlanStates.New)} nouveau(x)");
        return new PlanResult(lines, new(), true, process.Id, s.Id);
    }
}
