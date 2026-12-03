// SPDX-License-Identifier: GPL-3.0-or-later

using Jellyfin.Plugin.Oidc.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Oidc;

/// <summary>
/// OpenID Connect sign-in for Jellyfin.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>Route prefix of every endpoint of the plugin.</summary>
    public const string RoutePrefix = "oidc";

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Application paths.</param>
    /// <param name="xmlSerializer">XML serializer.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>Gets the running instance.</summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "OIDC";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("2d8d7b0e-4f6e-4c39-9f0a-6a1b3c5d7e91");

    /// <inheritdoc />
    public override string Description => "Connexion OpenID Connect (Authentik, passkeys).";

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = Name,
            EmbeddedResourcePath = $"{GetType().Namespace}.Web.configPage.html",
        };
    }
}
