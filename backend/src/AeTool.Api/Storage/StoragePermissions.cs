using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace AeTool.Api.Storage;

/// <summary>Contrôle conservateur du pilote sur poste individuel. Ne modifie jamais les droits.</summary>
internal static class StoragePermissions
{
    private const UnixFileMode Shared = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    internal static void CheckTree(DirectoryInfo folder, string role)
    {
        try
        {
            RequirePrivate(folder, role);
            PrivateFiles.RejectLinks(folder, role);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            throw new StorageRefusedException($"Stockage protégé · contrôle du dossier impossible ({role}). Faire vérifier les droits.");
        }
    }

    internal static void RequirePrivate(FileSystemInfo item, string role)
    {
        if (!OperatingSystem.IsWindows())
        {
            // Le parent privé empêche l’accès aux fichiers internes sous Unix.
            if (item is DirectoryInfo && (File.GetUnixFileMode(item.FullName) & Shared) != 0)
                throw new StorageRefusedException($"Stockage protégé · réserver le dossier au compte d’exécution ({role}, chmod 700).");
            return;
        }
        try
        {
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new StorageRefusedException($"Stockage protégé · lien ou jonction interdit ({role}).");
            using var identity = WindowsIdentity.GetCurrent();
            var parts = AccessControlSections.Owner | AccessControlSections.Access;
            FileSystemSecurity access = item is DirectoryInfo directory
                ? directory.GetAccessControl(parts)
                : ((FileInfo)item).GetAccessControl(parts);
            if (identity.User is { } user && IsPrivate(access, user)) return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
                                      or NotSupportedException or ArgumentException)
        {
            throw new StorageRefusedException($"Stockage protégé · droits Windows invérifiables ({role}). Faire vérifier le stockage par l’exploitation.");
        }
        throw new StorageRefusedException($"Stockage protégé · accès trop larges ({role}). Réserver le stockage au compte d’exécution, au système et aux administrateurs locaux.");
    }

    [SupportedOSPlatform("windows")]
    private static bool IsPrivate(FileSystemSecurity access, SecurityIdentifier user)
    {
        bool Trusted(SecurityIdentifier sid) => sid.Equals(user) || sid.IsWellKnown(WellKnownSidType.LocalSystemSid)
            || sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid);
        var descriptor = new RawSecurityDescriptor(access.GetSecurityDescriptorBinaryForm(), 0);
        // Une DACL absente ou nulle laisse l'accès à tous. Ne pas ignorer les entrées inhabituelles.
        if (descriptor.Owner is not { } owner || !Trusted(owner) || descriptor.DiscretionaryAcl is not { Count: > 0 } acl)
            return false;
        foreach (GenericAce entry in acl)
        {
            if (entry is not CommonAce rule || rule.IsCallback) return false;
            if (rule.AceQualifier == AceQualifier.AccessDenied) continue;
            if (rule.AceQualifier != AceQualifier.AccessAllowed) return false;
            // CREATOR OWNER et OWNER RIGHTS ne désignent pas un tiers sur un objet au propriétaire vérifié.
            var sid = rule.SecurityIdentifier;
            if (!Trusted(sid) && sid.Value is not ("S-1-3-0" or "S-1-3-4")) return false;
        }
        return true;
    }
}
