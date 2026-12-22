using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Astral.Core.Updates;

public static class ProtectedUpdateStaging
{
    public static string CreateVersionDirectory(
        string rootDirectory,
        string version,
        bool restrictAccess)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        if (version.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || version.Contains(Path.DirectorySeparatorChar)
            || version.Contains(Path.AltDirectorySeparatorChar))
        {
            throw new ArgumentException(
                "Güncelleme sürümü güvenli bir klasör adı değil.",
                nameof(version));
        }

        var root = Path.GetFullPath(rootDirectory);
        var sharedRoot = Path.GetDirectoryName(root)
            ?? throw new InvalidOperationException("Güncelleme kök klasörü çözümlenemedi.");
        PrepareDirectory(sharedRoot, restrictAccess);
        PrepareDirectory(root, restrictAccess);

        var versionDirectory = Path.Combine(root, version);
        PrepareDirectory(versionDirectory, restrictAccess);
        var directory = Path.Combine(
            versionDirectory,
            Guid.NewGuid().ToString("N"));
        RejectReparsePointsInExistingAncestors(directory);
        Directory.CreateDirectory(directory);
        RejectReparsePoint(directory);
        if (restrictAccess)
        {
            RestrictToAdministrators(directory);
        }
        return directory;
    }

    private static void PrepareDirectory(string directory, bool restrictAccess)
    {
        var fullPath = Path.GetFullPath(directory);
        RejectReparsePointsInExistingAncestors(fullPath);
        Directory.CreateDirectory(fullPath);
        RejectReparsePoint(fullPath);
        if (restrictAccess)
        {
            RestrictToAdministrators(fullPath);
        }
    }

    private static void RejectReparsePointsInExistingAncestors(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrWhiteSpace(root))
        {
            throw new InvalidOperationException("Güncelleme yolu çözümlenemedi.");
        }

        var current = root;
        foreach (var part in fullPath[root.Length..].Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (Directory.Exists(current))
            {
                RejectReparsePoint(current);
            }
        }
    }

    private static void RejectReparsePoint(string directory)
    {
        var info = new DirectoryInfo(directory);
        if (info.Exists
            && info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new InvalidOperationException(
                "Güncelleme staging klasörü junction veya symlink olamaz.");
        }
    }

    public static void RestrictToAdministrators(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var security = new DirectorySecurity();
        var inheritance = InheritanceFlags.ContainerInherit
            | InheritanceFlags.ObjectInherit;
        var administrators = new SecurityIdentifier(
            WellKnownSidType.BuiltinAdministratorsSid,
            domainSid: null);
        var system = new SecurityIdentifier(
            WellKnownSidType.LocalSystemSid,
            domainSid: null);

        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(
            administrators,
            FileSystemRights.FullControl,
            inheritance,
            PropagationFlags.None,
            AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            system,
            FileSystemRights.FullControl,
            inheritance,
            PropagationFlags.None,
            AccessControlType.Allow));

        var target = new DirectoryInfo(directory);
        var takeOwnership = IsElevated()
            && !IsTrustedOwner(target.GetAccessControl(AccessControlSections.Owner)
                .GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier);
        if (takeOwnership)
        {
            // Klasörü önceden başka bir hesap açtıysa sahibi olarak ACL'yi geri
            // değiştirebilir; sahiplik ve içerideki özel izinler sıfırlanır.
            security.SetOwner(administrators);
        }

        target.SetAccessControl(security);
        if (takeOwnership)
        {
            ResetChildren(target, administrators);
        }
    }

    [SupportedOSPlatform("windows")]
    internal static bool IsTrustedOwner(SecurityIdentifier? owner) =>
        owner is not null
        && (owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
            || owner.IsWellKnown(WellKnownSidType.LocalSystemSid));

    [SupportedOSPlatform("windows")]
    private static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    [SupportedOSPlatform("windows")]
    private static void ResetChildren(DirectoryInfo directory, SecurityIdentifier owner)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new InvalidOperationException(
                    "Astral veri klasöründe junction veya symlink bulunamaz.");
            }

            if (entry is DirectoryInfo child)
            {
                var childSecurity = new DirectorySecurity();
                childSecurity.SetOwner(owner);
                childSecurity.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
                child.SetAccessControl(childSecurity);
                ResetChildren(child, owner);
            }
            else if (entry is FileInfo file)
            {
                var fileSecurity = new FileSecurity();
                fileSecurity.SetOwner(owner);
                fileSecurity.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
                file.SetAccessControl(fileSecurity);
            }
        }
    }
}
