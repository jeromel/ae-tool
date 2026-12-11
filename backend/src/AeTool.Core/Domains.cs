namespace AeTool.Core;

/// <summary>
/// Domaine d'un objet (032 §2 point 4) : la capacité de premier niveau qu'il sert, directement ou par son application.
/// Une technologie prend le domaine de ce qu'elle héberge. Sinon, l'objet est « sans domaine ». Rien ne se saisit.
/// </summary>
public static class Domains
{
    public const string None = "sans domaine";

    /// <summary>Domaines de chaque objet actif, triés ; un objet sans domaine n'est pas dans le dictionnaire.</summary>
    public static Dictionary<string, List<string>> Of(Repository repo)
    {
        var m = repo.Metamodel;
        var caps = m.TypeKeysWith(Roles.Capability);
        var apps = m.TypeKeysWith(Roles.Application);
        var decomposition = m.RelTypeKeysWith(Roles.Decomposition);
        bool Is(string id, HashSet<string> types) => repo.Objects.TryGetValue(id, out var o) && !o.Archived && types.Contains(o.TypeKey);
        var rels = repo.ActiveRelationships.Where(r => repo.Objects.TryGetValue(r.SourceId, out var s) && !s.Archived
            && repo.Objects.TryGetValue(r.TargetId, out var t) && !t.Archived).ToList();

        // Parent d'une capacité : la capacité qui la décompose.
        var parent = new Dictionary<string, string>();
        foreach (var r in rels.Where(r => decomposition.Contains(r.TypeKey) && Is(r.SourceId, caps) && Is(r.TargetId, caps)))
            parent.TryAdd(r.TargetId, r.SourceId);
        string Root(string id)
        {
            var seen = new HashSet<string>();
            while (parent.TryGetValue(id, out var p) && seen.Add(id)) id = p;
            return id;
        }

        var result = new Dictionary<string, HashSet<string>>();
        void Add(string id, string capId) => (result.TryGetValue(id, out var s) ? s : result[id] = new()).Add(repo.Objects[Root(capId)].Name);
        foreach (var c in repo.ActiveObjects.Where(o => caps.Contains(o.TypeKey))) Add(c.Id, c.Id);
        // Directement : toute relation entre l'objet et une capacité, hors décomposition entre capacités.
        foreach (var r in rels)
        {
            if (Is(r.TargetId, caps) && !Is(r.SourceId, caps)) Add(r.SourceId, r.TargetId);
            else if (Is(r.SourceId, caps) && !Is(r.TargetId, caps)) Add(r.TargetId, r.SourceId);
        }
        // Par l'application : un objet relié à une application prend ses domaines, s'il n'en a pas en propre.
        var appDomains = result.Where(kv => Is(kv.Key, apps)).ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
        foreach (var r in rels)
            foreach (var (app, other) in new[] { (r.SourceId, r.TargetId), (r.TargetId, r.SourceId) })
                if (appDomains.TryGetValue(app, out var ds) && !Is(other, caps) && !Is(other, apps) && !HasOwn(other))
                    foreach (var d in ds) (result.TryGetValue(other, out var s) ? s : result[other] = new()).Add(d);
        bool HasOwn(string id) => rels.Any(r => (r.SourceId == id && Is(r.TargetId, caps)) || (r.TargetId == id && Is(r.SourceId, caps)));
        return result.ToDictionary(kv => kv.Key, kv => kv.Value.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    /// <summary>Le domaine retenu pour regrouper : le premier dans l'ordre alphabétique, sinon « sans domaine ».</summary>
    public static string First(Dictionary<string, List<string>> domains, string id) =>
        domains.TryGetValue(id, out var d) && d.Count > 0 ? d[0] : None;
}
