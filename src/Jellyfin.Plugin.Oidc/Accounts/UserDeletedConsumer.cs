// SPDX-License-Identifier: GPL-3.0-or-later

using Jellyfin.Data.Events.Users;
using MediaBrowser.Controller.Events;

namespace Jellyfin.Plugin.Oidc.Accounts;

/// <summary>
/// Removes the links of a deleted account.
/// </summary>
internal sealed class UserDeletedConsumer : IEventConsumer<UserDeletedEventArgs>
{
    private readonly ILinkStore _links;

    public UserDeletedConsumer(ILinkStore links)
    {
        _links = links;
    }

    public Task OnEvent(UserDeletedEventArgs eventArgs)
    {
        ArgumentNullException.ThrowIfNull(eventArgs);
        _links.RemoveUser(eventArgs.Argument.Id);
        return Task.CompletedTask;
    }
}
