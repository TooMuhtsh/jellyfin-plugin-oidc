// SPDX-License-Identifier: GPL-3.0-or-later
//
// Account creation, the unguessable password of new accounts, the policy update path and the
// checks skipped by AuthenticateDirect follow 9p4/jellyfin-plugin-sso and its forks
// K0lin/jellyfin-plugin-sso and DylanLatapie/jellyfin-plugin-sso-login (all GPL-3.0).

using System.Net;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Oidc.Configuration;
using Jellyfin.Plugin.Oidc.Login;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Cryptography;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Oidc.Accounts;

/// <summary>
/// Device that receives the Jellyfin session.
/// </summary>
/// <param name="DeviceId">Device id.</param>
/// <param name="DeviceName">Device name.</param>
/// <param name="AppName">Client name.</param>
/// <param name="AppVersion">Client version.</param>
public sealed record DeviceInfo(string DeviceId, string DeviceName, string AppName, string AppVersion);

/// <summary>
/// Finds or creates the Jellyfin account of an identity, applies its rights and opens sessions.
/// </summary>
public interface IAccountService
{
    /// <summary>Finds, links or creates the account, then applies administrator rights.</summary>
    /// <param name="identity">Identity.</param>
    /// <param name="decision">Access decision.</param>
    /// <param name="config">Configuration.</param>
    /// <param name="remoteAddress">Client address.</param>
    /// <returns>The Jellyfin user id.</returns>
    Task<Guid> PrepareAsync(ExternalIdentity identity, AccessDecision decision, PluginConfiguration config, IPAddress? remoteAddress);

    /// <summary>Opens a Jellyfin session.</summary>
    /// <param name="userId">User id.</param>
    /// <param name="device">Device.</param>
    /// <param name="remoteAddress">Client address.</param>
    /// <returns>The session.</returns>
    Task<AuthenticationResult> OpenSessionAsync(Guid userId, DeviceInfo device, IPAddress? remoteAddress);
}

/// <inheritdoc />
internal sealed partial class AccountService : IAccountService
{
    private readonly IUserManager _userManager;
    private readonly ISessionManager _sessionManager;
    private readonly INetworkManager _networkManager;
    private readonly ICryptoProvider _cryptoProvider;
    private readonly ILinkStore _links;
    private readonly TimeProvider _time;
    private readonly ILogger<AccountService> _logger;

    public AccountService(
        IUserManager userManager,
        ISessionManager sessionManager,
        INetworkManager networkManager,
        ICryptoProvider cryptoProvider,
        ILinkStore links,
        TimeProvider time,
        ILogger<AccountService> logger)
    {
        _userManager = userManager;
        _sessionManager = sessionManager;
        _networkManager = networkManager;
        _cryptoProvider = cryptoProvider;
        _links = links;
        _time = time;
        _logger = logger;
    }

    public async Task<Guid> PrepareAsync(ExternalIdentity identity, AccessDecision decision, PluginConfiguration config, IPAddress? remoteAddress)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(config);

        var user = await ResolveAsync(identity, config).ConfigureAwait(false);
        EnsureCanSignIn(user, remoteAddress);
        await ApplyAdminAsync(user, decision).ConfigureAwait(false);
        return user.Id;
    }

    public async Task<AuthenticationResult> OpenSessionAsync(Guid userId, DeviceInfo device, IPAddress? remoteAddress)
    {
        ArgumentNullException.ThrowIfNull(device);
        var user = _userManager.GetUserById(userId)
            ?? throw new LoginException(LoginError.NoAccount, $"User {userId} no longer exists.");

        // Checked again: the account may have changed during the hand-off.
        EnsureCanSignIn(user, remoteAddress);

        try
        {
            return await _sessionManager.AuthenticateDirect(new AuthenticationRequest
            {
                UserId = user.Id,
                Username = user.Username,
                App = device.AppName,
                AppVersion = device.AppVersion,
                DeviceId = device.DeviceId,
                DeviceName = device.DeviceName,
                RemoteEndPoint = remoteAddress?.ToString() ?? string.Empty,
            }).ConfigureAwait(false);
        }
        catch (SecurityException ex)
        {
            throw new LoginException(LoginError.Restricted, $"Session refused for '{user.Username}': {ex.Message}", ex);
        }
    }

    internal static string NormalizeUsername(string username)
    {
        var builder = new StringBuilder();
        foreach (var c in (username ?? string.Empty).Normalize(NormalizationForm.FormC))
        {
            builder.Append(char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'' or '.' or '_' or '@' or '+' ? c : '_');
        }

        var result = Spaces().Replace(builder.ToString(), " ").Trim();
        if (result.Length == 0 || result is "." or "..")
        {
            throw new LoginException(LoginError.NoAccount, $"User name '{username}' cannot be used as a Jellyfin user name.");
        }

        return result;
    }

    /// <summary>Gets whether accounts of an authentication provider are linked automatically by name.</summary>
    /// <param name="providerId">Authentication provider of the account.</param>
    /// <param name="config">Configuration.</param>
    /// <returns>True when listed in <see cref="PluginConfiguration.AutoLinkProviderIds"/>.</returns>
    internal static bool IsAutoLinkProvider(string? providerId, PluginConfiguration config) =>
        !string.IsNullOrWhiteSpace(providerId)
        && (config.AutoLinkProviderIds ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(providerId, StringComparer.Ordinal);

    // AuthenticateDirect skips the checks of the password login: do them here.
    private void EnsureCanSignIn(User user, IPAddress? remoteAddress)
    {
        if (user.HasPermission(PermissionKind.IsDisabled))
        {
            throw new LoginException(LoginError.AccountDisabled, $"Account '{user.Username}' is disabled.");
        }

        if (remoteAddress is not null && !user.HasPermission(PermissionKind.EnableRemoteAccess) && !_networkManager.IsInLocalNetwork(remoteAddress))
        {
            throw new LoginException(LoginError.Restricted, $"Account '{user.Username}' has no remote access and {remoteAddress} is not local.");
        }

        if (!user.IsParentalScheduleAllowed())
        {
            throw new LoginException(LoginError.Restricted, $"Account '{user.Username}' is outside its allowed schedule.");
        }
    }

    private async Task<User> ResolveAsync(ExternalIdentity identity, PluginConfiguration config)
    {
        var link = _links.Find(identity.Issuer, identity.Subject);
        if (link is not null)
        {
            var linked = _userManager.GetUserById(link.UserId);
            if (linked is not null)
            {
                return linked;
            }

            _logger.LogInformation("OIDC: the account linked to {Subject} was deleted; the link is removed.", identity.Subject);
            _links.RemoveUser(link.UserId);
        }

        var name = NormalizeUsername(identity.Username);
        var existing = _userManager.GetUserByName(name);
        if (existing is not null)
        {
            var fromTrustedDirectory = IsAutoLinkProvider(existing.AuthenticationProviderId, config);
            if (!fromTrustedDirectory)
            {
                if (!config.LinkExistingByName)
                {
                    throw new LoginException(LoginError.NoAccount, $"Account '{name}' already exists and linking by name is off.");
                }

                if (existing.HasPermission(PermissionKind.IsAdministrator) && !config.LinkAdminsByName)
                {
                    throw new LoginException(LoginError.NoAccount, $"Account '{name}' is an administrator and linking administrators by name is off.");
                }
            }

            if (_links.IsLinked(existing.Id))
            {
                throw new LoginException(LoginError.NoAccount, $"Account '{name}' is already linked to another identity.");
            }

            AddLink(existing.Id, identity);
            _logger.LogInformation(
                "OIDC: existing account {User} linked by name ({Reason}).",
                existing.Username,
                fromTrustedDirectory ? existing.AuthenticationProviderId : "linking by name allowed");
            return existing;
        }

        if (!config.AutoCreateUsers)
        {
            throw new LoginException(LoginError.NoAccount, $"No account for '{name}' and automatic creation is off.");
        }

        var user = await _userManager.CreateUserAsync(name).ConfigureAwait(false);
        try
        {
            user.AuthenticationProviderId = OidcOnlyAuthenticationProvider.ProviderId;

            // An account without a password accepts an empty one on the login form: give it one nobody knows.
            user.Password = _cryptoProvider.CreatePasswordHash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))).ToString();
            await _userManager.UpdateUserAsync(user).ConfigureAwait(false);
        }
        catch
        {
            await _userManager.DeleteUserAsync(user.Id).ConfigureAwait(false);
            throw;
        }

        AddLink(user.Id, identity);
        _logger.LogInformation("OIDC: account {User} created.", user.Username);
        return _userManager.GetUserById(user.Id) ?? user;
    }

    private async Task ApplyAdminAsync(User user, AccessDecision decision)
    {
        if (!decision.ManagesAdmin)
        {
            return;
        }

        var isAdmin = user.HasPermission(PermissionKind.IsAdministrator);
        bool target;
        if (decision.IsAdmin)
        {
            target = true;
        }
        else if (isAdmin && string.Equals(user.AuthenticationProviderId, OidcOnlyAuthenticationProvider.ProviderId, StringComparison.Ordinal))
        {
            // Only accounts created by the plugin lose their rights: an account with a local
            // password stays a working fallback administrator.
            target = false;
        }
        else
        {
            return;
        }

        if (target == isAdmin)
        {
            return;
        }

        var policy = _userManager.GetUserDto(user).Policy;

        // UpdatePolicyAsync clears and re-adds schedules: give it fresh instances.
        policy.AccessSchedules = (policy.AccessSchedules ?? [])
            .Select(s => new AccessSchedule(s.DayOfWeek, s.StartHour, s.EndHour, user.Id))
            .ToArray();

        // GetUserDto does not fill this permission on every version: keep it.
        policy.EnableLyricManagement = user.HasPermission(PermissionKind.EnableLyricManagement);
        policy.IsAdministrator = target;

        await _userManager.UpdatePolicyAsync(user.Id, policy).ConfigureAwait(false);
        _logger.LogInformation("OIDC: administrator rights of {User} set to {Admin}.", user.Username, target);
    }

    private void AddLink(Guid userId, ExternalIdentity identity) =>
        _links.Save(new AccountLink
        {
            Issuer = identity.Issuer,
            Subject = identity.Subject,
            UserId = userId,
            UsernameAtLink = identity.Username,
            LinkedAt = _time.GetUtcNow(),
        });

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
