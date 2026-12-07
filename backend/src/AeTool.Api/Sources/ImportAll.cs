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
}

public sealed record ImportAllRun(DateTime At, string User, List<ImportAllSection> Sections, string? Stopped);

/// <summary>
/// Liste des sources de « Tout importer », dans import-sources.json du dossier de données (écriture atomique), et
/// lancement dans l'ordre. Le chemin est lu par l'exécutable : sur le poste du PO, un chemin local ou un partage.
/// </summary>
public sealed class ImportAll
{
    public const string Archi = "archi", Urba = "urbanisation", Catalogue = "catalogue", Drawio = "drawio", Source = "source";
    public static readonly string[] Natures = { Archi, Urba, Catalogue, Drawio, Source };
    public const int MaxEntries = 50;
    public const long MaxFileBytes = 100 * 1024 * 1024;
    /// <summary>Le compte rendu garde au plus ce nombre de lignes « à décider » par source ; le total est donné.</summary>
    public const int MaxListed = 200;
    public const string Imported = "importé", Pending = "à décider", Blocked = "bloqué", NotRun = "non lancé";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly object _gate = new();
    private readonly SemaphoreSlim _running = new(1, 1);
    private readonly string _path;
    private readonly Workspace _ws;
    private readonly SourceStore _sources;
    private readonly SourceService _service;
    private List<ImportAllEntry> _entries;

    public ImportAllRun? Last { get; private set; }

    public ImportAll(DataPaths paths, Workspace ws, SourceStore sources, SourceService service)
    {
        _path = paths.File("import-sources.json");
        _ws = ws; _sources = sources; _service = service;
        _entries = File.Exists(_path) ? JsonSerializer.Deserialize<List<ImportAllEntry>>(File.ReadAllText(_path), Json) ?? new() : new();
    }

    public static string NatureLabel(string nature) => nature switch
    {
        Archi => "Modèle Archi", Urba => "Classeur d'urbanisation", Catalogue => "Catalogue des données et des flux",
        Drawio => "Dessin draw.io", Source => "Source externe", _ => nature,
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
            if (!Natures.Contains(e.Nature)) return $"Ligne {i} : nature inconnue (Archi, urbanisation, catalogue, draw.io ou source externe).";
            SourceProfile? profile = null;
            if (e.Nature == Source && (string.IsNullOrWhiteSpace(e.SourceKey) || (profile = _sources.Get(e.SourceKey)) is null))
                return $"Ligne {i} : source externe inconnue. Créez-la d'abord sur l'écran Sources.";
            var needsPath = profile is null || profile.Kind == SourceProfile.KindFile;
            if (needsPath && PathError(path) is { } error) return $"Ligne {i} : {error}";
            clean.Add(new ImportAllEntry { Nature = e.Nature, Path = needsPath ? path : "", SourceKey = profile?.Key, Included = e.Included });
        }
        lock (_gate)
        {
            _entries = clean;
            AtomicFile.Write(_path, ownerOnly: true, content: JsonSerializer.SerializeToUtf8Bytes(_entries, Json));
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

    /// <summary>Le fichier d'une ligne, pour rouvrir ses cas « à décider » dans l'écran d'import de sa nature.</summary>
    public (byte[]? Bytes, string Name, string? Error) ReadFile(int index)
    {
        var entries = List();
        if (index < 0 || index >= entries.Count || entries[index].Path.Length == 0) return (null, "", "Ligne inconnue, ou sans fichier.");
        var path = entries[index].Path;
        var (bytes, error) = Read(path);
        return (bytes, System.IO.Path.GetFileName(path), error);
    }

    private static (byte[]? Bytes, string? Error) Read(string path)
    {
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
                sections.Add(section);
                if (section.Status == Blocked) stopped = $"{label} ({System.IO.Path.GetFileName(e.Path)}) : {section.Error}";
            }
            var run = new ImportAllRun(DateTime.UtcNow, user, sections, stopped);
            Last = run;
            return run;
        }
        finally { _running.Release(); }
    }

    private async Task<ImportAllSection> RunOne(int i, ImportAllEntry e, string label, string user, CancellationToken ct)
    {
        ImportAllSection Fail(string error) => new(i, e.Nature, label, e.Path, Blocked, error, null, null, new(), 0);
        ImportAllSection Done(ImportReport report, List<ToDecide> toDecide) =>
            Rejected(report) is { } why ? new(i, e.Nature, label, e.Path, Blocked, why, report, null, new(), 0)
                                        : new(i, e.Nature, label, e.Path, Imported, null, report, null, toDecide.Take(MaxListed).ToList(), toDecide.Count);

        byte[]? bytes = null;
        var profile = e.Nature == Source ? _sources.Get(e.SourceKey ?? "") : null;
        if (e.Nature == Source && profile is null) return Fail("source externe retirée depuis : retirez-la de la liste.");
        if (profile is null || profile.Kind == SourceProfile.KindFile)
        {
            var (read, error) = Read(e.Path);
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
                    return Done(report, doubtful.Select(x => new ToDecide(x.Code, x.Detail is null ? x.Label : $"{x.Label} ({x.Detail})", x.Reason)).ToList());
                }
                case Drawio:
                {
                    // Une forme douteuse se décide une fois (EV-05 R3) : importée en dessin, elle ne serait plus redemandée. Un
                    // dessin qui en a n'est donc pas importé ; il attend sur son écran, et la suite continue.
                    var analysis = _ws.Read((repo, _) => DrawioImporter.Analyse(new MemoryStream(bytes!), name, repo));
                    var undecided = analysis.Items.Where(Undecided).Select(x => new ToDecide(x.Key, $"{x.Label} (page « {x.Page} »)", x.Reason)).ToList();
                    if (undecided.Count > 0) return new(i, e.Nature, label, e.Path, Pending, null, null, null, undecided.Take(MaxListed).ToList(), undecided.Count);
                    return Done(_ws.Import(repo => DrawioImporter.Apply(new MemoryStream(bytes!), name, repo, user, null), BackupReasons.DrawioImport), new());
                }
                default:
                {
                    // Une source externe se rapproche sans rien écrire : les décisions se prennent sur sa page.
                    var run = await _service.RunAsync(profile!, bytes is null ? null : new MemoryStream(bytes), bytes is null ? null : name, user, ct);
                    var counts = run.Report.Counts;
                    var open = run.Report.Lines.Where(l => l.Status is "proposé" or "nouveau" or "ambigu").ToList();
                    return new(i, e.Nature, label, e.Path, Imported, null, null, counts, open.Take(MaxListed).Select(l => new ToDecide(l.ExternalId, l.Name, l.Status)).ToList(), open.Count);
                }
            }
        }
        catch (InvalidDataException x) { return Fail(x.Message); }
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
        (i.Proposal == DrawioItem.Link && i.TargetId is null) || (i.Proposal == DrawioItem.Create && i.TypeKey is null)
        || (i.Proposal == DrawioItem.Drawing && i.Candidates.Count > 1) || (i.Change != "inchangé" && i.Kind == "objet" && i.Label.Trim().Length > 0 && i.Proposal == DrawioItem.Drawing);

    public const string IgnoredByUser = "ignoré à votre demande", LeftByImportAll = "laissé « à décider » par Tout importer";

    private static ImportAllEntry Copy(ImportAllEntry e) => new() { Nature = e.Nature, Path = e.Path, SourceKey = e.SourceKey, Included = e.Included };
}
