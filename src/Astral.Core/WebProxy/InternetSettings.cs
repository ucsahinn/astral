using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Astral.Core.WebProxy;

/// <summary>Kullanıcının Windows otomatik proxy (PAC) ayarına erişim.</summary>
public interface IInternetSettings
{
    string? GetAutoConfigUrl();

    /// <summary>Boş değer ayarı tamamen kaldırır.</summary>
    void SetAutoConfigUrl(string? url);
}

/// <summary>
/// Ayarı süreç içinden yazar. Eskiden her okuma ve yazma için powershell.exe
/// başlatılıyordu; yavaş makinelerde 20 saniyelik sınırı aşıp bağlantıyı düşürüyordu.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsInternetSettings : IInternetSettings
{
    private const string KeyPath =
        @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const string ValueName = "AutoConfigURL";
    private const int InternetOptionRefresh = 37;
    private const int InternetOptionSettingsChanged = 39;

    public string? GetAutoConfigUrl()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        return key?.GetValue(ValueName) as string;
    }

    public void SetAutoConfigUrl(string? url)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true))
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            else
            {
                key.SetValue(ValueName, url, RegistryValueKind.String);
            }
        }

        _ = InternetSetOption(IntPtr.Zero, InternetOptionSettingsChanged, IntPtr.Zero, 0);
        _ = InternetSetOption(IntPtr.Zero, InternetOptionRefresh, IntPtr.Zero, 0);

        // Yayın her pencereyi sırayla bekler; yanıt vermeyen pencereler bağlantıyı
        // geciktirmesin diye arka planda gönderilir.
        _ = Task.Run(static () => SendMessageTimeout(
            new IntPtr(0xffff),
            0x001A,
            UIntPtr.Zero,
            KeyPath,
            0x0002,
            200,
            out _));
    }

    [DllImport("wininet.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InternetSetOption(
        IntPtr internet,
        int option,
        IntPtr buffer,
        int bufferLength);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr window,
        uint message,
        UIntPtr wParam,
        string lParam,
        uint flags,
        uint timeout,
        out UIntPtr result);
}
