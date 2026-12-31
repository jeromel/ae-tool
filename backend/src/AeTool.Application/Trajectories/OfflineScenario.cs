using System.Globalization;
using System.Text.Json;
using AeTool.Core;

namespace AeTool.Application.Trajectories;

/// <summary>Un champ modifiable hors ligne : sa clé (nature, identifiant, champ), son libellé et sa valeur de départ.</summary>
public sealed record OfflineField(string Key, string Owner, string Label, string? Value, bool Lines);
public sealed record OfflineChange(string Label, OfflineField? Note);
public sealed record OfflineStep(string Name, string Status, string? Date, bool Elsewhere, List<OfflineField> Fields, List<OfflineChange> Changes);
/// <summary>Ce qui quitte l'outil : le scénario choisi et le nom des seuls éléments qu'il cite.</summary>
public sealed record OfflineContent(string Project, string Scenario, List<OfflineStep> Steps, List<OfflineField> Objects);

public sealed record OfflineValue(string Key, string? Value);
public sealed record OfflineRow(string Key, string Owner, string Label, string State, string? Start, string? Current, string? Returned);
public sealed record OfflineReview(string Token, List<OfflineRow> Rows);

/// <summary>
/// Aller-retour hors ligne d'un scénario en brouillon (041). L'extrait porte des champs choisis. Le retour ne vise que ces
/// champs, se compare à l'état présent et n'écrit que les lignes retenues, dans ce même brouillon.
/// </summary>
public static class OfflineScenario
{
    public const string Applicable = "applicable", Done = "déjà fait", Conflict = "conflit", Impossible = "impossible", Invalid = "non valide";
    public const int NameSize = 160, TextSize = 4000, FieldLimit = 2000;
    private const string Planned = "Prévue";

    public static ScenarioRefusal? Closed(Repository repo, string id)
    {
        if (!repo.Scenarios.TryGetValue(id, out var s)) return ScenarioRefusal.Missing("Scénario introuvable.");
        if (s.Status != ScenarioStatus.Draft) return ScenarioRefusal.Conflict("Seul un scénario en brouillon s'emporte et se rapporte. Copiez-le d'abord.");
        if (!repo.Objects.TryGetValue(s.ProjectId, out var project) || project.Archived) return ScenarioRefusal.Conflict("Le projet est archivé ou introuvable.");
        return null;
    }

    public static OfflineContent Capture(Repository repo, string id)
    {
        var s = repo.Scenarios[id];
        var chain = Projection.ScenariosOf(repo, s).ToList();
        var links = chain.SelectMany(x => x.Steps).SelectMany(x => x.Changes).Where(c => c.Relation is not null)
            .GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First().Relation!);
        ArchObject? Find(string? key) => key is null ? null
            : chain.Select(x => x.Envisioned.GetValueOrDefault(key)).FirstOrDefault(o => o is not null) ?? repo.Objects.GetValueOrDefault(key);
        bool OtherProject(ArchObject o) => o.Id != s.ProjectId && repo.Metamodel.IsA(o.TypeKey, Roles.Project);
        // Une relation peut en viser une autre : la profondeur est bornée pour ne pas suivre un cycle.
        string Name(string? key, int depth = 0)
        {
            // 041 §3 : un autre projet cité par un changement ne se nomme pas.
            if (Find(key) is { } other && OtherProject(other)) return "un autre projet";
            if (Find(key) is { } o) return $"« {o.Name} » ({repo.Metamodel.Type(o.TypeKey)?.Label ?? o.TypeKey})";
            if (key is null || depth > 3) return "un élément";
            if (links.TryGetValue(key, out var plan)) return Link(plan.SourceId, plan.TargetId, depth);
            return repo.Relationships.TryGetValue(key, out var r) ? Link(r.SourceId, r.TargetId, depth) : "un élément disparu";
        }
        // Un lien pris dans un autre lien se met entre parenthèses.
        string Link(string from, string to, int depth) => depth == 0 ? $"lien {Name(from, 1)} → {Name(to, 1)}" : $"({Name(from, depth + 1)} → {Name(to, depth + 1)})";
        // Les propriétés visées ne sortent pas : elles peuvent décrire l'infrastructure.
        string Describe(TrajectoryChange c) => c.Op switch
        {
            ChangeOps.Add => "Ajout · " + (c.Relation is { } r ? Link(r.SourceId, r.TargetId, 0) : Name(c.ElementId)),
            ChangeOps.Remove => "Retrait · " + Name(c.ElementId),
            ChangeOps.Replace => $"Remplacement · {Name(c.ElementId)} par {Name(c.ReplacementId)}",
            _ => "Modification · " + Name(c.ElementId) + (c.NewName is null || Find(c.ElementId) is not { } target || OtherProject(target) ? "" : $", nouveau nom « {c.NewName} »"),
        };
        return new(repo.Objects[s.ProjectId].Name, s.Name,
            s.Steps.OrderBy(x => x.Order).Select(x => new OfflineStep(x.Name, x.Status, Day(x.Date), x.After is not null,
                x.Status == Planned ? StepFields(x).ToList() : [],
                x.Changes.Select(c => new OfflineChange(Describe(c), x.Status == Planned ? NoteField(x, c, Describe(c)) : null)).ToList())).ToList(),
            s.Envisioned.Values.Where(o => !OtherProject(o)).OrderBy(o => o.Name, StringComparer.Ordinal).SelectMany(ObjectFields).ToList());
    }

    /// <summary>Tous les champs modifiables, avec leur valeur présente. La même liste sert au départ et au retour.</summary>
    public static Dictionary<string, OfflineField> Fields(Repository repo, string id)
    {
        var content = Capture(repo, id);
        return content.Steps.SelectMany(x => x.Fields.Concat(x.Changes.Select(c => c.Note).OfType<OfflineField>()))
            .Concat(content.Objects).DistinctBy(f => f.Key).ToDictionary(f => f.Key);
    }

    private static IEnumerable<OfflineField> StepFields(TrajectoryStep x)
    {
        var owner = $"Étape « {x.Name} »";
        if (x.After is null) yield return new($"etape:{x.Id}:date", owner, "Date prévue", Day(x.Date), false);
        yield return new($"etape:{x.Id}:description", owner, "Description", Clean(x.Description), true);
    }

    private static OfflineField NoteField(TrajectoryStep x, TrajectoryChange c, string label) =>
        new($"changement:{c.Id}:note", $"Étape « {x.Name} » · {label}", "Note", Clean(c.Note), true);

    private static IEnumerable<OfflineField> ObjectFields(ArchObject o)
    {
        var owner = $"Objet envisagé « {o.Name} »";
        yield return new($"objet:{o.Id}:nom", owner, "Nom", Line(o.Name), false);
        yield return new($"objet:{o.Id}:description", owner, "Description", Clean(o.Documentation), true);
    }

    private static string? Day(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    // Départ, état présent et retour passent par le même nettoyage : un caractère invisible ne fait ni refus, ni faux écart.
    private static string? Clean(string? text) => text is null || Text.Visible(text.ReplaceLineEndings("\n")).Trim() is not { Length: > 0 } clean ? null : clean;
    private static string? Line(string? text) => Clean(text)?.Replace('\n', ' ');
    private static string? Read(OfflineValue v) => v.Key.EndsWith(":nom", StringComparison.Ordinal) ? Line(v.Value) : Clean(v.Value);

    /// <summary>Le retour ne vise que l'extrait. Le message ne nomme jamais ce qui a été visé en dehors.</summary>
    public static string? Check(IReadOnlyDictionary<string, OfflineField> start, IReadOnlyList<OfflineValue>? values)
    {
        return values is null || values.Count > FieldLimit || values.Any(v => v?.Key is null || !start.ContainsKey(v.Key))
            || values.Select(v => v.Key).Distinct().Count() != values.Count ? "Ce fichier ne correspond pas à l'extrait emporté." : null;
    }

    // Un champ non valide s'écarte seul : le reste de la saisie garde sa valeur. Un texte déjà plus long au départ garde sa taille.
    private static bool Valid(OfflineField field, string? value)
    {
        if (field.Key.EndsWith(":date", StringComparison.Ordinal))
            return value is null || DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        var name = field.Key.EndsWith(":nom", StringComparison.Ordinal);
        return !(name && value is null) && (value?.Length ?? 0) <= Math.Max(name ? NameSize : TextSize, field.Value?.Length ?? 0);
    }

    public static OfflineReview Compare(Repository repo, string id, IReadOnlyDictionary<string, OfflineField> start, IReadOnlyList<OfflineValue> values)
    {
        var now = Fields(repo, id);
        var rows = values.Select(v =>
        {
            var (origin, returned) = (start[v.Key], Read(v));
            if (!Valid(origin, returned)) return new OfflineRow(v.Key, origin.Owner, origin.Label, Invalid, origin.Value, now.GetValueOrDefault(v.Key)?.Value, returned);
            if (!now.TryGetValue(v.Key, out var field)) return new OfflineRow(v.Key, origin.Owner, origin.Label, Impossible, origin.Value, null, returned);
            var state = field.Value == returned ? Done : field.Value == origin.Value ? Applicable : Conflict;
            return new OfflineRow(v.Key, field.Owner, field.Label, state, origin.Value, field.Value, returned);
        }).ToList();
        // Le jeton suit tout le scénario et le contenu rapporté : un choix fait sur une comparaison dépassée ne s'écrit pas.
        return new(StableIds.Of("retour", id, JsonSerializer.Serialize(new { s = repo.Scenarios[id], rows })), rows);
    }

    public static (int Written, ScenarioRefusal? Refusal) Apply(Repository repo, string id, IReadOnlyDictionary<string, OfflineField> start,
        IReadOnlyList<OfflineValue> values, string? token, IReadOnlyCollection<string>? chosen, string user, string? author, string mark, DateTime now)
    {
        var review = Compare(repo, id, start, values);
        if (token != review.Token) return (0, ScenarioRefusal.Conflict("Le scénario a changé depuis la comparaison. Rouvrez le fichier de retour."));
        var keys = (chosen ?? []).ToHashSet();
        var rows = review.Rows.Where(r => keys.Contains(r.Key)).ToList();
        if (rows.Count == 0) return (0, ScenarioRefusal.Invalid("Choisissez au moins une ligne à reprendre."));
        if (rows.Count != keys.Count || rows.Any(r => r.State is not (Applicable or Conflict)))
            return (0, ScenarioRefusal.Invalid("Une ligne choisie ne peut pas être reprise."));

        var s = repo.Scenarios[id];
        foreach (var row in rows)
        {
            // L'identifiant peut contenir « : » s'il vient d'un import : la nature est avant le premier, le champ après le dernier.
            var (first, last) = (row.Key.IndexOf(':'), row.Key.LastIndexOf(':'));
            var target = row.Key[(first + 1)..last];
            var step = s.Steps.FirstOrDefault(x => x.Id == target);
            switch (row.Key[..first], row.Key[(last + 1)..])
            {
                case ("etape", "date"): step!.Date = row.Returned is null ? null : DateOnly.ParseExact(row.Returned, "yyyy-MM-dd", CultureInfo.InvariantCulture); break;
                case ("etape", _): step!.Description = row.Returned; break;
                case ("objet", "nom"): s.Envisioned[target].Name = row.Returned!; break;
                case ("objet", _): s.Envisioned[target].Documentation = row.Returned; break;
                default: s.Steps.SelectMany(x => x.Changes).First(c => c.Id == target).Note = row.Returned; break;
            }
        }
        s.Participants = (s.Participants ?? new ScenarioParticipants()) with { Editor = user };
        s.UpdatedBy = user;
        s.UpdatedAt = now;
        repo.Log(user, "Retour hors ligne repris", "scenario", id,
            rows.Select(r => new FieldChange($"{r.Owner} · {r.Label}", r.Current, r.Returned)).ToList(),
            $"« {s.Name} » · {rows.Count} ligne(s) reprise(s), {review.Rows.Count - rows.Count} laissée(s) · extrait {mark}"
            + (author is null ? "" : $" · auteur déclaré, non vérifié : {author}"));
        return (rows.Count, null);
    }
}
