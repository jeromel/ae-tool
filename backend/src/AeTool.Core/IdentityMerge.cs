using System.Text.Json;

namespace AeTool.Core;

public sealed record MergeReview(string? Error, string? Token = null, int Relations = 0, int Occurrences = 0,
    string[]? Fields = null, bool Applied = false, string[]? Projects = null,
    IdentityAudit.Card? Keep = null, IdentityAudit.Card? Retire = null, bool DifferentNames = false,
    ImpactConflict[]? ImpactConflicts = null, string[]? Origins = null, bool PreviouslyDistinct = false);

/// <summary>Conserve l'identifiant natif du dessin et regroupe les liaisons par instance.</summary>
public static class IdentityMerge
{
    public static MergeReview Review(Repository repo, string keep, string retire, string? confirmation = null, string user = "",
        bool confirmDifferentNames = false, Dictionary<string, string>? impactChoices = null, bool distinct = false)
    {
        if (string.IsNullOrEmpty(keep) || string.IsNullOrEmpty(retire) || keep == retire ||
            !repo.Objects.TryGetValue(keep, out var a) || !repo.Objects.TryGetValue(retire, out var b) ||
            a.Archived || b.Archived || a.Source != "archi" || !IdentityAudit.IsExternal(b) ||
            a.TypeKey != b.TypeKey || repo.DynamicGroups.ContainsKey(keep) || repo.DynamicGroups.ContainsKey(retire))
            return new("Sélectionnez une fiche Archi et une fiche de source externe active du même type.");
        var analyzer = new Analyzer(repo);
        var left = IdentityAudit.Describe(repo, analyzer, a);
        var right = IdentityAudit.Describe(repo, analyzer, b);
        var differentNames = !left.Aliases.Prepend(a.Name).Select(Text.Key)
            .Intersect(right.Aliases.Prepend(b.Name).Select(Text.Key)).Any(k => k.Length > 0);
        MergeReview Blocked(string error) => new(error, Keep: left, Retire: right, DifferentNames: differentNames);
        var origins = new MergeOrigins();
        if (origins.Prepare(repo, a, b) is { } problem) return Blocked(problem);
        if (b.VisualOverride != null ||
            b.ArchimateType != null || b.Owner != null && a.Owner != null && b.Owner != a.Owner ||
            b.Documentation != null && a.Documentation != null && b.Documentation != a.Documentation)
            return Blocked("Vérifiez la représentation, le responsable et la documentation des deux fiches.");
        var projects = new MergeProjects();
        if (projects.Prepare(repo, keep, retire) is { } conflict) return Blocked(conflict);
        var other = JsonSerializer.Serialize(new { repo.Assessments, repo.DataAttributes,
            repo.Decisions, repo.Opinions, repo.DynamicGroups, repo.Workstations, repo.CatalogueLists,
            Fields = repo.Objects.Values.Select(o => o.Properties), Links = repo.Relationships.Values.Select(r => r.Properties) });
        if (other.Contains(JsonSerializer.Serialize(retire)[1..^1], StringComparison.Ordinal))
            return Blocked("Une autre donnée du référentiel cite cette fiche. Vérifiez ses usages avant fusion.");
        var additions = new List<PropertyValue>();
        foreach (var group in b.Properties.Where(p => p.Key != CreationPlan.AliasProperty).GroupBy(p => p.Key))
        {
            var current = a.Properties.Where(p => p.Key == group.Key).ToList();
            if (current.Count == 0) additions.AddRange(group);
            else if (!current.Select(p => p.Value).SequenceEqual(group.Select(p => p.Value)))
                return Blocked($"Valeurs différentes pour « {group.Key} ». Vérifiez les deux fiches.");
        }
        var relations = repo.Relationships.Values.Where(r => r.SourceId == retire || r.TargetId == retire).ToArray();
        if (relations.Any(r => r.SourceId == keep || r.TargetId == keep))
            return Blocked("Une relation directe entre les fiches deviendrait une boucle.");
        var nodes = repo.Diagrams.Values.SelectMany(d => d.AllNodes()).Where(n => n.ElementId == retire).ToArray();
        const string separate = "Fiches maintenues distinctes";
        var lastDecision = repo.Journal.LastOrDefault(e => e.Action == separate && e.TargetId == keep && e.Detail == retire);
        var token = StableIds.Of("merge", JsonSerializer.Serialize(new
        {
            a, b, left, right, relations, nodes, repo.Folders, projects, lastDecision,
            KeepOrigins = repo.FieldOrigins.GetValueOrDefault(keep), RetireOrigins = repo.FieldOrigins.GetValueOrDefault(retire),
        }));
        var sources = origins.Fields.Select(p =>
            $"{(p.Key == FieldOrigin.Name ? "Nom" : FieldOrigin.Property(p.Key))} · {string.Join(", ", p.Value.Values.Values.Select(v => v.Active ? v.Source : v.Source + " (inactive)"))}" +
            (p.Value.Authority != null ? $" · autorité : {p.Value.Authority}" : "") +
            (p.Value.Conflict ? " · observations divergentes" : "")).ToArray();
        var result = new MergeReview(null, token, relations.Length, nodes.Length,
            additions.Select(p => $"{p.Key} · {p.Value}").ToArray(), Projects: projects.Preview.ToArray(),
            Keep: left, Retire: right, DifferentNames: differentNames, ImpactConflicts: projects.Conflicts.ToArray(),
            Origins: sources, PreviouslyDistinct: lastDecision != null);
        if (confirmation == null) return result;
        if (confirmation != token) return new("Les données ont changé. Recommencez la vérification.");
        if (distinct)
        {
            repo.Log(user, separate, JournalKinds.Object, keep, null, retire);
            return result with { Applied = true };
        }
        if (differentNames && !confirmDifferentNames)
            return new("Confirmez que les deux fiches sans nom ou alias commun désignent le même objet.");
        if (!projects.ValidChoices(keep, retire, impactChoices))
            return new("Sélectionnez une qualification pour chaque projet ayant deux impacts.");

        var before = ChangeSet.Capture(a);
        a.Properties.AddRange(additions);
        foreach (var alias in CreationPlan.Aliases(b).Prepend(b.Name))
            CreationPlan.AddAlias(a, alias, repo.Metamodel);
        a.Documentation ??= b.Documentation;
        a.Owner ??= b.Owner;
        var transferred = string.Join(" · ", right.Refs);
        a.ExternalRefs = origins.References;
        b.ExternalRefs.Clear();
        repo.FieldOrigins.Remove(retire);
        repo.FieldOrigins[keep] = origins.Fields;
        foreach (var r in relations)
        {
            if (r.SourceId == retire) r.SourceId = keep;
            if (r.TargetId == retire) r.TargetId = keep;
        }
        foreach (var node in nodes) node.ElementId = keep;
        void Redirect(Folder folder)
        {
            if (folder.Entries.RemoveAll(id => id == retire) > 0 && !folder.Entries.Contains(keep)) folder.Entries.Add(keep);
            foreach (var child in folder.Children) Redirect(child);
        }
        foreach (var folder in repo.Folders) Redirect(folder);
        projects.Apply(repo, keep, retire, user, impactChoices);
        b.Archived = true;
        a.ValidationStatus = Validation.Proposed;
        (a.ValidatedBy, a.ValidatedAt, a.ReviewedAt) = (null, null, null);
        (a.ProposedBy, a.ProposedAt) = (user, DateTime.UtcNow);
        a.UpdatedBy = b.UpdatedBy = user;
        a.UpdatedAt = b.UpdatedAt = DateTime.UtcNow;
        repo.Log(user, "Fusion de fiches", JournalKinds.Object, keep, ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(a)),
            $"Depuis {retire} · {transferred} · {relations.Length} relations · {nodes.Length} occurrences" +
            (differentNames ? " · noms différents confirmés" : ""));
        repo.Log(user, "Archivage après fusion", JournalKinds.Object, retire, null, $"Fiche conservée {keep}");
        return result with { Applied = true };
    }
}
