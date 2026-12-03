// SPDX-License-Identifier: GPL-3.0-or-later
//
// The login is bound to the browser that started it (cookie) and the Jellyfin session is handed
// over through a single-use code bound to the same cookie, as in DylanLatapie/jellyfin-plugin-sso-login
// (GPL-3.0). The OIDC client setup follows 9p4/jellyfin-plugin-sso (GPL-3.0).

using System.Net;
using Duende.IdentityModel.OidcClient;
using Jellyfin.Plugin.Oidc.Accounts;
using Jellyfin.Plugin.Oidc.Configuration;
using MediaBrowser.Controller.Authentication;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Oidc.Login;

/// <summary>Pending login, between the redirect to the provider and its answer.</summary>
/// <param name="Authorize">State, nonce and PKCE verifier.</param>
/// <param name="BrowserBinding">Hash of the browser cookie.</param>
/// <param name="Issuer">Issuer when the login started.</param>
/// <param name="ClientId">Client id when the login started.</param>
public sealed record PendingLogin(AuthorizeState Authorize, string BrowserBinding, string Issuer, string ClientId);

/// <summary>Successful login waiting for the browser to collect its session.</summary>
/// <param name="UserId">Jellyfin user id.</param>
/// <param name="BrowserBinding">Hash of the browser cookie.</param>
public sealed record Handoff(Guid UserId, string BrowserBinding);

/// <summary>
/// The three steps of a sign-in: start, provider answer, session hand-off.
/// </summary>
public interface ILoginFlow
{
    /// <summary>Prepares the redirect to the provider.</summary>
    /// <param name="redirectUri">Callback address.</param>
    /// <param name="browserBinding">Hash of the browser cookie.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Address of the provider's login page.</returns>
    Task<string> StartAsync(string redirectUri, string browserBinding, CancellationToken cancellationToken);

    /// <summary>Validates the provider's answer and prepares the account.</summary>
    /// <param name="queryString">Query string of the callback.</param>
    /// <param name="browserBinding">Hash of the browser cookie, or null.</param>
    /// <param name="remoteAddress">Client address.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Single-use hand-off code.</returns>
    Task<string> CompleteAsync(string queryString, string? browserBinding, IPAddress? remoteAddress, CancellationToken cancellationToken);

    /// <summary>Exchanges a hand-off code for a Jellyfin session.</summary>
    /// <param name="code">Hand-off code.</param>
    /// <param name="browserBinding">Hash of the browser cookie, or null.</param>
    /// <param name="device">Device.</param>
    /// <param name="remoteAddress">Client address.</param>
    /// <returns>The session.</returns>
    Task<AuthenticationResult> RedeemAsync(string code, string? browserBinding, DeviceInfo device, IPAddress? remoteAddress);
}

/// <inheritdoc />
internal sealed class LoginFlow : ILoginFlow
{
    /// <summary>Time allowed at the provider (passkey, second factor).</summary>
    internal static readonly TimeSpan LoginLifetime = TimeSpan.FromMinutes(10);

    /// <summary>Time allowed to collect the session after the provider's answer.</summary>
    internal static readonly TimeSpan HandoffLifetime = TimeSpan.FromSeconds(60);

    private readonly Func<PluginConfiguration> _config;
    private readonly IOidcClientFactory _clients;
    private readonly ExpiringStore<PendingLogin> _pending;
    private readonly ExpiringStore<Handoff> _handoffs;
    private readonly IAccountService _accounts;
    private readonly ILogger<LoginFlow> _logger;

    public LoginFlow(
        Func<PluginConfiguration> config,
        IOidcClientFactory clients,
        ExpiringStore<PendingLogin> pending,
        ExpiringStore<Handoff> handoffs,
        IAccountService accounts,
        ILogger<LoginFlow> logger)
    {
        _config = config;
        _clients = clients;
        _pending = pending;
        _handoffs = handoffs;
        _accounts = accounts;
        _logger = logger;
    }

    public async Task<string> StartAsync(string redirectUri, string browserBinding, CancellationToken cancellationToken)
    {
        var config = UsableConfig();
        var client = _clients.Create(config, redirectUri);

        AuthorizeState state;
        try
        {
            state = await client.PrepareLoginAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            throw new LoginException(LoginError.Unreachable, $"Cannot prepare the login: {ex.Message}", ex);
        }

        if (state.IsError)
        {
            throw new LoginException(LoginError.Unreachable, $"Cannot prepare the login: {state.Error} {state.ErrorDescription}");
        }

        _pending.Put(state.State, new PendingLogin(state, browserBinding, config.Issuer.Trim(), config.ClientId.Trim()), LoginLifetime);
        return state.StartUrl;
    }

    public async Task<string> CompleteAsync(string queryString, string? browserBinding, IPAddress? remoteAddress, CancellationToken cancellationToken)
    {
        var query = QueryHelpers.ParseQuery(queryString);
        var stateKey = query.TryGetValue("state", out var stateValue) ? stateValue.ToString() : null;

        // Taken, not read: a state can be used only once.
        if (!_pending.TryTake(stateKey, out var pending))
        {
            throw new LoginException(LoginError.InvalidState, "Unknown, expired or already used state.");
        }

        if (browserBinding is null || !string.Equals(pending!.BrowserBinding, browserBinding, StringComparison.Ordinal))
        {
            throw new LoginException(LoginError.InvalidState, "The browser that finished the login is not the one that started it.");
        }

        if (query.TryGetValue("error", out var error))
        {
            var description = query.TryGetValue("error_description", out var d) ? d.ToString() : string.Empty;
            throw new LoginException(LoginError.Denied, $"The provider returned '{error}': {description}");
        }

        var config = UsableConfig();
        if (!string.Equals(config.Issuer.Trim(), pending.Issuer, StringComparison.Ordinal)
            || !string.Equals(config.ClientId.Trim(), pending.ClientId, StringComparison.Ordinal))
        {
            throw new LoginException(LoginError.InvalidState, "The provider settings changed during the login.");
        }

        var client = _clients.Create(config, pending.Authorize.RedirectUri);
        LoginResult result;
        try
        {
            result = await client.ProcessResponseAsync(queryString, pending.Authorize, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new LoginException(LoginError.Unreachable, $"Token request failed: {ex.Message}", ex);
        }

        if (result.IsError)
        {
            throw new LoginException(LoginError.Denied, $"Invalid answer from the provider: {result.Error} {result.ErrorDescription}");
        }

        var issuer = client.Options.ProviderInformation?.IssuerName ?? config.Issuer.Trim();
        var identity = ExternalIdentity.FromClaims(result.User.Claims, issuer, config.UsernameClaim, config.GroupsClaim);
        var decision = AccessDecision.Evaluate(identity.Groups, config);
        if (!decision.IsAllowed)
        {
            throw new LoginException(LoginError.NotInGroup, $"'{identity.Username}' is not in the group '{config.AccessGroup}' ({identity.Groups.Count} group(s) received).");
        }

        var userId = await _accounts.PrepareAsync(identity, decision, config, remoteAddress).ConfigureAwait(false);
        var code = SecureKey.New();
        _handoffs.Put(code, new Handoff(userId, pending.BrowserBinding), HandoffLifetime);
        _logger.LogInformation("OIDC: '{User}' authenticated, waiting for the browser.", identity.Username);
        return code;
    }

    public Task<AuthenticationResult> RedeemAsync(string code, string? browserBinding, DeviceInfo device, IPAddress? remoteAddress)
    {
        if (!_handoffs.TryTake(code, out var handoff))
        {
            throw new LoginException(LoginError.InvalidState, "Unknown, expired or already used hand-off code.");
        }

        if (browserBinding is null || !string.Equals(handoff!.BrowserBinding, browserBinding, StringComparison.Ordinal))
        {
            throw new LoginException(LoginError.InvalidState, "Hand-off code presented by another browser.");
        }

        return _accounts.OpenSessionAsync(handoff.UserId, device, remoteAddress);
    }

    private PluginConfiguration UsableConfig()
    {
        var config = _config();
        if (!config.Enabled
            || string.IsNullOrWhiteSpace(config.Issuer)
            || string.IsNullOrWhiteSpace(config.ClientId))
        {
            throw new LoginException(LoginError.Disabled, "The plugin is disabled or not configured.");
        }

        return config;
    }
}
