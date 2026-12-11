using System.Globalization;

namespace AeTool.Core;

/// <summary>Un socle d'une application, au « tout » seulement : le chemin de l'échéance (025, B1).</summary>
public sealed record SocleLine(string Id, string Name, string Type, string? Date, string State);

/// <summary>Échéance complète d'une application : état, date, et le chemin par ses socles. Jamais stockée.</summary>
public sealed record Deadline(string State, string? Date, List<SocleLine> Path);

/// <summary>
/// Valeur réduite (025 §2 et §3) : ce qu'une vue sans l'infrastructure sait de l'échéance. Deux champs, pas un de plus :
/// ni nom, ni version, ni identifiant, ni nombre de socles, ni source. La date est vide si l'échéance est inconnue.
/// </summary>
public sealed record ReducedDeadline(string State, string? Date);

/// <summary>
/// EV-22, obsolescence des socles. Un socle est un logiciel système, un nœud ou un équipement dont la règle d'hébergement
/// (<see cref="HostedApplications"/>, la seule) dit qu'il porte l'application. L'échéance se calcule, ne se stocke pas :
/// le pire état connu gagne ; sans socle, ou avec un socle sans date et rien de pire, elle est inconnue, jamais saine (B5).
/// </summary>
public static class Obsolescence
{
    public const string EndOfSupport = "fin-support";
    public const string EndOfSupportSource = "fin-support.source";
    /// <summary>Clés de la valeur réduite, posées par la lecture projetée seulement (comme « accès à distance »).</summary>
    public const string ReducedState = "echeance-socles", ReducedDate = "echeance-socles.date";

    public const string OutOfSupport = "hors support", Within12Months = "dans 12 mois", Later = "plus tard", Unknown = "échéance inconnue";
    public const int SoonMonths = 12;

    /// <summary>Concepts ArchiMate des socles (Colbert, 11/12 : les équipements en sont, sinon le risque industriel se tait).</summary>
    public static readonly IReadOnlySet<string> SocleConcepts = new HashSet<string> { "SystemSoftware", "Node", "Device" };

    /// <summary>Du pire au meilleur ; l'inconnu passe avant « plus tard » : une échéance n'est saine que si tout est daté.</summary>
    private static readonly string[] Order = { OutOfSupport, Within12Months, Unknown, Later };
    public static int Rank(string state) => Array.IndexOf(Order, state) is var i and >= 0 ? i : Order.Length;

    public static HashSet<string> SocleTypes(Metamodel m)
    {
        var keys = m.Transcoding.Elements.Where(r => SocleConcepts.Contains(r.ArchimateType)).Select(r => r.TypeKey).ToHashSet();
        foreach (var k in new[] { "noeud", "equipement", "logiciel-systeme" }) if (m.Type(k) is not null) keys.Add(k);
        return keys;
    }

    /// <summary>Les types de nœuds et d'équipements : la pastille « Serveurs » (I1) et la fin de support propre d'un serveur.</summary>
    public static HashSet<string> ServerTypes(Metamodel m)
    {
        var keys = m.Transcoding.Elements.Where(r => r.ArchimateType is "Node" or "Device").Select(r => r.TypeKey).ToHashSet();
        foreach (var k in new[] { "noeud", "equipement" }) if (m.Type(k) is not null) keys.Add(k);
        return keys;
    }

    public static DateOnly? DateOf(string? s) =>
        DateOnly.TryParseExact((s ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>État d'une date de fin de support à la date du jour ; inconnu sans date.</summary>
    public static string StateOf(DateOnly? end, DateOnly today) =>
        end is not { } d ? Unknown : d < today ? OutOfSupport : d <= today.AddMonths(SoonMonths) ? Within12Months : Later;

    /// <summary>Socles de chaque application active : les éléments de type socle dont <see cref="HostedApplications.Of"/> la contient.</summary>
    public static Dictionary<string, List<ArchObject>> Socles(Repository repo, HostedApplications? hosting = null) =>
        Hosts(repo, hosting, SocleTypes(repo.Metamodel));

    /// <summary>
    /// Ce qui héberge chaque application active, par la seule règle d'hébergement ; <paramref name="types"/> restreint aux socles,
    /// null garde tout élément d'hébergement (« arrêtées, encore hébergées » d'« À traiter »).
    /// </summary>
    public static Dictionary<string, List<ArchObject>> Hosts(Repository repo, HostedApplications? hosting = null, HashSet<string>? types = null)
    {
        hosting ??= new HostedApplications(repo);
        var result = new Dictionary<string, List<ArchObject>>();
        foreach (var socle in repo.ActiveObjects.Where(o => (types is null || types.Contains(o.TypeKey)) && hosting.IsHost(o.Id)))
            foreach (var app in hosting.Of(socle.Id))
                (result.TryGetValue(app, out var l) ? l : result[app] = new()).Add(socle);
        return result;
    }

    /// <summary>Échéance de chaque application active, avec son chemin.</summary>
    public static Dictionary<string, Deadline> Of(Repository repo, DateOnly today)
    {
        var socles = Socles(repo);
        var apps = repo.Metamodel.TypeKeysWith(Roles.Application);
        return repo.ActiveObjects.Where(o => apps.Contains(o.TypeKey)).ToDictionary(o => o.Id, o => For(repo, socles.GetValueOrDefault(o.Id) ?? new(), today));
    }

    public static Deadline For(Repository repo, List<ArchObject> socles, DateOnly today)
    {
        var path = socles.Select(s => (s, d: DateOf(s.Get(EndOfSupport))))
            .Select(x => new SocleLine(x.s.Id, x.s.Name, repo.Metamodel.Type(x.s.TypeKey)?.Label ?? x.s.TypeKey, x.d is { } d ? Day(d) : null, StateOf(x.d, today)))
            .OrderBy(l => Rank(l.State)).ThenBy(l => l.Date ?? "9999").ThenBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (path.Count == 0) return new Deadline(Unknown, null, path);
        var worst = path.Min(l => Rank(l.State));
        var state = Order[worst];
        // La date : la plus proche des socles qui portent le pire état ; vide si l'échéance est inconnue (025).
        var date = state == Unknown ? null : path.Where(l => Rank(l.State) == worst && l.Date is not null).Select(l => l.Date).Min(StringComparer.Ordinal);
        return new Deadline(state, date, path);
    }

    /// <summary>
    /// La valeur réduite que la projection a posée, dans une vue sans l'infrastructure seulement ; null au « tout » ou dans une
    /// vue qui garde l'infrastructure, où l'échéance se calcule. Décidé par la vue, jamais par la présence de la propriété.
    /// </summary>
    public static ReducedDeadline? ReducedOf(Repository repo, ArchObject o) =>
        repo.Reduced && o.Get(ReducedState) is { } state ? new ReducedDeadline(state, o.Get(ReducedDate)) : null;

    public static ReducedDeadline Reduce(Deadline d) => new(d.State, d.State == Unknown ? null : d.Date);

    /// <summary>Fin de support propre d'un serveur (nœud ou équipement), pour la pastille « Serveurs » d'I1.</summary>
    public static Dictionary<string, string> Servers(Repository repo, DateOnly today)
    {
        var types = ServerTypes(repo.Metamodel);
        return repo.ActiveObjects.Where(o => types.Contains(o.TypeKey)).ToDictionary(o => o.Id, o => StateOf(DateOf(o.Get(EndOfSupport)), today));
    }
}
