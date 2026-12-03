using Jellyfin.Plugin.Oidc.Login;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Jellyfin.Plugin.Oidc.Tests;

public class ExpiringStoreTests
{
    [Fact]
    public void A_value_can_be_taken_only_once()
    {
        var store = new ExpiringStore<string>(new FakeTimeProvider());
        store.Put("k", "v", TimeSpan.FromMinutes(1));

        Assert.True(store.TryTake("k", out var first));
        Assert.Equal("v", first);
        Assert.False(store.TryTake("k", out _));
    }

    [Fact]
    public void An_expired_value_is_refused()
    {
        var time = new FakeTimeProvider();
        var store = new ExpiringStore<string>(time);
        store.Put("k", "v", TimeSpan.FromSeconds(60));

        time.Advance(TimeSpan.FromSeconds(61));

        Assert.False(store.TryTake("k", out _));
    }

    [Fact]
    public void The_oldest_entries_are_evicted_beyond_capacity()
    {
        var time = new FakeTimeProvider();
        var store = new ExpiringStore<string>(time, capacity: 3);
        for (var i = 0; i < 5; i++)
        {
            store.Put($"k{i}", "v", TimeSpan.FromMinutes(1));
            time.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(3, store.Count);
        Assert.False(store.TryTake("k0", out _));
        Assert.True(store.TryTake("k4", out _));
    }

    [Fact]
    public void Keys_are_random_and_url_safe()
    {
        var a = SecureKey.New();
        var b = SecureKey.New();

        Assert.NotEqual(a, b);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", a);
    }
}
