using AeTool.Core;

namespace AeTool.Api.Endpoints;

/// <summary>
/// Actions de la fiche d'un objet selon son type (inventaire des liens de Camille du 28/11, F4 ; règle de sens de
/// Haussman, `note-revue-bugs-navigation-liens-haussman` §2, §5). Une action absente plutôt qu'un lien vers un écran vide.
/// </summary>
internal static class Actions
{
    /// <summary>« Voir le parcours » pour une donnée, « Voir ses données » pour une application ; null pour le reste.</summary>
    public static string? LineageLabel(Repository repo, string id)
    {
        var reader = new LineageReader(repo);
        if (!reader.Supports(id)) return null;
        return reader.KindOf(id) switch { "donnee" => "Voir le parcours", "application" => "Voir ses données", _ => null };
    }

    /// <summary>L'impact n'a pas de sens pour un acteur, un rôle ou un événement : rien ne repose sur eux dans le référentiel.</summary>
    public static bool ImpactUseful(Repository repo, string id)
    {
        if (!repo.Objects.TryGetValue(id, out var o)) return false;
        var m = repo.Metamodel;
        if (m.TypeKeysWith(Roles.Who).Contains(o.TypeKey)) return false;
        return m.ConceptOf(o.TypeKey) is not { } c || !c.EndsWith("Event");
    }

    /// <summary>
    /// La chaîne à ouvrir depuis la fiche d'une chaîne de valeur, d'une de ses étapes, ou d'une capacité qui la sert (dans
    /// une étape ou toute la chaîne) ; null sinon.
    /// </summary>
    public static string? ChainOf(Repository repo, string id)
    {
        var g = new StepGrid(repo);
        return g.Chains.FirstOrDefault(c => c.Id == id || c.Columns.Any(col => col.Id == id && col.Kind == "etape"))?.Id
            ?? g.Chains.FirstOrDefault(c => (c.Whole is null ? c.Columns : c.Columns.Append(c.Whole))
                .Any(col => col.Id == id || col.Capabilities.Any(k => k.Id == id)))?.Id;
    }

    /// <summary>« Voir sur les chaînes » : pour une application, un serveur ou un projet qui touche au moins une étape.</summary>
    public static bool OnChains(Repository repo, string id)
    {
        var g = new StepGrid(repo);
        return g.ImpactLayer(id) is not null && (g.Touched(id).Count > 0 || g.TouchedOffChain(id).Count > 0);
    }
}
