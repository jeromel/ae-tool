namespace AeTool.Core;

public sealed record EnvisionedInput(string? Name, string? TypeKey, string? Documentation, List<PropertyValue>? Properties);
public sealed record ChangeInput(string? Op, string? Target, string? ElementId, string? ReplacementId, PlannedRelation? Relation,
    string? NewName, List<PropertyValue>? Set, string? Note, EnvisionedInput? NewObject);

/// <summary>Prépare le changement et son éventuel objet envisagé sans écrire dans le scénario.</summary>
public sealed class TrajectoryChangePolicy(Metamodel meta, IReadOnlyDictionary<string, ArchObject> objects,
    IReadOnlyDictionary<string, Relationship> relations, IEnumerable<Scenario> scenarios)
{
    public sealed record Plan(TrajectoryChange Change, ArchObject? Created);

    /// <summary>Une propriété sans contenu ferait échouer toute lecture du scénario ensuite.</summary>
    public static bool Incomplete(List<PropertyValue>? values) => values?.Any(p => p?.Key is null) == true;
    public const string IncompleteError = "Une propriété est vide : donnez-lui un nom, ou retirez-la.";

    public static (ArchObject? Object, string? Error) NewEnvisioned(Metamodel meta, EnvisionedInput input,
        string user, Func<string, string> newId)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) return (null, "Donnez un nom à l'objet envisagé.");
        if (input.TypeKey is null || meta.Type(input.TypeKey) is null) return (null, "Choisissez le type de l'objet envisagé.");
        if (Incomplete(input.Properties)) return (null, IncompleteError);
        return (new ArchObject
        {
            Id = newId("env"), Name = input.Name.Trim(), TypeKey = input.TypeKey, Documentation = input.Documentation,
            Properties = input.Properties ?? new(), Source = "scénario", ValidationStatus = "Envisagé", UpdatedBy = user, UpdatedAt = DateTime.UtcNow,
        }, null);
    }

    private bool Envisioned(string? id) => id is not null && scenarios.Any(s => s.Envisioned.ContainsKey(id));

    private bool Known(string? id) => id is not null && (objects.TryGetValue(id, out var o) && !o.Archived
        || relations.TryGetValue(id, out var r) && !r.Archived || Envisioned(id));

    // ADR 031 §3 : un flux prévu peut lui-même être une extrémité.
    private bool KnownEnd(string? id) => Known(id) || id is not null &&
        scenarios.SelectMany(s => s.Steps).SelectMany(s => s.Changes)
            .Any(c => c.Id == id && c.Op == ChangeOps.Add && c.Target == "relation");

    public (Plan? Plan, string? Error) Prepare(ChangeInput input, string user, Func<string, string> newId)
    {
        var op = input.Op ?? "";
        if (!ChangeOps.All.Contains(op)) return (null, "Opération inconnue.");
        if (Incomplete(input.Set) || Incomplete(input.Relation?.Properties)) return (null, IncompleteError);
        if (input.Relation is { Properties: null } bare) bare.Properties = new();
        var c = new TrajectoryChange { Id = newId("chg"), Op = op, Target = input.Target == "relation" ? "relation" : "objet", Note = input.Note };
        ArchObject? created = null;
        switch (op)
        {
            case ChangeOps.Add when c.Target == "relation":
                var spec = input.Relation;
                if (spec is null || meta.RelType(spec.TypeKey) is null) return (null, "Choisissez le type de la relation.");
                if (!KnownEnd(spec.SourceId) || !KnownEnd(spec.TargetId)) return (null, "Choisissez les deux extrémités parmi le référentiel, les objets envisagés ou les relations ajoutées par le scénario.");
                if (spec.SourceId == spec.TargetId) return (null, "Une relation relie deux éléments différents.");
                c.Relation = spec;
                break;
            case ChangeOps.Add:
            case ChangeOps.Replace:
                if (op == ChangeOps.Replace && (!Known(input.ElementId) || relations.ContainsKey(input.ElementId!)))
                    return (null, "Choisissez l'objet remplacé.");
                if (input.NewObject is { } candidate)
                {
                    var (obj, error) = NewEnvisioned(meta, candidate, user, newId);
                    if (obj is null) return (null, error);
                    created = obj;
                }
                if (op == ChangeOps.Add)
                {
                    c.ElementId = created?.Id ?? input.ElementId;
                    if (created is null && !Envisioned(c.ElementId)) return (null, "On ajoute un objet envisagé : créez-le ou choisissez-le.");
                }
                else
                {
                    c.ElementId = input.ElementId;
                    c.ReplacementId = created?.Id ?? input.ReplacementId;
                    if (c.ReplacementId == c.ElementId || (created is null && !Known(c.ReplacementId)))
                        return (null, "Choisissez le remplaçant, existant ou envisagé.");
                }
                break;
            case ChangeOps.Remove:
            case ChangeOps.Modify:
                if (!Known(input.ElementId)) return (null, op == ChangeOps.Remove ? "Choisissez ce qui est retiré." : "Choisissez ce qui est modifié.");
                c.ElementId = input.ElementId;
                c.Target = relations.ContainsKey(input.ElementId!) ? "relation" : "objet";
                if (op == ChangeOps.Remove) break;
                if (string.IsNullOrWhiteSpace(input.NewName) && input.Set is not { Count: > 0 }) return (null, "Indiquez le nouveau nom ou au moins une propriété.");
                c.NewName = string.IsNullOrWhiteSpace(input.NewName) ? null : input.NewName.Trim();
                c.Set = input.Set?.Where(v => !string.IsNullOrWhiteSpace(v.Key)).Select(v => new PropertyValue { Key = v.Key.Trim(), Value = v.Value }).ToList();
                // Conserver les valeurs de l'existant pour que la projection signale une dérive.
                var objBefore = objects.GetValueOrDefault(c.ElementId!);
                var relBefore = relations.GetValueOrDefault(c.ElementId!);
                if ((objBefore?.Properties ?? relBefore?.Properties) is { } props)
                {
                    c.BeforeName = objBefore?.Name ?? relBefore?.Name;
                    c.Before = (c.Set ?? new()).Select(v => new PropertyValue { Key = v.Key, Value = props.FirstOrDefault(x => x.Key == v.Key)?.Value ?? "" }).ToList();
                }
                break;
        }
        return (new Plan(c, created), null);
    }
}
