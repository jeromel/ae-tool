namespace AeTool.Core;

/// <summary>
/// Ce qui se note au sens de l'urbanisation : une application (rôle « application » du métamodèle), active. Le serveur sait
/// partir d'une notation vierge ; cette règle dit à l'écran où proposer « Noter » (régression du 03/12).
/// </summary>
public static class Notation
{
    public static bool IsScorable(Repository repo, ArchObject o) =>
        !o.Archived && repo.Metamodel.TypeKeysWith(Roles.Application).Contains(o.TypeKey);
}
