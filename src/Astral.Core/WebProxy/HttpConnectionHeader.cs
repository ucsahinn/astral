using System.Text;

namespace Astral.Core.WebProxy;

public static class HttpConnectionHeader
{
    /// <summary>
    /// Proxy yalnız ilk isteğin hostunu denetler. Bağlantının başka bir host için
    /// yeniden kullanılmaması amacıyla sunucudan yanıttan sonra kapatması istenir.
    /// Upgrade (WebSocket) istekleri değiştirilmez.
    /// </summary>
    public static byte[] ForceClose(byte[] headerBytes)
    {
        ArgumentNullException.ThrowIfNull(headerBytes);
        var lines = Encoding.Latin1.GetString(headerBytes)
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0 || lines.Any(line => HasName(line, "Upgrade")))
        {
            return headerBytes;
        }

        var kept = lines.Where(line => !HasName(line, "Connection")
            && !HasName(line, "Proxy-Connection")
            && !HasName(line, "Keep-Alive"));
        return Encoding.Latin1.GetBytes(
            string.Join("\r\n", kept) + "\r\nConnection: close\r\n\r\n");
    }

    private static bool HasName(string line, string name) =>
        line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase);
}
