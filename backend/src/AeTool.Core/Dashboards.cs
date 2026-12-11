using System.Globalization;

namespace AeTool.Core;

/// <summary>Une barre : son libellé, son nombre, et l'adresse de la liste qui compte les mêmes objets (032 §3.1).</summary>
/// <param name="Unknown">Ce qu'on ne sait pas : barre grise, jamais retirée du total (Camille).</param>
/// <param name="Anomaly">« hors support » seulement : la couleur d'anomalie, le mot et ⚠.</param>
public sealed record DashBar(string Label, int Count, string Link, bool Unknown = false, bool Anomaly = false);

/// <summary>Un graphique : « empilee » (barre unique à 100 %), « barres » (horizontales) ou « periodes » (verticales).</summary>
/// <param name="Note">Une phrase propre au graphique, sous son titre (série du référent, écart 4 de U21).</param>
public sealed record DashChart(string Kind, string Title, List<DashBar> Bars, string? Note = null);

/// <summary>Une pastille d'une carte (« Applications », « Serveurs ») : sa phrase réponse, ses graphiques, sa liste.</summary>
public sealed record DashPane(string Label, string Answer, List<DashChart> Charts, string ListLabel, string ListLink);

public sealed record DashCard(string Key, string Question, List<DashPane> Panes);

/// <summary>La page d'un point de vue : ses cartes, et la date des données (« Données au »).</summary>
public sealed record Dashboard(string Viewpoint, string Label, string? DataDate, List<DashCard> Cards);

/// <summary>
/// U21, tranche 1 (032 §3) : I1 à I4. Tout se compte sur les lignes des listes (<see cref="SpaceReader"/>), et chaque barre
/// ouvre la liste filtrée sur la même valeur : le tableau de bord et la liste ne peuvent pas donner deux nombres. La phrase
/// réponse est composée ici, pour que la fouille de l'export la voie (Colbert, §1.4).
/// </summary>
public static class Dashboards
{
    public const string Architecture = "architecture";
    public const string NotRated = "pas encore notée";
    public const string NotFilled = "non renseigné";
    public const string Other = "autre";
    public const string Departed = "déjà parti";
    /// <summary>Critique : la criticité métier la plus haute de la grille.</summary>
    public const int Critical = 4;

    /// <summary>I2 dans l'ordre de l'acronyme TIME ; « pas encore notée » à la fin.</summary>
    public static readonly string[] TimeOrder = { "Tolérer", "Maintenir", "Moderniser / Migrer", "Éliminer" };

    /// <summary>I3, du plus au moins exposé (Colbert, 11/12) ; « non accessible à distance » est la valeur réduite d'une vue (025).</summary>
    public static readonly string[] ExposureOrder =
        { AccessPoints.Internet, "accès privé publié", AccessPoints.ToPublish, AccessPoints.NotConcerned, AccessPoints.NotRemote, NotFilled };

    public static readonly string[] DeadlineOrder = { Obsolescence.OutOfSupport, Obsolescence.Within12Months, Obsolescence.Later, Obsolescence.Unknown };

    /// <summary>Les cartes de chaque point de vue (Camille §2, tranche 1 ; Colbert §4 : Direction devient Portefeuille).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Cards = new Dictionary<string, string[]>
    {
        [Viewpoints.Portfolio] = new[] { "i1", "i2", "i3" },
        [Viewpoints.Security] = new[] { "i3", "i4" },
        [Viewpoints.Operations] = new[] { "i1" },
        [Architecture] = new[] { "i4", "i1" },
    };

    public static Dashboard Build(string key, string label, Repository repo, Analyzer an, DateOnly today)
    {
        var reader = new SpaceReader(repo, an);
        var apps = reader.Applications();
        var cards = new List<DashCard>();
        foreach (var card in Cards.GetValueOrDefault(key) ?? [])
        {
            var built = card switch
            {
                "i1" => I1(repo, reader, apps, today, servers: key != Viewpoints.Portfolio),
                "i2" => I2(apps),
                "i3" => I3(repo, apps),
                "i4" => I4(repo, apps),
                _ => null,
            };
            if (built is not null) cards.Add(built);
        }
        var last = repo.ActiveObjects.Select(o => o.UpdatedAt).Where(d => d.Year >= 2000).DefaultIfEmpty().Max();
        return new Dashboard(key, label, last.Year >= 2000 ? last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null, cards);
    }

    // ---------- I1 : fins de support ----------

    private static DashCard I1(Repository repo, SpaceReader reader, List<ApplicationRow> apps, DateOnly today, bool servers)
    {
        var panes = new List<DashPane> { ApplicationsPane(repo, apps, today) };
        // La pastille « Serveurs » : seulement dans une vue qui garde l'infrastructure (dans une autre, il n'y a pas de serveur).
        if (servers && !repo.Reduced)
        {
            var rows = reader.Infrastructure().Where(r => r.EndOfSupport is not null).ToList();
            if (rows.Count > 0) panes.Add(ServersPane(rows, today));
        }
        return new DashCard("i1", "Qu'est-ce qui arrive en fin de support, et quand ?", panes);
    }

    private static DashPane ApplicationsPane(Repository repo, List<ApplicationRow> apps, DateOnly today)
    {
        const string list = "/applications?question=fin-support";
        int N(string s) => apps.Count(a => a.Deadline == s);
        var outOf = N(Obsolescence.OutOfSupport);
        var critical = apps.Count(a => a.Deadline == Obsolescence.OutOfSupport && a.Cm >= Critical);
        var soon = N(Obsolescence.Within12Months);
        var unknown = N(Obsolescence.Unknown);
        var answer = $"{Count(outOf, "application est hors support", "applications sont hors support", zero: "Aucune application n'est hors support")}"
            + (outOf > 0 ? $", dont {Count(critical, "critique", "critiques", zero: "aucune critique")}" : "")
            + $" ; {Count(soon, "de plus le sera", "de plus le seront", zero: "aucune autre ne le sera")} dans 12 mois. "
            + $"{Count(unknown, "a une échéance inconnue", "ont une échéance inconnue", zero: "Aucune n'a d'échéance inconnue")}.";
        var states = new DashChart("empilee", "État des socles", DeadlineOrder.Select(s => new DashBar(s, N(s), Param(list, "echeance", s),
            Unknown: s == Obsolescence.Unknown, Anomaly: s == Obsolescence.OutOfSupport)).ToList());
        var charts = new List<DashChart> { states, Periods("Échéances connues", list, apps.Select(a => (a.Deadline, a.DeadlineDate)).ToList(), today, "echeance", "voir l'état des socles") };
        // Seconde cause d'arrêt (032 §2 point 5) : le départ du référent, si la propriété existe ; presque tout gris, c'est voulu.
        if (repo.Metamodel.Property(Worklist.ReferentLeaving) is not null)
        {
            charts.Add(Referents(apps, today));
            // Décision de Haussman (revue de Camille d'U21) : la phrase dit aussi le référent, en mots.
            var days = apps.Select(a => Obsolescence.DateOf(a.ReferentLeaving)).ToList();
            var horizon = new DateOnly(today.Year + 2, 12, 31);
            var leaving = days.Count(d => d >= today && d <= horizon);
            var gone = days.Count(d => d < today);
            var undated = days.Count(d => d is null);
            answer += $" {Count(leaving, "référent part", "référents partent", zero: "Aucun référent ne part")} d'ici {horizon.Year}"
                + (gone > 0 ? $", {Count(gone, "est déjà parti", "sont déjà partis")}" : "")
                + $" ; {Count(undated, "application n'a pas de référent daté", "applications n'ont pas de référent daté", zero: "toutes ont un référent daté")}.";
        }
        return new DashPane("Applications", answer, charts, $"Voir les {apps.Count} applications", list);
    }

    private static DashPane ServersPane(List<InfrastructureRow> rows, DateOnly today)
    {
        const string list = "/infrastructure?question=fin-support";
        int N(string s) => rows.Count(r => r.EndOfSupport == s);
        var answer = $"{Count(N(Obsolescence.OutOfSupport), "serveur est hors support", "serveurs sont hors support", zero: "Aucun serveur n'est hors support")} ; "
            + $"{Count(N(Obsolescence.Within12Months), "de plus le sera", "de plus le seront", zero: "aucun autre ne le sera")} dans 12 mois. "
            + $"{Count(N(Obsolescence.Unknown), "n'a pas de date de fin de support", "n'ont pas de date de fin de support", zero: "Tous ont une date de fin de support")}.";
        var states = new DashChart("empilee", "État des serveurs", DeadlineOrder.Select(s => new DashBar(s, N(s), Param(list, "echeance", s),
            Unknown: s == Obsolescence.Unknown, Anomaly: s == Obsolescence.OutOfSupport)).ToList());
        return new DashPane("Serveurs", answer,
            new() { states, Periods("Échéances connues", list, rows.Select(r => (r.EndOfSupport, r.EndDate)).ToList(), today, "echeance", "voir l'état des serveurs") },
            $"Voir les {rows.Count} serveurs", list);
    }

    /// <summary>
    /// Barres par période (Colbert, 11/12) : hors support ; un trimestre par barre sur 2 ans, à partir du trimestre en cours ;
    /// une barre par année jusqu'à 5 ans ; « plus tard ». L'inconnu n'est pas une barre ici (revue de Camille : il écrasait
    /// l'échelle et contredisait le titre) : il est écrit sous le graphique, et compté dans l'état, juste au-dessus.
    /// </summary>
    private static DashChart Periods(string title, string list, List<(string? State, string? Date)> items, DateOnly today, string param, string see)
    {
        var bars = new List<DashBar>();
        var dated = items.Select(i => (i.State, Day: Obsolescence.DateOf(i.Date))).ToList();
        bars.Add(new DashBar(Obsolescence.OutOfSupport, dated.Count(i => i.State == Obsolescence.OutOfSupport), Param(list, param, Obsolescence.OutOfSupport), Anomaly: true));
        var future = dated.Where(i => i.State != Obsolescence.OutOfSupport && i.Day is not null).Select(i => i.Day!.Value).ToList();
        var start = new DateOnly(today.Year, (today.Month - 1) / 3 * 3 + 1, 1);
        var from = today;
        // Huit trimestres, puis ceux qui restent jusqu'à la fin de l'année : une barre d'année couvre toujours une année entière.
        for (var q = 0; q < 8 || start.Month != 1; q++)
        {
            var end = start.AddMonths(3).AddDays(-1);
            bars.Add(new DashBar($"T{(start.Month - 1) / 3 + 1} {start.Year}", future.Count(d => d >= from && d <= end), Range(list, from, end)));
            from = start = start.AddMonths(3);
        }
        var limit = today.AddYears(5);
        while (from <= limit)
        {
            var end = new DateOnly(from.Year, 12, 31);
            bars.Add(new DashBar(from.Year.ToString(CultureInfo.InvariantCulture), future.Count(d => d >= from && d <= end), Range(list, from, end)));
            from = new DateOnly(from.Year + 1, 1, 1);
        }
        bars.Add(new DashBar(Obsolescence.Later, future.Count(d => d >= from), Range(list, from, null)));
        var unknown = dated.Count(i => i.State != Obsolescence.OutOfSupport && i.Day is null);
        return new DashChart("periodes", title, bars, unknown > 0 ? $"et {unknown} à échéance inconnue ({see})" : null);
    }

    private static DashChart Referents(List<ApplicationRow> apps, DateOnly today)
    {
        const string list = "/applications?question=depart-referent";
        var days = apps.Select(a => Obsolescence.DateOf(a.ReferentLeaving)).ToList();
        var bars = new List<DashBar> { new(Departed, days.Count(d => d < today), list + "&referent=" + Uri.EscapeDataString(Departed), Anomaly: false) };
        for (var y = today.Year; y < today.Year + 5; y++)
        {
            var from = y == today.Year ? today : new DateOnly(y, 1, 1);
            var end = new DateOnly(y, 12, 31);
            bars.Add(new DashBar(y.ToString(CultureInfo.InvariantCulture), days.Count(d => d >= from && d <= end),
                $"{list}&referent-du={Iso(from)}&referent-au={Iso(end)}"));
        }
        var later = new DateOnly(today.Year + 5, 1, 1);
        bars.Add(new DashBar(Obsolescence.Later, days.Count(d => d >= later), $"{list}&referent-du={Iso(later)}"));
        bars.Add(new DashBar(NotFilled, days.Count(d => d is null), list + "&referent=" + Uri.EscapeDataString(NotFilled), Unknown: true));
        var known = days.Count(d => d is not null);
        var note = $"Départ connu pour {known} application{(known > 1 ? "s" : "")} sur {apps.Count} ; {apps.Count - known} sans référent daté.";
        return new DashChart("periodes", "Départ du référent", bars, note);
    }

    // ---------- I2 : TIME ----------

    private static DashCard I2(List<ApplicationRow> apps)
    {
        const string list = "/applications?question=time";
        int N(string s) => apps.Count(a => a.Time == s);
        var rated = apps.Count(a => a.Time != NotRated);
        var answer = $"{Count(rated, "application notée", "applications notées")} sur {apps.Count} : "
            + $"{N("Éliminer")} à éliminer, {N("Moderniser / Migrer")} à moderniser ou migrer. "
            + $"{Count(N(NotRated), "n'est pas encore notée", "ne sont pas encore notées", zero: "Toutes sont notées")}.";
        var bars = TimeOrder.Append(NotRated).Select(s => new DashBar(s, N(s), Param(list, "time", s), Unknown: s == NotRated)).ToList();
        return new DashCard("i2", "Où en est le portefeuille ?",
            new() { new DashPane("Applications", answer, new() { new DashChart("barres", "Position TIME", bars) }, $"Voir les {apps.Count} applications", list) });
    }

    // ---------- I3 : exposition ----------

    private static DashCard? I3(Repository repo, List<ApplicationRow> apps)
    {
        if (repo.Metamodel.Type(AccessPoints.TypeKey) is null || repo.Metamodel.Property(AccessPoints.Exposure) is null) return null;
        const string list = "/applications?question=exposition";
        int N(string s) => apps.Count(a => a.Exposure == s);
        // Dans une vue sans l'infrastructure, l'accès privé n'est connu que par sa valeur réduite (025) : pas de « à publier ».
        var order = repo.Reduced
            ? ExposureOrder.Where(s => s is not (AccessPoints.ToPublish or AccessPoints.NotConcerned)).ToArray()
            : ExposureOrder.Where(s => s != AccessPoints.NotRemote).ToArray();
        var answer = $"{Count(N(AccessPoints.Internet), "application est exposée à internet", "applications sont exposées à internet", zero: "Aucune application n'est exposée à internet")}"
            + (repo.Reduced ? $", {Count(N("accès privé publié"), "passe", "passent", zero: "aucune ne passe")} par l'accès privé. "
                : $" ; {Count(N(AccessPoints.ToPublish), "reste", "restent", zero: "aucune ne reste")} à publier par l'accès privé. ")
            + $"{Count(N(NotFilled), "n'a pas d'accès renseigné", "n'ont pas d'accès renseigné", zero: "Toutes ont un accès renseigné")}.";
        var bars = order.Select(s => new DashBar(s, N(s), Param(list, "exposition", s), Unknown: s == NotFilled)).ToList();
        return new DashCard("i3", "Comment les applications sont-elles exposées ?",
            new() { new DashPane("Applications", answer, new() { new DashChart("empilee", "Le point d'accès le plus exposé", bars) }, $"Voir les {apps.Count} applications", list) });
    }

    // ---------- I4 : annuaire ----------

    private static DashCard? I4(Repository repo, List<ApplicationRow> apps)
    {
        if (repo.Metamodel.Property(ShippedProperties.Directory) is null) return null;
        const string list = "/applications?question=annuaire";
        var users = apps.Where(a => a.Directory is { Count: > 0 }).ToList();
        var usages = users.Sum(a => a.Directory!.Count);
        var by = users.SelectMany(a => a.Directory!).GroupBy(p => p).ToDictionary(g => g.Key, g => g.Count());
        // Triées par valeur ; « autre » puis « non renseigné » toujours en dernier (Camille §2).
        var bars = by.Where(kv => kv.Key is not (Other or NotFilled)).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => new DashBar(kv.Key, kv.Value, Param(list, "annuaire", kv.Key))).ToList();
        foreach (var tail in new[] { Other, NotFilled })
            if (by.TryGetValue(tail, out var n)) bars.Add(new DashBar(tail, n, Param(list, "annuaire", tail), Unknown: tail == NotFilled));
        var answer = users.Count == 0
            ? "Aucune application n'échange avec un annuaire, ou aucun annuaire n'est marqué."
            : $"{Count(users.Count, "application", "applications")}, {Count(usages, "usage", "usages")} : une application peut en avoir plusieurs. "
              + $"{Count(by.GetValueOrDefault(NotFilled), "usage n'a pas de protocole", "usages n'ont pas de protocole", zero: "Tous les usages ont un protocole")}.";
        return new DashCard("i4", "Qui dépend de l'annuaire, et par quel protocole ?",
            new() { new DashPane("Applications", answer, new() { new DashChart("barres", "Usages par protocole", bars) }, $"Voir les {users.Count} applications", list) });
    }

    // ---------- aides ----------

    /// <summary>« 1 application est », « 3 applications sont », ou la forme du zéro.</summary>
    public static string Count(int n, string one, string many, string? zero = null) =>
        n == 0 && zero is not null ? zero : $"{n} {(n == 1 ? one : many)}";

    private static string Param(string list, string key, string value) => $"{list}&{key}={Uri.EscapeDataString(value)}";
    private static string Range(string list, DateOnly from, DateOnly? to) => $"{list}&du={Iso(from)}" + (to is { } t ? $"&au={Iso(t)}" : "");
    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
