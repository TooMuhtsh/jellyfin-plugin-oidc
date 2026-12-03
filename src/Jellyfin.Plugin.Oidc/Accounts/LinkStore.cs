// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Oidc.Accounts;

/// <summary>
/// Link between an identity of the provider and a Jellyfin account.
/// </summary>
public sealed class AccountLink
{
    /// <summary>Gets or sets the issuer.</summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>Gets or sets the subject ("sub").</summary>
    public string Subject { get; set; } = string.Empty;

    /// <summary>Gets or sets the Jellyfin user id.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets the provider user name at the time of linking (information only).</summary>
    public string UsernameAtLink { get; set; } = string.Empty;

    /// <summary>Gets or sets when the link was created.</summary>
    public DateTimeOffset LinkedAt { get; set; }
}

/// <summary>
/// Account links, kept in their own JSON file so that saving the settings page never overwrites them.
/// </summary>
public interface ILinkStore
{
    /// <summary>Finds the link of an identity.</summary>
    /// <param name="issuer">Issuer.</param>
    /// <param name="subject">Subject.</param>
    /// <returns>The link, or null.</returns>
    AccountLink? Find(string issuer, string subject);

    /// <summary>Gets whether a Jellyfin account already has a link.</summary>
    /// <param name="userId">Jellyfin user id.</param>
    /// <returns>True when linked.</returns>
    bool IsLinked(Guid userId);

    /// <summary>Adds or replaces the link of an identity.</summary>
    /// <param name="link">Link.</param>
    void Save(AccountLink link);

    /// <summary>Removes every link of a Jellyfin account.</summary>
    /// <param name="userId">Jellyfin user id.</param>
    void RemoveUser(Guid userId);
}

/// <inheritdoc />
internal sealed class LinkStore : ILinkStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly object _lock = new();
    private readonly string _path;
    private readonly ILogger<LinkStore> _logger;
    private List<AccountLink>? _links;

    public LinkStore(string path, ILogger<LinkStore> logger)
    {
        _path = path;
        _logger = logger;
    }

    public AccountLink? Find(string issuer, string subject)
    {
        lock (_lock)
        {
            return Load().FirstOrDefault(l => SameIssuer(l.Issuer, issuer) && string.Equals(l.Subject, subject, StringComparison.Ordinal));
        }
    }

    public bool IsLinked(Guid userId)
    {
        lock (_lock)
        {
            return Load().Any(l => l.UserId == userId);
        }
    }

    public void Save(AccountLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        lock (_lock)
        {
            var links = Load();
            links.RemoveAll(l => SameIssuer(l.Issuer, link.Issuer) && string.Equals(l.Subject, link.Subject, StringComparison.Ordinal));
            links.Add(link);
            Write(links);
        }
    }

    public void RemoveUser(Guid userId)
    {
        lock (_lock)
        {
            var links = Load();
            if (links.RemoveAll(l => l.UserId == userId) > 0)
            {
                Write(links);
            }
        }
    }

    // Issuers differ only by a trailing slash between discovery and configuration.
    private static bool SameIssuer(string a, string b) =>
        string.Equals(a.TrimEnd('/'), b.TrimEnd('/'), StringComparison.Ordinal);

    private List<AccountLink> Load()
    {
        if (_links is not null)
        {
            return _links;
        }

        if (!File.Exists(_path))
        {
            _links = [];
            return _links;
        }

        // A corrupt file must stop sign-ins rather than silently drop every link.
        _links = JsonSerializer.Deserialize<List<AccountLink>>(File.ReadAllText(_path)) ?? [];
        return _links;
    }

    private void Write(List<AccountLink> links)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(links, JsonOptions));
        File.Move(temp, _path, overwrite: true);
        _logger.LogDebug("OIDC: {Count} account link(s) saved.", links.Count);
    }
}
