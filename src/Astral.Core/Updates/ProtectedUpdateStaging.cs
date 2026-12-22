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
        CreateDirectory(directory, restrictAccess);
        return directory;
    }

    private static void PrepareDirectory(string directory, bool restrictAccess)
    {
        var fullPath = Path.GetFullPath(directory);
        RejectReparsePointsInExistingAncestors(fullPath);
        CreateDirectory(fullPath, restrictAccess);
    }

    // Korumalı klasör izinleriyle birlikte doğar; önce herkese açık oluşturulup
    // sonra kısıtlanmaz.
    private static void CreateDirectory(string directory, bool restrictAccess)
    {
        if (restrictAccess)
        {
            RestrictToAdministrators(directory);
        }
        else
        {
            Directory.CreateDirectory(directory);
        }

        RejectReparsePoint(directory);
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
            Directory.CreateDirectory(directory);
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

        var elevated = IsElevated();
        if (elevated)
        {
            // Sahip, izinleri her zaman geri değiştirebilir; bu yüzden hesap değil
            // yönetici grubu sahip olur.
            security.SetOwner(administrators);
        }

        var target = new DirectoryInfo(directory);
        if (target.Exists && elevated && !IsTrustedOwner(GetOwner(target)))
        {
            // Yükseltilmemiş bir süreç klasörü önceden açmış. İçeriğe güvenilmez:
            // yönetilen ağacın dışına alınır ve yeni klasör açılır.
            RejectReparsePoint(target.FullName);
            Directory.Move(
                target.FullName,
                Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.CommonApplicationData),
                    "Astral.untrusted-" + Guid.NewGuid().ToString("N")));
            target.Refresh();
        }

        if (!target.Exists)
        {
            security.CreateDirectory(target.FullName);
            RejectReparsePoint(target.FullName);
            if (elevated && !IsTrustedOwner(GetOwner(target)))
            {
                throw new InvalidOperationException(
                    "Astral veri klasörü güvenli biçimde oluşturulamadı.");
            }
        }

        target.SetAccessControl(security);
    }

    [SupportedOSPlatform("windows")]
    private static SecurityIdentifier? GetOwner(DirectoryInfo directory) =>
        directory.GetAccessControl(AccessControlSections.Owner)
            .GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;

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
}
