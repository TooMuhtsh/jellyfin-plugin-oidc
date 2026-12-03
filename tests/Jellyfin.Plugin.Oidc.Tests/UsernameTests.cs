using Jellyfin.Plugin.Oidc.Accounts;
using Jellyfin.Plugin.Oidc.Login;
using Xunit;

namespace Jellyfin.Plugin.Oidc.Tests;

public class UsernameTests
{
    [Theory]
    [InlineData("alice", "alice")]
    [InlineData("  Élodie   Martin ", "Élodie Martin")]
    [InlineData("a/b\\c<d>", "a_b_c_d_")]
    [InlineData("john.doe@example.org", "john.doe@example.org")]
    public void Normalizes_names(string input, string expected)
    {
        Assert.Equal(expected, AccountService.NormalizeUsername(input));
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("..")]
    public void Refuses_unusable_names(string input)
    {
        var ex = Assert.Throws<LoginException>(() => AccountService.NormalizeUsername(input));
        Assert.Equal(LoginError.NoAccount, ex.Error);
    }
}
