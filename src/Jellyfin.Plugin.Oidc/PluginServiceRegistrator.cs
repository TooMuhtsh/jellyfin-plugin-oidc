// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Http.Headers;
using Jellyfin.Data.Events.Users;
using Jellyfin.Plugin.Oidc.Accounts;
using Jellyfin.Plugin.Oidc.Configuration;
using Jellyfin.Plugin.Oidc.Login;
using Jellyfin.Plugin.Oidc.LoginPage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Oidc;

/// <summary>
/// Registers the plugin services.
/// </summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.TryAddSingleton(TimeProvider.System);
        serviceCollection.AddSingleton<Func<PluginConfiguration>>(_ => () => Plugin.Instance?.Configuration ?? new PluginConfiguration());

        var version = typeof(PluginServiceRegistrator).Assembly.GetName().Version?.ToString() ?? "0";
        serviceCollection.AddHttpClient(OidcClientFactory.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Jellyfin-Plugin-Oidc", version));
        });

        serviceCollection.AddSingleton<IOidcClientFactory, OidcClientFactory>();
        serviceCollection.AddSingleton(sp => new ExpiringStore<PendingLogin>(sp.GetRequiredService<TimeProvider>()));
        serviceCollection.AddSingleton(sp => new ExpiringStore<Handoff>(sp.GetRequiredService<TimeProvider>()));
        serviceCollection.AddSingleton<RateLimiter>();
        serviceCollection.AddSingleton<ILoginFlow, LoginFlow>();

        serviceCollection.AddSingleton<ILinkStore>(sp => new LinkStore(
            Path.Combine(Plugin.Instance?.DataFolderPath ?? throw new InvalidOperationException("The OIDC plugin is not loaded."), "links.json"),
            sp.GetRequiredService<ILogger<LinkStore>>()));
        serviceCollection.AddSingleton<IAccountService, AccountService>();
        serviceCollection.AddSingleton<IAuthenticationProvider, OidcOnlyAuthenticationProvider>();
        serviceCollection.AddScoped<IEventConsumer<UserDeletedEventArgs>, UserDeletedConsumer>();

        serviceCollection.AddSingleton<IStartupFilter, IndexHtmlInjectionStartupFilter>();
    }
}
