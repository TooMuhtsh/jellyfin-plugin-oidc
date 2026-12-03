using System.Net;
using Duende.IdentityModel.OidcClient;
using Jellyfin.Plugin.Oidc.Accounts;
using Jellyfin.Plugin.Oidc.Configuration;
using Jellyfin.Plugin.Oidc.Login;
using MediaBrowser.Controller.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Jellyfin.Plugin.Oidc.Tests;

public class LoginFlowTests
{
    private static readonly DeviceInfo Device = new("dev", "Firefox", "Jellyfin Web", "12");

    private readonly FakeTimeProvider _time = new();
    private readonly ExpiringStore<PendingLogin> _pending;
    private readonly ExpiringStore<Handoff> _handoffs;
    private readonly FakeAccounts _accounts = new();
    private readonly PluginConfiguration _config = new() { Enabled = true, Issuer = "https://auth.example.org/application/o/jellyfin/", ClientId = "jf" };

    public LoginFlowTests()
    {
        _pending = new ExpiringStore<PendingLogin>(_time);
        _handoffs = new ExpiringStore<Handoff>(_time);
    }

    private LoginFlow Flow() => new(() => _config, new NoNetwork(), _pending, _handoffs, _accounts, NullLogger<LoginFlow>.Instance);

    private void Pending(string state, string binding) =>
        _pending.Put(state, new PendingLogin(new AuthorizeState { State = state }, binding, _config.Issuer, _config.ClientId), LoginFlow.LoginLifetime);

    [Fact]
    public async Task Callback_from_another_browser_is_refused_and_burns_the_state()
    {
        Pending("st", "browser-a");

        var ex = await Assert.ThrowsAsync<LoginException>(() => Flow().CompleteAsync("?state=st&code=x", "browser-b", null, default));
        Assert.Equal(LoginError.InvalidState, ex.Error);

        // The real browser cannot reuse it either: one attempt per state.
        ex = await Assert.ThrowsAsync<LoginException>(() => Flow().CompleteAsync("?state=st&code=x", "browser-a", null, default));
        Assert.Equal(LoginError.InvalidState, ex.Error);
    }

    [Fact]
    public async Task Callback_without_cookie_is_refused()
    {
        Pending("st", "browser-a");

        var ex = await Assert.ThrowsAsync<LoginException>(() => Flow().CompleteAsync("?state=st&code=x", null, null, default));
        Assert.Equal(LoginError.InvalidState, ex.Error);
    }

    [Fact]
    public async Task Expired_login_is_refused()
    {
        Pending("st", "browser-a");
        _time.Advance(LoginFlow.LoginLifetime + TimeSpan.FromSeconds(1));

        var ex = await Assert.ThrowsAsync<LoginException>(() => Flow().CompleteAsync("?state=st&code=x", "browser-a", null, default));
        Assert.Equal(LoginError.InvalidState, ex.Error);
    }

    [Fact]
    public async Task Provider_refusal_is_reported_as_denied()
    {
        Pending("st", "browser-a");

        var ex = await Assert.ThrowsAsync<LoginException>(() => Flow().CompleteAsync("?state=st&error=access_denied", "browser-a", null, default));
        Assert.Equal(LoginError.Denied, ex.Error);
    }

    [Fact]
    public async Task Settings_changed_during_the_login_are_refused()
    {
        Pending("st", "browser-a");
        _config.ClientId = "other";

        var ex = await Assert.ThrowsAsync<LoginException>(() => Flow().CompleteAsync("?state=st&code=x", "browser-a", null, default));
        Assert.Equal(LoginError.InvalidState, ex.Error);
    }

    [Fact]
    public async Task Disabled_plugin_refuses_to_start()
    {
        _config.Enabled = false;

        var ex = await Assert.ThrowsAsync<LoginException>(() => Flow().StartAsync("https://jf/oidc/callback", "b", default));
        Assert.Equal(LoginError.Disabled, ex.Error);
    }

    [Fact]
    public async Task Handoff_code_works_once_and_only_in_the_same_browser()
    {
        var user = Guid.NewGuid();
        _handoffs.Put("code", new Handoff(user, "browser-a"), LoginFlow.HandoffLifetime);

        await Flow().RedeemAsync("code", "browser-a", Device, null);
        Assert.Equal(user, _accounts.OpenedFor);

        var ex = await Assert.ThrowsAsync<LoginException>(() => Flow().RedeemAsync("code", "browser-a", Device, null));
        Assert.Equal(LoginError.InvalidState, ex.Error);
    }

    [Fact]
    public async Task Handoff_code_from_another_browser_is_refused()
    {
        _handoffs.Put("code", new Handoff(Guid.NewGuid(), "browser-a"), LoginFlow.HandoffLifetime);

        var ex = await Assert.ThrowsAsync<LoginException>(() => Flow().RedeemAsync("code", "browser-b", Device, null));
        Assert.Equal(LoginError.InvalidState, ex.Error);
        Assert.Null(_accounts.OpenedFor);
    }

    [Fact]
    public async Task Handoff_code_expires_after_a_minute()
    {
        _handoffs.Put("code", new Handoff(Guid.NewGuid(), "browser-a"), LoginFlow.HandoffLifetime);
        _time.Advance(LoginFlow.HandoffLifetime + TimeSpan.FromSeconds(1));

        var ex = await Assert.ThrowsAsync<LoginException>(() => Flow().RedeemAsync("code", "browser-a", Device, null));
        Assert.Equal(LoginError.InvalidState, ex.Error);
    }

    private sealed class NoNetwork : IOidcClientFactory
    {
        public OidcClient Create(PluginConfiguration config, string redirectUri) =>
            throw new InvalidOperationException("No network in tests.");
    }

    private sealed class FakeAccounts : IAccountService
    {
        public Guid? OpenedFor { get; private set; }

        public Task<Guid> PrepareAsync(ExternalIdentity identity, AccessDecision decision, PluginConfiguration config, IPAddress? remoteAddress) =>
            Task.FromResult(Guid.NewGuid());

        public Task<AuthenticationResult> OpenSessionAsync(Guid userId, DeviceInfo device, IPAddress? remoteAddress)
        {
            OpenedFor = userId;
            return Task.FromResult(new AuthenticationResult());
        }
    }
}
