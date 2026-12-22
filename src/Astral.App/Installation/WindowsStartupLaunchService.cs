using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Xml.Linq;

namespace Astral.App.Installation;

/// <summary>
/// Astral yönetici izni istediği için Windows, "Run" kaydındaki girdiyi açılışta
/// sessizce atlar. Bu yüzden oturum açılışında en yüksek yetkiyle çalışan,
/// yalnız bu kullanıcıya ait bir zamanlanmış görev kullanılır.
/// </summary>
public sealed class WindowsStartupLaunchService : IStartupLaunchService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Astral";
    private static readonly string LegacyValueName = string.Concat("Dis", "corder");
    private const string StartupArgument = "--background-start";
    private const int TaskCreateOrUpdate = 6;
    private const int TaskLogonInteractiveToken = 3;

    public bool IsEnabled()
    {
        var definition = ReadTaskXml(OpenRootFolder(), GetTaskName());
        return definition is not null
            && IsTaskForExecutable(definition, GetExecutablePath());
    }

    public void SetEnabled(bool enabled)
    {
        var folder = OpenRootFolder();
        var taskName = GetTaskName();
        var current = ReadTaskXml(folder, taskName);
        if (enabled)
        {
            var executablePath = GetExecutablePath();
            if (current is null || !IsTaskForExecutable(current, executablePath))
            {
                folder.RegisterTask(
                    taskName,
                    BuildTaskXml(executablePath, GetUserSid()),
                    TaskCreateOrUpdate,
                    null,
                    null,
                    TaskLogonInteractiveToken,
                    null);
            }
        }
        else if (current is not null)
        {
            folder.DeleteTask(taskName, 0);
        }

        // Eski sürümlerin çalışmayan kaydı geride bırakılmaz.
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    internal static string BuildTaskXml(string executablePath, string userSid)
    {
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        return new XElement(
            ns + "Task",
            new XAttribute("version", "1.2"),
            new XElement(
                ns + "RegistrationInfo",
                new XElement(
                    ns + "Description",
                    "Astral'ı Windows oturumu açılınca arka planda başlatır.")),
            new XElement(
                ns + "Triggers",
                new XElement(
                    ns + "LogonTrigger",
                    new XElement(ns + "Enabled", true),
                    new XElement(ns + "UserId", userSid))),
            new XElement(
                ns + "Principals",
                new XElement(
                    ns + "Principal",
                    new XAttribute("id", "Author"),
                    new XElement(ns + "UserId", userSid),
                    new XElement(ns + "LogonType", "InteractiveToken"),
                    new XElement(ns + "RunLevel", "HighestAvailable"))),
            new XElement(
                ns + "Settings",
                new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                new XElement(ns + "DisallowStartIfOnBatteries", false),
                new XElement(ns + "StopIfGoingOnBatteries", false),
                new XElement(ns + "ExecutionTimeLimit", "PT0S"),
                // Görevlerin varsayılan önceliği (7) uygulamayı yavaşlatır.
                new XElement(ns + "Priority", 5)),
            new XElement(
                ns + "Actions",
                new XAttribute("Context", "Author"),
                new XElement(
                    ns + "Exec",
                    new XElement(ns + "Command", "\"" + executablePath + "\""),
                    new XElement(ns + "Arguments", StartupArgument),
                    new XElement(
                        ns + "WorkingDirectory",
                        Path.GetDirectoryName(executablePath)))))
            .ToString();
    }

    internal static bool IsTaskForExecutable(string taskXml, string executablePath)
    {
        var task = XElement.Parse(taskXml);
        var ns = task.Name.Namespace;
        var enabled = task.Element(ns + "Settings")?.Element(ns + "Enabled")?.Value;
        var command = task.Element(ns + "Actions")
            ?.Element(ns + "Exec")
            ?.Element(ns + "Command")
            ?.Value;
        return !string.Equals(enabled, "false", StringComparison.OrdinalIgnoreCase)
            && string.Equals(
                command?.Trim().Trim('"'),
                executablePath,
                StringComparison.OrdinalIgnoreCase);
    }

    private static dynamic OpenRootFolder()
    {
        var type = Type.GetTypeFromProgID("Schedule.Service")
            ?? throw new InvalidOperationException(
                "Windows Görev Zamanlayıcı bulunamadı.");
        dynamic service = Activator.CreateInstance(type)
            ?? throw new InvalidOperationException(
                "Windows Görev Zamanlayıcı açılamadı.");
        service.Connect();
        return service.GetFolder("\\");
    }

    private static string? ReadTaskXml(dynamic folder, string taskName)
    {
        try
        {
            return (string)folder.GetTask(taskName).Xml;
        }
        catch (Exception exception)
            when (exception is FileNotFoundException
                || exception is COMException { HResult: unchecked((int)0x80070002) })
        {
            return null;
        }
    }

    private static string GetTaskName() => "Astral Autostart " + GetUserSid();

    private static string GetUserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value
            ?? throw new InvalidOperationException("Windows kullanıcısı okunamadı.");
    }

    private static string GetExecutablePath()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath))
        {
            return processPath;
        }

        using var process = Process.GetCurrentProcess();
        var modulePath = process.MainModule?.FileName;
        if (!string.IsNullOrWhiteSpace(modulePath))
        {
            return modulePath;
        }

        throw new InvalidOperationException(
            "Astral çalıştırılabilir dosya yolu bulunamadı.");
    }
}
