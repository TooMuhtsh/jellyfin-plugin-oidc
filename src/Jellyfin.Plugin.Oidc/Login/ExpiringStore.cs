// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;

namespace Jellyfin.Plugin.Oidc.Login;

/// <summary>
/// Thread-safe store of short-lived, single-use entries (login flows, hand-off codes).
/// </summary>
/// <typeparam name="T">Type of the stored value.</typeparam>
public class ExpiringStore<T>
    where T : class
{
    private readonly ConcurrentDictionary<string, (T Value, DateTimeOffset Expires)> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _time;
    private readonly int _capacity;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpiringStore{T}"/> class.
    /// </summary>
    /// <param name="time">Clock.</param>
    /// <param name="capacity">Maximum number of live entries; the oldest are evicted beyond it.</param>
    public ExpiringStore(TimeProvider time, int capacity = 1000)
    {
        _time = time;
        _capacity = capacity;
    }

    /// <summary>Gets the number of entries, expired ones included.</summary>
    public int Count => _entries.Count;

    /// <summary>Stores a value.</summary>
    /// <param name="key">Key.</param>
    /// <param name="value">Value.</param>
    /// <param name="lifetime">Time to live.</param>
    public void Put(string key, T value, TimeSpan lifetime)
    {
        Purge();
        _entries[key] = (value, _time.GetUtcNow() + lifetime);
    }

    /// <summary>Removes and returns a value. A value can be taken only once.</summary>
    /// <param name="key">Key.</param>
    /// <param name="value">The value when found and not expired.</param>
    /// <returns>True when a live value was found.</returns>
    public bool TryTake(string? key, out T? value)
    {
        value = null;
        if (string.IsNullOrEmpty(key) || !_entries.TryRemove(key, out var entry))
        {
            return false;
        }

        if (entry.Expires <= _time.GetUtcNow())
        {
            return false;
        }

        value = entry.Value;
        return true;
    }

    private void Purge()
    {
        var now = _time.GetUtcNow();
        foreach (var pair in _entries)
        {
            if (pair.Value.Expires <= now)
            {
                _entries.TryRemove(pair.Key, out _);
            }
        }

        var excess = _entries.Count - _capacity + 1;
        if (excess > 0)
        {
            foreach (var pair in _entries.OrderBy(p => p.Value.Expires).Take(excess))
            {
                _entries.TryRemove(pair.Key, out _);
            }
        }
    }
}

/// <summary>
/// Random keys for URLs and cookies.
/// </summary>
public static class SecureKey
{
    /// <summary>Creates a random key suitable for a URL.</summary>
    /// <returns>A 256-bit random key, base64url.</returns>
    public static string New() =>
        Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
