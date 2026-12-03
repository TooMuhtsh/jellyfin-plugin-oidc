using System.Security.Claims;
using Jellyfin.Plugin.Oidc.Login;
using Xunit;

namespace Jellyfin.Plugin.Oidc.Tests;

public class ExternalIdentityTests
{
    private const string Issuer = "https://auth.example.org/application/o/jellyfin/";

    [Fact]
    public void Reads_subject_name_and_groups_given_as_several_claims()
    {
        var identity = ExternalIdentity.FromClaims(
            [new Claim("sub", "abc"), new Claim("preferred_username", "alice"), new Claim("groups", "Jellyfin"), new Claim("groups", "Admins")],
            Issuer,
            "preferred_username",
            "groups");

        Assert.Equal("abc", identity.Subject);
        Assert.Equal("alice", identity.Username);
        Assert.Equal(["Jellyfin", "Admins"], identity.Groups);
    }

    [Fact]
    public void Reads_groups_given_as_a_json_array()
    {
        var identity = ExternalIdentity.FromClaims(
            [new Claim("sub", "abc"), new Claim("groups", "[\"Jellyfin\",\"Admins\",\"Jellyfin\"]")],
            Issuer,
            null,
            "groups");

        Assert.Equal(["Jellyfin", "Admins"], identity.Groups);
    }

    [Fact]
    public void Falls_back_to_the_subject_when_the_name_is_missing()
    {
        var identity = ExternalIdentity.FromClaims([new Claim("sub", "abc")], Issuer, "preferred_username", "groups");

        Assert.Equal("abc", identity.Username);
        Assert.Empty(identity.Groups);
    }

    [Fact]
    public void Refuses_an_answer_without_subject()
    {
        var ex = Assert.Throws<LoginException>(() =>
            ExternalIdentity.FromClaims([new Claim("preferred_username", "alice")], Issuer, null, "groups"));

        Assert.Equal(LoginError.Internal, ex.Error);
    }

    [Fact]
    public void Keeps_a_group_name_that_only_looks_like_json()
    {
        var identity = ExternalIdentity.FromClaims([new Claim("sub", "abc"), new Claim("groups", "[not json")], Issuer, null, "groups");

        Assert.Equal(["[not json"], identity.Groups);
    }
}
