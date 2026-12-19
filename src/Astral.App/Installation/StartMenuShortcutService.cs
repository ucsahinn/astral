using System.Diagnostics;
using System.IO;

namespace Astral.App.Installation;

/// <summary>
/// Portable ZIP paketi Başlat menüsüne kayıt olmadığı için Windows aramasında
/// görünmez. Uygulama açıldığında kullanıcının Başlat menüsünde "Astral VPN"
/// kısayolunu oluşturur; mevcut kısayol yalnızca hedefi yoksa veya daha eski
/// bir sürümü gösteriyorsa bu exe'ye yönlendirilir.
/// </summary>
public static class StartMenuShortcutService
{
    public const string DisableEnvironmentVariable = "ASTRAL_DISABLE_START_MENU_SHORTCUT";
    private const string ShortcutFileName = "Astral VPN.lnk";

    public static string ShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        ShortcutFileName);

    public static string EnsureShortcut(string executablePath)
    {
        if (string.Equals(
                Environment.GetEnvironmentVariable(DisableEnvironmentVariable),
                "1",
                StringComparison.Ordinal))
        {
            return "disabled-env";
        }

        if (!OperatingSystem.IsWindows() || !File.Exists(executablePath))
        {
            return "skipped";
        }

        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
        {
            return "no-shell";
        }

        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            var path = ShortcutPath;
            // Yükseltilmiş süreç kullanıcıya ait bir klasöre yazıyor: bağlantı
            // (junction/symlink) izlenirse korumalı bir dosyanın üzerine yazılabilir.
            if (HasReparsePointInPath(path))
            {
                return "refused-reparse-point";
            }

            var exists = File.Exists(path);
            dynamic shortcut = shell.CreateShortcut(path);
            if (exists && !ShouldRepoint((string?)shortcut.TargetPath, executablePath))
            {
                return "kept";
            }

            shortcut.TargetPath = executablePath;
            shortcut.WorkingDirectory = Path.GetDirectoryName(executablePath);
            shortcut.IconLocation = executablePath + ",0";
            shortcut.Description = "Astral VPN";
            shortcut.Save();
            return exists ? "updated" : "created";
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    internal static bool ShouldRepoint(string? currentTarget, string executablePath)
    {
        if (string.IsNullOrWhiteSpace(currentTarget) || !File.Exists(currentTarget))
        {
            return true;
        }

        if (string.Equals(
                Path.GetFullPath(currentTarget),
                Path.GetFullPath(executablePath),
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return TryGetVersion(currentTarget) is { } current
            && TryGetVersion(executablePath) is { } candidate
            && candidate > current;
    }

    internal static bool HasReparsePointInPath(string path)
    {
        var current = new FileInfo(path) as FileSystemInfo;
        while (current is not null)
        {
            if (current.Exists
                && current.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return true;
            }

            current = current switch
            {
                FileInfo file => file.Directory,
                DirectoryInfo directory => directory.Parent,
                _ => null
            };
        }

        return false;
    }

    private static Version? TryGetVersion(string path)
    {
        var text = FileVersionInfo.GetVersionInfo(path).FileVersion;
        return Version.TryParse(text, out var version) ? version : null;
    }
}
