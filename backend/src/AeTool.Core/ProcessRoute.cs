namespace AeTool.Core;

/// <summary>Ordre de lecture local à un processus. Les retours restent visibles mais ne prolongent pas le rang.</summary>
internal sealed class ProcessRoute
{
    public List<string> Steps { get; }
    public Dictionary<string, int> Rank { get; }
    public Dictionary<string, List<Relationship>> Links { get; }
    public HashSet<string> Returns { get; } = new();
    public bool Ordered { get; }
    public bool Branched { get; }

    public ProcessRoute(IEnumerable<string> ids, Func<string, IEnumerable<Relationship>> outgoing, Func<string, string> name)
    {
        var nodes = ids.Distinct().OrderBy(name, Text.Order).ThenBy(x => x, StringComparer.Ordinal).ToList();
        var set = nodes.ToHashSet();
        Links = nodes.ToDictionary(x => x, x => outgoing(x).Where(r => set.Contains(r.TargetId))
            .OrderBy(r => name(r.TargetId), Text.Order).ThenBy(r => r.Id, StringComparer.Ordinal).ToList());
        var incoming = Links.Values.SelectMany(x => x).ToLookup(r => r.TargetId);
        var starts = nodes.Where(x => !incoming.Contains(x)).ToList();
        var ends = nodes.Where(x => Links[x].Count == 0);
        // Une sortie peut exiger de repasser par la décision. Vérifier la desserte sur le graphe complet.
        var finish = new HashSet<string>();
        var pending = new Stack<string>(ends);
        while (pending.TryPop(out var x))
            if (finish.Add(x)) foreach (var r in incoming[x]) pending.Push(r.SourceId);

        var seen = new HashSet<string>();
        var path = new HashSet<string>();
        var post = new List<string>();
        void Visit(string start)
        {
            if (!seen.Add(start)) return;
            path.Add(start);
            var stack = new Stack<(string Id, int Index)>();
            stack.Push((start, 0));
            while (stack.TryPop(out var frame))
            {
                var (id, index) = frame;
                if (index == Links[id].Count) { path.Remove(id); post.Add(id); continue; }
                stack.Push((id, index + 1));
                var edge = Links[id][index];
                if (path.Contains(edge.TargetId)) Returns.Add(edge.Id);
                else if (seen.Add(edge.TargetId))
                {
                    path.Add(edge.TargetId);
                    stack.Push((edge.TargetId, 0));
                }
            }
        }
        foreach (var id in starts) Visit(id);
        Ordered = seen.Count == nodes.Count && finish.Count == nodes.Count &&
            (nodes.Count <= 1 || starts.All(x => Links[x].Count > 0));
        foreach (var id in nodes) Visit(id);
        Rank = nodes.ToDictionary(id => id, _ => 1);
        post.Reverse();
        foreach (var id in post)
            foreach (var edge in Links[id].Where(r => !Returns.Contains(r.Id)))
                Rank[edge.TargetId] = Math.Max(Rank[edge.TargetId], Rank[id] + 1);
        Steps = nodes.OrderBy(x => Rank[x]).ToList();
        Branched = Returns.Count > 0 || nodes.Any(x => Links[x].Count > 1 || incoming[x].Skip(1).Any())
            || starts.Count(x => Links[x].Count > 0) > 1;
    }
}
