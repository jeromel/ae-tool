using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text.Json;
using AeTool.Api.Endpoints;
using AeTool.Api.Storage;
using AeTool.Connectors;
using AeTool.Core;

namespace AeTool.Api.Sources;

/// <summary>
/// Une ligne de « Tout importer » (029 §5) : une nature de source, le fichier que l'exécutable lit, et si elle est incluse.
/// L'ordre est celui de la liste. Une source externe (CMDB) est désignée par sa clé ; lue par API, elle n'a pas de chemin.
/// </summary>
public sealed class ImportAllEntry
{
    public string Nature { get; set; } = "";
    public string Path { get; set; } = "";
    public string? SourceKey { get; set; }
    public bool Included { get; set; } = true;
}

/// <summary>Une chose que l'import n'a pas tranchée seul : la ligne, ce qu'elle est, pourquoi.</summary>
public sealed record ToDecide(string Ref, string Label, string Reason);

/// <summary>Une section du compte rendu : une source, ce qu'elle a donné, ce qui reste à décider.</summary>
public sealed record ImportAllSection(int Index, string Nature, string Label, string Path, string Status, string? Error,
    ImportReport? Report, Dictionary<string, int>? Reconciliation, List<ToDecide> ToDecide, int ToDecideTotal)
{
    /// <summary>Clé de la source externe, pour mener à sa page.</summary>
    public string? SourceKey { get; init; }
    /// <summary>Empreinte des octets analysés, pour ne rouvrir que cette version depuis le compte rendu.</summary>
    public string? FileHash { get; init; }
    /// <summary>Identifie cette ligne de ce lot, même si deux lots relisent les mêmes fichiers.</summary>
    public string? ResumeToken { get; init; }
    /// <summary>Source externe lue en partie, ou sans que rien n'établisse qu'elle l'a été en entier.</summary>
    public bool Truncated { get; init; }
    /// <summary>Notes du rapport de la source externe, telles que sa page les montre.</summary>
    public List<string> Notes { get; init; } = new();
}

public sealed record ImportAllRun(DateTime At, string User, List<ImportAllSection> Sections, string? Stopped);

/// <summary>
/// Liste des sources de « Tout importer », dans import-sources.json du dossier de données (écriture atomique), et
/// lancement dans l'ordre. Le chemin est lu par l'exécutable : sur le poste du PO, un chemin local ou un partage.
/// </summary>
public sealed class ImportAll
{
    public const string Archi = "archi", Urba = "urbanisation", Catalogue = "catalogue", Drawio = "drawio", Source = "source", Trajectories = "trajectoires", Decisions = "decisions";
    public static readonly string[] Natures = { Archi, Urba, Catalogue, Drawio, Source, Trajectories, Decisions };
    public const int MaxEntries = 50;
    public const long MaxFileBytes = 100 * 1024 * 1024;
    /// <summary>Le compte rendu garde au plus ce nombre de lignes « à décider » par source ; le total est donné.</summary>
    public const int MaxListed = 200;
    public const string Imported = "importé", Pending = "à décider", Blocked = "bloqué", NotRun = "non lancé";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly object _gate = new();
    private readonly SemaphoreSlim _running = new(1, 1);
    private readonly string _path;
    private readonly PrivateFiles _files;
    private readonly Workspace _ws;
    private readonly SourceStore _sources;
    private readonly SourceService _service;
    private List<ImportAllEntry> _entries;
    private readonly string _dataDir;
    private readonly string _lastPath;
    private volatile ImportAllRun? _last;
    private readonly string? _root;

    /// <summary>
    /// Sur un serveur, seuls les chemins sous cette racine sont acceptés, partages compris (securite.md, revue de Colbert
    /// du 10/12). Absente sur l'exécutable portable : le PO lit ses fichiers où ils sont.
    /// </summary>
    public const string RootSetting = "ImportAll:Racine";

    /// <summary>Extensions acceptées par nature : un fichier d'une autre sorte n'est pas lu, même par erreur.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Extensions = new Dictionary<string, string[]>
    {
        [Archi] = new[] { ".xml", ".archimate" }, [Urba] = new[] { ".xlsx" }, [Catalogue] = new[] { ".xlsx" },
        [Drawio] = new[] { ".drawio", ".xml" }, [Source] = new[] { ".csv", ".json", ".xlsx" },
        [Trajectories] = new[] { ".json" }, [Decisions] = new[] { ".json" },
    };

    public ImportAllRun? Last => _last;

    public ImportAll(DataPaths paths, Workspace ws, SourceStore sources, SourceService service, IConfiguration config)
    {
        _files = paths.Files;
        _path = paths.File("import-sources.json");
        _dataDir = Real(paths.Directory);
        // Le dernier compte rendu survit au redémarrage (revue de Colbert, 10/12). Illisible : on repart sans, le journal garde chaque import.
        _lastPath = paths.File("import-dernier.json");
        try { _last = File.Exists(_lastPath) ? JsonSerializer.Deserialize<ImportAllRun>(_files.Text(_lastPath), Json) : null; }
        catch (Exception x) when (!_files.Protected && x is JsonException or IOException or NotSupportedException) { _last = null; }
        _root = config[RootSetting] is { Length: > 0 } root ? Real(root) : null;
        _ws = ws; _sources = sources; _service = service;
        _entries = File.Exists(_path) ? JsonSerializer.Deserialize<List<ImportAllEntry>>(_files.Text(_path), Json) ?? new() : new();
    }

    public static string NatureLabel(string nature) => nature switch
    {
        Archi => "Modèle Archi", Urba => "Classeur d'urbanisation", Catalogue => "Catalogue des données et des flux",
        Drawio => "Dessin draw.io", Source => "Source externe", Trajectories => "Trajectoires des projets",
        Decisions => "Décisions d'architecture", _ => nature,
    };

    public List<ImportAllEntry> List()
    {
        lock (_gate) return _entries.Select(Copy).ToList();
    }

    /// <summary>Remplace la liste entière, après contrôle ; renvoie le message d'erreur, ou null.</summary>
    public string? Put(List<ImportAllEntry> entries)
    {
        if (entries.Count > MaxEntries) return $"Trop de sources ({MaxEntries} au plus).";
        var clean = new List<ImportAllEntry>();
        foreach (var (e, i) in entries.Select((e, i) => (e, i + 1)))
        {
            var path = (e.Path ?? "").Trim();
            if (!Natures.Contains(e.Nature)) return $"Ligne {i} : nature inconnue (Archi, urbanisation, catalogue, draw.io, source externe, trajectoires ou décisions).";
            SourceProfile? profile = null;
            if (e.Nature == Source && (string.IsNullOrWhiteSpace(e.SourceKey) || (profile = _sources.Get(e.SourceKey)) is null))
                return $"Ligne {i} : source externe inconnue. Créez-la d'abord sur l'écran Sources.";
            var needsPath = profile is null || profile.Kind == SourceProfile.KindFile;
            if (needsPath && (PathError(path) ?? Refused(e.Nature, path)) is { } error) return $"Ligne {i} : {error}";
            clean.Add(new ImportAllEntry { Nature = e.Nature, Path = needsPath ? path : "", SourceKey = profile?.Key, Included = e.Included });
        }
        lock (_gate)
        {
            _files.Write(_path, JsonSerializer.SerializeToUtf8Bytes(clean, Json));
            _entries = clean;
        }
        return null;
    }

    /// <summary>Un chemin complet, sans caractère de contrôle : il est lu par l'exécutable, jamais deviné.</summary>
    public static string? PathError(string path)
    {
        if (path.Length == 0) return "le chemin du fichier est obligatoire.";
        if (path.Length > 1000 || path.Any(char.IsControl)) return "chemin illisible.";
        if (!System.IO.Path.IsPathFullyQualified(path)) return "donnez le chemin complet du fichier (C:\\…, \\\\serveur\\partage\\… ou /…).";
        return null;
    }

    /// <summary>
    /// Ce que le service ne lit jamais, même pour un administrateur (revue de Colbert, 10/12) : un fichier d'une autre
    /// sorte que la nature, un fichier du dossier de données (clés, comptes, sauvegardes), et, si la racine est posée, un
    /// fichier hors d'elle. Le chemin est jugé une fois résolu, liens suivis : un raccourci ne contourne rien.
    /// </summary>
    public string? Refused(string nature, string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        if (Extensions.TryGetValue(nature, out var allowed) && !allowed.Contains(ext))
            return $"un fichier {string.Join(" ou ", allowed)} est attendu pour « {NatureLabel(nature)} ».";
        // Hors de la racine, on refuse avant de toucher au chemin : un \\hôte\… ferait s'authentifier le service auprès de cet hôte.
        string outside = _root is null ? "" : $"seuls les fichiers rangés sous {_root} sont acceptés sur ce serveur.";
        try { if (_root is not null && !Under(System.IO.Path.GetFullPath(path), _root)) return outside; }
        catch (Exception x) when (x is ArgumentException or NotSupportedException or PathTooLongException) { return "chemin illisible."; }
        string real;
        try { real = Real(path); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return "chemin illisible."; }
        if (Under(real, _dataDir)) return "ce chemin est dans le dossier de données de l'outil : il n'est pas lu.";
        if (_root is not null && !Under(real, _root)) return outside;
        return null;
    }

    /// <summary>Le chemin complet, chaque lien symbolique remplacé par sa cible, de la racine au fichier.</summary>
    internal static string Real(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        var root = System.IO.Path.GetPathRoot(full) ?? "";
        var current = root;
        foreach (var part in full[root.Length..].Split(new[] { System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries))
        {
            current = System.IO.Path.Combine(current, part);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.Exists && info.LinkTarget is not null) current = info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? current;
        }
        return System.IO.Path.TrimEndingDirectorySeparator(current);
    }

    private static bool Under(string path, string dir)
    {
        var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return path.Equals(dir, cmp) || path.StartsWith(dir + System.IO.Path.DirectorySeparatorChar, cmp);
    }

    /// <summary>Le fichier d'une ligne, pour rouvrir ses cas « à décider » dans l'écran d'import de sa nature.</summary>
    public (byte[]? Bytes, string Name, string? Error, bool Stale) ReadFile(int index, string? resumeToken)
    {
        const string stale = "La source ne correspond plus au compte rendu. Relancez « Tout importer » avant de reprendre les décisions.";
        // Les anciens comptes rendus restent consultables. Leur reprise exige une nouvelle analyse.
        if (string.IsNullOrEmpty(resumeToken)) return (null, "", stale, true);

        ImportAllEntry? entry;
        string hash;
        lock (_gate)
        {
            var section = _last?.Sections.FirstOrDefault(s => s.Index == index);
            entry = _entries.ElementAtOrDefault(index);
            if (section is null || section.ResumeToken != resumeToken || section.FileHash is null ||
                entry is not { Included: true, Path.Length: > 0 } || section.Nature != entry.Nature ||
                section.Path != entry.Path || section.SourceKey != entry.SourceKey)
                return (null, "", stale, true);
            hash = section.FileHash;
        }
        var (bytes, error) = Read(entry.Nature, entry.Path);
        if (bytes != null && Hash(bytes) != hash) return (null, "", stale, true);
        return (bytes, System.IO.Path.GetFileName(entry.Path), error, false);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private (byte[]? Bytes, string? Error) Read(string nature, string path)
    {
        // Jugé aussi à la lecture : la racine a pu être posée, ou un lien changé, depuis l'enregistrement de la liste.
        if (Refused(nature, path) is { } refused) return (null, $"Fichier refusé ({refused.TrimEnd('.')}) : {path}");
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return (null, $"Fichier introuvable : {path}");
            if (info.Length > MaxFileBytes) return (null, $"Fichier trop grand ({info.Length / (1024 * 1024)} Mo ; 100 Mo au plus) : {path}");
            return (File.ReadAllBytes(path), null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return (null, $"Lecture impossible ({e.GetType().Name.Replace("Exception", "")}) : {path}");
        }
    }

    /// <summary>
    /// Lance les sources incluses, dans l'ordre. Une erreur bloquante (fichier introuvable ou refusé en entier, source
    /// injoignable) arrête la suite : ce qui a été importé avant est gardé, et le compte rendu dit où cela s'est arrêté.
    /// Renvoie null si un lancement est déjà en cours.
    /// </summary>
    public async Task<ImportAllRun?> RunAsync(string user, CancellationToken ct)
    {
        if (!await _running.WaitAsync(0, ct)) return null;
        try
        {
            var sections = new List<ImportAllSection>();
            string? stopped = null;
            foreach (var (e, i) in List().Select((e, i) => (e, i)).Where(x => x.e.Included))
            {
                var label = e.Nature == Source ? $"{NatureLabel(Source)} : {_sources.Get(e.SourceKey!)?.Label ?? e.SourceKey}" : NatureLabel(e.Nature);
                if (stopped is not null) { sections.Add(new(i, e.Nature, label, e.Path, NotRun, null, null, null, new(), 0) { SourceKey = e.SourceKey }); continue; }
                var section = await RunOne(i, e, label, user, ct) with { SourceKey = e.SourceKey };
                sections.Add(section.FileHash == null ? section : section with { ResumeToken = Guid.NewGuid().ToString("N") });
                if (section.Status == Blocked) stopped = $"{label} ({System.IO.Path.GetFileName(e.Path)}) : {section.Error}";
            }
            var run = new ImportAllRun(DateTime.UtcNow, user, sections, stopped);
            _files.Write(_lastPath, JsonSerializer.SerializeToUtf8Bytes(run, Json));
            lock (_gate) _last = run;
            return run;
        }
        finally { _running.Release(); }
    }

    private async Task<ImportAllSection> RunOne(int i, ImportAllEntry e, string label, string user, CancellationToken ct)
    {
        ImportAllSection Fail(string error) => new(i, e.Nature, label, e.Path, Blocked, error, null, null, new(), 0);
        ImportAllSection Done(ImportReport report, List<ToDecide> toDecide) =>
            // L’arbitrage se refait dans l’import individuel. Ne pas conserver candidats et jeton dans le bilan.
            Rejected(report) is { } why ? new(i, e.Nature, label, e.Path, Blocked, why,
                report.IdentityReview is null ? report : null, null, new(), 0)
                                        : new(i, e.Nature, label, e.Path, Imported, null, report, null, toDecide.Take(MaxListed).ToList(), toDecide.Count);

        byte[]? bytes = null;
        var snapshot = e.Nature == Source ? _sources.Snapshot(e.SourceKey ?? "") : null;
        if (e.Nature == Source && snapshot is null) return Fail("source externe retirée depuis : retirez-la de la liste.");
        if (snapshot is null || snapshot.Profile.Kind == SourceProfile.KindFile)
        {
            var (read, error) = Read(e.Nature, e.Path);
            if (read is null) return Fail(error!);
            bytes = read;
        }
        var name = System.IO.Path.GetFileName(e.Path);
        try
        {
            switch (e.Nature)
            {
                case Archi:
                    return Done(_ws.Import(repo => ArchimateExchange.Import(new MemoryStream(bytes!), repo, user), BackupReasons.ArchiImport), new());
                case Urba:
                    return Done(_ws.Import(repo => UrbaImporter.Import(new MemoryStream(bytes!), repo, user), BackupReasons.UrbaImport), new());
                case Catalogue:
                {
                    // Le certain s'applique ; le douteux (noms proches, plusieurs candidats) est laissé de côté et mis « à décider ».
                    var analysis = _ws.Read((repo, _) => CatalogueImporter.Analyse(new MemoryStream(bytes!), name, repo));
                    var doubtful = analysis.Items.Where(Doubtful).ToList();
                    var decisions = doubtful.ToDictionary(x => x.Code, _ => new CatalogueDecision { Action = CatalogueItem.Ignore });
                    var report = _ws.Import(repo => CatalogueImporter.Apply(new MemoryStream(bytes!), name, repo, user, decisions), CatalogueEndpoints.BackupReason);
                    // Ce n'est pas l'utilisateur qui les a écartées : le rapport ordinaire le dit aussi.
                    report.Notes = report.Notes.Select(n => doubtful.Any(d => n.StartsWith(d.Code + " ", StringComparison.Ordinal)) ? n.Replace(IgnoredByUser, LeftByImportAll) : n).ToList();
                    // Ce qui reste à décider se relit après l'import, comme l'écran du catalogue le montrera.
                    if (Rejected(report) is null)
                        doubtful = _ws.Read((repo, _) => CatalogueImporter.Analyse(new MemoryStream(bytes!), name, repo)).Items.Where(Doubtful).ToList();
                    return Done(report, doubtful.Select(x => new ToDecide(x.Code, x.Detail is null ? x.Label : $"{x.Label} ({x.Detail})", x.Reason)).ToList())
                        with { FileHash = Hash(bytes!) };
                }
                case Trajectories:
                    return Done(_ws.Import(repo => TrajectoryImporter.Import(new MemoryStream(bytes!), repo, user), BackupReasons.TrajectoryImport), new());
                case Decisions:
                    return Done(_ws.Import(repo => DecisionImporter.Import(new MemoryStream(bytes!), repo, user), BackupReasons.DecisionImport), new());
                case Drawio:
                {
                    // Garder le verrou du référentiel jusqu'à l'import pour qu'une autre écriture ne crée pas de
                    // question de version entre l'analyse et l'application. Toute question suspend le dessin entier.
                    var section = _ws.ReadCurrent((repo, _) =>
                    {
                        var analysis = DrawioImporter.Analyse(new MemoryStream(bytes!), name, repo);
                        var undecided = analysis.Versions.Select(v => new ToDecide(v.PageId, $"Page « {v.PageName} »",
                            $"Nouvelle version de « {(v.PreviousFile.Length > 0 ? v.PreviousFile : v.ViewName)} » ou dessin distinct ?")).ToList();
                        undecided.AddRange(analysis.Items.Where(Undecided).Select(x => new ToDecide(x.Key, $"{x.Label} (page « {x.Page} »)", x.Reason)));
                        undecided.AddRange(analysis.Withdrawals.Select(w => new ToDecide(w.Token, w.Label, w.Blocked ?? "Retrait à examiner dans le dessin")));
                        if (undecided.Count > 0) return new ImportAllSection(i, e.Nature, label, e.Path, Pending, null, null, null, undecided.Take(MaxListed).ToList(), undecided.Count);
                        return Done(_ws.Import(r => DrawioImporter.Apply(new MemoryStream(bytes!), name, r, user, null), BackupReasons.DrawioImport), new());
                    });
                    return section with { FileHash = Hash(bytes!) };
                }
                default:
                {
                    // Une source externe se rapproche sans rien écrire : les décisions se prennent sur sa page.
                    var run = await _service.RunAsync(snapshot!, bytes is null ? null : new MemoryStream(bytes), bytes is null ? null : name, user, ct);
                    var counts = run.Report.Counts;
                    var open = run.Report.Lines.Where(l => l.Status is "proposé" or "nouveau" or "ambigu").ToList();
                    return new(i, e.Nature, label, e.Path, Imported, null, null, counts, open.Take(MaxListed).Select(l => new ToDecide(l.ExternalId, l.Name, l.Status)).ToList(), open.Count)
                        { Truncated = run.Truncated, Notes = run.Report.Notes };
                }
            }
        }
        catch (InvalidDataException x) { return Fail(x.Message); }
        catch (SourceChangedException x) { return Fail(x.Message); }
        catch (SourceAccessException x) { return Fail(x.Message); }
    }

    /// <summary>Un fichier refusé en entier : une erreur, et rien de compté. Les anomalies ordinaires ne bloquent pas.</summary>
    public static string? Rejected(ImportReport r) =>
        r.Counts.Values.Sum(t => t.Total + t.Archived) == 0 && r.Anomalies.FirstOrDefault(a => a.Severity == "erreur") is { } a ? a.Message : null;

    /// <summary>Même règle que l'écran d'import du catalogue : création malgré des noms proches, ou lien sans candidat unique.</summary>
    public static bool Doubtful(CatalogueItem i) =>
        (i.Proposal == CatalogueItem.Create && i.Candidates.Count > 0) || (i.Proposal == CatalogueItem.Link && (i.TargetId is null || i.Candidates.Count > 1));

    /// <summary>Même règle que l'écran draw.io (EV-05 §0.4) : une forme nommée laissée en dessin, nouvelle ou modifiée, ou une ligne incomplète.</summary>
    public static bool Undecided(DrawioItem i) =>
        i.BpmnKind != null && i.Proposal == DrawioItem.Create || (i.Proposal == DrawioItem.Link && i.TargetId is null) || (i.Proposal == DrawioItem.Create && i.TypeKey is null)
        || (i.Proposal == DrawioItem.Drawing && i.Candidates.Count > 1) || (i.Change != "inchangé" && i.Kind == "objet" && i.Label.Trim().Length > 0 && i.Proposal == DrawioItem.Drawing);

    public const string IgnoredByUser = "ignoré à votre demande", LeftByImportAll = "laissé « à décider » par Tout importer";

    private static ImportAllEntry Copy(ImportAllEntry e) => new() { Nature = e.Nature, Path = e.Path, SourceKey = e.SourceKey, Included = e.Included };
}
