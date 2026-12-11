using System.Globalization;
using System.Text;

namespace AeTool.Core;

/// <summary>Une ligne de l'inventaire des adresses, telle que l'import la comprend.</summary>
public sealed record AccessImportLine(
    int Row, string? Address, string? Application, string? ApplicationId, string? Exposure, string? PrivateAccess, string State, string? Note);

/// <summary>Compte rendu de l'import : colonnes reconnues, lignes, bilan.</summary>
public sealed record AccessImportReport(
    Dictionary<string, string> Columns, List<string> Ignored, List<AccessImportLine> Lines, int Created, int Verified, int ToDecide, bool Applied);

/// <summary>
/// Import de l'inventaire des adresses (023, chemin juste ; note de Colbert du 10/12 §1) : un classeur ou un CSV avec
/// l'adresse, l'application, interne ou internet, et l'état d'accès privé.
/// - L'application est trouvée par son nom ou un autre nom. Un nom inconnu ou ambigu reste « à décider » et ne s'importe
///   pas : on ne devine rien et on ne crée pas d'application.
/// - Une adresse déjà connue pour l'application n'est pas doublée : c'est une vérification, datée du jour de l'import.
/// - Un point créé arrive « Proposé ». Le classeur n'est pas gardé par l'outil.
/// </summary>
public static class AccessImport
{
    public const string New = "nouvelle";
    public const string Known = "déjà connue";
    public const string Undecided = "à décider";
    public const string Rejected = "refusée";

    private static readonly (string Field, string[] Names)[] Headers =
    {
        ("adresse", new[] { "url", "adresse", "hote", "host", "nom d'hote", "fqdn", "lien" }),
        ("application", new[] { "application", "appli", "app", "logiciel" }),
        ("exposition", new[] { "exposition", "interne ou internet", "internet", "interne", "acces", "exposee" }),
        ("acces-prive", new[] { "acces prive", "statut d'acces prive", "statut acces prive", "acces a distance", "publication", "statut" }),
    };

    private static string Plain(string s)
    {
        var d = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).Replace('’', '\'');
    }

    /// <summary>Colonne du fichier pour chaque champ : un nom exact d'abord, puis un nom qui le contient.</summary>
    public static Dictionary<string, string> Columns(IReadOnlyList<string> columns)
    {
        var found = new Dictionary<string, string>();
        foreach (var exact in new[] { true, false })
            foreach (var (field, names) in Headers)
            {
                if (found.ContainsKey(field)) continue;
                var c = columns.FirstOrDefault(c => !found.ContainsValue(c) && names.Any(n => exact ? Plain(c) == n : Plain(c).Contains(n)));
                if (c is not null) found[field] = c;
            }
        return found;
    }

    public static AccessImportReport Run(SourceTable table, Repository repo, string user, DateOnly today, bool apply)
    {
        var columns = Columns(table.Columns);
        var ignored = table.Columns.Where(c => !columns.ContainsValue(c)).ToList();
        if (!columns.ContainsKey("adresse") || !columns.ContainsKey("application"))
            throw new InvalidDataException("Le fichier doit avoir une colonne d'adresse (URL, adresse, hôte) et une colonne application.");

        var appTypes = repo.Metamodel.TypeKeysWith(Roles.Application);
        var apps = repo.ActiveObjects.Where(o => appTypes.Contains(o.TypeKey)).ToList();
        var byName = new Dictionary<string, List<ArchObject>>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in apps)
            foreach (var n in new[] { a.Name }.Concat(CreationPlan.Aliases(a)).Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
                (byName.TryGetValue(n, out var l) ? l : byName[n] = new()).Add(a);

        var lines = new List<AccessImportLine>();
        var seen = new HashSet<(string, string)>();
        int created = 0, verified = 0;
        var row = 1;
        foreach (var r in table.Rows)
        {
            row++;
            string? Cell(string field) => columns.TryGetValue(field, out var c) && r.TryGetValue(c, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
            var raw = Cell("adresse");
            var name = Cell("application");
            if (raw is null && name is null) continue;
            var exposure = AccessPoints.ExposureFrom(Cell("exposition"));
            var priv = exposure == AccessPoints.Internet ? null : AccessPoints.PrivateFrom(Cell("acces-prive"));
            var normal = AccessPoints.Normalize(raw);
            AccessImportLine Line(string state, string? appId, string? note) => new(row, normal ?? raw, name, appId, exposure, priv, state, note);
            if (normal is null) { lines.Add(Line(Rejected, null, raw is null ? "adresse vide" : "ce n'est ni une URL http ou https, ni un nom d'hôte")); continue; }
            if (name is null || !byName.TryGetValue(name, out var matches)) { lines.Add(Line(Undecided, null, name is null ? "application vide" : "application inconnue")); continue; }
            if (matches.Count > 1) { lines.Add(Line(Undecided, null, "nom porté par " + string.Join(" et ", matches.Select(m => m.Name)))); continue; }
            var app = matches[0];
            if (!seen.Add((app.Id, normal))) { lines.Add(Line(Rejected, app.Id, "en double dans le fichier")); continue; }
            var existing = AccessPoints.Of(repo, app.Id).FirstOrDefault(p => p.Address == normal);
            var elsewhere = existing is null ? AccessPoints.Of(repo).FirstOrDefault(p => p.Address == normal && p.ApplicationId != app.Id)?.ApplicationName : null;
            lines.Add(Line(existing is null ? New : Known, app.Id, elsewhere is null ? null : "déjà déclarée pour " + elsewhere));
            if (existing is null) created++; else verified++;
            if (!apply) continue;
            AccessPoints.Upsert(repo, app, existing?.Id, new AccessValues(normal, null, exposure, null, priv, null, today), user, Validation.Proposed, "import de l'inventaire des adresses");
        }
        return new AccessImportReport(columns, ignored, lines, created, verified, lines.Count(l => l.State == Undecided), apply);
    }
}
