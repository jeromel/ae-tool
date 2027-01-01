using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AeTool.Core;

namespace AeTool.Application.Trajectories;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublishValue(string? Key, string? Value);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublishLine(string? ChangeId, string? Verdict, List<PublishValue>? Values, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublishFlow(string? TypeKey, string? SourceId, string? TargetId, List<PublishValue>? Values, string? Note);
/// <param name="Identities">Objet du plan → fiche de même nom déjà présente, ou vide si ce sont deux objets distincts.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublishInput(DateOnly? On, List<PublishLine>? Lines, List<PublishFlow>? Flows, Dictionary<string, string>? Identities, string? Token);

public sealed record PublishField(string Key, string Label, bool Planned, string? PlannedValue, string? Current, List<string>? Options);
public sealed record PublishRow(string ChangeId, bool CanDiffer, List<PublishField> Fields);
public sealed record PublishSheet(List<PublishRow> Rows, List<string> Warnings, List<string> FlowTypes);
public sealed record PublishEffect(string Kind, string Id, string Label, string Action, string? ChangeId, List<FieldChange> Changes);
public sealed record PublishProblem(string? ChangeId, string Message);
public sealed record SameNamed(string PlannedId, string Name, string ChangeId, List<SameNamedCard> Cards);
public sealed record SameNamedCard(string Id, string Name, string Source, string Status, string Hint);
public sealed record PublishPlan(List<PublishEffect> Effects, List<MasterRequest> Requests, List<PublishProblem> Problems, List<SameNamed> Identities,
    List<string> Warnings, List<string> Notes, bool Cancelled, string Token)
{
    /// <summary>Hors de la réponse : c'est l'écriture elle-même.</summary>
    [JsonIgnore] public Action<Repository> Write { get; init; } = _ => { };
}

/// <summary>
/// 042 : confronter une étape retenue au réalisé et calculer exactement ce qui entre dans l'existant. Le calcul travaille sur
/// des copies : tant que <see cref="PublishPlan.Write"/> n'est pas appelé, ni l'existant, ni le journal ne bougent.
/// </summary>
public sealed class StepPublishing
{
    public const string Address = "adresse-ip";
    public const string Reference = "Publication d'une étape";
    private const int MaxChanges = 500, MaxFlows = 20, MaxName = 160, MaxValue = 2000, MaxText = 1000, MaxDescription = 20000;

    private readonly Repository _repo, _p;
    private readonly Scenario _s;
    private readonly TrajectoryStep _step;
    private readonly Dictionary<string, string> _aliases, _mine = new();
    private readonly Dictionary<string, ArchObject> _envisioned = new();
    private readonly List<PublishProblem> _problems = new();
    private readonly List<SameNamed> _identities = new();
    private readonly List<MasterRequest> _requests = new();
    private readonly List<string> _notes = new();
    /// <summary>Éléments touchés, dans l'ordre, avec la première ligne qui les a changés.</summary>
    private readonly List<(string Id, string? ChangeId)> _touched = new();
    private readonly HashSet<string> _created = new();
    private IReadOnlyDictionary<string, string> _choices = new Dictionary<string, string>();
    private string? _line;
    /// <summary>Champs saisis par le valideur, par ligne.</summary>
    private readonly HashSet<(string?, string)> _typed = new();

    private List<PublishedLine> _lines = [];
    private readonly HashSet<string> _applied = new();
    private readonly HashSet<(string Id, string? Key)> _settled = new();

    private StepPublishing(Repository repo, Scenario s, TrajectoryStep step)
    {
        (_repo, _s, _step) = (repo, s, step);
        _p = new Repository
        {
            Metamodel = repo.Metamodel, Diagrams = repo.Diagrams, Scenarios = repo.Scenarios,
            Objects = new(repo.Objects), Relationships = new(repo.Relationships),
        };
        _aliases = Projection.Aliases(repo, s);
        foreach (var x in Projection.ScenariosOf(repo, s)) foreach (var (id, o) in x.Envisioned) _envisioned.TryAdd(id, o);
    }

    // ------------------------------------------------------------ Lecture

    public static ScenarioRefusal? Closed(Repository repo, string scenarioId, string stepId)
    {
        if (!repo.Scenarios.TryGetValue(scenarioId, out var s) || s.Steps.FirstOrDefault(x => x.Id == stepId) is not { } step)
            return ScenarioRefusal.Missing("Étape introuvable.");
        if (step.Status != StepStatus.Planned) return ScenarioRefusal.Conflict($"Cette étape est déjà « {step.Status} » : elle ne se publie pas une seconde fois.");
        if (s.Status != ScenarioStatus.Retained) return ScenarioRefusal.Conflict("Seule une étape d'un scénario retenu se publie dans l'existant.");
        if (step.Changes.Count == 0) return ScenarioRefusal.Conflict("Cette étape ne prévoit aucun changement : il n'y a rien à publier.");
        if (step.Changes.Count > MaxChanges) return ScenarioRefusal.Conflict($"Cette étape dépasse {MaxChanges} changements.");
        if (step.Changes.Select(c => c.Id).Distinct().Count() != step.Changes.Count) return ScenarioRefusal.Conflict("Deux changements de cette étape portent le même identifiant.");
        return Projection.Chain(repo, s, step).FirstOrDefault(x => x != step && x.Changes.Count > 0) is { } earlier
            ? ScenarioRefusal.Conflict($"L'étape « {earlier.Name} » vient avant celle-ci : publiez-la d'abord.") : null;
    }

    /// <summary>Ce qui était prévu, face à l'existant d'aujourd'hui.</summary>
    public static PublishSheet Sheet(Repository repo, string scenarioId, string stepId)
    {
        var s = repo.Scenarios[scenarioId];
        var step = s.Steps.First(x => x.Id == stepId);
        var e = new StepPublishing(repo, s, step);
        return new(step.Changes.Select(c => new PublishRow(c.Id, c.Target != "vue" && c.Op != ChangeOps.Remove, e.Fields(c))).ToList(), e.Warnings(), repo.Metamodel.RelTypeKeysWith(Roles.Flow).ToList());
    }

    private List<string> Warnings() =>
        _step.After is { } a && _repo.Scenarios.GetValueOrDefault(a.ScenarioId)?.Steps.FirstOrDefault(x => x.Id == a.StepId) is { Status: StepStatus.Planned } other
            ? [$"Cette étape devait suivre « {other.Name} », encore prévue. Le réalisé peut tout de même être publié."] : [];

    private List<PublishField> Fields(TrajectoryChange c)
    {
        if (c.Op == ChangeOps.Remove || c.Target == "vue") return [];
        var m = _repo.Metamodel;
        var id = c.Op == ChangeOps.Replace ? c.ReplacementId : c.Relation is null ? c.ElementId : null;
        var real = Resolve(id);
        var o = _repo.Objects.GetValueOrDefault(real);
        var r = _repo.Relationships.GetValueOrDefault(real);
        var env = o is null && r is null ? _envisioned.GetValueOrDefault(real) : null;
        // Une relation ajoutée plus haut dans la même étape se modifie aussi.
        var spec = c.Relation ?? (o is null && r is null && env is null ? _step.Changes.FirstOrDefault(x => x.Id == real)?.Relation : null);
        var name = c.Relation is not null ? c.Relation.Name : c.Op == ChangeOps.Modify ? c.NewName : env?.Name;
        var planned = c.Relation?.Properties ?? (c.Op == ChangeOps.Modify ? c.Set : env?.Properties) ?? new();
        var type = o?.TypeKey ?? env?.TypeKey;
        var relType = r?.TypeKey ?? spec?.TypeKey;

        var fields = new List<PublishField> { new(MasterRequest.NameKey, "Nom", name is not null, name, o?.Name ?? r?.Name, null) };
        void Add(string key, bool isPlanned, string? value)
        {
            if (fields.Any(f => f.Key == key)) return;
            var def = m.Property(key);
            fields.Add(new(key, ChangeSet.PropertyLabel(m, key), isPlanned, value, (o?.Properties ?? r?.Properties)?.FirstOrDefault(p => p.Key == key)?.Value,
                def is { DataType: PropertyTypes.List, AllowedValues.Count: > 0 } ? def.AllowedValues : null));
        }
        foreach (var v in planned.GroupBy(v => v.Key).Select(g => g.Last())) Add(v.Key, true, v.Value);
        if (type is not null && m.Property(Address) is { } ip && ip.AppliesToType(type)) Add(Address, false, null);
        if (relType is not null && m.RelIsA(relType, Roles.Flow))
        {
            foreach (var key in new[] { m.Settings.FlowProtocolKey, m.Settings.FlowEncryptionKey }) if (m.Property(key) is not null) Add(key, false, null);
            if (m.CanSetFlowPort(relType)) Add(m.Settings.FlowPortKey, false, null);
        }
        return fields;
    }

    // ------------------------------------------------------------ Calcul

    /// <summary>L'effet exact d'une publication. La même fonction sert à l'aperçu et, sous le verrou, à l'écriture.</summary>
    public static PublishPlan Plan(Repository repo, string scenarioId, string stepId, PublishInput input, string user, DateTime now)
    {
        var s = repo.Scenarios[scenarioId];
        return new StepPublishing(repo, s, s.Steps.First(x => x.Id == stepId)).Run(input, user, now);
    }

    private PublishPlan Run(PublishInput input, string user, DateTime now)
    {
        _choices = input.Identities ?? new();
        var lines = _lines = Lines(input.Lines ?? []);
        var flows = input.Flows ?? [];
        var record = new StepPublication { By = user, At = now, Lines = lines };
        if (input.On is not { } on) Problem("Indiquez la date de réalisation.");
        else if (on > BusinessDate.At(now) || on.Year < 2000) Problem("La date de réalisation ne peut pas être dans l'avenir.");
        else record.On = on;
        if (flows.Count > MaxFlows) Problem($"Pas plus de {MaxFlows} flux non prévus par étape.");

        foreach (var line in lines.Where(l => l.Verdict != PublishVerdicts.NotDone))
        {
            _line = line.ChangeId;
            if (_applied.Add(line.ChangeId)) Apply(_step.Changes.First(c => c.Id == line.ChangeId), line);
        }
        _line = null;
        foreach (var f in flows.Take(MaxFlows)) Unplanned(f, record);
        foreach (var id in _choices.Keys.Where(k => _identities.All(i => i.PlannedId != k))) Problem("Un choix d'identité ne correspond plus à cette étape.");
        // Une relation posée puis privée d'une extrémité par une ligne suivante ne doit pas rester active.
        foreach (var r in _touched.Select(t => _p.Relationships.GetValueOrDefault(t.Id)).OfType<Relationship>().Where(r => !r.Archived && !(Alive(r.SourceId) && Alive(r.TargetId))))
            Problem($"« {NameOf(r.Id)} » relierait un élément retiré : revoyez les lignes de cette étape.");

        var cancelled = lines.Count > 0 && lines.All(l => l.Verdict == PublishVerdicts.NotDone) && flows.Count == 0;
        record.Aliases = _mine;
        record.Requests = _requests;
        var effects = Effects();
        var plan = new PublishPlan(effects, _requests, _problems, _identities, Warnings(), _notes, cancelled, Stamp(new
        {
            effects, _requests, _problems, _identities, lines, record.On, record.Unplanned, record.Aliases, cancelled, Plan = Projection.ScenariosOf(_repo, _s),
        })) { Write = repo => Write(repo, record, effects, cancelled) };
        return plan;
    }

    private List<PublishedLine> Lines(List<PublishLine> input)
    {
        var known = _step.Changes.Select(c => c.Id).ToHashSet();
        if (input.Any(l => l is null || l.ChangeId is null || !known.Contains(l.ChangeId))) Problem("Une ligne ne correspond à aucun changement de cette étape.");
        var list = new List<PublishedLine>();
        foreach (var c in _step.Changes)
        {
            _line = c.Id;
            var given = input.Where(l => l?.ChangeId == c.Id).Take(2).ToList();
            if (given.Count != 1) { Problem(given.Count == 0 ? "Dites si ce changement a été réalisé." : "Cette ligne est donnée deux fois."); continue; }
            var l = given[0];
            if (!PublishVerdicts.All.Contains(l.Verdict)) { Problem("Dites si ce changement a été réalisé."); continue; }
            var line = new PublishedLine { ChangeId = c.Id, Verdict = l.Verdict! };
            if (l.Verdict != PublishVerdicts.AsPlanned) line.Reason = Note(l.Reason, "Donnez le motif de l'écart.");
            if (l.Verdict == PublishVerdicts.Different)
            {
                if (c.Target == "vue") { Problem("Une vue se publie comme prévu ou non réalisée, sans correction champ par champ."); continue; }
                var fields = Fields(c).ToDictionary(f => f.Key);
                if (fields.Count == 0) Problem("Un retrait est réalisé ou non réalisé.");
                var values = Read(l.Values, fields.Keys);
                var gap = values.Where(v => Clean(v.Value) != Clean(fields[v.Key].Planned ? fields[v.Key].PlannedValue : fields[v.Key].Current)).ToList();
                if (fields.Count > 0 && gap.Count == 0) Problem("Aucune valeur ne diffère du plan : choisissez « Comme prévu » ou corrigez une valeur.");
                if (gap.Any(v => v.Key == MasterRequest.NameKey && Clean(v.Value) is null)) Problem("Un nom ne s'efface pas : saisissez le nom constaté ou gardez celui du plan.");
                line.Name = gap.FirstOrDefault(v => v.Key == MasterRequest.NameKey)?.Value;
                line.Values = gap.Where(v => v.Key != MasterRequest.NameKey).ToList();
            }
            list.Add(line);
        }
        _line = null;
        return list;
    }

    /// <summary>Valeurs saisies par le valideur, nettoyées et contrôlées.</summary>
    private List<PropertyValue> Read(List<PublishValue>? values, IEnumerable<string> allowed)
    {
        var keys = allowed.ToHashSet();
        var read = new List<PropertyValue>();
        foreach (var v in values ?? [])
        {
            if (v?.Key is not { } key || !keys.Contains(key) || read.Any(x => x.Key == key)) { Problem("Un champ saisi n'est pas corrigeable ici."); continue; }
            var value = Clean(Text.Visible(v.Value ?? ""));
            if (key == MasterRequest.NameKey) value = value?.ReplaceLineEndings(" ");
            if (key == Address && value is not null && (value.Length > 45 || value.Contains('%') || !IPAddress.TryParse(value, out var ip) || !value.Contains(':') && ip.ToString() != value))
                Problem("Adresse IP invalide.");
            _typed.Add((_line, key));
            read.Add(new() { Key = key, Value = value });
        }
        return read;
    }

    private string? Note(string? text, string missing)
    {
        var clean = Clean(Text.Visible(text ?? ""));
        if (clean is null || clean.Length < 3) Problem(missing);
        else if (clean.Length > MaxText) Problem($"Un motif tient en {MaxText} caractères.");
        return clean;
    }

    private void Apply(TrajectoryChange c, PublishedLine line)
    {
        string? Name(string? planned) => line.Name ?? planned;
        List<PropertyValue> Values(IEnumerable<PropertyValue>? planned) => Merged(planned, line);
        if (c.Target == "vue") { ApplyView(c, line); return; }
        switch (c.Op)
        {
            case ChangeOps.Add when c.Relation is { } spec:
                AddRelation(c.Id, spec.TypeKey, spec.SourceId, spec.TargetId, Name(spec.Name), Values(spec.Properties), spec);
                break;
            case ChangeOps.Add:
                Introduce(c.ElementId, line);
                break;
            case ChangeOps.Modify:
                Modify(Resolve(c.ElementId), Name(c.NewName), Values(c.Set), c.NewName, c.Set);
                break;
            case ChangeOps.Remove:
                Remove(Resolve(c.ElementId));
                break;
            case ChangeOps.Replace:
                var from = Resolve(c.ElementId);
                if (!Alive(from) || !_p.Objects.ContainsKey(from)) { Problem($"« {NameOf(from)} » n'est plus dans l'existant : cette ligne n'a rien à remplacer. Marquez-la « Non réalisé »."); break; }
                if (Introduce(c.ReplacementId, line) is { } to) Replace(from, to);
                break;
            default: Problem("Changement inconnu."); break;
        }
    }

    private void ApplyView(TrajectoryChange c, PublishedLine line)
    {
        if (line.Verdict == PublishVerdicts.Different) { Problem("Une vue se publie comme prévu ou non réalisée."); return; }
        if (c.ElementId is null || c.View is null || !_p.Diagrams.TryGetValue(c.ElementId, out var current))
        {
            Problem("La vue prévue n'existe plus dans l'existant : marquez la ligne « Non réalisé ».");
            return;
        }
        if (ReferenceEquals(_p.Diagrams, _repo.Diagrams)) _p.Diagrams = new Dictionary<string, Diagram>(_p.Diagrams);
        var diagram = ReferenceEquals(current, _repo.Diagrams.GetValueOrDefault(c.ElementId)) ? current.Copy() : current;
        _p.Diagrams[c.ElementId] = diagram;
        c.View.ApplyTo(diagram);
        Touch(c.ElementId);
    }

    private static List<PropertyValue> Merged(IEnumerable<PropertyValue>? planned, PublishedLine? line)
    {
        var all = (planned ?? []).GroupBy(p => p.Key).Select(g => g.Last().Copy()).ToList();
        foreach (var v in line?.Values ?? []) { all.RemoveAll(x => x.Key == v.Key); all.Add(v.Copy()); }
        return all;
    }

    // ------------------------------------------------------------ Objets

    /// <summary>L'objet cité par le plan : déjà là, reconnu dans une fiche existante, ou créé.</summary>
    private string? Introduce(string? planned, PublishedLine? line)
    {
        var id = Resolve(planned);
        if (_p.Objects.TryGetValue(id, out var present) && (_created.Contains(id) || !_envisioned.ContainsKey(id) || _aliases.ContainsKey(planned ?? "")))
        {
            if (present.Archived) { Problem($"« {present.Name} » est archivé : restaurez-le ou marquez la ligne « Non réalisé »."); return null; }
            // Remplaçant déjà dans l'existant : seules les valeurs constatées comptent.
            if (line is { Verdict: PublishVerdicts.Different }) Modify(id, line.Name, (line.Values ?? []).ToList(), null, null);
            return id;
        }
        if (!_envisioned.TryGetValue(id, out var plan)) { Problem("L'objet prévu n'existe plus dans le scénario."); return null; }
        if (Taken(id)) { Problem($"L'identifiant de « {plan.Name} » sert déjà dans le référentiel : cet objet ne peut pas entrer sous cette identité."); return null; }
        if (_p.Metamodel.Type(plan.TypeKey) is null) { Problem($"« {plan.Name} » : type inconnu."); return null; }

        var name = Clean(Text.Visible(line?.Name ?? plan.Name))?.ReplaceLineEndings(" ");
        var properties = Merged(plan.Properties, line);
        var twins = _p.Objects.Values.Where(o => !o.Archived && !_created.Contains(o.Id) && o.TypeKey == plan.TypeKey && Text.Key(o.Name) == Text.Key(name)).OrderBy(o => o.Id, StringComparer.Ordinal).ToList();
        if (twins.Count > 0)
        {
            // Déjà demandé pour un lien qui le cite : la question ne se pose qu'une fois.
            if (_identities.Any(i => i.PlannedId == id) && !_choices.ContainsKey(id)) return null;
            _identities.RemoveAll(i => i.PlannedId == id);
            _identities.Add(new(id, name ?? "", _line ?? "", twins.Select(o => new SameNamedCard(o.Id, o.Name, SourceLabel(o.Source), o.ValidationStatus, Hint(o))).ToList()));
            if (!_choices.TryGetValue(id, out var chosen)) { Problem($"Une fiche « {name} » existe déjà. Dites si c'est le même objet."); return null; }
            if (chosen != "")
            {
                if (twins.All(o => o.Id != chosen)) { Problem("La fiche choisie ne correspond plus à cet objet."); return null; }
                _mine[id] = chosen;
                _notes.Add($"« {_p.Objects[chosen].Name} » : fiche existante reprise, aucune nouvelle fiche n'est créée.");
                Modify(chosen, name, properties, plan.Name, plan.Properties);
                return chosen;
            }
        }
        var created = new ArchObject
        {
            Id = id, TypeKey = plan.TypeKey, Name = name ?? "", Documentation = Clean(Text.Visible(plan.Documentation ?? "")), Source = "saisie",
        };
        CheckName(created.Name);
        if (created.Documentation?.Length > MaxDescription) Problem($"La description de « {created.Name} » dépasse {MaxDescription} caractères.");
        foreach (var v in properties) if (Checked(v, o: created) is { } value) created.Properties.Add(value);
        if (created.Get(CatalogueModel.Code) is { } code && _p.Objects.Values.Any(o => o.Get(CatalogueModel.Code) == code)) Problem($"Le code « {code} » de « {name} » est déjà pris.");
        CatalogueModel.AssignCode(_p, created);
        _p.Objects[id] = created;
        _created.Add(id); _mine[id] = id;
        Touch(id);
        return id;
    }

    private void Modify(string id, string? name, List<PropertyValue> values, string? plannedName, IEnumerable<PropertyValue>? planned)
    {
        if (!Alive(id)) { Problem($"« {NameOf(id)} » n'est plus dans l'existant : marquez la ligne « Non réalisé »."); return; }
        name = Clean(Text.Visible(name ?? ""))?.ReplaceLineEndings(" ");
        if (name is not null) { CheckName(name); Field(id, MasterRequest.NameKey, name, plannedName); }
        foreach (var v in values)
            if (Checked(v, _p.Objects.GetValueOrDefault(id), _p.Relationships.GetValueOrDefault(id)) is { } value)
                Field(id, value.Key, value.Value, planned?.LastOrDefault(p => p.Key == value.Key)?.Value);
    }

    /// <summary>Un champ : écrit ici si l'outil en est maître, demandé à son maître sinon.</summary>
    private void Field(string id, string key, string? wanted, string? planned)
    {
        var o = _p.Objects.GetValueOrDefault(id);
        var r = _p.Relationships.GetValueOrDefault(id);
        _settled.Add((id, key));
        var current = key == MasterRequest.NameKey ? o?.Name ?? r?.Name : (o?.Properties ?? r!.Properties).FirstOrDefault(p => p.Key == key)?.Value;
        var same = Clean(current) == Clean(wanted);
        var label = key == MasterRequest.NameKey ? "Nom" : ChangeSet.PropertyLabel(_p.Metamodel, key);
        if ((o is not null ? MasterOf(o, key) : MasterOf(r!, key)) is { } master)
        {
            _requests.RemoveAll(x => x.ElementId == id && x.Key == key);
            if (same) return;
            _requests.Add(new() { ChangeId = _line ?? "", ElementId = id, Label = NameOf(id), Master = master, Key = key, Field = label, Current = current, Wanted = wanted, Planned = planned });
            return;
        }
        if (o is not null && o.Source == Mastery.Archi && !_created.Contains(id))
        {
            // Rien ne dit si le fichier d'Archi porte ce champ. La valeur s'écrit ici et reste suivie : si un import la remplace, elle redevient à porter.
            if (!same) _notes.Add($"« {o.Name} » · {label} : écrit ici. Si un import le remplace, la correction redeviendra « À faire » dans l'outil d'origine.");
            _requests.RemoveAll(x => x.ElementId == id && x.Key == key);
            _requests.Add(new() { ChangeId = _line ?? "", ElementId = id, Label = o.Name, Master = "Archi", Key = key, Field = label, Current = current, Wanted = wanted, Planned = planned, Here = true });
        }
        if (same) return;
        if (o is not null) o = EditObject(id); else r = EditRelation(id);
        if (key == MasterRequest.NameKey) { if (o is not null) o.Name = wanted!; else r!.Name = wanted; return; }
        var list = o?.Properties ?? r!.Properties;
        list.RemoveAll(p => p.Key == key);
        if (Clean(wanted) is { } value) list.Add(new() { Key = key, Value = value });
    }

    private string? MasterOf(ArchObject o, string key)
    {
        if (_created.Contains(o.Id)) return null;
        if (key == MasterRequest.NameKey) { if (o.Source == Mastery.Archi) return "Archi"; }
        else if (Mastery.MasterOfProperty(_p.Metamodel, o, key) is { } master) return SourceLabel(master);
        else if (FromCatalogue(o) && (CatalogueModel.IsOwned(key) || key == _p.Metamodel.Settings.FlowProtocolKey)) return SourceLabel("catalogue");
        // Une valeur qu'une source observe encore serait remplacée à sa prochaine synchronisation, sauf si l'outil a été choisi.
        if (_repo.FieldOrigins.GetValueOrDefault(o.Id)?.GetValueOrDefault(FieldOrigin.Key(key == MasterRequest.NameKey ? FieldOrigin.Name : key)) is not { } origin || origin.Authority == FieldOrigin.Local) return null;
        var source = origin.Values.Values.FirstOrDefault(v => v.Active && v.Source == origin.Authority) ?? origin.Values.Values.FirstOrDefault(v => v.Active);
        return source is null ? null : string.IsNullOrWhiteSpace(source.SourceLabel) ? source.Source : source.SourceLabel;
    }

    private string? MasterOf(Relationship r, string? key) => _created.Contains(r.Id) ? null
        : r.Source == Mastery.Archi ? "Archi"
        : (r.Source == "catalogue" || r.Properties.Any(p => p.Key == CatalogueModel.Code && Clean(p.Value) is not null)) && (key is null || CatalogueModel.IsOwned(key)) ? SourceLabel("catalogue") : null;

    /// <summary>Le catalogue réécrit ses champs sur toute fiche qu'il a créée ou reconnue par son code, même venue d'Archi. Un profil de poste reçoit son code de l'outil.</summary>
    private bool FromCatalogue(ArchObject o) => o.Source == "catalogue"
        || Clean(o.Get(CatalogueModel.Code)) is not null && !_p.Metamodel.TypeKeysWith(Roles.Workstation).Contains(o.TypeKey);

    private static string SourceLabel(string source) => source switch { "archi" => "Archi", "catalogue" => "Catalogue des flux", "saisie" => "Saisi dans l'outil", _ => source };

    // ------------------------------------------------------------ Relations

    private void AddRelation(string id, string type, string sourceId, string targetId, string? name, List<PropertyValue> values, PlannedRelation? plan)
    {
        var (source, target) = (End(sourceId), End(targetId));
        if (source is null || target is null) return;
        if (Pair(type, source, target) is { } problem) { Problem(problem); return; }
        name = Clean(Text.Visible(name ?? ""))?.ReplaceLineEndings(" ");
        if (name is not null) CheckName(name);
        if (_p.Relationships.Values.FirstOrDefault(x => !x.Archived && x.TypeKey == type && x.SourceId == source && x.TargetId == target && Text.Key(x.Name) == Text.Key(name)) is { } twin)
        {
            if (plan is null) { Problem("Ce flux existe déjà : corrigez sa fiche ou la ligne prévue."); return; }
            _mine[id] = twin.Id;
            _notes.Add($"« {NameOf(twin.Id)} » est déjà dans l'existant : aucun double n'est créé.");
            Modify(twin.Id, name, values, plan.Name, plan.Properties);
            return;
        }
        if (Taken(id)) { Problem("L'identifiant de ce lien sert déjà dans le référentiel : il ne peut pas entrer sous cette identité."); return; }
        var r = new Relationship { Id = id, TypeKey = type, SourceId = source, TargetId = target, Name = name, Source = "saisie" };
        foreach (var v in values) if (Checked(v, r: r) is { } value) r.Properties.Add(value);
        _p.Relationships[id] = r;
        _created.Add(id);
        if (plan is not null) _mine[id] = id;
        Touch(id);
    }

    private string? End(string planned)
    {
        var id = Resolve(planned);
        // Un objet envisagé peut n'être cité que par un lien : il entre alors tel que prévu.
        if (!_p.Objects.ContainsKey(id) && _envisioned.ContainsKey(id))
        {
            var add = _step.Changes.FirstOrDefault(c => c.Op == ChangeOps.Add && c.ElementId == planned || c.Op == ChangeOps.Replace && c.ReplacementId == planned);
            if (add is null)
            {
                if (Skipped(planned) is { } before) _notes.Add($"« {_envisioned[id].Name} » avait été constaté « non réalisé » à l'étape « {before.Name} ». Ce lien le fait entrer dans l'existant.");
                return Introduce(planned, null);
            }
            // Le plan peut citer un objet avant la ligne qui l'ajoute : il entre alors avec le constat de cette ligne.
            if (Done(add) is { } line) return On(add, () => Introduce(planned, line));
        }
        else if (!_p.Relationships.ContainsKey(id) && _step.Changes.FirstOrDefault(c => c.Id == planned && c.Relation is not null) is { } link && Done(link) is { } seen && _applied.Add(link.Id))
        {
            On(link, () => { Apply(link, seen); return null; });
            id = Resolve(planned);
        }
        if (Alive(id)) return id;
        Problem($"Ce lien repose sur « {NameOf(id)} », absent ou non réalisé : marquez-le aussi « Non réalisé ».");
        return null;
    }

    private PublishedLine? Done(TrajectoryChange c) => _lines.FirstOrDefault(l => l.ChangeId == c.Id && l.Verdict != PublishVerdicts.NotDone);

    private string? On(TrajectoryChange c, Func<string?> action)
    {
        var line = _line;
        _line = c.Id;
        try { return action(); } finally { _line = line; }
    }

    /// <summary>L'étape déjà publiée qui a constaté que cet objet n'était pas entré.</summary>
    private TrajectoryStep? Skipped(string planned) => Projection.ScenariosOf(_repo, _s).SelectMany(x => x.Steps).FirstOrDefault(x => x.Publication is { } p
        && x.Changes.Any(c => (c.Op == ChangeOps.Add && c.ElementId == planned || c.Op == ChangeOps.Replace && c.ReplacementId == planned)
                              && p.Lines.Any(l => l.ChangeId == c.Id && l.Verdict == PublishVerdicts.NotDone)));

    private string? Pair(string type, string source, string target)
    {
        if (source == target) return "Un lien relie deux éléments différents.";
        if (_p.Objects.TryGetValue(source, out var a) && _p.Objects.TryGetValue(target, out var b)) return _p.Metamodel.CheckRelationship(type, a.TypeKey, b.TypeKey);
        return _p.Metamodel.RelType(type) is null ? $"Type de relation inconnu : {type}" : null;
    }

    private void Unplanned(PublishFlow f, StepPublication record)
    {
        if (f is null || f.TypeKey is null || !_p.Metamodel.RelIsA(f.TypeKey, Roles.Flow) || !Alive(f.SourceId ?? "") || !Alive(f.TargetId ?? "")
            || !_p.Objects.ContainsKey(f.SourceId!) || !_p.Objects.ContainsKey(f.TargetId!)) { Problem("Flux non prévu : choisissez deux objets de l'existant."); return; }
        var settings = _p.Metamodel.Settings;
        var values = Read(f.Values, [MasterRequest.NameKey, settings.FlowProtocolKey, settings.FlowEncryptionKey, settings.FlowPortKey]);
        var name = values.FirstOrDefault(v => v.Key == MasterRequest.NameKey)?.Value;
        var note = Note(f.Note, "Expliquez en une ligne pourquoi ce flux n'était pas prévu.");
        var id = StableIds.Relation(_p, f.TypeKey, f.SourceId!, f.TargetId!, name);
        AddRelation(id, f.TypeKey, f.SourceId!, f.TargetId!, name, values.Where(v => v.Key != MasterRequest.NameKey && v.Value is not null).ToList(), null);
        if (_created.Contains(id)) record.Unplanned[id] = note ?? "";
    }

    // ------------------------------------------------------------ Retrait et remplacement

    private void Remove(string id)
    {
        if (!Alive(id)) { _notes.Add($"« {NameOf(id)} » est déjà absent de l'existant."); return; }
        var links = Dependents(id);
        void Ask(string element, string master)
        {
            _settled.Add((element, null));
            _requests.RemoveAll(x => x.ElementId == element && x.Key is null);
            _requests.Add(new() { ChangeId = _line ?? "", ElementId = element, Label = NameOf(element), Master = master });
        }
        var master = _p.Objects.TryGetValue(id, out var o)
            ? _created.Contains(id) ? null : o.Source == Mastery.Archi ? "Archi" : FromCatalogue(o) ? SourceLabel("catalogue") : null
            : MasterOf(_p.Relationships[id], null);
        // Le catalogue n'archive rien à l'import : la ligne se retire là-bas, la fiche s'archive ici.
        if (master is not null) { Ask(id, master == SourceLabel("catalogue") ? master + ", puis archivage ici" : master); return; }
        // Un retrait partiel laisserait un lien tenu ailleurs sans extrémité : ces liens se retirent chez leur maître, puis la fiche s'archive ici.
        var elsewhere = links.Where(l => MasterOf(l, null) is not null).Reverse().ToList();
        if (elsewhere.Count > 0)
        {
            foreach (var l in elsewhere) Ask(l.Id, MasterOf(l, null)!);
            Ask(id, "AE Tool, une fois ses liens retirés");
            return;
        }
        if (o is not null) EditObject(id).Archived = true; else EditRelation(id).Archived = true;
        foreach (var l in links) EditRelation(l.Id).Archived = true;
    }

    private List<Relationship> Dependents(string id)
    {
        var found = new Dictionary<string, Relationship>();
        var queue = new Queue<string>([id]);
        while (queue.TryDequeue(out var end))
            foreach (var r in _p.Relationships.Values.Where(r => !r.Archived && (r.SourceId == end || r.TargetId == end)))
                if (r.Id != id && found.TryAdd(r.Id, r)) queue.Enqueue(r.Id);
        return found.Values.ToList();
    }

    /// <summary>Les liens saisis ici changent d'extrémité. Un lien tenu ailleurs reste en place, un nouveau est posé sur le remplaçant.</summary>
    private void Replace(string from, string to)
    {
        var moved = new Dictionary<string, string> { [from] = to };
        var queue = new Queue<string>([from]);
        var seen = new HashSet<string>();
        while (queue.TryDequeue(out var end))
            foreach (var r in _p.Relationships.Values.Where(r => !r.Archived && (r.SourceId == end || r.TargetId == end)).OrderBy(r => r.Id, StringComparer.Ordinal).ToList())
            {
                if (!seen.Add(r.Id)) continue;
                var source = moved.GetValueOrDefault(r.SourceId, r.SourceId);
                var target = moved.GetValueOrDefault(r.TargetId, r.TargetId);
                if (source == target) continue;
                if (Pair(r.TypeKey, source, target) is { } problem) { Problem($"« {NameOf(r.Id)} » ne peut pas être reporté : {problem}."); continue; }
                var twin = _p.Relationships.Values.FirstOrDefault(x => !x.Archived && x.Id != r.Id && x.TypeKey == r.TypeKey && x.SourceId == source && x.TargetId == target && Text.Key(x.Name) == Text.Key(r.Name));
                if (MasterOf(r, null) is null)
                {
                    if (twin is not null) { EditRelation(r.Id).Archived = true; moved[r.Id] = twin.Id; queue.Enqueue(r.Id); continue; }
                    var e = EditRelation(r.Id);
                    (e.SourceId, e.TargetId) = (source, target);
                    continue;
                }
                if (twin is null)
                {
                    twin = new Relationship
                    {
                        Id = StableIds.Relation(_p, r.TypeKey, source, target, r.Name), TypeKey = r.TypeKey, SourceId = source, TargetId = target, Name = r.Name,
                        AccessType = r.AccessType, IsDirected = r.IsDirected, Source = "saisie",
                        // Le code désigne le flux du catalogue : le nouveau lien n'en est pas un.
                        Properties = r.Properties.Where(p => p.Key != CatalogueModel.Code).Select(p => p.Copy()).ToList(),
                    };
                    _p.Relationships[twin.Id] = twin;
                    _created.Add(twin.Id);
                    Touch(twin.Id);
                }
                moved[r.Id] = twin.Id;
                queue.Enqueue(r.Id);
            }
        Remove(from);
    }

    // ------------------------------------------------------------ Contrôles

    private void CheckName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) Problem("Le nom constaté est vide.");
        else if (name.Length > MaxName) Problem($"Un nom tient en {MaxName} caractères.");
    }

    /// <summary>Mêmes règles qu'à la saisie, que la valeur vienne du plan ou du constat.</summary>
    private PropertyValue? Checked(PropertyValue v, ArchObject? o = null, Relationship? r = null)
    {
        var m = _p.Metamodel;
        var value = Clean(Text.Visible(v.Value ?? ""));
        var typed = _typed.Contains((_line, v.Key));
        if (string.IsNullOrWhiteSpace(v.Key) || v.Key.StartsWith('@')) { Problem("Une propriété prévue n'a pas de nom valide."); return null; }
        if (v.Key.Length > MaxName || Text.Visible(v.Key) != v.Key) { Problem("Une propriété prévue porte un nom trop long ou un caractère invisible : corrigez le plan."); return null; }
        var label = ChangeSet.PropertyLabel(m, v.Key);
        if (value is not null)
        {
            if (ShippedProperties.Reserved.Contains(v.Key)) { Problem($"« {label} » est calculée par l'outil, elle ne se publie pas."); return null; }
            if (value.Length > MaxValue) { Problem($"« {label} » dépasse {MaxValue} caractères."); return null; }
            if (m.Property(v.Key) is { } def && Conformity.ValueProblem(def, value) is { } bad)
            {
                // Comme à l'import, une valeur déjà écrite dans le plan se garde hors liste ; une saisie, elle, s'y tient.
                if (bad.Code != "valeur-hors-liste" || typed) { Problem(bad.Message); return null; }
                _notes.Add("Gardée telle que prévue : " + bad.Message);
            }
            if (v.Key == m.Settings.FlowPortKey && (r is null || PortProblem(m, r.TypeKey, value) is not null))
            { Problem(r is null ? "Le port se saisit sur un flux." : PortProblem(m, r.TypeKey, value)!); return null; }
            if (v.Key == m.Settings.FlowPortKey) value = value.ToUpperInvariant();
        }
        // Un objet neuf ne garde pas de propriété vide ; sur un élément existant, elle efface la valeur.
        return value is null && (o ?? (object?)r) is { } x && _p.Objects.GetValueOrDefault(o?.Id ?? "") is null && _p.Relationships.GetValueOrDefault(r?.Id ?? "") is null
            ? null : new() { Key = v.Key, Value = value };
    }

    public static string? PortProblem(Metamodel meta, string type, string? port)
    {
        if (port is null) return null;
        if (!meta.CanSetFlowPort(type)) return "Le port doit être une propriété technique d’un flux.";
        if (port.Trim().Length == 0) return null;
        return Regex.IsMatch(port.Trim(), @"^(?:(?:TCP|UDP) )?[0-9]{1,5}$", RegexOptions.IgnoreCase) && int.Parse(port.Trim().Split(' ')[^1]) is >= 1 and <= 65535
            ? null : "Saisissez un port de 1 à 65535, éventuellement précédé de TCP ou UDP.";
    }

    /// <summary>Un identifiant ne sert qu'une fois, même celui d'un élément archivé : un plan ne peut pas prendre la place d'une fiche.</summary>
    private bool Taken(string id) => string.IsNullOrWhiteSpace(id) || _p.Objects.ContainsKey(id) || _p.Relationships.ContainsKey(id) || _repo.Diagrams.ContainsKey(id) || _repo.Scenarios.ContainsKey(id);

    // ------------------------------------------------------------ Aides

    private void Problem(string message) { if (_problems.Count < 200) _problems.Add(new(_line, message)); }
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private bool Alive(string id) => _p.Objects.TryGetValue(id, out var o) ? !o.Archived : _p.Relationships.TryGetValue(id, out var r) && !r.Archived;
    private string Resolve(string? id) => id is null ? "" : _mine.TryGetValue(id, out var mine) ? mine : _aliases.GetValueOrDefault(id, id);
    private void Touch(string id) { if (_touched.All(t => t.Id != id)) _touched.Add((id, _line)); }

    private ArchObject EditObject(string id)
    {
        var o = _p.Objects[id];
        if (ReferenceEquals(o, _repo.Objects.GetValueOrDefault(id))) _p.Objects[id] = o = o.Copy();
        Touch(id);
        return o;
    }

    private Relationship EditRelation(string id)
    {
        var r = _p.Relationships[id];
        if (ReferenceEquals(r, _repo.Relationships.GetValueOrDefault(id))) _p.Relationships[id] = r = r.Copy();
        Touch(id);
        return r;
    }

    private string NameOf(string id) => _p.Objects.TryGetValue(id, out var o) ? o.Name
        : _p.Relationships.TryGetValue(id, out var r) ? RelationLabel(_p, r) : _p.Diagrams.TryGetValue(id, out var d) ? d.Name
        : _envisioned.TryGetValue(id, out var e) ? e.Name
        : _step.Changes.FirstOrDefault(c => c.Id == id)?.Relation is { } spec ? $"{NameOf(Resolve(spec.SourceId))} → {NameOf(Resolve(spec.TargetId))}" : id;

    public static string LabelOf(Repository repo, string relationId) => repo.Relationships.TryGetValue(relationId, out var r) ? RelationLabel(repo, r) : relationId;

    /// <summary>De quoi distinguer deux fiches de même nom : adresse, code, puis nombre de liens.</summary>
    private string Hint(ArchObject o)
    {
        var links = _p.Relationships.Values.Count(r => !r.Archived && (r.SourceId == o.Id || r.TargetId == o.Id));
        return string.Join(" · ", new[] { Clean(o.Get(Address)), Clean(o.Get(CatalogueModel.Code)), links == 0 ? "aucun lien" : links == 1 ? "1 lien" : $"{links} liens" }.Where(x => x is not null));
    }

    private static string RelationLabel(Repository repo, Relationship r)
    {
        string End(string id) => repo.Objects.TryGetValue(id, out var o) ? o.Name : repo.Relationships.TryGetValue(id, out var x) ? x.Name ?? repo.Metamodel.RelType(x.TypeKey)?.Label ?? "lien" : id;
        var ends = $"{End(r.SourceId)} → {End(r.TargetId)}";
        return string.IsNullOrWhiteSpace(r.Name) ? ends : $"{r.Name} ({ends})";
    }

    private List<PublishEffect> Effects()
    {
        var list = new List<PublishEffect>();
        foreach (var (id, change) in _touched)
        {
            if (!_p.Objects.ContainsKey(id) && !_p.Relationships.ContainsKey(id) && _p.Diagrams.TryGetValue(id, out var view))
            {
                var viewChanges = ViewChanges(_repo.Diagrams.GetValueOrDefault(id), view);
                if (viewChanges.Count > 0) list.Add(new("vue", id, view.Name, "modifié", change, viewChanges));
                continue;
            }
            var isObject = _p.Objects.ContainsKey(id);
            var before = isObject ? _repo.Objects.GetValueOrDefault(id)?.Archived : _repo.Relationships.GetValueOrDefault(id)?.Archived;
            var after = isObject ? _p.Objects[id].Archived : _p.Relationships[id].Archived;
            var changes = isObject
                ? ChangeSet.Between(_p.Metamodel, _repo.Objects.TryGetValue(id, out var o) ? ChangeSet.Capture(o) : null, Entering(_p.Objects[id]))
                : ChangeSet.Between(_p.Metamodel, _repo.Relationships.TryGetValue(id, out var r) ? ChangeSet.Capture(_repo, r) : null, ChangeSet.Capture(_p, _p.Relationships[id]));
            // L'historique tient les extrémités pour fixes : un remplacement les change, il faut le dire.
            if (!isObject && _repo.Relationships.TryGetValue(id, out var was) && _p.Relationships[id] is var now)
            {
                if (was.SourceId != now.SourceId) changes.Add(new("Source", NameOf(was.SourceId), NameOf(now.SourceId)));
                if (was.TargetId != now.TargetId) changes.Add(new("Cible", NameOf(was.TargetId), NameOf(now.TargetId)));
            }
            if (!isObject && _p.Relationships[id] is var link)
            {
                // L'historique note « (relation) » pour un lien posé sur un lien : ici, on dit lequel.
                string? Say(string? text, string end) => text == "(relation)" ? NameOf(end) : text;
                changes = changes.Select(c => c.Field == "Source" ? c with { After = Say(c.After, link.SourceId) } : c.Field == "Cible" ? c with { After = Say(c.After, link.TargetId) } : c).ToList();
            }
            // Créé puis retiré dans la même étape, ou remis à sa valeur : rien n'entre dans l'existant.
            if (changes.Count == 0 || before is null && after) continue;
            list.Add(new(isObject ? JournalKinds.Object : JournalKinds.Relationship, id, NameOf(id), before is null ? "créé" : after ? "archivé" : "modifié", change, changes));
        }
        return list;
    }

    private static List<FieldChange> ViewChanges(Diagram? before, Diagram after)
    {
        var changes = new List<FieldChange>();
        if (before?.Name != after.Name) changes.Add(new("Nom", before?.Name, after.Name));
        if (before?.Documentation != after.Documentation) changes.Add(new("Description", before?.Documentation, after.Documentation));
        var oldGeometry = before is null ? null : JsonSerializer.Serialize(new { before.Nodes, before.Connections, before.Layout });
        var newGeometry = JsonSerializer.Serialize(new { after.Nodes, after.Connections, after.Layout });
        if (oldGeometry != newGeometry)
        {
            var oldMark = oldGeometry is null ? "absente" : Stamp(oldGeometry)[..8];
            var newMark = Stamp(newGeometry)[..8];
            changes.Add(new("Formes, traits et positions", $"{before?.AllNodes().Count() ?? 0} formes · {oldMark}", $"{after.AllNodes().Count()} formes · {newMark}"));
        }
        return changes;
    }

    private ObjectState Entering(ArchObject o)
    {
        if (!_created.Contains(o.Id)) return ChangeSet.Capture(o);
        var copy = o.Copy();
        copy.ValidationStatus = Validation.Validated;
        return ChangeSet.Capture(copy);
    }

    public static string Stamp(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    // ------------------------------------------------------------ Écriture

    private void Write(Repository repo, StepPublication record, List<PublishEffect> effects, bool cancelled)
    {
        if (!ReferenceEquals(repo, _repo) || _problems.Count > 0) throw new InvalidOperationException("Le calcul ne porte pas sur ce référentiel ou n'est pas publiable.");
        foreach (var old in repo.Scenarios.Values.SelectMany(x => x.Steps).SelectMany(x => x.Publication?.Requests ?? []))
            if (_settled.Contains((old.ElementId, old.Key))) old.Superseded = true;
        var labels = _step.Changes.ToDictionary(c => c.Id, c => c.Relation is not null ? NameOf(c.Id) : NameOf(Resolve(c.ReplacementId ?? c.ElementId)));
        var gaps = record.Lines.Where(l => l.Verdict != PublishVerdicts.AsPlanned).SelectMany(l => Gap(l, labels[l.ChangeId])).ToList();
        foreach (var e in effects)
        {
            if (e.Kind == "vue") { repo.Diagrams[e.Id] = _p.Diagrams[e.Id]; continue; }
            if (e.Kind == JournalKinds.Object)
            {
                var o = repo.Objects[e.Id] = _p.Objects[e.Id];
                if (e.Action == "créé") Validation.Enter(o, Validation.Validated, record.By, record.At);
                (o.UpdatedAt, o.UpdatedBy) = (record.At, record.By);
                if (e.Action != "archivé") o.ReviewedAt = record.At;
            }
            else repo.Relationships[e.Id] = _p.Relationships[e.Id];
        }
        foreach (var e in effects)
        {
            if (e.Kind == "vue") { repo.Log(record.By, "Vue modifiée", "vue", e.Id, e.Changes, Reference); continue; }
            var isObject = e.Kind == JournalKinds.Object;
            repo.Log(record.By, isObject ? e.Action switch { "créé" => "Objet créé", "archivé" => "Objet archivé", _ => "Objet modifié" }
                : e.Action switch { "créé" => "Relation créée", "archivé" => "Relation archivée", _ => "Relation modifiée" }, e.Kind, e.Id, e.Changes, Reference);
            // Comme à la saisie, un lien se lit aussi sur la fiche dont il part.
            if (!isObject && Validation.SourceObject(repo, repo.Relationships[e.Id]) is { } source)
                repo.Log(record.By, e.Action switch { "créé" => Validation.RelationAdded, "archivé" => Validation.RelationRemoved, _ => Validation.RelationChanged }, JournalKinds.Object, source.Id,
                    [new(Validation.RelationField, e.Action == "créé" ? null : e.Label, e.Action == "archivé" ? null : e.Label)], Reference);
        }
        _step.Status = cancelled ? StepStatus.Cancelled : StepStatus.Delivered;
        _step.Publication = record;
        (_s.UpdatedBy, _s.UpdatedAt) = (record.By, record.At);
        repo.Log(record.By, cancelled ? "Étape annulée" : "Étape publiée dans l'existant", "scenario", _s.Id, gaps,
            $"« {_s.Name} » · « {_step.Name} » · réalisée le {record.On:dd/MM/yyyy} · {effects.Count} écriture(s), {record.Requests.Count(r => !r.Here)} demande(s) à corriger dans l'outil d'origine"
            + _s.Participants?.PublicationNote(record.By));
    }

    private IEnumerable<FieldChange> Gap(PublishedLine l, string label)
    {
        var fields = Fields(_step.Changes.First(c => c.Id == l.ChangeId)).ToDictionary(f => f.Key);
        if (l.Name is not null) yield return new($"{label} · Nom constaté", fields[MasterRequest.NameKey].PlannedValue, l.Name);
        foreach (var v in l.Values ?? []) yield return new($"{label} · {fields[v.Key].Label}", fields[v.Key].PlannedValue, v.Value);
        yield return new($"{label} · {l.Verdict}", null, l.Reason);
    }
}
