using System.Collections.Concurrent;
using System.Net;

namespace Astral.Core.WebProxy;

/// <summary>Proxy'nin DoH yanıtları için küçük, süreli önbellek.</summary>
public sealed class ExpiringAddressCache(TimeProvider? timeProvider = null)
{
    public static readonly TimeSpan MinimumTimeToLive = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MaximumTimeToLive = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan FailureTimeToLive = TimeSpan.FromSeconds(3);
    private const int MaximumEntries = 1024;

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (IReadOnlyList<IPAddress> Addresses, DateTimeOffset Expires)>
        _entries = new(StringComparer.OrdinalIgnoreCase);

    public bool TryGet(string host, out IReadOnlyList<IPAddress> addresses)
    {
        if (_entries.TryGetValue(host, out var entry)
            && entry.Expires > _timeProvider.GetUtcNow())
        {
            addresses = entry.Addresses;
            return true;
        }

        addresses = [];
        return false;
    }

    public void Remove(string host) => _entries.TryRemove(host, out _);

    /// <summary>Boş yanıt da kısa süre saklanır; her bağlantı engelli DoH'u beklemez.</summary>
    public void Set(string host, IReadOnlyList<IPAddress> addresses, TimeSpan timeToLive)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        if (_entries.Count >= MaximumEntries)
        {
            _entries.Clear();
        }

        var lifetime = addresses.Count == 0
            ? FailureTimeToLive
            : TimeSpan.FromTicks(Math.Clamp(
                timeToLive.Ticks,
                MinimumTimeToLive.Ticks,
                MaximumTimeToLive.Ticks));
        _entries[host] = (addresses, _timeProvider.GetUtcNow() + lifetime);
    }
}
