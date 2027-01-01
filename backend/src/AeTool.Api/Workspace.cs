using AeTool.Application.Trajectories;
using AeTool.Application.Qualification;
using AeTool.Application.Decisions;
using System.Text.Json.Serialization.Metadata;
using System.Text.Json;
using AeTool.Api.Storage;
using AeTool.Connectors;
using AeTool.Core;

namespace AeTool.Api;

/// <summary>
/// Emplacement des données de l'application. Tous les fichiers (référentiel, journal, comptes, sources externes, sauvegardes)
/// vivent dans le dossier du fichier du référentiel : un seul dossier à sauvegarder et à protéger.
/// </summary>
public sealed class DataPaths
{
    public string RepositoryFile { get; }
    public PrivateFiles Files { get; internal set; }
    public string Directory { get; }

    public DataPaths(string repositoryFile)
    {
        RepositoryFile = Path.GetFullPath(repositoryFile);
        Files = new PrivateFiles(RepositoryFile);
        Directory = Path.GetDirectoryName(RepositoryFile)!;
    }

    /// <summary>Chemin d'un fichier ou d'un sous-dossier du dossier de données ; le dossier parent est créé au besoin.</summary>
    public string File(params string[] parts)
    {
        var path = Path.Combine(new[] { Directory }.Concat(parts).ToArray());
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }
}

/// <summary>Motifs des sauvegardes d'avant opération risquée (ils font le nom du fichier).</summary>
public static class BackupReasons
{
    public const string Daily = BackupStore.DailyReason;
    public const string Manual = "manuelle";
    public const string ArchiImport = "import-archi";
    public const string UrbaImport = "import-urbanisation";
    public const string DrawioImport = "import-drawio";
    public const string TrajectoryImport = "import-trajectoires";
    public const string DecisionImport = "import-decisions";
    public const string MetamodelImport = "import-metamodele";
    public const string MatrixReapplied = "matrice-reappliquee";
    public const string BeforeRestore = "avant-restauration";
    public const string Reset = "remise-a-zero";
    public const string Publication = BackupStore.PublicationReason;
}

/// <summary>État partagé de l'application : un référentiel en mémoire, protégé par un verrou, sauvegardé après chaque écriture.</summary>
public sealed class Workspace : IDecisionTransaction, IQualificationWriter
{
    private readonly IRepositoryStore _store;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private Repository _repo;
    private Analyzer? _analyzer;
    private DateOnly? _lastDaily;
    /// <summary>États projetés déjà calculés, valables jusqu'à la prochaine écriture.</summary>
    private readonly Dictionary<(string, string), (Projected Projected, Analyzer Analyzer)> _projections = new();
    /// <summary>Référentiels vus au périmètre « métier » (existant ou état projeté), valables jusqu'à la prochaine écriture.</summary>
    private readonly Dictionary<(string, string, string), (Repository Repo, Analyzer Analyzer, ResponsibilityScope? Perimeter)> _scoped = new();

    public List<ImportReport> Reports { get; } = new();

    public Workspace(IRepositoryStore store, TimeProvider clock)
    {
        _store = store;
        _clock = clock;
        _repo = store.Load();
        _lastDaily = _store.Backups().Where(b => b.Reason == BackupReasons.Daily).Select(b => (DateOnly?)DateOnly.FromDateTime(b.At)).FirstOrDefault();
    }

    /// <summary>
    /// Lecture. Pendant une requête qui demande un état projeté (paramètre « etat »), la lecture porte sur le SI à cette
    /// étape, calculé à partir de l'existant : tous les espaces, vues et analyses le montrent sans changer de code.
    /// </summary>
    public T Read<T>(Func<Repository, Analyzer, T> query)
    {
        lock (_gate)
        {
            if (ProjectionContext.Current is { } state)
            {
                var (projected, analyzer) = ProjectedState(state.ScenarioId, state.StepId);
                // Périmètre « métier » : l'état projeté est filtré après projection (décision 012, point 3).
                if (ScopeContext.View is { } v) { ScopeContext.MarkFiltered(); var s = Scoped((state.ScenarioId, state.StepId, v.Key), projected.Repo, v); return query(s.Repo, s.Analyzer); }
                return query(projected.Repo, analyzer);
            }
            if (ScopeContext.View is { } view) { ScopeContext.MarkFiltered(); var s = Scoped(("", "", view.Key), _repo, view); return query(s.Repo, s.Analyzer); }
            return query(_repo, _analyzer ??= new Analyzer(_repo));
        }
    }

    /// <summary>
    /// Lecture au travers d'une vue donnée, hors de la vue de la requête : les onglets des tableaux de bord au « tout » (U21).
    /// Même cache borné que les vues (contrôle de Colbert).
    /// </summary>
    public T ReadAs<T>(ViewSpec view, Func<Repository, Analyzer, T> query)
    {
        if (ProjectionContext.Current is not null) throw new InvalidOperationException("ReadAs porte sur l'existant : la requête demande un état projeté.");
        lock (_gate)
        {
            var s = Scoped(("", "", "onglet:" + view.Key), _repo, view);
            return query(s.Repo, s.Analyzer);
        }
    }

    /// <summary>
    /// Référentiel vu par une vue, mis en cache par état et par vue. Le cache est vidé à chaque écriture et borné : seules
    /// les vues demandées y entrent (revue de Colbert, 10/12). Le périmètre « responsable » se calcule sur la source, à la
    /// lecture : la vue suit le référentiel sans être redéfinie (029 §6, point 4).
    /// </summary>
    private (Repository Repo, Analyzer Analyzer, ResponsibilityScope? Perimeter) Scoped((string, string, string) key, Repository source, ViewSpec view)
    {
        // Un fichier exporté a sa propre projection (adresses internes retirées) : il ne partage pas le cache de l'aperçu.
        if (ViewExport.Exporting.Value) key = (key.Item1, key.Item2 + ":fichier", key.Item3);
        if (_scoped.TryGetValue(key, out var cached)) return cached;
        var perimeter = view.OrgId is { } org ? Responsibility.Of(source, org) ?? new ResponsibilityScope { OrgId = org } : null;
        // Périmètre « projet » : calculé sur l'existant, qui porte les scénarios, puis appliqué à la source, projetée ou non
        // (projeté puis filtré, 012 point 3).
        IReadOnlySet<string>? ids = view.ProjectId is { } pid ? ProjectScope.Build(_repo, pid).Ids : perimeter?.Ids;
        var filter = (view.Viewpoint is { } vp ? vp.Filter(ids) : ViewFilter.Business) with { ForFile = ViewExport.Exporting.Value };
        var repo = ReadScope.Project(source, filter);
        var entry = (repo, new Analyzer(repo), perimeter);
        if (_scoped.Count > 20) _scoped.Clear();
        _scoped[key] = entry;
        return entry;
    }

    /// <summary>Le périmètre de la vue de la requête, liste par liste avec ses critères ; null hors périmètre « responsable ».</summary>
    public ResponsibilityScope? ViewPerimeter()
    {
        if (ScopeContext.View is not { OrgId: not null } view) return null;
        lock (_gate)
        {
            ScopeContext.MarkFiltered();
            if (ProjectionContext.Current is { } state) return Scoped((state.ScenarioId, state.StepId, view.Key), ProjectedState(state.ScenarioId, state.StepId).Projected.Repo, view).Perimeter;
            return Scoped(("", "", view.Key), _repo, view).Perimeter;
        }
    }

    /// <summary>
    /// Lecture qui ignore l'état projeté demandé : la gestion des scénarios porte toujours sur l'existant. Elle ignore aussi
    /// le périmètre de lecture : SEC-01 point 9, elle est donc fermée à la source pendant une requête au périmètre « métier »
    /// (<see cref="ScopeClosedException"/>, rendue en 403), quelle que soit la route qui l'appelle.
    /// </summary>
    public T ReadCurrent<T>(Func<Repository, Analyzer, T> query)
    {
        ScopeClosedException.ThrowIfBusiness();
        lock (_gate) return query(_repo, _analyzer ??= new Analyzer(_repo));
    }

    public GetDecision.Result? ReadDecisionSheet(string id, bool canValidate) =>
        ReadCurrent((repo, _) => GetDecision.Execute(new DecisionReader(repo), id, DecisionRegister.Today(Clock), canValidate));

    /// <summary>
    /// 031a : la page d'un projet se calcule sur l'existant entier (ses jalons s'y projettent), et ne montre que le périmètre
    /// du projet. Elle s'ouvre au « tout », et dans une vue qui garde l'infrastructure, sans organisation, au « tout » ou
    /// sur ce projet. Ailleurs (périmètre « métier », vue sans infrastructure, autre périmètre), elle est fermée.
    /// </summary>
    public T ReadProjectPage<T>(string projectId, Func<Repository, ViewFilter?, T> query)
    {
        var filter = ProjectFilter(projectId);
        lock (_gate) return query(_repo, filter);
    }

    /// <summary>Filtre applicable à une écriture ou un fichier qui porte sur ce projet.</summary>
    public ViewFilter? ProjectFilter(string projectId)
    {
        ViewFilter? filter = null;
        if (ScopeContext.View is { } view)
        {
            if (view.Viewpoint is not { IncludeInfrastructure: true } vp || view.OrgId is not null || (view.ProjectId is not null && view.ProjectId != projectId))
                throw new ScopeClosedException();
            ScopeContext.MarkFiltered();
            filter = vp.Filter(null) with { ForFile = ViewExport.Exporting.Value };
        }
        else ScopeClosedException.ThrowIfBusiness();
        return filter;
    }

    /// <summary>Lit un scénario dans le périmètre de son projet, sans ouvrir le référentiel entier à une vue restreinte.</summary>
    public T ReadScenarioPage<T>(string scenarioId, Func<Repository, ViewFilter?, T> query)
    {
        string projectId;
        lock (_gate)
        {
            if (!_repo.Scenarios.TryGetValue(scenarioId, out var scenario)) throw new KeyNotFoundException("Scénario introuvable.");
            projectId = scenario.ProjectId;
        }
        return ReadProjectPage(projectId, query);
    }

    /// <summary>SI à une étape d'un scénario (calculé une fois par version du référentiel), non filtré : fermé au périmètre « métier ».</summary>
    public Projected Project(string scenarioId, string stepId)
    {
        ScopeClosedException.ThrowIfBusiness();
        lock (_gate) return ProjectedState(scenarioId, stepId).Projected;
    }

    private (Projected Projected, Analyzer Analyzer) ProjectedState(string scenarioId, string stepId)
    {
        if (_projections.TryGetValue((scenarioId, stepId), out var cached)) return cached;
        var projected = Projection.Build(_repo, scenarioId, stepId);
        var entry = (projected, new Analyzer(projected.Repo));
        if (_projections.Count > 20) _projections.Clear();
        _projections[(scenarioId, stepId)] = entry;
        return entry;
    }

    /// <summary>
    /// Exécute une écriture puis sauvegarde. Avant la première écriture de chaque jour, une sauvegarde automatique est prise ;
    /// avant une opération risquée (<paramref name="backupReason"/>), une sauvegarde de l'état d'avant l'est aussi.
    /// </summary>
    public T Write<T>(Func<Repository, T> command, string? backupReason = null)
    {
        lock (_gate)
        {
            RefuseIfReadOnly();
            var before = JsonSerializer.SerializeToUtf8Bytes(_repo, SnapshotOptions);
            var journal = _repo.Journal.Count;
            T result;
            try
            {
                DailyBackup();
                if (backupReason is not null) _store.Backup(_repo, backupReason, Now());
                // 042 : tout import de fichier passe ici, le suivi des valeurs publiées ne dépend donc d'aucun connecteur.
                using var published = backupReason?.StartsWith("import-", StringComparison.Ordinal) == true
                    ? MasterRequest.Importing(_repo, backupReason switch
                    {
                        BackupReasons.DrawioImport => "draw.io", BackupReasons.UrbaImport => "Fichier d'urbanisation",
                        Endpoints.CatalogueEndpoints.BackupReason => "Catalogue des flux", _ => "Archi",
                    }) : null;
                result = command(_repo);
            }
            catch
            {
                Rewind(before);
                _repo.Journal.RemoveRange(journal, _repo.Journal.Count - journal);
                throw;
            }
            // Un rapprochement suspendu n'a rien modifié. Ne pas dater les entrées ni enregistrer le référentiel.
            if (result is ImportReport { IdentityReview: not null }) return result;
            // Une demande refusée n'est pas une écriture : elle ne prive personne de « Annuler ».
            var changed = !JsonSerializer.SerializeToUtf8Bytes(_repo, SnapshotOptions).AsSpan().SequenceEqual(before);
            if (!changed && _repo.Journal.Count == journal) return result;
            _analyzer = null; _projections.Clear(); _scoped.Clear();
            ArchObject.StampEntries(_repo, DateTime.UtcNow);
            SaveOr(() => Rewind(before), journal, null);
            if (changed) _writes++;
            return result;
        }
    }

    /// <summary>
    /// Ajoute une entrée au journal sans réécrire le référentiel : une seule ligne est écrite. Pour les événements qui ne modifient
    /// pas le référentiel (connexion, gestion des comptes).
    /// </summary>
    public void Append(JournalEntry entry)
    {
        lock (_gate)
        {
            _repo.Journal.Add(entry);
            _store.SaveJournal(_repo);
        }
    }

    void IQualificationWriter.SaveDraft(Action save)
    {
        lock (_gate)
        {
            RefuseIfReadOnly();
            save();
        }
    }

    BatchResult IQualificationWriter.Commit(Func<Repository, BatchResult> apply)
    {
        lock (_gate)
        {
            RefuseIfReadOnly();
            // Travailler sur une copie pour isoler les erreurs de lecture, de contrôle et de sauvegarde.
            using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(_repo, SnapshotOptions));
            var candidate = RepositoryUpgrader.Read(stream, out _);
            candidate.Journal = new(_repo.Journal);
            var result = apply(candidate);
            if (result.Added == 0) return result;
            DailyBackup();
            _store.Backup(_repo, BackupReasons.ArchiImport, Now());
            ArchObject.StampEntries(candidate, _clock.GetUtcNow().UtcDateTime);
            var (current, journal) = (_repo, _repo.Journal.Count);
            _repo = candidate;
            SaveOr(() => _repo = current, journal, null);
            _writes++;
            _analyzer = null;
            _projections.Clear();
            _scoped.Clear();
            return result;
        }
    }

    public ImportReport Import(Func<Repository, ImportReport> import, string backupReason)
    {
        var report = Write(import, backupReason);
        // Les candidats et leurs références sont réservés à l'administrateur ayant lancé la revue.
        if (report.IdentityReview != null) return report;
        lock (_gate)
        {
            Reports.Insert(0, report);
            if (Reports.Count > 10) Reports.RemoveAt(10);
        }
        return report;
    }

    /// <summary>Repart d'un référentiel vide (métamodèle par défaut), après sauvegarde. Le journal est conservé : il retrace aussi cette remise à zéro.</summary>
    public void Reset(string user)
    {
        lock (_gate)
        {
            RefuseIfReadOnly();
            _writes++;
            _store.Backup(_repo, BackupReasons.Reset, Now());
            var journal = _repo.Journal;
            _repo = new Repository { Journal = journal, FieldReturnReceipts = _repo.FieldReturnReceipts };
            _repo.Log(user, "Remise à zéro du référentiel");
            _analyzer = null; _projections.Clear(); _scoped.Clear();
            ArchObject.StampEntries(_repo, DateTime.UtcNow);
            _store.Save(_repo);
        }
    }

    // ------------------------------------------------------------ Annuler la dernière modification (EV-18, E2)

    /// <summary>La dernière modification annulable : qui, quoi, l'état d'avant, et le numéro de l'écriture qui l'a faite.</summary>
    private sealed record UndoSlot(string User, string Label, byte[] Before, long Write, DateTime At, string? ProcessId, List<PublishEffect>? Published = null, string? ScenarioId = null, string? StepId = null, string? Trace = null);
    private UndoSlot? _undo;
    /// <summary>Compte des écritures du référentiel (pas du journal seul : une connexion n'empêche pas d'annuler).</summary>
    private long _writes;

    private static readonly JsonSerializerOptions SnapshotOptions = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers = { info => { if (info.Type == typeof(Repository)) info.Properties.Remove(info.Properties.First(p => p.Name == nameof(Repository.Journal))); } },
        },
    };

    /// <summary>
    /// Écriture annulable (saisie dans la vue en couloirs) : l'état d'avant est photographié en mémoire. Tout ou rien : si la
    /// commande échoue en cours de route, l'état d'avant est rendu et rien n'est sauvegardé. Si elle aboutit sans rien faire
    /// (<paramref name="done"/> faux), il n'y a rien à annuler.
    /// <paramref name="scenarioId"/> réserve l'annulation au valideur qui nomme ce scénario ; <paramref name="trace"/> dit seulement où la journaliser.
    /// </summary>
    public T WriteUndoable<T>(Func<Repository, T> command, Func<T, bool> done, string user, Func<T, string> label, Func<T, string?> processId, string? scenarioId = null, string? trace = null)
    {
        lock (_gate)
        {
            RefuseIfReadOnly();
            var before = JsonSerializer.SerializeToUtf8Bytes(_repo, SnapshotOptions);
            var journal = _repo.Journal.Count;
            T result;
            try
            {
                DailyBackup();
                result = command(_repo);
            }
            catch
            {
                Rewind(before);
                _repo.Journal.RemoveRange(journal, _repo.Journal.Count - journal);
                throw;
            }
            // Revue de Colbert (R1-R4, point 3) : une écriture refusée qui n'a rien changé n'en est pas une. Elle ne compte
            // pas et rien n'est enregistré : « Annuler » annule toujours la dernière vraie modification.
            if (!done(result) && JsonSerializer.SerializeToUtf8Bytes(_repo, SnapshotOptions).AsSpan().SequenceEqual(before))
            {
                return result;
            }
            _analyzer = null; _projections.Clear(); _scoped.Clear();
            ArchObject.StampEntries(_repo, DateTime.UtcNow);
            SaveOr(() => Rewind(before), journal, null);
            _writes++;
            if (done(result)) _undo = new UndoSlot(user, label(result), before, _writes, Now(), processId(result), null, scenarioId, null, trace);
            return result;
        }
    }

    /// <summary>
    /// Enregistre, ou rend l'état d'avant : une écriture perdue ne doit pas réapparaître avec la suivante. Les lignes de
    /// journal déjà sur le disque gardent leur place, et la dernière dit que rien n'a été enregistré.
    /// </summary>
    private void SaveOr(Action restore, int journalCount, JournalEntry? failure)
    {
        try { _store.Save(_repo); }
        catch
        {
            var journal = _repo.Journal;
            restore();
            _repo.Journal = journal;
            var keep = Math.Clamp(_store.PersistedJournalCount, journalCount, journal.Count);
            journal.RemoveRange(keep, journal.Count - keep);
            _analyzer = null; _projections.Clear(); _scoped.Clear();
            // L'historique d'une fiche se lit seul : une ligne restée sur le disque y est démentie à côté.
            var orphans = journal.Skip(journalCount).Where(e => e.TargetId is not null && e.TargetId != failure?.TargetId).Select(e => (e.User, e.TargetKind, e.TargetId)).Distinct().ToList();
            foreach (var (who, kind, id) in orphans)
                journal.Add(new JournalEntry { At = DateTime.UtcNow, User = who, Action = "Modification non enregistrée", TargetKind = kind, TargetId = id });
            if (keep > journalCount || failure is not null)
            {
                journal.Add(failure ?? new JournalEntry { At = DateTime.UtcNow, User = journal.Count > 0 ? journal[^1].User : "", Action = "Modification non enregistrée" });
                try { _store.SaveJournal(_repo); } catch (Exception) { /* écrite avec la prochaine sauvegarde */ }
            }
            throw;
        }
    }

    /// <summary>
    /// 042 : publier une étape. Le calcul se fait sur des copies ; la sauvegarde n'est prise qu'une fois les contrôles passés, et
    /// rien n'entre en mémoire qui ne soit aussi sur le disque.
    /// </summary>
    public PublicationCheck Publish(string scenarioId, string stepId, string user, PublishInput input)
    {
        ScopeClosedException.ThrowIfBusiness();
        lock (_gate)
        {
            RefuseIfReadOnly();
            var check = PublicationCheck.Confirm(_repo, scenarioId, stepId, input, user, _clock.GetUtcNow().UtcDateTime);
            if (check.Approved is not { } result) return check;
            DailyBackup();
            _store.Backup(_repo, BackupReasons.Publication, Now());
            var before = JsonSerializer.SerializeToUtf8Bytes(_repo, SnapshotOptions);
            var journal = _repo.Journal.Count;
            try { result.Write(_repo); }
            catch
            {
                Rewind(before);
                _repo.Journal.RemoveRange(journal, _repo.Journal.Count - journal);
                throw;
            }
            _analyzer = null; _projections.Clear(); _scoped.Clear();
            ArchObject.StampEntries(_repo, _clock.GetUtcNow().UtcDateTime);
            SaveOr(() => Rewind(before), journal, new JournalEntry { At = DateTime.UtcNow, User = user, Action = "Publication non enregistrée", TargetKind = "scenario", TargetId = scenarioId });
            _writes++;
            _undo = new UndoSlot(user, "Publication d'une étape", before, _writes, Now(), null, result.Effects, scenarioId, stepId);
            return check;
        }
    }

    internal string CommitOpinion(Func<IOpinionBook, DateTimeOffset, string> apply)
    {
        lock (_gate)
        {
            RefuseIfReadOnly();
            var book = new OpinionBook(_repo);
            var id = apply(book, _clock.GetUtcNow());
            DailyBackup();
            var previous = _repo.Opinions;
            _repo.Opinions = book.Items;
            try { _store.Save(_repo); }
            catch { _repo.Opinions = previous; throw; }
            _writes++;
            _analyzer = null;
            _projections.Clear();
            _scoped.Clear();
            return id;
        }
    }

    ActDecision.Result? IDecisionTransaction.Commit(Func<IDecisionBook, TimeProvider, ActDecision.Result?> apply)
    {
        lock (_gate)
        {
            RefuseIfReadOnly();
            // Seul le registre est modifiable. Préserver ensemble la décision et son éventuel successeur.
            var book = new DecisionBook(_repo);
            var result = apply(book, _clock);
            if (result is null || book.Actions.Count == 0) return result;
            DailyBackup();
            var previous = _repo.Decisions;
            var journalCount = _repo.Journal.Count;
            _repo.Decisions = book.Decisions;
            _repo.Journal.AddRange(book.Actions);
            try { _store.Save(_repo); }
            catch
            {
                _repo.Decisions = previous;
                // Une trace déjà ajoutée au fichier séparé doit garder sa place au prochain enregistrement.
                var keep = Math.Clamp(_store.PersistedJournalCount, journalCount, _repo.Journal.Count);
                _repo.Journal.RemoveRange(keep, _repo.Journal.Count - keep);
                throw;
            }
            _writes++;
            _analyzer = null;
            _projections.Clear();
            _scoped.Clear();
            return result;
        }
    }

    /// <summary>
    /// Une écriture du registre des décisions (033 §3 règles 7 et 8) : tout ou rien. Si la commande échoue en route, l'état
    /// d'avant est rendu et rien n'est enregistré ; si elle rend null (décision introuvable), rien n'est enregistré non plus.
    /// </summary>
    public T? WriteDecision<T>(Func<Repository, T?> command) where T : class
    {
        lock (_gate)
        {
            RefuseIfReadOnly();
            var before = JsonSerializer.SerializeToUtf8Bytes(_repo, SnapshotOptions);
            var journal = _repo.Journal.Count;
            T? result;
            try { result = command(_repo); }
            catch
            {
                Rewind(before);
                // Le journal n'est pas dans la photographie : une ligne écrite par une opération refusée est retirée.
                if (_repo.Journal.Count > journal) _repo.Journal.RemoveRange(journal, _repo.Journal.Count - journal);
                throw;
            }
            if (result is null) return null;
            DailyBackup();
            _analyzer = null; _projections.Clear(); _scoped.Clear();
            SaveOr(() => Rewind(before), journal, null);
            _writes++;
            return result;
        }
    }

    /// <summary>Ce que « Annuler » annulerait pour cet utilisateur, ou null : rien, ou quelqu'un a écrit depuis.</summary>
    public (string Label, DateTime At, string? ProcessId, string? StepId, string? ScenarioId)? Undoable(string user)
    {
        lock (_gate) return _undo is { } u && u.User == user && u.Write == _writes ? (u.Label, u.At, u.ProcessId, u.StepId, u.ScenarioId) : null;
    }

    /// <summary>
    /// Annule la dernière modification de cet utilisateur, si personne n'a écrit depuis : l'état d'avant est rendu, le journal
    /// n'est pas rembobiné (il garde la modification et son annulation). Renvoie ce qui a été annulé, ou null.
    /// Une publication ou une décision de comité ne s'annule qu'en la nommant : un « Annuler » d'un autre écran ne peut pas les défaire.
    /// </summary>
    public string? Undo(string user, bool validator = false, string? stepId = null, string? scenarioId = null)
    {
        lock (_gate)
        {
            if (_undo is not { } u || u.User != user || u.Write != _writes || u.ScenarioId is not null && !validator
                || stepId != u.StepId || (u.StepId is null || scenarioId is not null) && scenarioId != u.ScenarioId) return null;
            RefuseIfReadOnly();
            var (current, journal) = (_repo, _repo.Journal.Count);
            var receipts = _repo.FieldReturnReceipts;
            Rewind(u.Before);
            foreach (var (fingerprint, receipt) in receipts) _repo.FieldReturnReceipts.TryAdd(fingerprint, receipt);
            if (u.Published is { } effects)
            {
                foreach (var e in effects)
                    _repo.Log(user, "Publication annulée", e.Kind, e.Id, e.Changes.Select(c => c with { Before = c.After, After = c.Before }).ToList(), u.Label);
                _repo.Log(user, "Publication annulée", "scenario", u.ScenarioId, null, $"{effects.Count} écriture(s) reprise(s)");
            }
            else if (u.ScenarioId is not null) _repo.Log(user, "Décision annulée", "scenario", u.ScenarioId, null, u.Label);
            else if (u.Trace is not null) _repo.Log(user, "Modification annulée", "scenario", u.Trace, null, u.Label);
            else _repo.Log(user, "Modification annulée (vue en couloirs)", JournalKinds.Object, u.ProcessId, null, u.Label);
            ArchObject.StampEntries(_repo, DateTime.UtcNow);
            SaveOr(() => _repo = current, journal, null);
            _undo = null;
            _writes++;
            return u.Label;
        }
    }

    private void Rewind(byte[] before)
    {
        using var stream = new MemoryStream(before);
        var restored = RepositoryUpgrader.Read(stream, out _);
        restored.Journal = _repo.Journal;
        _repo = restored;
        _analyzer = null; _projections.Clear(); _scoped.Clear();
    }

    // ------------------------------------------------------------ Sauvegardes

    public List<BackupInfo> Backups() { lock (_gate) return _store.Backups(); }

    /// <summary>Sauvegarde à la demande. Elle ne dépend d'aucune écriture : elle photographie l'état courant.</summary>
    public BackupInfo Backup(string reason, string user)
    {
        lock (_gate)
        {
            var info = _store.Backup(_repo, reason, Now());
            Append(new JournalEntry { At = DateTime.UtcNow, User = user, Action = "Sauvegarde créée", TargetKind = JournalKinds.Import, Detail = info.Name });
            return info;
        }
    }

    public string? BackupPath(string? name) { lock (_gate) return _store.BackupPath(name); }

    /// <summary>
    /// Rend l'état d'une sauvegarde. L'état courant est d'abord sauvegardé, puis la sauvegarde est lue par le migrateur de schéma.
    /// Le journal n'est jamais rembobiné : il garde tout ce qui s'est passé, restauration comprise.
    /// Renvoie null si le nom ne désigne aucune sauvegarde.
    /// </summary>
    public BackupInfo? Restore(string name, string user)
    {
        lock (_gate)
        {
            if (_store.BackupPath(name) is not { } path) return null;
            // Lu avant toute écriture : une sauvegarde illisible ne détruit rien.
            var restored = _store.ReadBackup(path);
            // 033 §7 : en lecture seule, restaurer reste permis (c'est le retour arrière), mais jamais une sauvegarde plus
            // récente que l'exe : elle rouvrirait la même lecture seule, après avoir écrasé l'état courant.
            if (restored.ReadOnly) throw new ReadOnlyRepositoryException(restored.SchemaVersion);
            _store.Backup(_repo, BackupReasons.BeforeRestore, Now());
            _writes++;
            foreach (var (fingerprint, receipt) in _repo.FieldReturnReceipts) restored.FieldReturnReceipts.TryAdd(fingerprint, receipt);
            restored.Journal = AeTool.Api.Storage.JournalFile.Union(_repo.Journal, restored.Journal);
            _repo = restored;
            _repo.Log(user, "Sauvegarde restaurée", JournalKinds.Import, null, null, name);
            _analyzer = null; _projections.Clear(); _scoped.Clear();
            ArchObject.StampEntries(_repo, DateTime.UtcNow);
            _store.Save(_repo);
            return _store.Backups().FirstOrDefault(b => b.Name == name) ?? new BackupInfo(name, "", Now(), 0);
        }
    }

    private DateTime Now() => _clock.GetUtcNow().UtcDateTime;

    /// <summary>L'horloge de l'outil (remplacée dans les tests) : les dates du registre des décisions s'y lisent (033 §3 règle 4).</summary>
    public TimeProvider Clock => _clock;

    /// <summary>Vrai si le référentiel vient d'une version plus récente de l'outil (033 §7) : le bandeau le dit (/summary).</summary>
    public bool ReadOnly { get { lock (_gate) return _repo.ReadOnly; } }
    public int SchemaVersion { get { lock (_gate) return _repo.SchemaVersion; } }

    /// <summary>
    /// 033 §7, le seul point de la garde : toute écriture du référentiel passe ici avant de toucher quoi que ce soit (écrire,
    /// écrire en annulable, annuler, remettre à zéro). Restent permises : les lectures, la sauvegarde complète, et la
    /// restauration d'une sauvegarde dont le schéma ne dépasse pas celui de l'exe.
    /// </summary>
    private void RefuseIfReadOnly()
    {
        if (_repo.ReadOnly) throw new ReadOnlyRepositoryException(_repo.SchemaVersion);
    }

    private void DailyBackup()
    {
        var today = DateOnly.FromDateTime(Now());
        if (_lastDaily == today) return;
        _store.Backup(_repo, BackupReasons.Daily, Now());
        _lastDaily = today;
    }
}

/// <summary>Une écriture refusée parce que le référentiel vient d'une version plus récente (033 §7) ; rendue en 409.</summary>
public sealed class ReadOnlyRepositoryException(int schema) : InvalidOperationException(
    $"Ce référentiel a été écrit par une version plus récente de l'outil (schéma {schema}, cette version lit jusqu'au schéma {Repository.CurrentSchemaVersion}). " +
    "Il est ouvert en lecture seule : aucune modification n'est enregistrée.")
{
    public int Schema { get; } = schema;
}
