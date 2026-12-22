using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Astral.Core.WebProxy;

/// <summary>
/// PAC dosyasının yerel proxy üzerinden HTTP ile sunulması. Chrome, Edge ve
/// WinHTTP file:// PAC adreslerini yok sayar; o durumda seçili siteler sessizce
/// tünel dışından çıkar.
/// </summary>
public static class PacEndpoint
{
    public const string Path = "/proxy.pac";

    /// <summary>İçerik değişince adres de değişir; tarayıcı eski PAC'i önbellekten kullanmaz.</summary>
    public static string CreateUrl(int port, string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(script)))[..12];
        return $"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}{Path}?v={hash}";
    }

    public static bool IsPacUrl(string? url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttp
            && uri.Host == "127.0.0.1"
            && uri.AbsolutePath == Path
            && uri.Query.StartsWith("?v=", StringComparison.Ordinal);
    }

    public static bool IsPacRequest(string method, string requestTarget)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(requestTarget);
        return method.Equals("GET", StringComparison.Ordinal)
            && (requestTarget.Equals(Path, StringComparison.Ordinal)
                || requestTarget.StartsWith(Path + "?", StringComparison.Ordinal));
    }

    /// <summary>
    /// Yalnız doğrudan loopback isteklerini yanıtlar. DNS rebinding ve web
    /// sayfalarının seçili hedefleri okuması Host ve Sec-Fetch-Site ile engellenir.
    /// </summary>
    public static byte[] CreateResponse(
        IEnumerable<string> headerLines,
        int port,
        string script)
    {
        ArgumentNullException.ThrowIfNull(headerLines);
        ArgumentNullException.ThrowIfNull(script);
        var hosts = new List<string>();
        var fromWebPage = false;
        foreach (var line in headerLines)
        {
            var separator = line.IndexOf(':');
            if (separator <= 0)
            {
                continue;
            }

            var name = line[..separator];
            var value = line[(separator + 1)..].Trim();
            if (name.Equals("Host", StringComparison.OrdinalIgnoreCase))
            {
                hosts.Add(value);
            }
            else if (name.Equals("Origin", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Referer", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Sec-Fetch-Site", StringComparison.OrdinalIgnoreCase)
                    && !value.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                fromWebPage = true;
            }
        }

        var expectedHost = "127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
        if (fromWebPage || hosts.Count != 1 || hosts[0] != expectedHost)
        {
            return Encoding.ASCII.GetBytes(
                "HTTP/1.1 403 Forbidden\r\nConnection: close\r\nContent-Length: 0\r\n\r\n");
        }

        var body = Encoding.UTF8.GetBytes(script);
        var head = Encoding.ASCII.GetBytes(
            "HTTP/1.1 200 OK\r\n" +
            "Content-Type: application/x-ns-proxy-autoconfig\r\n" +
            $"Content-Length: {body.Length.ToString(CultureInfo.InvariantCulture)}\r\n" +
            "Cache-Control: no-store\r\n" +
            "X-Content-Type-Options: nosniff\r\n" +
            "Cross-Origin-Resource-Policy: same-origin\r\n" +
            "Connection: close\r\n\r\n");
        return [.. head, .. body];
    }
}
