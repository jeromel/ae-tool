using System.Text;
using System.Text.Json;
using AeTool.Core;

namespace AeTool.Application.Qualification;

public sealed record SessionInfo(Guid Id, string Name, int Version, DateTimeOffset UpdatedAt);
public sealed record QualificationSession(SessionInfo Info, string State);
public sealed record SaveSession(Guid? Id, string Name, int Version, string State);
public sealed record ApplySession(int Version, BatchEntry[] Entries, string[]? RelationIds = null, string[]? ViewIds = null);
public sealed class SessionConflict() : Exception("Cette session a changé. Rechargez-la avant de poursuivre.");

public enum WorkshopKind { Archi, Drawing }

public interface IQualificationStore
{
    IReadOnlyList<SessionInfo> List(string owner, WorkshopKind kind);
    QualificationSession? Read(string owner, Guid id, WorkshopKind kind);
    void Save(string owner, QualificationSession session, WorkshopKind kind);
}

public interface IQualificationWriter
{
    void SaveDraft(Action save);
    BatchResult Commit(Func<Repository, BatchResult> apply);
}

/// <summary>Les écritures de session et de lot partagent la même frontière de concurrence.</summary>
public sealed class QualificationSessions(IQualificationStore store, IQualificationWriter writer,
    IntegrateBatch batch, TimeProvider clock)
{
    private sealed record Choice(string Key, string TypeKey, string Value);
    private sealed record Draft(string Xml, string Property, Choice[] Choices, string[]? Excluded = null, string[]? RelationIds = null, string[]? ViewIds = null);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public IReadOnlyList<SessionInfo> List(string owner, WorkshopKind kind = WorkshopKind.Archi) => store.List(owner, kind);
    public QualificationSession Get(string owner, Guid id, WorkshopKind kind = WorkshopKind.Archi) =>
        store.Read(owner, id, kind) ?? throw new KeyNotFoundException("Session de qualification introuvable.");

    private static Draft Parse(string state)
    {
        if (string.IsNullOrEmpty(state) || Encoding.UTF8.GetByteCount(state) > 16 * 1024 * 1024)
            throw new ArgumentException("Session vide ou supérieure à 16 Mio.");
        Draft? draft;
        try { draft = JsonSerializer.Deserialize<Draft>(state, Json); }
        catch (JsonException) { throw new ArgumentException("Format de session illisible."); }
        if (draft is null || string.IsNullOrWhiteSpace(draft.Xml) || Encoding.UTF8.GetByteCount(draft.Xml) > 10_000_000 ||
            draft.Property is null || draft.Choices is null ||
            draft.Choices.Any(c => c is null || string.IsNullOrWhiteSpace(c.Key) || string.IsNullOrWhiteSpace(c.TypeKey) || c.Value is null) ||
            draft.Choices.DistinctBy(c => c.Key).Count() != draft.Choices.Length)
            throw new ArgumentException("Vérifiez les choix et la taille du modèle XML (10 Mo maximum).");
        return draft;
    }

    private static void CheckDrawing(string state)
    {
        if (string.IsNullOrEmpty(state) || Encoding.UTF8.GetByteCount(state) > 16 * 1024 * 1024)
            throw new ArgumentException("Session vide ou supérieure à 16 Mio.");
        try
        {
            using var doc = JsonDocument.Parse(state);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("fileName", out var name) && name.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(name.GetString()) &&
                root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("sameDrawing", out var pages) && pages.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("rules", out var rules) && rules.ValueKind == JsonValueKind.Array &&
                root.TryGetProperty("content", out var data) && data.ValueKind == JsonValueKind.String &&
                data.TryGetBytesFromBase64(out var bytes) && bytes.Length is > 0 and <= 10_000_000) return;
        }
        catch (JsonException ex) { throw new ArgumentException("Session illisible.", ex); }
        throw new ArgumentException("Vérifiez les données de session et la taille du dessin (10 Mo maximum).");
    }

    public SessionInfo Save(string owner, SaveSession input, WorkshopKind kind = WorkshopKind.Archi)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 120)
            throw new ArgumentException("Nom de session requis, limité à 120 caractères.");
        if (kind == WorkshopKind.Drawing) CheckDrawing(input.State);
        else Parse(input.State);
        SessionInfo? info = null;
        writer.SaveDraft(() =>
        {
            var version = input.Id is Guid id ? Get(owner, id, kind).Info.Version : 0;
            if (version != input.Version) throw new SessionConflict();
            info = new SessionInfo(input.Id ?? Guid.NewGuid(), input.Name.Trim(), version + 1, clock.GetUtcNow());
            store.Save(owner, new QualificationSession(info, input.State), kind);
        });
        return info!;
    }

    public BatchResult Apply(string owner, Guid id, ApplySession input) =>
        writer.Commit(repo => Run(repo, owner, id, input, false));

    public BatchResult Preview(Repository repo, string owner, Guid id, ApplySession input) =>
        Run(repo, owner, id, input, true);

    private BatchResult Run(Repository repo, string owner, Guid id, ApplySession input, bool preview)
    {
        var session = Get(owner, id);
        if (session.Info.Version != input.Version) throw new SessionConflict();
        var draft = Parse(session.State);
        var excluded = (draft.Excluded ?? []).ToHashSet();
        var validated = draft.Choices.Where(c => c.Value == c.TypeKey && !excluded.Contains(c.Key)).Select(c => new BatchEntry(c.Key, c.TypeKey)).ToHashSet();
        var links = input.RelationIds ?? [];
        var views = input.ViewIds ?? [];
        if (input.Entries is null || input.Entries.Length + links.Length + views.Length is < 1 or > 1000 ||
            (input.Entries.Length > 0 && (draft.Property != new Transcoder(repo.Metamodel).Marker || string.IsNullOrWhiteSpace(draft.Property))) ||
            input.Entries.Any(e => !validated.Contains(e)) || links.Except(draft.RelationIds ?? []).Any() ||
            views.Except(draft.ViewIds ?? []).Any())
            throw new ArgumentException("Sélectionnez de 1 à 1 000 éléments du lot enregistré avec des types validés.");
        var result = batch.Execute(repo, draft.Xml, input.Entries, owner, preview, links, views);
        if (!preview && result.Added > 0)
            repo.Log(owner, "Intégration d’un lot Archi", JournalKinds.Import, id.ToString(), null,
                detail: $"Version {session.Info.Version} · {result.Added} ajout(s) · {result.Conflicts.Count} conflit(s)");
        return result;
    }
}
