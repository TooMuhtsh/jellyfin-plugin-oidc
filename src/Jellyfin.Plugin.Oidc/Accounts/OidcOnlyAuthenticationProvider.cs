// SPDX-License-Identifier: GPL-3.0-or-later

using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Model.Cryptography;

namespace Jellyfin.Plugin.Oidc.Accounts;

/// <summary>
/// Authentication provider of accounts created by the plugin: they cannot sign in with a password.
/// An administrator can still switch an account back to the default provider from the dashboard.
/// </summary>
public sealed class OidcOnlyAuthenticationProvider : IAuthenticationProvider
{
    private readonly ICryptoProvider _cryptoProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="OidcOnlyAuthenticationProvider"/> class.
    /// </summary>
    /// <param name="cryptoProvider">Crypto provider.</param>
    public OidcOnlyAuthenticationProvider(ICryptoProvider cryptoProvider)
    {
        _cryptoProvider = cryptoProvider;
    }

    /// <summary>Gets the id stored on the accounts.</summary>
    public static string ProviderId { get; } = typeof(OidcOnlyAuthenticationProvider).FullName!;

    /// <inheritdoc />
    public string Name => "OIDC (connexion par le fournisseur uniquement)";

    /// <inheritdoc />
    public bool IsEnabled => true;

    /// <inheritdoc />
    public Task<ProviderAuthenticationResult> Authenticate(string username, string password)
        => throw new AuthenticationException("This account signs in through OpenID Connect only.");

    /// <inheritdoc />
    public Task ChangePassword(User user, string newPassword)
    {
        ArgumentNullException.ThrowIfNull(user);
        user.Password = string.IsNullOrEmpty(newPassword) ? null : _cryptoProvider.CreatePasswordHash(newPassword).ToString();
        return Task.CompletedTask;
    }
}
