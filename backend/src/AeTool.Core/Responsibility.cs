namespace AeTool.Core;

/// <summary>Un objet retenu par le périmètre, avec le critère qui l'a retenu : le bandeau de la vue le montre.</summary>
public sealed record Retained(string Id, string Name, string Criterion);

/// <summary>Un responsable écrit en texte qui ne désigne aucune organisation, ou plusieurs : il ne retient rien.</summary>
public sealed record UnresolvedOwner(string ObjectId, string ObjectName, string Kind, string Text, int Matches);

/// <summary>Le périmètre « ce dont O est responsable », liste par liste.</summary>
public sealed class ResponsibilityScope
{
    public string OrgId { get; init; } = "";
    public string OrgName { get; init; } = "";
    public List<Retained> Organisations { get; } = new();
    public List<Retained> Processes { get; } = new();
    public List<Retained> Steps { get; } = new();
    public List<Retained> Applications { get; } = new();
    public List<Retained> Data { get; } = new();
    /// <summary>Vrai si aucun processus du référentiel n'a de responsable, ni par lien ni en texte : le bandeau le dit.</summary>
    public bool NoProcessHasOwner { get; set; }

    public HashSet<string> Ids => Organisations.Concat(Processes).Concat(Steps).Concat(Applications).Concat(Data).Select(r => r.Id).ToHashSet();
}

/// <summary>
/// 029 §6, point 4 : « ce dont O est responsable », pour une organisation O et ses sous-organisations.
/// - les processus dont O, ou une sous-organisation, est responsable, avec leurs étapes ;
/// - les applications dont elle est responsable métier ;
/// - les données dont une de ces applications est maître (EV-23) ;
/// - O et ses sous-organisations.
/// « Responsable » se lit sur un lien d'affectation (Assignment) de l'organisation vers l'objet, ou sur le texte
/// <c>org.owner</c> s'il désigne une seule organisation, par son nom ou un autre nom, à la casse et aux accents près.
/// Pas de cascade : on ne repart pas d'une application retenue. Un rôle n'est jamais responsable (décision de Haussman,
/// 10/12) : il exécute un processus, il n'en répond pas. La règle se calcule à la lecture, sur le référentiel du moment.
/// </summary>
public static class Responsibility
{
    public const string OwnerProperty = CatalogueModel.BusinessOwner;

    public static bool IsOrganisation(Repository repo, ArchObject o) => repo.Metamodel.ConceptOf(o.TypeKey) == "BusinessActor";
    private static bool IsProcess(Repository repo, ArchObject o) => repo.Metamodel.ConceptOf(o.TypeKey) == "BusinessProcess";

    /// <summary>Les organisations, pour le formulaire : nom et identifiant, dans l'ordre alphabétique.</summary>
    public static List<(string Id, string Name)> Organisations(Repository repo) =>
        repo.Objects.Values.Where(o => !o.Archived && IsOrganisation(repo, o)).OrderBy(o => o.Name, Text.Order).Select(o => (o.Id, o.Name)).ToList();

    /// <summary>Organisations désignées par un texte : par leur nom ou un de leurs autres noms.</summary>
    public static List<ArchObject> Resolve(Repository repo, string? text)
    {
        var key = Text.Key(text);
        if (key.Length == 0) return new();
        return repo.Objects.Values.Where(o => !o.Archived && IsOrganisation(repo, o)
            && (Text.Key(o.Name) == key || CreationPlan.Aliases(o).Any(a => Text.Key(a) == key))).ToList();
    }

    private static string? OwnerText(ArchObject o) => o.Properties.FirstOrDefault(p => p.Key == OwnerProperty)?.Value is { Length: > 0 } v ? v.Trim() : null;

    /// <summary>Applications et processus dont le responsable écrit en texte ne désigne pas une seule organisation.</summary>
    public static List<UnresolvedOwner> Unresolved(Repository repo)
    {
        var list = new List<UnresolvedOwner>();
        foreach (var o in repo.Objects.Values.Where(o => !o.Archived).OrderBy(o => o.Name, Text.Order))
        {
            var kind = repo.Metamodel.IsA(o.TypeKey, Roles.Application) ? "application" : IsProcess(repo, o) ? "processus" : null;
            if (kind is null || OwnerText(o) is not { } text) continue;
            var matches = Resolve(repo, text).Count;
            if (matches != 1) list.Add(new(o.Id, o.Name, kind, text, matches));
        }
        return list;
    }

    public static ResponsibilityScope? Of(Repository repo, string orgId)
    {
        if (!repo.Objects.TryGetValue(orgId, out var org) || org.Archived || !IsOrganisation(repo, org)) return null;
        var m = repo.Metamodel;
        var rels = repo.ActiveRelationships.ToList();
        string Concept(Relationship r) => m.RelConceptOf(r.TypeKey) ?? "";
        bool Structural(Relationship r) => Concept(r) is "Composition" or "Aggregation";
        var scope = new ResponsibilityScope { OrgId = org.Id, OrgName = org.Name };

        // O et ses sous-organisations : composition ou agrégation, du parent vers l'enfant, sans boucle.
        var orgs = new Dictionary<string, ArchObject> { [org.Id] = org };
        scope.Organisations.Add(new(org.Id, org.Name, "organisation choisie"));
        var queue = new Queue<ArchObject>(new[] { org });
        while (queue.Count > 0)
        {
            var parent = queue.Dequeue();
            foreach (var r in rels.Where(r => r.SourceId == parent.Id && Structural(r)))
                if (repo.Objects.TryGetValue(r.TargetId, out var child) && !child.Archived && IsOrganisation(repo, child) && orgs.TryAdd(child.Id, child))
                {
                    scope.Organisations.Add(new(child.Id, child.Name, $"sous-organisation de {parent.Name}"));
                    queue.Enqueue(child);
                }
        }

        // Responsable par lien (affectation de l'organisation vers l'objet), sinon par texte résolu sans ambiguïté.
        string? Why(ArchObject o, string word)
        {
            var link = rels.FirstOrDefault(r => r.TargetId == o.Id && orgs.ContainsKey(r.SourceId) && Concept(r) == "Assignment");
            if (link is not null) return $"{word} : {orgs[link.SourceId].Name} (lien)";
            if (OwnerText(o) is not { } text || Resolve(repo, text) is not [var only] || !orgs.ContainsKey(only.Id)) return null;
            var how = Text.Key(only.Name) == Text.Key(text) ? $"nom de {only.Name}" : $"autre nom de {only.Name}";
            return $"{word} (texte « {text} », {how})";
        }

        var active = repo.Objects.Values.Where(o => !o.Archived).OrderBy(o => o.Name, Text.Order).ToList();
        var processes = active.Where(o => IsProcess(repo, o)).ToList();
        scope.NoProcessHasOwner = !processes.Any(p => OwnerText(p) is not null
            || rels.Any(r => r.TargetId == p.Id && Concept(r) == "Assignment" && repo.Objects.TryGetValue(r.SourceId, out var s) && IsOrganisation(repo, s)));
        foreach (var p in processes)
            if (Why(p, "responsable") is { } why) scope.Processes.Add(new(p.Id, p.Name, why));
        foreach (var a in active.Where(o => m.IsA(o.TypeKey, Roles.Application)))
            if (Why(a, "responsable métier") is { } why) scope.Applications.Add(new(a.Id, a.Name, why));

        // Étapes des processus retenus : leurs enfants (composition ou agrégation), à toute profondeur.
        var kept = scope.Processes.Select(p => p.Id).ToHashSet();
        var walk = new Queue<string>(kept);
        while (walk.Count > 0)
        {
            var parent = walk.Dequeue();
            foreach (var r in rels.Where(r => r.SourceId == parent && Structural(r)))
                if (repo.Objects.TryGetValue(r.TargetId, out var step) && !step.Archived && IsProcess(repo, step) && kept.Add(step.Id))
                {
                    scope.Steps.Add(new(step.Id, step.Name, $"étape de {repo.Objects[parent].Name}"));
                    walk.Enqueue(step.Id);
                }
        }

        // Données dont une application retenue est maître (EV-23).
        var apps = scope.Applications.ToDictionary(a => a.Id, a => a.Name);
        foreach (var d in active.Where(o => DataMasters.IsData(repo, o.Id)))
            if (DataMasters.Masters(repo, d.Id).FirstOrDefault(x => apps.ContainsKey(x.AppId)) is { } master)
                scope.Data.Add(new(d.Id, d.Name, $"maître : {master.AppName}"));
        return scope;
    }
}
