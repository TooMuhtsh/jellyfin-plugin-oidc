using Jellyfin.Plugin.Oidc.Configuration;
using Jellyfin.Plugin.Oidc.Login;
using Xunit;

namespace Jellyfin.Plugin.Oidc.Tests;

public class AccessDecisionTests
{
    private static PluginConfiguration Config(string access, string admin) => new() { AccessGroup = access, AdminGroup = admin };

    [Fact]
    public void Member_of_the_access_group_may_sign_in_without_admin_rights()
    {
        var decision = AccessDecision.Evaluate(["Jellyfin"], Config("Jellyfin", "Jellyfin Admins"));

        Assert.True(decision.IsAllowed);
        Assert.False(decision.IsAdmin);
        Assert.True(decision.ManagesAdmin);
    }

    [Fact]
    public void User_outside_the_access_group_is_refused()
    {
        var decision = AccessDecision.Evaluate(["Famille"], Config("Jellyfin", "Jellyfin Admins"));

        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void Admin_group_alone_grants_access_and_admin()
    {
        var decision = AccessDecision.Evaluate(["Jellyfin Admins"], Config("Jellyfin", "Jellyfin Admins"));

        Assert.True(decision.IsAllowed);
        Assert.True(decision.IsAdmin);
    }

    [Fact]
    public void Group_names_are_case_sensitive()
    {
        var decision = AccessDecision.Evaluate(["jellyfin"], Config("Jellyfin", string.Empty));

        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public void No_admin_group_means_admin_rights_are_not_managed()
    {
        var decision = AccessDecision.Evaluate(["Jellyfin"], Config("Jellyfin", " "));

        Assert.False(decision.ManagesAdmin);
        Assert.False(decision.IsAdmin);
    }

    [Fact]
    public void No_access_group_lets_everyone_in()
    {
        var decision = AccessDecision.Evaluate([], Config(string.Empty, string.Empty));

        Assert.True(decision.IsAllowed);
    }
}
