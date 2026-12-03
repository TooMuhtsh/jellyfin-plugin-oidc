// SPDX-License-Identifier: GPL-3.0-or-later

namespace Jellyfin.Plugin.Oidc.Login;

/// <summary>
/// Reasons a sign-in can fail. The public code is shown to the user, the message only goes to the log.
/// </summary>
public enum LoginError
{
    /// <summary>Unexpected error.</summary>
    Internal,

    /// <summary>The plugin is disabled or not configured.</summary>
    Disabled,

    /// <summary>Unknown, reused or expired login, or started in another browser.</summary>
    InvalidState,

    /// <summary>The identity provider refused or the user cancelled.</summary>
    Denied,

    /// <summary>The identity provider cannot be reached.</summary>
    Unreachable,

    /// <summary>The user is not in the access group.</summary>
    NotInGroup,

    /// <summary>No linked account and creation is not allowed, or the name is taken.</summary>
    NoAccount,

    /// <summary>The Jellyfin account is disabled.</summary>
    AccountDisabled,

    /// <summary>Remote access or parental schedule forbids the sign-in.</summary>
    Restricted,

    /// <summary>Too many requests.</summary>
    RateLimited,
}

/// <summary>
/// A sign-in failure with a known reason.
/// </summary>
public class LoginException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LoginException"/> class.
    /// </summary>
    /// <param name="error">Reason.</param>
    /// <param name="message">Detail for the log.</param>
    /// <param name="inner">Inner exception.</param>
    public LoginException(LoginError error, string message, Exception? inner = null)
        : base(message, inner)
    {
        Error = error;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LoginException"/> class.
    /// </summary>
    public LoginException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LoginException"/> class.
    /// </summary>
    /// <param name="message">Detail for the log.</param>
    public LoginException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LoginException"/> class.
    /// </summary>
    /// <param name="message">Detail for the log.</param>
    /// <param name="innerException">Inner exception.</param>
    public LoginException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Gets the reason.</summary>
    public LoginError Error { get; }

    /// <summary>Gets the code shown to the user.</summary>
    public string PublicCode => ToPublicCode(Error);

    /// <summary>Gets the code shown to the user for a reason.</summary>
    /// <param name="error">Reason.</param>
    /// <returns>Code, for example "not-in-group".</returns>
    public static string ToPublicCode(LoginError error) => error switch
    {
        LoginError.Disabled => "disabled",
        LoginError.InvalidState => "invalid-state",
        LoginError.Denied => "denied",
        LoginError.Unreachable => "unreachable",
        LoginError.NotInGroup => "not-in-group",
        LoginError.NoAccount => "no-account",
        LoginError.AccountDisabled => "account-disabled",
        LoginError.Restricted => "restricted",
        LoginError.RateLimited => "rate-limited",
        _ => "internal",
    };
}
