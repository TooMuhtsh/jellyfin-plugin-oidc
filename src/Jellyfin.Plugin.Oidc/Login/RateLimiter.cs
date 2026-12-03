// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;
using System.Net;

namespace Jellyfin.Plugin.Oidc.Login;

/// <summary>
/// Fixed window limit of the anonymous endpoints, per client address.
/// </summary>
public class RateLimiter
{
    /// <summary>Requests allowed per minute and per address.</summary>
    public const int Limit = 30;

    private readonly ConcurrentDictionary<string, (long Window, int Count)> _counters = new(StringComparer.Ordinal);
    private readonly TimeProvider _time;

    /// <summary>
    /// Initializes a new instance of the <see cref="RateLimiter"/> class.
    /// </summary>
    /// <param name="time">Clock.</param>
    public RateLimiter(TimeProvider time)
    {
        _time = time;
    }

    /// <summary>Counts a request.</summary>
    /// <param name="address">Client address.</param>
    /// <returns>False when the limit is reached.</returns>
    public bool TryAcquire(IPAddress? address)
    {
        var window = _time.GetUtcNow().ToUnixTimeSeconds() / 60;
        var key = address?.ToString() ?? "unknown";
        if (_counters.Count > 10_000)
        {
            foreach (var pair in _counters.Where(p => p.Value.Window != window))
            {
                _counters.TryRemove(pair.Key, out _);
            }
        }

        var entry = _counters.AddOrUpdate(
            key,
            _ => (window, 1),
            (_, current) => current.Window == window ? (window, current.Count + 1) : (window, 1));
        return entry.Count <= Limit;
    }
}
