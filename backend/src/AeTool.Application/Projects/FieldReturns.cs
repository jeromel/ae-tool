using System.Net;
using AeTool.Core;

namespace AeTool.Application.Projects;

public delegate string FieldVersion(string scenario, string step, string change, Scenario plan,
    ArchObject target, PropertyValue[] fields, JournalEntry? last);

public record DeploymentObservation(string? Version, string? Name, string? Key, string? Value);
public record FieldReview(string Version, string Name, PropertyValue[] Fields, JournalEntry[] History);

/// <summary>Un constat ajoute une correction à la projection. Le plan initial et les objets réels restent intacts.</summary>
public static class FieldReturns
{
    private const string Address = "adresse-ip";
    private const string Action = "Retour terrain";

    public static FieldReview? Read(FieldVersion versionOf, Repository repo, string scenario, string step, string change)
    {
        if (!repo.Scenarios.TryGetValue(scenario, out var s) || s.Status != ScenarioStatus.Draft) return null;
        var stage = s.Steps.FirstOrDefault(x => x.Id == step && x.Status == "Prévue");
        var replacement = stage?.Changes.FirstOrDefault(x => x.Id == change && x.Op == ChangeOps.Replace);
        if (replacement?.ReplacementId is not string id || !s.Envisioned.ContainsKey(id) || repo.Objects.ContainsKey(id)) return null;
        var p = Projection.Build(repo, scenario, step);
        if (replacement.ElementId is not string source || p.Repo.Replacements?.GetValueOrDefault(source) != id
            || p.Issues.Any(i => i.ChangeId == change) || !p.Repo.Objects.TryGetValue(id, out var target) || target.Archived) return null;
        var def = repo.Metamodel.Property(Address);
        PropertyValue[] fields = def is { EffectiveInfrastructure: true, DataType: PropertyTypes.Text }
            && def.AppliesToType(target.TypeKey) && Mastery.MasterOfProperty(repo.Metamodel, target, Address) == null
            && target.Properties.Count(x => x.Key == Address) <= 1
            ? [new() { Key = Address, Value = target.Properties.FirstOrDefault(x => x.Key == Address)?.Value }] : [];
        var history = repo.Journal.Where(j => j.Action == Action && j.TargetKind == "scenario" && j.TargetId == scenario
            && j.Detail == Reference(step, change, id)).Reverse().Take(50).ToArray();
        var version = versionOf(scenario, step, change, s, target, fields, history.FirstOrDefault());
        return new(version, target.Name, fields, history);
    }

    private static string Reference(string step, string change, string id) => $"Étape {step} · remplacement {change} · cible {id}";

    public static string? Apply(FieldVersion versionOf, Repository repo, string scenario, string step, string change, DeploymentObservation input, string user)
    {
        var review = Read(versionOf, repo, scenario, step, change);
        if (review == null || input.Version != review.Version) return "Le scénario a changé ou n’est plus disponible. Rouvrez le retour.";
        var name = input.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 160 || name.Any(char.IsControl)) return "Nom du remplaçant invalide.";
        var s = repo.Scenarios[scenario];
        var stage = s.Steps.First(x => x.Id == step);
        var replacement = stage.Changes.First(x => x.Id == change);
        var id = replacement.ReplacementId!;
        if (repo.Objects.TryGetValue(replacement.ElementId!, out var original)
            && string.Equals(name, original.Name.Trim(), StringComparison.OrdinalIgnoreCase) && name != review.Name)
            return "Le nom du remplaçant doit rester distinct du nom d’origine.";
        var correction = new TrajectoryChange { Id = $"chg-{Guid.NewGuid():N}", Op = ChangeOps.Modify, ElementId = id, Note = Action };
        var changes = new List<FieldChange>();
        if (name != review.Name)
        {
            changes.Add(new("Nom", review.Name, name));
            correction.BeforeName = review.Name;
            correction.NewName = name;
        }
        if (!string.IsNullOrEmpty(input.Key))
        {
            var field = review.Fields.FirstOrDefault(x => x.Key == input.Key);
            var value = input.Value?.Trim();
            if (field == null || value is not { Length: > 0 and <= 45 } || !IPAddress.TryParse(value, out var ip)
                || value.Contains('%') || (!value.Contains(':') && ip.ToString() != value))
                return "Adresse IP invalide ou champ non modifiable.";
            if (value != field.Value)
            {
                changes.Add(new(field.Key, field.Value, value));
                correction.Before = [new() { Key = field.Key, Value = field.Value }];
                correction.Set = [new() { Key = field.Key, Value = value }];
            }
        }
        if (changes.Count > 0) stage.Changes.Add(correction);
        s.UpdatedBy = user;
        s.UpdatedAt = DateTime.UtcNow;
        repo.Log(user, Action, "scenario", scenario, changes, Reference(step, change, id));
        return null;
    }
}
