// SPDX-License-Identifier: GPL-3.0-or-later

using System.Security.Claims;
using System.Text.Json;

namespace Jellyfin.Plugin.Oidc.Login;

/// <summary>
/// What the plugin keeps from the identity provider's answer.
/// </summary>
/// <param name="Issuer">Issuer of the identity.</param>
/// <param name="Subject">Immutable subject ("sub"): accounts are linked on it, never on the name.</param>
/// <param name="Username">Name used for a new Jellyfin account.</param>
/// <param name="Groups">Groups of the user.</param>
public sealed record ExternalIdentity(string Issuer, string Subject, string Username, IReadOnlyList<string> Groups)
{
    /// <summary>
    /// Reads the identity from the claims of the ID token and user info.
    /// </summary>
    /// <param name="claims">Claims.</param>
    /// <param name="issuer">Issuer.</param>
    /// <param name="usernameClaim">Claim holding the user name.</param>
    /// <param name="groupsClaim">Claim holding the groups.</param>
    /// <returns>The identity.</returns>
    /// <exception cref="LoginException">The subject is missing.</exception>
    public static ExternalIdentity FromClaims(IEnumerable<Claim> claims, string issuer, string? usernameClaim, string? groupsClaim)
    {
        var list = claims.ToList();
        var subject = list.FirstOrDefault(c => c.Type == "sub")?.Value;
        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new LoginException(LoginError.Internal, "The identity provider returned no \"sub\" claim.");
        }

        var nameType = string.IsNullOrWhiteSpace(usernameClaim) ? "preferred_username" : usernameClaim.Trim();
        var username = list.FirstOrDefault(c => c.Type == nameType)?.Value;
        if (string.IsNullOrWhiteSpace(username))
        {
            username = subject;
        }

        var groups = new List<string>();
        if (!string.IsNullOrWhiteSpace(groupsClaim))
        {
            var groupType = groupsClaim.Trim();
            foreach (var claim in list.Where(c => c.Type == groupType))
            {
                groups.AddRange(ReadValues(claim.Value));
            }
        }

        return new ExternalIdentity(issuer, subject, username.Trim(), groups.Distinct(StringComparer.Ordinal).ToList());
    }

    // A multi-valued claim comes either as several claims or as one JSON array.
    private static IEnumerable<string> ReadValues(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith('['))
        {
            List<string>? parsed = null;
            try
            {
                using var document = JsonDocument.Parse(trimmed);
                parsed = document.RootElement.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString()!)
                    .ToList();
            }
            catch (JsonException)
            {
                // Not JSON after all: fall through and keep the raw value.
            }

            if (parsed is not null)
            {
                return parsed.Where(v => v.Length > 0);
            }
        }

        return trimmed.Length > 0 ? [trimmed] : [];
    }
}
