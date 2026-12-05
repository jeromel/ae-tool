namespace AeTool.Core;

/// <summary>
/// EV-23 (cadrage de Colbert, 03/12) : l'application maître d'une donnée est la relation d'accès application → donnée qui
/// porte <c>data.role</c> = « Maître » (décision 009). Rien de nouveau n'est modélisé : on écrit ce que le parcours, le
/// registre et les contrôles lisent déjà. Deux maîtres sont permis et signalés : c'est un état réel du SI.
/// </summary>
public static class DataMasters
{
    /// <summary>Ancienne saisie en texte libre, reliée à rien (« Source maîtresse ») : reprise par EV-23 D5.</summary>
    public const string LegacyText = "data.master";

    /// <summary>Que faire des maîtres déjà déclarés : la question est posée sans réponse cochée d'avance.</summary>
    public enum Mode { Ask, Replace, Add }

    public enum Status { Done, Unchanged, Question, NotData, NotApplication, Invalid, NotMaster }

    public sealed record Master(string AppId, string AppName, string RelationshipId);

    /// <summary>Résultat d'une désignation ou d'un retrait : ce qu'il faut journaliser.</summary>
    public sealed class Outcome
    {
        public Status Status { get; set; }
        public string? Error { get; init; }
        public List<Master> Before { get; init; } = new();
        public List<Master> After { get; set; } = new();
        public Relationship? Created { get; set; }
        /// <summary>Relations existantes modifiées, avec leur état d'avant.</summary>
        public List<(Relationship Relationship, RelationState Before)> Changed { get; } = new();
    }

    /// <summary>Type de la relation d'accès : celui que la transcodification associe au concept Access, comme l'import du catalogue.</summary>
    public static string AccessType(Metamodel m) =>
        m.Transcoding.Relations.FirstOrDefault(r => r.ArchimateType == "Access" && r.Principal && m.RelType(r.TypeKey) is { Archived: false })?.TypeKey ?? "acces";

    public static bool IsData(Repository repo, string id) =>
        repo.Objects.TryGetValue(id, out var o) && !o.Archived && repo.Metamodel.TypeKeysWith(Roles.Data).Contains(o.TypeKey);

    public static bool IsApplication(Repository repo, string id) =>
        repo.Objects.TryGetValue(id, out var o) && !o.Archived && repo.Metamodel.TypeKeysWith(Roles.Application).Contains(o.TypeKey);

    private static string? Role(Relationship r) => r.Properties.FirstOrDefault(p => p.Key == CatalogueModel.DataRole)?.Value is { Length: > 0 } v ? v.Trim() : null;

    private static string Other(Relationship r, string id) => r.SourceId == id ? r.TargetId : r.SourceId;

    /// <summary>Les maîtres d'une donnée : les relations qui la touchent, côté application, avec le rôle « Maître ».</summary>
    public static List<Master> Masters(Repository repo, string dataId) =>
        repo.ActiveRelationships.Where(r => (r.SourceId == dataId || r.TargetId == dataId) && Role(r) == CatalogueModel.RoleMaster && IsApplication(repo, Other(r, dataId)))
            .Select(r => new Master(Other(r, dataId), repo.Objects[Other(r, dataId)].Name, r.Id))
            .GroupBy(m => m.AppId).Select(g => g.First()).OrderBy(m => m.AppName, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>« CRM Usagers, Mon Espace Eau », ou « aucun ».</summary>
    public static string Names(IEnumerable<Master> masters) => masters.Any() ? string.Join(", ", masters.Select(m => m.AppName)) : "aucun";

    /// <summary>
    /// Désigne <paramref name="appId"/> maître de <paramref name="dataId"/>. L'accès existant prend le rôle ; sans accès, un
    /// accès en écriture est créé. S'il y a déjà un autre maître, <see cref="Mode.Ask"/> rend la question : remplacer (l'ancien
    /// devient « Relais ») ou ajouter (deux maîtres).
    /// </summary>
    public static Outcome Designate(Repository repo, string dataId, string appId, Mode mode)
    {
        if (!IsData(repo, dataId)) return new Outcome { Status = Status.NotData };
        if (!IsApplication(repo, appId)) return new Outcome { Status = Status.NotApplication };
        var before = Masters(repo, dataId);
        var others = before.Where(m => m.AppId != appId).ToList();
        var already = before.Any(m => m.AppId == appId);
        if (others.Count > 0 && mode == Mode.Ask) return new Outcome { Status = Status.Question, Before = before, After = before };
        if (already && (others.Count == 0 || mode == Mode.Add)) return new Outcome { Status = Status.Unchanged, Before = before, After = before };

        var outcome = new Outcome { Status = Status.Done, Before = before };
        var access = AccessType(repo.Metamodel);
        if (!already)
        {
            var link = repo.ActiveRelationships.FirstOrDefault(r => r.TypeKey == access && ((r.SourceId == appId && r.TargetId == dataId) || (r.SourceId == dataId && r.TargetId == appId)));
            if (link is null)
            {
                if (repo.Metamodel.CheckRelationship(access, repo.Objects[appId].TypeKey, repo.Objects[dataId].TypeKey) is string problem)
                    return new Outcome { Status = Status.Invalid, Error = problem, Before = before, After = before };
                link = new Relationship
                {
                    Id = StableIds.Relation(repo, access, appId, dataId), TypeKey = access, SourceId = appId, TargetId = dataId, AccessType = "write",
                };
                repo.Relationships[link.Id] = link;
                outcome.Created = link;
            }
            else outcome.Changed.Add((link, ChangeSet.Capture(repo, link)));
            SetRole(link, CatalogueModel.RoleMaster);
        }
        if (mode == Mode.Replace)
            foreach (var m in others)
            {
                var r = repo.Relationships[m.RelationshipId];
                outcome.Changed.Add((r, ChangeSet.Capture(repo, r)));
                SetRole(r, CatalogueModel.RoleRelay);
            }
        outcome.After = Masters(repo, dataId);
        return outcome;
    }

    /// <summary>Retire le rôle « Maître » de l'application : l'accès reste, sans rôle.</summary>
    public static Outcome Remove(Repository repo, string dataId, string appId)
    {
        if (!IsData(repo, dataId)) return new Outcome { Status = Status.NotData };
        var before = Masters(repo, dataId);
        var links = repo.ActiveRelationships.Where(r => (r.SourceId == dataId && r.TargetId == appId || r.SourceId == appId && r.TargetId == dataId)
                                                       && Role(r) == CatalogueModel.RoleMaster).ToList();
        if (links.Count == 0) return new Outcome { Status = Status.NotMaster, Before = before, After = before };
        var outcome = new Outcome { Status = Status.Done, Before = before };
        foreach (var r in links)
        {
            outcome.Changed.Add((r, ChangeSet.Capture(repo, r)));
            r.Properties.RemoveAll(p => p.Key == CatalogueModel.DataRole);
        }
        outcome.After = Masters(repo, dataId);
        return outcome;
    }

    /// <summary>Les données dont l'application est maître (fiche de l'application, D2).</summary>
    public static List<(string Id, string Name)> MasterOf(Repository repo, string appId) =>
        repo.ActiveRelationships.Where(r => (r.SourceId == appId || r.TargetId == appId) && Role(r) == CatalogueModel.RoleMaster && IsData(repo, Other(r, appId)))
            .Select(r => Other(r, appId)).Distinct().Select(id => (id, repo.Objects[id].Name))
            .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Un maître saisi en texte, et l'application qu'il désigne : à l'identique (nom ou autre nom, à la casse près), ou proposée par un nom proche.</summary>
    public sealed record Recognition(string Text, string? ExactId, string? ExactName, string? ProposedId, string? ProposedName);

    /// <summary>
    /// EV-23 D5 : reconnaître le texte de <c>data.master</c>. À l'identique : même nom ou autre nom retenu (R4), à la casse et
    /// aux accents près. Sinon le nom le plus proche, au-dessus du seuil de R1, proposé et jamais appliqué sans geste.
    /// </summary>
    public static Recognition? Recognize(Repository repo, ArchObject data)
    {
        var text = data.Get(LegacyText)?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        var apps = repo.ActiveObjects.Where(o => IsApplication(repo, o.Id)).ToList();
        var key = Text.Key(text);
        var exact = apps.Where(o => Text.Key(o.Name) == key || CreationPlan.Aliases(o).Any(a => Text.Key(a) == key)).ToList();
        if (exact.Count == 1) return new Recognition(text, exact[0].Id, exact[0].Name, null, null);
        var best = apps.Select(o => (o, s: new[] { o.Name }.Concat(CreationPlan.Aliases(o)).Max(n => CreationPlan.Closeness(n, text, NearMode.Proposal))))
            .Where(x => x.s >= CreationPlan.ProposalThreshold).OrderByDescending(x => x.s).ThenBy(x => x.o.Name, StringComparer.Ordinal).FirstOrDefault();
        return new Recognition(text, null, null, best.o?.Id, best.o?.Name);
    }

    private static void SetRole(Relationship r, string role)
    {
        r.Properties.RemoveAll(p => p.Key == CatalogueModel.DataRole);
        r.Properties.Add(new PropertyValue { Key = CatalogueModel.DataRole, Value = role });
    }
}
