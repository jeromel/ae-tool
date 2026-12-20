using System.Text.Json;

namespace AeTool.Core;

public sealed record MergeReview(string? Error, string? Token = null, int Relations = 0, int Occurrences = 0,
    string[]? Fields = null, bool Applied = false, string[]? Projects = null);

/// <summary>Conserve l'identifiant natif du dessin et déplace la liaison de la source tabulaire.</summary>
public static class IdentityMerge
{
    public static MergeReview Review(Repository repo, string keep, string retire, string? confirmation = null, string user = "")
    {
        if (string.IsNullOrEmpty(keep) || string.IsNullOrEmpty(retire) || keep == retire ||
            !repo.Objects.TryGetValue(keep, out var a) || !repo.Objects.TryGetValue(retire, out var b) ||
            a.Archived || b.Archived || a.Source != "archi" || b.Source == "archi" ||
            b.ExternalRefs.Count != 1 || !b.ExternalRefs.ContainsKey(b.Source) || b.Source.StartsWith('@') ||
            a.TypeKey != b.TypeKey || repo.DynamicGroups.ContainsKey(keep) || repo.DynamicGroups.ContainsKey(retire))
            return new("Sélectionnez une fiche Archi et une fiche de source externe active du même type.");
        if (!IdentityAudit.Find(repo).Any(m => m.Objects.Contains(a) && m.Objects.Contains(b)))
            return new("Les fiches ne partagent plus de nom ou d’alias.");
        if (a.ExternalRefs.Count != 0 || repo.FieldOrigins.ContainsKey(keep))
            return new("La fiche Archi possède déjà une liaison ou une provenance externe.");
        if (b.VisualOverride != null ||
            b.ArchimateType != null || b.Owner != null && a.Owner != null && b.Owner != a.Owner ||
            b.Documentation != null && a.Documentation != null && b.Documentation != a.Documentation)
            return new("Vérifiez la représentation, le responsable et la documentation des deux fiches.");
        var projects = new MergeProjects();
        if (projects.Prepare(repo, keep, retire) is { } conflict) return new(conflict);
        var other = JsonSerializer.Serialize(new { repo.Assessments, repo.DataAttributes,
            repo.Decisions, repo.DynamicGroups, repo.Workstations, repo.CatalogueLists,
            Fields = repo.Objects.Values.Select(o => o.Properties), Links = repo.Relationships.Values.Select(r => r.Properties) });
        if (other.Contains(JsonSerializer.Serialize(retire)[1..^1], StringComparison.Ordinal))
            return new("Une autre donnée du référentiel cite cette fiche. Vérifiez ses usages avant fusion.");
        var additions = new List<PropertyValue>();
        foreach (var group in b.Properties.Where(p => p.Key != CreationPlan.AliasProperty).GroupBy(p => p.Key))
        {
            var current = a.Properties.Where(p => p.Key == group.Key).ToList();
            if (current.Count == 0) additions.AddRange(group);
            else if (!current.Select(p => p.Value).SequenceEqual(group.Select(p => p.Value)))
                return new($"Valeurs différentes pour « {group.Key} ». Vérifiez les deux fiches.");
        }
        var relations = repo.Relationships.Values.Where(r => r.SourceId == retire || r.TargetId == retire).ToArray();
        if (relations.Any(r => r.SourceId == keep || r.TargetId == keep))
            return new("Une relation directe entre les fiches deviendrait une boucle.");
        var nodes = repo.Diagrams.Values.SelectMany(d => d.AllNodes()).Where(n => n.ElementId == retire).ToArray();
        var origins = repo.FieldOrigins.GetValueOrDefault(retire);
        var token = StableIds.Of("merge", JsonSerializer.Serialize(new { a, b, relations, nodes, origins, repo.Folders, projects }));
        var result = new MergeReview(null, token, relations.Length, nodes.Length,
            additions.Select(p => $"{p.Key} · {p.Value}").ToArray(), Projects: projects.Preview.ToArray());
        if (confirmation == null) return result;
        if (confirmation != token) return new("Les données ont changé. Recommencez la vérification.");

        var before = ChangeSet.Capture(a);
        a.Properties.AddRange(additions);
        foreach (var alias in CreationPlan.Aliases(b).Prepend(b.Name))
            CreationPlan.AddAlias(a, alias, repo.Metamodel);
        a.Documentation ??= b.Documentation;
        a.Owner ??= b.Owner;
        a.ExternalRefs.Add(b.Source, b.ExternalRefs[b.Source]);
        b.ExternalRefs.Clear();
        repo.FieldOrigins.Remove(retire);
        repo.FieldOrigins[keep] = origins ?? new();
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
        projects.Apply(repo, keep, retire, user);
        b.Archived = true;
        a.ValidationStatus = Validation.Proposed;
        (a.ValidatedBy, a.ValidatedAt, a.ReviewedAt) = (null, null, null);
        (a.ProposedBy, a.ProposedAt) = (user, DateTime.UtcNow);
        a.UpdatedBy = b.UpdatedBy = user;
        a.UpdatedAt = b.UpdatedAt = DateTime.UtcNow;
        repo.Log(user, "Fusion de fiches", JournalKinds.Object, keep, ChangeSet.Between(repo.Metamodel, before, ChangeSet.Capture(a)),
            $"Depuis {retire} · {b.Source} · {a.ExternalRefs[b.Source]} · {relations.Length} relations · {nodes.Length} occurrences");
        repo.Log(user, "Archivage après fusion", JournalKinds.Object, retire, null, $"Fiche conservée {keep}");
        return result with { Applied = true };
    }
}
