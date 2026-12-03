// SPDX-License-Identifier: GPL-3.0-or-later

using Duende.IdentityModel.OidcClient;
using Jellyfin.Plugin.Oidc.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Oidc.Login;

/// <summary>
/// Creates the OIDC client for the current settings.
/// </summary>
public interface IOidcClientFactory
{
    /// <summary>Creates a client.</summary>
    /// <param name="config">Settings.</param>
    /// <param name="redirectUri">Callback address.</param>
    /// <returns>The client.</returns>
    OidcClient Create(PluginConfiguration config, string redirectUri);
}

/// <inheritdoc />
internal sealed class OidcClientFactory : IOidcClientFactory
{
    public const string HttpClientName = "Jellyfin.Plugin.Oidc";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILoggerFactory _loggerFactory;

    public OidcClientFactory(IHttpClientFactory httpClientFactory, ILoggerFactory loggerFactory)
    {
        _httpClientFactory = httpClientFactory;
        _loggerFactory = loggerFactory;
    }

    internal static string BuildScope(string? scopes) =>
        string.Join(' ', (scopes ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Prepend("openid")
            .Distinct(StringComparer.Ordinal));

    public OidcClient Create(PluginConfiguration config, string redirectUri)
    {
        ArgumentNullException.ThrowIfNull(config);
        var options = new OidcClientOptions
        {
            Authority = config.Issuer.Trim(),
            ClientId = config.ClientId.Trim(),
            ClientSecret = string.IsNullOrWhiteSpace(config.ClientSecret) ? null : config.ClientSecret.Trim(),
            RedirectUri = redirectUri,
            Scope = BuildScope(config.Scopes),
            LoadProfile = true,
            LoggerFactory = _loggerFactory,
            HttpClientFactory = _ => _httpClientFactory.CreateClient(HttpClientName),
        };

        // Strict defaults: HTTPS, issuer name and endpoints checked against the discovery document.
        options.Policy.Discovery.RequireHttps = true;
        options.Policy.Discovery.ValidateIssuerName = true;
        options.Policy.Discovery.ValidateEndpoints = true;

        // Authentik serves one issuer per application (/application/o/<slug>/) but shared endpoints
        // (/application/o/token/...): allow the endpoints of the issuer's host, nothing else.
        options.Policy.Discovery.AdditionalEndpointBaseAddresses.Add(new Uri(config.Issuer.Trim()).GetLeftPart(UriPartial.Authority));
        return new OidcClient(options);
    }
}
