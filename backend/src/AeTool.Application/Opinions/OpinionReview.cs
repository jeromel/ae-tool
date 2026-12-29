using AeTool.Core;
using System.Security.Cryptography;
using System.Text.Json;

namespace AeTool.Application.Opinions;

public sealed record Draft(string ProjectId, string? ScenarioId, OpinionText Text, string? Id = null, int Version = 0);
public sealed record Review(int Version, string? Token = null, bool Attested = false, string? Reason = null);
public sealed class OpinionConflict() : Exception("Le dossier ou l’avis a changé. Relisez le dossier.");

public static class OpinionReview
{
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);
    // L'avis entier : après une restauration, un même numéro de version peut porter un autre texte.
    private static string Token(ArchitectureOpinion item, Dictionary<string,string> basis, string? active) =>
        Convert.ToHexString(HMACSHA256.HashData(Key, JsonSerializer.SerializeToUtf8Bytes(new { item, basis, active })));

    private static ArchitectureOpinion Current(IOpinionBook book, string id, int version)
    {
        var item = book.Entries.SingleOrDefault(x => x.Id == id);
        return item?.Version == version ? item : throw new OpinionConflict();
    }

    private static ArchitectureOpinion? Active(IOpinionBook book, string project, string? scenario) =>
        book.Entries.SingleOrDefault(x => x.ProjectId == project && x.ScenarioId == scenario && x.Status == "rendu");

    public static object Read(IOpinionBook book, string projectId, string? scenarioId)
    {
        var basis = book.Capture(projectId, scenarioId);
        var active = Active(book, projectId, scenarioId);
        var decisions = book.ReadDecisions();
        return book.Entries.Where(x => x.ProjectId == projectId && x.ScenarioId == scenarioId).Select(x => new
        {
            x.Id, x.ProjectId, x.ScenarioId, x.Text, x.Status, x.Version, x.PreparedBy,
            History = x.History.Select(e => new { e.Action, e.Actor, e.At, e.Reason }),
            samePerson = x.SamePerson(),
            changed = x.Basis is null ? [] : basis.Keys.Union(x.Basis.Keys).Where(k => basis.GetValueOrDefault(k) != x.Basis.GetValueOrDefault(k)).ToArray(),
            decisions = decisions[x.Id].ToArray(),
            token = Token(x, basis, active?.Id)
        }).ToArray();
    }

    public static string Prepare(IOpinionBook book, Draft input, string user, DateTimeOffset now, string? userId = null)
    {
        if (input.Text is null || string.IsNullOrWhiteSpace(input.ProjectId)) throw new ArgumentException("Projet et avis requis.");
        input.Text.Validate(false);
        book.Capture(input.ProjectId, input.ScenarioId);
        var old = input.Id is null ? null : Current(book, input.Id, input.Version);
        if (old is null ? input.Version != 0 : old.Status != "brouillon" || old.ProjectId != input.ProjectId || old.ScenarioId != input.ScenarioId)
            throw new OpinionConflict();
        var id = old?.Id ?? Guid.NewGuid().ToString("N");
        book.Save(new(id, input.ProjectId, input.ScenarioId, input.Text, input.Version + 1, "brouillon", user,
            [..old?.History ?? [], new("brouillon", user, now, null, userId)], null, userId));
        return id;
    }

    public static string Act(IOpinionBook book, string id, string action, Review input, string user, DateTimeOffset now, string? userId = null)
    {
        var item = Current(book, id, input.Version);
        if (action is not ("abandonner" or "rendre" or "maintenir") || item.Status != (action == "maintenir" ? "rendu" : "brouillon"))
            throw new OpinionConflict();
        ArchitectureOpinion Update(ArchitectureOpinion x, string status, string label, string? reason = null) =>
            x with { Status = status, Version = x.Version + 1, History = [..x.History, new(label, user, now, reason, userId)] };
        if (action == "abandonner") book.Save(Update(item, "abandonne", "abandonne"));
        else
        {
            var basis = book.Capture(item.ProjectId, item.ScenarioId);
            var active = Active(book, item.ProjectId, item.ScenarioId);
            if (input.Token != Token(item, basis, active?.Id)) throw new OpinionConflict();
            if (!input.Attested) throw new ArgumentException("Attestation requise.");
            if (action == "maintenir")
            {
                if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 4000) throw new ArgumentException("Motif de maintien requis (4 000 caractères maximum).");
                book.Save(Update(item, "rendu", "maintenu", input.Reason) with { Basis = basis });
            }
            else
            {
                item.Text.Validate(true);
                if (active != null) book.Save(Update(active, "remplace", "remplace"));
                book.Save(Update(item, "rendu", "rendu") with { Basis = basis });
            }
        }
        return id;
    }
}
