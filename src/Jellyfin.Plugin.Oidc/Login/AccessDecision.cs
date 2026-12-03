// SPDX-License-Identifier: GPL-3.0-or-later

using Jellyfin.Plugin.Oidc.Configuration;

namespace Jellyfin.Plugin.Oidc.Login;

/// <summary>
/// What a user may do, derived from their groups.
/// </summary>
/// <param name="IsAllowed">The user may sign in.</param>
/// <param name="IsAdmin">The user is an administrator.</param>
/// <param name="ManagesAdmin">The plugin manages administrator rights (an admin group is set).</param>
public sealed record AccessDecision(bool IsAllowed, bool IsAdmin, bool ManagesAdmin)
{
    /// <summary>
    /// Applies the configured groups. Group names are compared exactly (case-sensitive).
    /// </summary>
    /// <param name="groups">Groups of the user.</param>
    /// <param name="config">Plugin configuration.</param>
    /// <returns>The decision.</returns>
    public static AccessDecision Evaluate(IReadOnlyCollection<string> groups, PluginConfiguration config)
    {
        var accessGroup = config.AccessGroup?.Trim() ?? string.Empty;
        var adminGroup = config.AdminGroup?.Trim() ?? string.Empty;

        var managesAdmin = adminGroup.Length > 0;
        var isAdmin = managesAdmin && groups.Contains(adminGroup, StringComparer.Ordinal);
        var isAllowed = accessGroup.Length == 0 || isAdmin || groups.Contains(accessGroup, StringComparer.Ordinal);
        return new AccessDecision(isAllowed, isAdmin, managesAdmin);
    }
}
