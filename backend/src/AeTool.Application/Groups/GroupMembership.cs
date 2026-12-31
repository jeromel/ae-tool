using AeTool.Core;

namespace AeTool.Application.Groups;

public sealed record GroupView(GroupRule? Rule, GroupResult? Result);
public enum GroupFailure { IncompleteRepository, NotFound, InvalidRule }
public sealed record GroupOperation<T>(T? Value, GroupFailure? Failure = null, string? Message = null) where T : class;

public static class GroupMembership
{
    public static GroupOperation<GroupView> Read(Repository repo, string id, bool currentRequest = true) =>
        Check<GroupView>(repo, id, null, currentRequest) ?? new(View(repo, id));

    public static GroupOperation<GroupResult> Preview(Repository repo, string id, GroupRule rule, bool currentRequest = true) =>
        Check<GroupResult>(repo, id, rule, currentRequest) ?? new(DynamicGroups.Evaluate(repo, id, rule));

    public static GroupOperation<GroupView> Save(Repository repo, string id, GroupRule? rule, string user,
        bool currentRequest = true)
    {
        if (Check<GroupView>(repo, id, rule, currentRequest) is { } refusal) return refusal;
        var name = repo.Objects[id].Name;
        if (rule == null)
        {
            if (repo.DynamicGroups.Remove(id))
                repo.Log(user, "Groupe dynamique désactivé", JournalKinds.Object, id, null, name);
            return new(new(null, null));
        }
        repo.DynamicGroups[id] = Copy(rule);
        repo.Log(user, "Groupe dynamique enregistré", JournalKinds.Object, id, null,
            $"{name} · {rule.Criteria.Count} critère(s), {rule.Include.Count} inclusion(s), {rule.Exclude.Count} exclusion(s)");
        return new(View(repo, id));
    }

    private static GroupOperation<T>? Check<T>(Repository repo, string id, GroupRule? rule, bool currentRequest) where T : class
    {
        if (!currentRequest || repo.Scope != null || repo.Reduced || repo.Projection != null)
            return new(null, GroupFailure.IncompleteRepository, "Les groupes nécessitent le référentiel courant complet.");
        if (!repo.Objects.TryGetValue(id, out var obj) || obj.Archived)
            return new(null, GroupFailure.NotFound);
        if (rule != null && DynamicGroups.Validate(repo, id, rule) is { } error)
            return new(null, GroupFailure.InvalidRule, error);
        return null;
    }

    private static GroupView View(Repository repo, string id) =>
        repo.DynamicGroups.TryGetValue(id, out var rule)
            ? new(Copy(rule), DynamicGroups.Evaluate(repo, id, rule))
            : new(null, null);

    private static GroupRule Copy(GroupRule rule) =>
        rule with { Criteria = [.. rule.Criteria], Include = [.. rule.Include], Exclude = [.. rule.Exclude] };
}
