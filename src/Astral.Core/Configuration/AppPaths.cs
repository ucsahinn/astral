using Astral.Core.Updates;

namespace Astral.Core.Configuration;

public sealed class AppPaths
{
    public const string ProductDataDirectoryName = "Astral";
    public static string LegacyProductDataDirectoryName => string.Concat("Dis", "corder");

    public AppPaths(string? localAppData = null, string? commonAppData = null)
    {
        var root = localAppData ?? Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);
        var sharedRoot = commonAppData
            ?? localAppData
            ?? Environment.GetFolderPath(
            Environment.SpecialFolder.CommonApplicationData);

        if (string.IsNullOrWhiteSpace(root)
            || string.IsNullOrWhiteSpace(sharedRoot))
        {
            throw new InvalidOperationException("Yerel uygulama veri klasörü kullanılamıyor.");
        }

        DataDirectory = Path.Combine(root, ProductDataDirectoryName);
        SharedDataDirectory = Path.Combine(sharedRoot, ProductDataDirectoryName);
        LegacyDataDirectory = Path.Combine(root, LegacyProductDataDirectoryName);
        LegacySharedDataDirectory = Path.Combine(
            sharedRoot,
            LegacyProductDataDirectoryName);
        UpdateStagingDirectory = Path.Combine(SharedDataDirectory, "updates");
        WireSockInstallerStagingDirectory = Path.Combine(
            SharedDataDirectory,
            "installers");
        ProtectUpdateStaging = localAppData is null;
        ProtectSharedData = localAppData is null && commonAppData is null;
        ToolsDirectory = Path.Combine(SharedDataDirectory, "tools");
        InstallerDirectory = Path.Combine(SharedDataDirectory, "installers");
        ProfileDirectory = Path.Combine(SharedDataDirectory, "profiles");
        WebProxyDirectory = Path.Combine(DataDirectory, "web-proxy");
        LogDirectory = Path.Combine(DataDirectory, "logs");
        DiagnosticBundleDirectory = Path.Combine(DataDirectory, "diagnostic-bundles");
        SettingsFile = Path.Combine(DataDirectory, "settings.json");
        WireSockInstallMarker = Path.Combine(DataDirectory, "wiresock-installed-by-astral.marker");
        LegacyWireSockInstallMarker = Path.Combine(
            LegacyDataDirectory,
            "wiresock-installed-by-" + LegacyProductDataDirectoryName.ToLowerInvariant() + ".marker");
        WireSockProcessMarker = Path.Combine(DataDirectory, "wiresock-process.json");
        WgcfExecutable = Path.Combine(ToolsDirectory, "wgcf.exe");
        WgcfAccount = Path.Combine(ProfileDirectory, "wgcf-account.toml");
        WgcfBaseProfile = Path.Combine(ProfileDirectory, "wgcf-profile.conf");
        // WireSock has shown version-sensitive behavior around profile file names.
        // Keep the runtime config filename on the known-compatible legacy value
        // while the public product surface and ownership checks remain Astral-scoped.
        ScopedProfile = Path.Combine(ProfileDirectory, "discord.conf");
        LegacyDiscordProfile = ScopedProfile;
        DiscordProfile = ScopedProfile;
        WebProxyPacFile = Path.Combine(WebProxyDirectory, "astral-scoped.pac");
        WebProxyStateFile = Path.Combine(WebProxyDirectory, "proxy-state.json");
        TunnelLog = Path.Combine(LogDirectory, "tunnel.log");
        ErrorLog = Path.Combine(LogDirectory, "errors.log");
        EventLog = Path.Combine(LogDirectory, "events.jsonl");
        HealthReport = Path.Combine(LogDirectory, "health.json");
        DiagnosticSummary = Path.Combine(LogDirectory, "diagnostics.md");
    }

    public string DataDirectory { get; }

    public string SharedDataDirectory { get; }

    public string LegacyDataDirectory { get; }

    public string LegacySharedDataDirectory { get; }

    public string UpdateStagingDirectory { get; }

    public string WireSockInstallerStagingDirectory { get; }

    public bool ProtectUpdateStaging { get; }

    public bool ProtectSharedData { get; }

    public string ToolsDirectory { get; }

    public string InstallerDirectory { get; }

    public string ProfileDirectory { get; }

    public string WebProxyDirectory { get; }

    public string LogDirectory { get; }

    public string DiagnosticBundleDirectory { get; }

    public string SettingsFile { get; }

    public string WireSockInstallMarker { get; }

    public string LegacyWireSockInstallMarker { get; }

    public string WireSockProcessMarker { get; }

    public string WgcfExecutable { get; }

    public string WgcfAccount { get; }

    public string WgcfBaseProfile { get; }

    public string ScopedProfile { get; }

    public string LegacyDiscordProfile { get; }

    public string DiscordProfile { get; }

    public string WebProxyPacFile { get; }

    public string WebProxyStateFile { get; }

    public string TunnelLog { get; }

    public string ErrorLog { get; }

    public string EventLog { get; }

    public string HealthReport { get; }

    public string DiagnosticSummary { get; }

    public void EnsureDirectories()
    {
        PrepareDirectory(DataDirectory, restrictAccess: false);
        PrepareDirectory(LogDirectory, restrictAccess: false);
        PrepareDirectory(DiagnosticBundleDirectory, restrictAccess: false);
        PrepareDirectory(SharedDataDirectory, ProtectSharedData);
        PrepareDirectory(ToolsDirectory, ProtectSharedData);
        PrepareDirectory(InstallerDirectory, ProtectSharedData);
        PrepareDirectory(ProfileDirectory, ProtectSharedData);
        PrepareDirectory(WebProxyDirectory, restrictAccess: false);
        PrepareDirectory(WireSockInstallerStagingDirectory, ProtectSharedData);
    }

    private static void PrepareDirectory(string directory, bool restrictAccess)
    {
        var fullPath = Path.GetFullPath(directory);
        RejectReparsePointsInExistingAncestors(fullPath);
        if (restrictAccess)
        {
            ProtectedUpdateStaging.RestrictToAdministrators(fullPath);
        }
        else
        {
            Directory.CreateDirectory(fullPath);
        }

        RejectReparsePoint(fullPath);
    }

    private static void RejectReparsePointsInExistingAncestors(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrWhiteSpace(root))
        {
            throw new InvalidOperationException(
                "Astral veri yolu çözümlenemedi.");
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
                "Astral veri klasörü junction veya symlink olamaz.");
        }
    }
}
