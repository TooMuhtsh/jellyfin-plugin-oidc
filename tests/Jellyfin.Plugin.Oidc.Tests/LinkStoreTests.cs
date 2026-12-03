using Jellyfin.Plugin.Oidc.Accounts;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.Oidc.Tests;

public sealed class LinkStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "oidc-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_dir, "links.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Links_survive_a_restart_and_ignore_a_trailing_slash_on_the_issuer()
    {
        var user = Guid.NewGuid();
        new LinkStore(FilePath, NullLogger<LinkStore>.Instance).Save(new AccountLink { Issuer = "https://auth/app/", Subject = "s1", UserId = user });

        var reloaded = new LinkStore(FilePath, NullLogger<LinkStore>.Instance);

        Assert.Equal(user, reloaded.Find("https://auth/app", "s1")?.UserId);
        Assert.True(reloaded.IsLinked(user));
        Assert.Null(reloaded.Find("https://auth/app/", "S1"));
    }

    [Fact]
    public void Removing_a_user_drops_its_links()
    {
        var store = new LinkStore(FilePath, NullLogger<LinkStore>.Instance);
        var user = Guid.NewGuid();
        store.Save(new AccountLink { Issuer = "i", Subject = "s1", UserId = user });
        store.Save(new AccountLink { Issuer = "i", Subject = "s2", UserId = Guid.NewGuid() });

        store.RemoveUser(user);

        Assert.Null(store.Find("i", "s1"));
        Assert.NotNull(new LinkStore(FilePath, NullLogger<LinkStore>.Instance).Find("i", "s2"));
    }

    [Fact]
    public void A_corrupt_file_stops_sign_ins_instead_of_dropping_links()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");

        var store = new LinkStore(FilePath, NullLogger<LinkStore>.Instance);

        Assert.ThrowsAny<Exception>(() => store.Find("i", "s"));
    }
}
