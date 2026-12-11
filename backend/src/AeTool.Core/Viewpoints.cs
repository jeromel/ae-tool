namespace AeTool.Core;

/// <summary>
/// Ce qu'une vue retire du référentiel (029 §6, point 3) : l'infrastructure ou non, les types gardés (null : tous), les
/// objets du périmètre (null : tous) et des propriétés en plus de la 024.
/// </summary>
/// <param name="RemoveUnclassified">027 §1.4 : une propriété libre (inconnue de l'outil) jamais classée « visible » est retirée.</param>
public sealed record ViewFilter(bool IncludeInfrastructure, IReadOnlySet<string>? Types, IReadOnlySet<string>? Perimeter,
    IReadOnlySet<string> RemovedProperties, bool RemoveUnclassified = false, bool ForFile = false)
{
    /// <summary>Le périmètre « métier » des comptes (012) : sans l'infrastructure ni les propriétés marquées (024).</summary>
    public static readonly ViewFilter Business = new(false, null, null, new HashSet<string>());
}

/// <summary>
/// Un point de vue (029 §3 et §6, ISO 42010) : pour qui, quels types, quelles propriétés, quelles pages. Il ne cite aucun
/// objet. Au lot 3, les cinq de base sont livrés tout faits et ne se modifient pas dans l'application.
/// </summary>
/// <param name="Types">Types fixes gardés (027 §2), traduits à la lecture ; null : tous. Aucun des cinq de base ne restreint
/// les types au lot 3 : la traduction viendra avec le premier point de vue qui en aura besoin.</param>
/// <param name="Pages">Routes de l'interface montrées dans le menu, dans l'ordre ; la première est la page d'accueil.</param>
public sealed record Viewpoint(string Key, string Label, string For, string Questions, bool IncludeInfrastructure,
    IReadOnlySet<string>? Types, IReadOnlySet<string> RemovedProperties, IReadOnlyList<string> Pages)
{
    /// <summary>Un export de ce point de vue montre l'infrastructure : chaque page porte « diffusion restreinte » (029 §6, point 6).</summary>
    public bool Restricted => IncludeInfrastructure;

    /// <summary>Hors infrastructure, la règle stricte de la 027 §1.4 s'applique : rien d'incertain ne sort.</summary>
    public ViewFilter Filter(IReadOnlySet<string>? perimeter) => new(IncludeInfrastructure, Types, perimeter, RemovedProperties, RemoveUnclassified: !IncludeInfrastructure);
}

public static class Viewpoints
{
    public const string Business = "metier";
    public const string Security = "securite";
    public const string Operations = "exploitation";
    public const string Portfolio = "portefeuille";
    public const string Project = "projet";

    private static readonly IReadOnlySet<string> None = new HashSet<string>();

    /// <summary>Les cinq points de vue de base (accord du PO, 07/12), dans l'ordre du formulaire.</summary>
    public static readonly IReadOnlyList<Viewpoint> Base = new[]
    {
        new Viewpoint(Business, "Métier", "directions métier",
            "Chaînes, processus en couloirs, données et leur maître, applications vues du métier, sans infrastructure.",
            false, null, None, new[] { "chaines", "capacites", "applications", "flux", "donnees", "vues", "impact" }),
        new Viewpoint(Security, "Sécurité", "RSSI",
            "Adresses d'accès, exposition, accès privé, DICT.",
            true, null, None, new[] { "tableaux", "applications", "flux", "infrastructure", "donnees-personnelles", "vues", "impact" }),
        new Viewpoint(Operations, "Exploitation", "production, infrastructure",
            "Serveurs, socles, fins de support, échéances.",
            true, null, None, new[] { "tableaux", "infrastructure", "applications", "flux", "vues", "impact" }),
        new Viewpoint(Portfolio, "Portefeuille", "direction, DSI",
            "Notations, TIME, cartographie.",
            false, null, None, new[] { "tableaux", "portefeuille", "capacites", "applications", "matrices" }),
        new Viewpoint(Project, "Projet", "un chef de projet",
            "Sa trajectoire, ce qui change à chaque jalon.",
            true, null, None, new[] { "projets", "applications", "vues" }),
    };

    public static Viewpoint? Find(string? key) => Base.FirstOrDefault(v => v.Key == key);
}
