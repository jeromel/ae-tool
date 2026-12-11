using System.Globalization;

namespace AeTool.Core;

/// <summary>Une ligne d'un groupe de la page « À traiter ».</summary>
public sealed record WorkItem(string Id, string Name, string Detail, string? Date, bool Anomaly);

/// <summary>Un domaine du groupe « pas revus » : combien d'objets sur combien, et le plus ancien revu.</summary>
public sealed record DomainFreshness(string Domain, int Unreviewed, int Total, string? Oldest, List<string> Ids);

/// <summary>Un groupe de la page « À traiter » (forme de Camille, revue des cas d'usage manquants §3).</summary>
/// <param name="InTotal">Faux pour un groupe de campagne (« Jamais revues ») : affiché, mais hors du total de l'accueil.</param>
public sealed record WorkGroup(string Key, string Label, int Count, List<WorkItem> Items, string? Link, string? Note,
    List<DomainFreshness>? Domains = null, bool InTotal = true);

/// <summary>
/// Calculs de la page « À traiter » (032 §2). Un seul calcul : les tableaux de bord (U21) appellent les mêmes fonctions,
/// et deux nombres ne peuvent pas diverger. Ce qui demande le serveur (import, Archi) est ajouté par l'API.
/// </summary>
public static class Worklist
{
    /// <summary>Date de fin de support (EV-22) : le groupe n'existe que si le métamodèle porte la propriété.</summary>
    public const string EndOfSupport = Obsolescence.EndOfSupport;
    /// <summary>« Départ du référent » (032 §2 point 5) : propriété datée de l'application, livrée avec le métamodèle.</summary>
    public const string ReferentLeaving = "referent.depart";
    public const int ReviewMonths = 12;
    public const int EvidenceMonths = 12;
    public const int LeavingMonths = 6;

    public static DateOnly? DateOf(string? s) =>
        DateOnly.TryParseExact((s ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static bool IsRetired(Repository repo, ArchObject o)
    {
        var grid = repo.Metamodel.Scoring;
        // L'état de l'urbanisation d'abord, sinon le cycle de vie venu d'Archi (« Retired »).
        var state = o.Get(grid.StatePropertyKey) ?? o.Get(CatalogueModel.Lifecycle);
        return state is not null && (grid.RetiredStates.Contains(state) || grid.RetiredStates.Contains(PropertyLabels.ValueLabel(CatalogueModel.Lifecycle, state) ?? ""));
    }

    private static List<ArchObject> Apps(Repository repo)
    {
        var types = repo.Metamodel.TypeKeysWith(Roles.Application);
        return repo.ActiveObjects.Where(o => types.Contains(o.TypeKey)).OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// Applications dont l'échéance est passée (anomalie, ⚠) ou dans les 12 mois, par la même fonction qu'I1 (EV-22) :
    /// hors support d'abord, puis dans 12 mois, les plus proches en tête. Le socle en cause est nommé : la page est fermée aux vues.
    /// </summary>
    public static WorkGroup? EndsOfSupport(Repository repo, DateOnly today)
    {
        if (repo.Metamodel.Property(EndOfSupport) is null) return null;
        var items = Obsolescence.Of(repo, today)
            .Where(kv => kv.Value.State is Obsolescence.OutOfSupport or Obsolescence.Within12Months)
            .Select(kv => (app: repo.Objects[kv.Key], d: kv.Value))
            .OrderBy(x => Obsolescence.Rank(x.d.State)).ThenBy(x => x.d.Date, StringComparer.Ordinal).ThenBy(x => x.app.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new WorkItem(x.app.Id, x.app.Name,
                x.d.State + " · " + string.Join(", ", x.d.Path.Where(l => l.State == x.d.State).Select(l => l.Name)), x.d.Date, x.d.State == Obsolescence.OutOfSupport))
            .ToList();
        return new WorkGroup("fins-de-support", "Fins de support", items.Count, items, null, null);
    }

    /// <summary>Applications arrêtées encore hébergées : une technologie leur est encore reliée (anomalie).</summary>
    public static WorkGroup RetiredHosted(Repository repo)
    {
        // La seule règle d'hébergement (EV-06, reprise par EV-22) : pas de seconde lecture des voisins.
        var hosting = Obsolescence.Hosts(repo);
        var items = new List<WorkItem>();
        foreach (var app in Apps(repo).Where(a => IsRetired(repo, a)))
        {
            var hosts = (hosting.GetValueOrDefault(app.Id) ?? new()).Select(h => h.Name).Distinct().OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (hosts.Count > 0) items.Add(new WorkItem(app.Id, app.Name, "encore sur " + string.Join(", ", hosts), null, true));
        }
        return new WorkGroup("arretees-hebergees", "Arrêtées, encore hébergées", items.Count, items, null, null);
    }

    /// <summary>
    /// Applications pas revues depuis 12 mois, par domaine (U12). La référence est « Revu le », sinon la date d'entrée dans le
    /// référentiel (review-029, 0.19.1) : un jeu importé aujourd'hui n'a rien de « pas revu ».
    /// </summary>
    public static WorkGroup Unreviewed(Repository repo, DateOnly today)
    {
        var limit = today.AddMonths(-ReviewMonths).ToDateTime(TimeOnly.MinValue);
        var rows = ByDomain(repo, a => (a.ReviewedAt ?? a.EnteredAt) is { } at && at < limit);
        return new WorkGroup("pas-revus", $"Pas revues depuis {ReviewMonths} mois", rows.Sum(d => d.Unreviewed), new(), null, null, rows);
    }

    /// <summary>Applications jamais revues : une campagne possible, montrée sur la page mais hors du total de l'accueil.</summary>
    public static WorkGroup NeverReviewed(Repository repo)
    {
        var rows = ByDomain(repo, a => a.ReviewedAt is null);
        return new WorkGroup("jamais-revues", "Jamais revues", rows.Sum(d => d.Unreviewed), new(), null,
            rows.Count > 0 ? "« Revu le » se remplit par une modification à la main ou par « Marquer revu ». Ce groupe n'entre pas dans le total de l'accueil." : null,
            rows, InTotal: false);
    }

    private static List<DomainFreshness> ByDomain(Repository repo, Func<ArchObject, bool> pending)
    {
        var domains = Domains.Of(repo);
        return Apps(repo).GroupBy(a => Domains.First(domains, a.Id)).Select(g =>
        {
            var due = g.Where(pending).ToList();
            var oldest = g.Where(a => a.ReviewedAt is not null).Select(a => a.ReviewedAt!.Value).DefaultIfEmpty().Min();
            return new DomainFreshness(g.Key, due.Count, g.Count(), oldest == default ? null : Day(DateOnly.FromDateTime(oldest)), due.Select(a => a.Id).ToList());
        }).Where(d => d.Unreviewed > 0)
          .OrderBy(d => d.Domain == Domains.None).ThenBy(d => d.Domain, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Preuves de l'évaluation du portefeuille datées de plus de 12 mois.</summary>
    public static WorkGroup StaleEvidence(Repository repo, DateOnly today)
    {
        var limit = today.AddMonths(-EvidenceMonths);
        var items = new List<WorkItem>();
        foreach (var (id, a) in repo.Assessments)
        {
            if (!repo.Objects.TryGetValue(id, out var o) || o.Archived) continue;
            foreach (var e in a.Evidences.Where(e => DateOf(e.Date) is { } d && d < limit).OrderBy(e => e.Date))
                items.Add(new WorkItem(o.Id, o.Name, $"{e.Code} {e.SubCriterion}".Trim() + (e.Reference is { Length: > 0 } r ? " · " + r : ""), e.Date, false));
        }
        items = items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.Date).ToList();
        return new WorkGroup("preuves-perimees", $"Preuves de plus de {EvidenceMonths} mois", items.Count, items, null, null);
    }

    /// <summary>Applications dont le référent part : départ passé ou dans les 6 mois.</summary>
    public static WorkGroup? Leaving(Repository repo, DateOnly today)
    {
        if (repo.Metamodel.Property(ReferentLeaving) is null) return null;
        var items = Apps(repo).Select(a => (a, d: DateOf(a.Get(ReferentLeaving)))).Where(x => x.d is { } d && d <= today.AddMonths(LeavingMonths))
            .OrderBy(x => x.d).Select(x => new WorkItem(x.a.Id, x.a.Name, x.d < today ? "référent parti" : "référent sur le départ", Day(x.d!.Value), false)).ToList();
        return new WorkGroup("depart-referent", "Départ du référent", items.Count, items, null, null);
    }

    /// <summary>Les groupes calculés sur le référentiel seul, dans l'ordre de la page.</summary>
    public static List<WorkGroup> Of(Repository repo, DateOnly today) =>
        new[] { EndsOfSupport(repo, today), RetiredHosted(repo), Leaving(repo, today), Unreviewed(repo, today), StaleEvidence(repo, today), NeverReviewed(repo) }
            .OfType<WorkGroup>().ToList();
}
