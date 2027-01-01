using System.Globalization;
using System.Text.Json;
using AeTool.Core;

namespace AeTool.Application.Trajectories;

public sealed record FieldReview(string Token, List<OfflineRow> Rows, string Author, string InterventionOn, string Scenario, string Step);
public sealed record FieldApply(int Written, string ScenarioId, string StepId);

public static partial class FieldScenario
{
    private enum Kind
    {
        StepDate, StepDescription, Note,
        ObjectAdded, ObjectName, ObjectDocumentation, ObjectProperty, ObjectRemoved,
        RelationAdded, RelationName, RelationDocumentation, RelationProperty, RelationRemoved,
        ViewName, ViewDocumentation, NodeAdded, NodePosition, NodeLabel, NodeRemoved,
        ConnectionAdded, ConnectionLabel, ConnectionBendpoints, ConnectionRemoved,
    }

    private sealed record Difference(OfflineRow Row, Kind Kind, string EntityId, string OwnerId, string? Key, string? Value);
    private sealed record Comparison(FieldReview Review, List<Difference> Differences);

    public static (ScenarioRefusal? Refusal, string? StepId) Open(Repository repo, string id, string? stepId)
    {
        if (!repo.Scenarios.TryGetValue(id, out var scenario)) return (ScenarioRefusal.Missing("Scénario introuvable."), null);
        if (scenario.Status is not (ScenarioStatus.Draft or ScenarioStatus.Proposed or ScenarioStatus.InReview or ScenarioStatus.Retained))
            return (ScenarioRefusal.Conflict("Ce scénario est écarté ou réalisé. Copiez-le pour proposer autre chose."), null);
        if (!repo.Objects.TryGetValue(scenario.ProjectId, out var project) || project.Archived)
            return (ScenarioRefusal.Conflict("Le projet est archivé ou introuvable."), null);
        var step = stepId is null ? scenario.Steps.Where(x => x.Status == StepStatus.Planned).OrderByDescending(x => x.Order).FirstOrDefault()
            : scenario.Steps.FirstOrDefault(x => x.Id == stepId);
        if (step is null) return (ScenarioRefusal.Missing("Étape introuvable."), null);
        if (step.Status != StepStatus.Planned) return (ScenarioRefusal.Conflict("Seule une étape prévue s'emporte dans un dossier de terrain."), null);
        return (null, step.Id);
    }

    public static bool Replay(Repository repo, string fingerprint) =>
        repo.FieldReturnReceipts.ContainsKey(fingerprint) || repo.Scenarios.Values.Any(s => s.FieldReturn?.ReturnFingerprint == fingerprint);

    public static ScenarioRefusal? AlreadyUsed(Repository repo, string fingerprint) => Replay(repo, fingerprint)
        ? ScenarioRefusal.Conflict("Ce fichier de retour a déjà été utilisé. Emportez un nouveau dossier de terrain.") : null;

    public static string? Check(FieldPack start, FieldPack? returned)
    {
        const string foreign = "Ce fichier ne correspond pas au dossier de terrain emporté.";
        if (returned is null || returned.Version != 2 || returned.ProjectId != start.ProjectId || returned.ScenarioId != start.ScenarioId || returned.StepId != start.StepId)
            return foreign;
        var count = returned.Objects.Sum(x => 1 + x.Properties.Count) + returned.Relations.Sum(x => 1 + x.Properties.Count)
            + returned.Views.Sum(x => 1 + x.Nodes.Count + x.Connections.Count) + returned.Steps.Sum(x => 1 + x.Notes.Count);
        if (count > OfflineScenario.FieldLimit) return "Ce dossier de terrain contient trop d'éléments.";
        if (Entities(start.Objects, returned.Objects, x => x.Id, x => x.Added) is { } objectError) return objectError;
        if (Entities(start.Relations, returned.Relations, x => x.Id, x => x.Added) is { } relationError) return relationError;
        if (Entities(start.Views, returned.Views, x => x.Id, _ => false) is { } viewError) return viewError;
        if (Entities(start.Steps, returned.Steps, x => x.Id, _ => false) is { } stepError) return stepError;

        var local = returned.Objects.Where(x => x.Added).Select(x => x.Id)
            .Concat(returned.Relations.Where(x => x.Added).Select(x => x.Id))
            .Concat(returned.Views.SelectMany(v => v.Nodes.Where(x => x.Added).Select(x => x.Id)))
            .Concat(returned.Views.SelectMany(v => v.Connections.Where(x => x.Added).Select(x => x.Id))).ToList();
        if (local.Any(x => !x.StartsWith("local-", StringComparison.Ordinal)) || local.Distinct().Count() != local.Count) return foreign;

        var startObjects = start.Objects.ToDictionary(x => x.Id);
        foreach (var item in returned.Objects)
        {
            if (item.Added && item.Removed || item.Properties.Any(p => p?.Key is null) || item.Properties.Select(p => p.Key).Distinct().Count() != item.Properties.Count) return foreign;
            if (!startObjects.TryGetValue(item.Id, out var old)) continue;
            if (item.TypeKey != old.TypeKey || item.Envisioned != old.Envisioned) return foreign;
            if (item.Removed && (item.Name != old.Name || item.Documentation != old.Documentation || !Properties(old.Properties, item.Properties))) return foreign;
        }
        var startRelations = start.Relations.ToDictionary(x => x.Id);
        foreach (var item in returned.Relations)
        {
            if (item.Added && item.Removed || item.Properties.Any(p => p?.Key is null) || item.Properties.Select(p => p.Key).Distinct().Count() != item.Properties.Count) return foreign;
            if (!startRelations.TryGetValue(item.Id, out var old)) continue;
            if (item.TypeKey != old.TypeKey || item.SourceId != old.SourceId || item.TargetId != old.TargetId) return foreign;
            if (item.Removed && (item.Name != old.Name || item.Documentation != old.Documentation || !Properties(old.Properties, item.Properties))) return foreign;
        }
        var startSteps = start.Steps.ToDictionary(x => x.Id);
        foreach (var item in returned.Steps)
        {
            var old = startSteps[item.Id];
            if (item.Name != old.Name || item.Order != old.Order || item.Editable != old.Editable) return foreign;
            if (Entities(old.Notes, item.Notes, x => x.ChangeId, _ => false) is not null) return foreign;
            if (!old.Editable && (item.Date != old.Date || item.Description != old.Description || item.Notes.Any(n => n.Note != old.Notes.First(x => x.ChangeId == n.ChangeId).Note))) return foreign;
        }
        var startViews = start.Views.ToDictionary(x => x.Id);
        foreach (var view in returned.Views)
        {
            var old = startViews[view.Id];
            if (Entities(old.Nodes, view.Nodes, x => x.Id, x => x.Added) is { } nodeError) return nodeError;
            if (Entities(old.Connections, view.Connections, x => x.Id, x => x.Added) is { } linkError) return linkError;
            var oldNodes = old.Nodes.ToDictionary(x => x.Id);
            foreach (var node in view.Nodes)
            {
                if (node.Added && (node.Removed || node.Kind != "Element")) return foreign;
                if (!oldNodes.TryGetValue(node.Id, out var before)) continue;
                if (node.Kind != before.Kind || node.ElementId != before.ElementId) return foreign;
                if (node.Removed && (node.Label != before.Label || Box(node) != Box(before))) return foreign;
            }
            var oldLinks = old.Connections.ToDictionary(x => x.Id);
            foreach (var link in view.Connections)
            {
                if (link.Added && link.Removed) return foreign;
                if (!oldLinks.TryGetValue(link.Id, out var before)) continue;
                if (link.RelationshipId != before.RelationshipId || link.SourceNodeId != before.SourceNodeId || link.TargetNodeId != before.TargetNodeId) return foreign;
                if (link.Removed && (link.Label != before.Label || Points(link.Bendpoints) != Points(before.Bendpoints))) return foreign;
            }
        }
        return null;
    }

    private static string? Entities<T>(IEnumerable<T> start, IEnumerable<T> returned, Func<T, string> id, Func<T, bool> added)
    {
        var before = start.ToList();
        var after = returned.ToList();
        if (before.Select(id).Distinct().Count() != before.Count || after.Select(id).Distinct().Count() != after.Count) return "Ce fichier contient des identifiants répétés.";
        if (after.Any(x => string.IsNullOrWhiteSpace(id(x)))) return "Ce fichier contient un identifiant vide.";
        if (before.Any(x => after.All(y => id(y) != id(x)))) return "Il manque un élément du dossier emporté. Rechargez le fichier initial.";
        foreach (var item in after)
        {
            var old = before.FirstOrDefault(x => id(x) == id(item));
            if (old is null && !added(item)) return "Ce fichier ajoute un élément qui n'est pas prévu par le format.";
            if (old is not null && added(item)) return "Un élément du dossier initial ne peut pas devenir une création.";
        }
        return null;
    }

    private static bool Properties(IEnumerable<PropertyValue> a, IEnumerable<PropertyValue> b) =>
        a.OrderBy(x => x.Key).Select(x => (x.Key, x.Value)).SequenceEqual(b.OrderBy(x => x.Key).Select(x => (x.Key, x.Value)));

    private static string Box(FieldNode n) => $"{n.X};{n.Y};{n.W};{n.H}";
    private static string Points(IEnumerable<Point> points) => string.Join(";", points.Select(p => $"{p.X},{p.Y}"));
    private static string? Clean(string? text) => text is null || Text.Visible(text.ReplaceLineEndings("\n")).Trim() is not { Length: > 0 } clean ? null : clean;
    private static string? Line(string? text) => Clean(text)?.Replace('\n', ' ');
    private static string YesNo(bool value) => value ? "oui" : "non";

    public static FieldReview Compare(Repository repo, FieldPack start, FieldPack returned, string author, DateOnly interventionOn,
        string fingerprint, ViewFilter? filter) => Review(repo, start, returned, author, interventionOn, fingerprint, filter).Review;

    private static Comparison Review(Repository repo, FieldPack start, FieldPack returned, string author, DateOnly interventionOn,
        string fingerprint, ViewFilter? filter)
    {
        var current = FieldPackCapture.Capture(repo, start.ScenarioId, start.StepId, start, filter);
        var differences = Differences(repo, start, returned, current);
        var rows = differences.Select(x => x.Row).ToList();
        var token = StableIds.Of("dossier-terrain", start.ScenarioId, start.StepId, fingerprint,
            JsonSerializer.Serialize(new { rows, author, interventionOn }));
        return new Comparison(new FieldReview(token, rows, author, interventionOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), start.Scenario, start.Step), differences);
    }

    private static List<Difference> Differences(Repository repo, FieldPack start, FieldPack returned, FieldPack current)
    {
        var list = new List<Difference>();
        var currentObjects = current.Objects.ToDictionary(x => x.Id);
        var startObjects = start.Objects.ToDictionary(x => x.Id);
        foreach (var item in returned.Objects)
        {
            var old = startObjects.GetValueOrDefault(item.Id);
            var now = currentObjects.GetValueOrDefault(item.Id);
            var owner = $"Objet « {old?.Name ?? item.Name} »";
            if (item.Added)
            {
                Add(Kind.ObjectAdded, item.Id, "", $"objet:{item.Id}:ajout", owner, "Ajout", null, null, Line(item.Name), null,
                    ValidNewObject(repo, start, returned, item));
                continue;
            }
            var missing = now is null;
            Add(Kind.ObjectRemoved, item.Id, "", $"objet:{item.Id}:retrait", owner, "Retrait", YesNo(old!.Removed), YesNo(now?.Removed ?? false), YesNo(item.Removed), null, true, missing);
            Add(Kind.ObjectName, item.Id, "", $"objet:{item.Id}:nom", owner, "Nom", Line(old.Name), Line(now?.Name), Line(item.Name), Line(item.Name), ValidName(item.Name), missing);
            Add(Kind.ObjectDocumentation, item.Id, "", $"objet:{item.Id}:description", owner, "Description", Clean(old.Documentation), Clean(now?.Documentation), Clean(item.Documentation), Clean(item.Documentation), ValidText(item.Documentation), missing);
            foreach (var key in old.Properties.Select(p => p.Key).Concat(item.Properties.Select(p => p.Key)).Distinct())
            {
                var before = old.Properties.FirstOrDefault(p => p.Key == key)?.Value;
                var actual = now?.Properties.FirstOrDefault(p => p.Key == key)?.Value;
                var value = item.Properties.FirstOrDefault(p => p.Key == key)?.Value;
                var label = start.Properties.FirstOrDefault(p => p.Key == key)?.Label ?? key;
                var cleaned = Clean(value);
                Add(Kind.ObjectProperty, item.Id, "", $"objet:{item.Id}:propriete:{key}", owner, label, Clean(before), Clean(actual), cleaned, cleaned,
                    ValidProperty(repo, start, item.TypeKey, key, cleaned, item.Added || old.Properties.All(p => p.Key != key)), missing, key);
            }
        }

        var currentRelations = current.Relations.ToDictionary(x => x.Id);
        var startRelations = start.Relations.ToDictionary(x => x.Id);
        foreach (var item in returned.Relations)
        {
            var old = startRelations.GetValueOrDefault(item.Id);
            var now = currentRelations.GetValueOrDefault(item.Id);
            var owner = $"Relation « {old?.Name ?? item.Name ?? item.Id} »";
            if (item.Added)
            {
                Add(Kind.RelationAdded, item.Id, "", $"relation:{item.Id}:ajout", owner, "Ajout", null, null, Line(item.Name) ?? item.Id, null,
                    ValidNewRelation(repo, start, returned, item));
                continue;
            }
            var missing = now is null;
            Add(Kind.RelationRemoved, item.Id, "", $"relation:{item.Id}:retrait", owner, "Retrait", YesNo(old!.Removed), YesNo(now?.Removed ?? false), YesNo(item.Removed), null, true, missing);
            Add(Kind.RelationName, item.Id, "", $"relation:{item.Id}:nom", owner, "Nom", Clean(old.Name), Clean(now?.Name), Clean(item.Name), Clean(item.Name), ValidText(item.Name), missing);
            Add(Kind.RelationDocumentation, item.Id, "", $"relation:{item.Id}:description", owner, "Description", Clean(old.Documentation), Clean(now?.Documentation), Clean(item.Documentation), Clean(item.Documentation), ValidText(item.Documentation), missing);
            foreach (var key in old.Properties.Select(p => p.Key).Concat(item.Properties.Select(p => p.Key)).Distinct())
            {
                var before = old.Properties.FirstOrDefault(p => p.Key == key)?.Value;
                var actual = now?.Properties.FirstOrDefault(p => p.Key == key)?.Value;
                var value = item.Properties.FirstOrDefault(p => p.Key == key)?.Value;
                var label = start.Properties.FirstOrDefault(p => p.Key == key)?.Label ?? key;
                var cleaned = Clean(value);
                Add(Kind.RelationProperty, item.Id, "", $"relation:{item.Id}:propriete:{key}", owner, label, Clean(before), Clean(actual), cleaned, cleaned,
                    ValidProperty(repo, start, item.TypeKey, key, cleaned, item.Added || old.Properties.All(p => p.Key != key)), missing, key);
            }
        }

        var startSteps = start.Steps.ToDictionary(x => x.Id);
        var currentSteps = current.Steps.ToDictionary(x => x.Id);
        foreach (var item in returned.Steps)
        {
            var old = startSteps[item.Id];
            var now = currentSteps.GetValueOrDefault(item.Id);
            var owner = $"Étape « {old.Name} »";
            var missing = now is null;
            if (old.Editable)
            {
                var date = item.Date;
                Add(Kind.StepDate, item.Id, "", $"etape:{item.Id}:date", owner, "Date prévue", old.Date, now?.Date, date, date,
                    date is null || DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _), missing);
                Add(Kind.StepDescription, item.Id, "", $"etape:{item.Id}:description", owner, "Description", Clean(old.Description), Clean(now?.Description), Clean(item.Description), Clean(item.Description), ValidText(item.Description), missing);
            }
            var oldNotes = old.Notes.ToDictionary(x => x.ChangeId);
            var nowNotes = now?.Notes.ToDictionary(x => x.ChangeId) ?? new();
            foreach (var note in item.Notes)
            {
                if (!old.Editable) continue;
                var before = oldNotes[note.ChangeId];
                Add(Kind.Note, note.ChangeId, item.Id, $"changement:{note.ChangeId}:note", owner, before.Label,
                    Clean(before.Note), Clean(nowNotes.GetValueOrDefault(note.ChangeId)?.Note), Clean(note.Note), Clean(note.Note), ValidText(note.Note), missing || !nowNotes.ContainsKey(note.ChangeId));
            }
        }

        var startViews = start.Views.ToDictionary(x => x.Id);
        var currentViews = current.Views.ToDictionary(x => x.Id);
        foreach (var view in returned.Views)
        {
            var old = startViews[view.Id];
            var now = currentViews.GetValueOrDefault(view.Id);
            var owner = $"Vue « {old.Name} »";
            var missing = now is null;
            Add(Kind.ViewName, view.Id, "", $"vue:{view.Id}:nom", owner, "Nom", Line(old.Name), Line(now?.Name), Line(view.Name), Line(view.Name), ValidName(view.Name), missing);
            Add(Kind.ViewDocumentation, view.Id, "", $"vue:{view.Id}:description", owner, "Description", Clean(old.Documentation), Clean(now?.Documentation), Clean(view.Documentation), Clean(view.Documentation), ValidText(view.Documentation), missing);
            var oldNodes = old.Nodes.ToDictionary(x => x.Id);
            var nowNodes = now?.Nodes.ToDictionary(x => x.Id) ?? new();
            foreach (var node in view.Nodes)
            {
                var before = oldNodes.GetValueOrDefault(node.Id);
                var actual = nowNodes.GetValueOrDefault(node.Id);
                var nodeOwner = $"{owner} · forme « {before?.Label ?? node.Label ?? node.ElementId ?? node.Id} »";
                if (node.Added)
                {
                    Add(Kind.NodeAdded, node.Id, view.Id, $"vue:{view.Id}:noeud:{node.Id}:ajout", nodeOwner, "Ajout", null, null, Box(node), null,
                        ValidNewNode(returned, view, node));
                    continue;
                }
                var nodeMissing = missing || actual is null;
                Add(Kind.NodeRemoved, node.Id, view.Id, $"vue:{view.Id}:noeud:{node.Id}:retrait", nodeOwner, "Retrait", YesNo(before!.Removed), YesNo(actual?.Removed ?? false), YesNo(node.Removed), null, true, nodeMissing);
                Add(Kind.NodePosition, node.Id, view.Id, $"vue:{view.Id}:noeud:{node.Id}:position", nodeOwner, "Position et taille", Box(before), actual is null ? null : Box(actual), Box(node), null, ValidBox(node), nodeMissing);
                Add(Kind.NodeLabel, node.Id, view.Id, $"vue:{view.Id}:noeud:{node.Id}:libelle", nodeOwner, "Libellé", Clean(before.Label), Clean(actual?.Label), Clean(node.Label), Clean(node.Label), ValidText(node.Label), nodeMissing);
            }
            var oldLinks = old.Connections.ToDictionary(x => x.Id);
            var nowLinks = now?.Connections.ToDictionary(x => x.Id) ?? new();
            foreach (var link in view.Connections)
            {
                var before = oldLinks.GetValueOrDefault(link.Id);
                var actual = nowLinks.GetValueOrDefault(link.Id);
                var linkOwner = $"{owner} · trait « {before?.Label ?? link.Label ?? link.Id} »";
                if (link.Added)
                {
                    Add(Kind.ConnectionAdded, link.Id, view.Id, $"vue:{view.Id}:lien:{link.Id}:ajout", linkOwner, "Ajout", null, null, link.RelationshipId ?? link.Label ?? link.Id, null,
                        ValidNewConnection(returned, view, link));
                    continue;
                }
                var linkMissing = missing || actual is null;
                Add(Kind.ConnectionRemoved, link.Id, view.Id, $"vue:{view.Id}:lien:{link.Id}:retrait", linkOwner, "Retrait", YesNo(before!.Removed), YesNo(actual?.Removed ?? false), YesNo(link.Removed), null, true, linkMissing);
                Add(Kind.ConnectionLabel, link.Id, view.Id, $"vue:{view.Id}:lien:{link.Id}:libelle", linkOwner, "Libellé", Clean(before.Label), Clean(actual?.Label), Clean(link.Label), Clean(link.Label), ValidText(link.Label), linkMissing);
                Add(Kind.ConnectionBendpoints, link.Id, view.Id, $"vue:{view.Id}:lien:{link.Id}:points", linkOwner, "Points de passage", Points(before.Bendpoints), actual is null ? null : Points(actual.Bendpoints), Points(link.Bendpoints), null, ValidPoints(link.Bendpoints), linkMissing);
            }
        }
        return list;

        void Add(Kind kind, string entityId, string ownerId, string key, string owner, string label,
            string? before, string? actual, string? value, string? cleaned, bool valid = true, bool missing = false, string? fieldKey = null)
        {
            if (before == value) return;
            var state = !valid ? OfflineScenario.Invalid : missing ? OfflineScenario.Impossible
                : value == actual ? OfflineScenario.Done : actual == before ? OfflineScenario.Applicable : OfflineScenario.Conflict;
            list.Add(new Difference(new OfflineRow(key, owner, label, state, before, actual, value), kind, entityId, ownerId, fieldKey ?? key, cleaned));
        }
    }

    private static bool ValidName(string? value) => Line(value) is { Length: > 0 and <= OfflineScenario.NameSize };
    private static bool ValidText(string? value) => Clean(value) is { } clean ? clean.Length <= OfflineScenario.TextSize : true;
    private static bool ValidBox(FieldNode node) => node.W > 0 && node.H > 0 && node.W <= 100000 && node.H <= 100000
        && Math.Abs(node.X) <= 10000000 && Math.Abs(node.Y) <= 10000000;
    private static bool ValidPoints(IEnumerable<Point> points) => points.Count() <= 200 && points.All(p => Math.Abs(p.X) <= 10000000 && Math.Abs(p.Y) <= 10000000);

    private static bool ValidProperty(Repository repo, FieldPack start, string typeKey, string key, string? value, bool requiresApplication)
    {
        if (value?.Length > OfflineScenario.TextSize || ShippedProperties.Reserved.Contains(key) || CatalogueModel.IsOwned(key)) return false;
        if (start.Properties.All(p => p.Key != key) || repo.Metamodel.Property(key) is not { } definition) return false;
        if (requiresApplication && !definition.AppliesToType(typeKey)) return false;
        return Conformity.ValueProblem(definition, value) is null;
    }

    private static bool ValidNewObject(Repository repo, FieldPack start, FieldPack returned, FieldObject item) =>
        ValidName(item.Name) && start.ObjectTypes.Any(t => t.Key == item.TypeKey) && repo.Metamodel.Type(item.TypeKey) is { Archived: false }
        && ValidText(item.Documentation) && item.Properties.All(p => ValidProperty(repo, start, item.TypeKey, p.Key, Clean(p.Value), true));

    private static bool ValidNewRelation(Repository repo, FieldPack start, FieldPack returned, FieldRelation item)
    {
        if (!start.RelationTypes.Any(t => t.Key == item.TypeKey) || repo.Metamodel.RelType(item.TypeKey) is not { Archived: false }
            || item.SourceId == item.TargetId || !ValidText(item.Name) || !ValidText(item.Documentation)
            || item.Properties.Any(p => !ValidProperty(repo, start, item.TypeKey, p.Key, Clean(p.Value), true))) return false;
        var source = Endpoint(returned, item.SourceId);
        var target = Endpoint(returned, item.TargetId);
        if (source is null || target is null) return false;
        return source is not FieldObject a || target is not FieldObject b || repo.Metamodel.CheckRelationship(item.TypeKey, a.TypeKey, b.TypeKey) is null;
    }

    private static object? Endpoint(FieldPack pack, string id)
    {
        var obj = pack.Objects.FirstOrDefault(x => x.Id == id && !x.Removed);
        if (obj is not null) return obj;
        return pack.Relations.FirstOrDefault(x => x.Id == id && !x.Removed);
    }

    private static bool ValidNewNode(FieldPack pack, FieldView view, FieldNode node) =>
        ValidBox(node) && ValidText(node.Label) && node.ElementId is { } id && pack.Objects.Any(x => x.Id == id && !x.Removed);

    private static bool ValidNewConnection(FieldPack pack, FieldView view, FieldConnection link) =>
        ValidText(link.Label) && ValidPoints(link.Bendpoints) && view.Nodes.Any(x => x.Id == link.SourceNodeId && !x.Removed)
        && view.Nodes.Any(x => x.Id == link.TargetNodeId && !x.Removed) && link.SourceNodeId != link.TargetNodeId
        && (link.RelationshipId is null && !string.IsNullOrWhiteSpace(link.Label)
            || link.RelationshipId is { } id && pack.Relations.Any(x => x.Id == id && !x.Removed));
}
