// SPDX-License-Identifier: GPL-3.0-or-later

using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Oidc.Configuration;

/// <summary>
/// Plugin settings, edited from the dashboard. One OpenID Connect provider only.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets a value indicating whether the login button and the login flow are active.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the issuer URL, for example https://auth.example.org/application/o/jellyfin/.</summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>Gets or sets the OAuth client id.</summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>Gets or sets the OAuth client secret.</summary>
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>Gets or sets the requested scopes, separated by spaces. "openid" is always added.</summary>
    public string Scopes { get; set; } = "openid profile email";

    /// <summary>Gets or sets the claim used as the Jellyfin user name of a new account.</summary>
    public string UsernameClaim { get; set; } = "preferred_username";

    /// <summary>Gets or sets the claim that holds the user's groups.</summary>
    public string GroupsClaim { get; set; } = "groups";

    /// <summary>Gets or sets the group required to sign in. Empty means every authenticated user may sign in.</summary>
    public string AccessGroup { get; set; } = "Jellyfin";

    /// <summary>Gets or sets the group that grants administrator rights. Empty means the plugin never touches them.</summary>
    public string AdminGroup { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether accounts are created on first sign-in.</summary>
    public bool AutoCreateUsers { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether an existing local account with the same name is linked on first sign-in.
    /// Never applies to an administrator account unless <see cref="LinkAdminsByName"/> is also set.
    /// </summary>
    public bool LinkExistingByName { get; set; }

    /// <summary>Gets or sets a value indicating whether an existing administrator account may be linked by name.</summary>
    public bool LinkAdminsByName { get; set; }

    /// <summary>
    /// Gets or sets the authentication providers whose accounts are linked automatically by name, administrators
    /// included, separated by commas. Meant for accounts that come from the same directory as the OpenID provider
    /// (for example the LDAP outpost of Authentik): the name is then the one the LDAP login already trusts.
    /// </summary>
    public string AutoLinkProviderIds { get; set; } = "Jellyfin.Plugin.LDAP_Auth.LdapAuthenticationProviderPlugin";

    /// <summary>Gets or sets the text of the login button.</summary>
    public string ButtonLabel { get; set; } = "Se connecter avec Authentik";

    /// <summary>
    /// Gets or sets the public address of Jellyfin, for example https://jellyfin.example.org.
    /// Empty means it is taken from the request (needs a correctly configured reverse proxy).
    /// </summary>
    public string PublicBaseUrl { get; set; } = string.Empty;
}
