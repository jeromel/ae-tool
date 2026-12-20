using AeTool.Core;

namespace AeTool.Application.Groups;

public sealed record GroupView(GroupRule? Rule, GroupResult? Result);

public static class GroupMembership
{
    public static GroupView Read(Repository repo, string id) =>
        repo.DynamicGroups.TryGetValue(id, out var rule) ? new(rule, DynamicGroups.Evaluate(repo, id, rule)) : new(null, null);

    public static void Save(Repository repo, string id, GroupRule? rule, string user)
    {
        var name = repo.Objects[id].Name;
        if (rule == null)
        {
            if (!repo.DynamicGroups.Remove(id)) return;
            repo.Log(user, "Groupe dynamique désactivé", JournalKinds.Object, id, null, name);
            return;
        }
        repo.DynamicGroups[id] = rule;
        repo.Log(user, "Groupe dynamique enregistré", JournalKinds.Object, id, null,
            $"{name} · {rule.Criteria.Count} critère(s), {rule.Include.Count} inclusion(s), {rule.Exclude.Count} exclusion(s)");
    }
}
