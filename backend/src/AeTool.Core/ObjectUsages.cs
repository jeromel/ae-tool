namespace AeTool.Core;

/// <summary>
/// Suivi des usages d'un objet : les étapes (processus feuilles) qui l'emploient et leurs processus de tête.
/// Responsabilité extraite de <see cref="CreationPlan"/> (maintenance A2, action 6) : elle ne lit que le référentiel
/// en mémoire, ne décide rien et n'écrit rien. Elle sert à l'aperçu du « renommer partout » (E4, §4.3 : ce que le
/// renommage touche est dit avant, en étapes et processus) et à la question de renommage d'une étape, qui décrit
/// où sert l'objet au nom proche. Le retrait d'une étape partagée (E3) garde sa propre détection, fondée sur les
/// parents par décomposition et non sur les étapes utilisatrices.
/// </summary>
public sealed class ObjectUsages
{
    private readonly Repository _repo;
    private readonly Metamodel _m;

    public ObjectUsages(Repository repo)
    {
        _repo = repo;
        _m = repo.Metamodel;
    }

    private bool IsRel(string typeKey, string role) => _m.RelType(typeKey)?.Roles.Contains(role) == true;

    private IEnumerable<string> Children(string id) =>
        _repo.ActiveRelationships.Where(r => r.SourceId == id && IsRel(r.TypeKey, Roles.Decomposition)
                                             && _repo.Objects.TryGetValue(r.TargetId, out var t) && !t.Archived && _m.IsA(t.TypeKey, Roles.Process))
            .Select(r => r.TargetId);

    /// <summary>Étapes (processus feuilles) qui emploient l'objet, sauf <paramref name="except"/>, et leurs processus de tête.</summary>
    public (List<string> Steps, List<string> Processes) Uses(string objectId, string? except = null)
    {
        var steps = _repo.ActiveRelationships.Where(r => (r.SourceId == objectId || r.TargetId == objectId) && !IsRel(r.TypeKey, Roles.Decomposition))
            .Select(r => r.SourceId == objectId ? r.TargetId : r.SourceId)
            .Where(id => id != except && _repo.Objects.TryGetValue(id, out var x) && !x.Archived && _m.IsA(x.TypeKey, Roles.Process) && !Children(id).Any())
            .Distinct().ToList();
        string Top(string id)
        {
            var seen = new HashSet<string>();
            while (seen.Add(id) && _repo.ActiveRelationships.FirstOrDefault(r => r.TargetId == id && IsRel(r.TypeKey, Roles.Decomposition)
                       && _repo.Objects.TryGetValue(r.SourceId, out var p) && !p.Archived && _m.IsA(p.TypeKey, Roles.Process)) is { } up) id = up.SourceId;
            return id;
        }
        var processes = steps.Select(Top).Distinct().Select(id => _repo.Objects[id].Name).OrderBy(n => n, Text.Order).ToList();
        return (steps, processes);
    }

    /// <summary>« sert aussi à 5 autres étapes dans 3 processus : A, B, C » ; ou « ne sert à aucune autre étape ».</summary>
    public string UsesText(string objectId, string? except)
    {
        var (steps, processes) = Uses(objectId, except);
        if (steps.Count == 0) return except is null ? "ne sert à aucune étape" : "ne sert à aucune autre étape";
        var other = except is null ? "" : (steps.Count > 1 ? " autres" : " autre");
        return $"sert {(except is null ? "" : "aussi ")}à {steps.Count}{other} étape{(steps.Count > 1 ? "s" : "")} dans {processes.Count} processus : {string.Join(", ", processes)}";
    }
}
