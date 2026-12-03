// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.Oidc.Accounts;
using Jellyfin.Plugin.Oidc.Configuration;
using Jellyfin.Plugin.Oidc.Login;
using MediaBrowser.Controller.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Oidc.Api;

/// <summary>Body of the hand-off request.</summary>
public sealed class HandoffRequest
{
    /// <summary>Gets or sets the single-use code.</summary>
    [Required]
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the device id of the web client.</summary>
    [Required]
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>Gets or sets the device name.</summary>
    public string? DeviceName { get; set; }

    /// <summary>Gets or sets the client name.</summary>
    public string? AppName { get; set; }

    /// <summary>Gets or sets the client version.</summary>
    public string? AppVersion { get; set; }
}

/// <summary>Error returned to the browser: a code and a reference to find the details in the log.</summary>
/// <param name="Code">Public code.</param>
/// <param name="Reference">Log reference.</param>
public sealed record ErrorResponse(string Code, string Reference);

/// <summary>Login button shown on the login page.</summary>
/// <param name="Enabled">Whether to show it.</param>
/// <param name="Label">Text.</param>
public sealed record ButtonInfo(bool Enabled, string Label);

/// <summary>
/// Anonymous endpoints of the sign-in.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route(Plugin.RoutePrefix)]
public class OidcController : ControllerBase
{
    private const string FlowCookie = "jellyfin_oidc_flow";

    private static readonly Dictionary<string, (string Resource, string ContentType)> Assets = new(StringComparer.Ordinal)
    {
        ["login.js"] = ("Web.login.js", "text/javascript; charset=utf-8"),
        ["login.css"] = ("Web.login.css", "text/css; charset=utf-8"),
        ["complete.js"] = ("Web.complete.js", "text/javascript; charset=utf-8"),
        ["complete.css"] = ("Web.complete.css", "text/css; charset=utf-8"),
    };

    private readonly ILoginFlow _flow;
    private readonly Func<PluginConfiguration> _config;
    private readonly RateLimiter _rateLimiter;
    private readonly ILogger<OidcController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OidcController"/> class.
    /// </summary>
    /// <param name="flow">Login flow.</param>
    /// <param name="config">Settings.</param>
    /// <param name="rateLimiter">Rate limiter.</param>
    /// <param name="logger">Logger.</param>
    public OidcController(ILoginFlow flow, Func<PluginConfiguration> config, RateLimiter rateLimiter, ILogger<OidcController> logger)
    {
        _flow = flow;
        _config = config;
        _rateLimiter = rateLimiter;
        _logger = logger;
    }

    /// <summary>Gets the login button.</summary>
    /// <returns>Button settings.</returns>
    [HttpGet("button")]
    public ActionResult<ButtonInfo> Button()
    {
        var config = _config();
        Response.Headers.CacheControl = "no-cache";
        var enabled = config.Enabled && !string.IsNullOrWhiteSpace(config.Issuer) && !string.IsNullOrWhiteSpace(config.ClientId);
        return new ButtonInfo(enabled, string.IsNullOrWhiteSpace(config.ButtonLabel) ? "OpenID Connect" : config.ButtonLabel.Trim());
    }

    /// <summary>Starts a sign-in: redirects to the provider.</summary>
    /// <returns>Redirect.</returns>
    [HttpGet("start")]
    public async Task<IActionResult> Start()
    {
        var reference = NewReference();
        try
        {
            EnsureNotFlooded();
            var baseUrl = BaseUrl();
            var binding = SetFlowCookie(baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
            var url = await _flow.StartAsync($"{baseUrl}/{Plugin.RoutePrefix}/callback", binding, HttpContext.RequestAborted).ConfigureAwait(false);
            return Redirect(url);
        }
        catch (Exception ex)
        {
            return RedirectToError(ex, reference);
        }
    }

    /// <summary>Answer of the provider.</summary>
    /// <returns>Redirect to the completion page.</returns>
    [HttpGet("callback")]
    public async Task<IActionResult> Callback()
    {
        var reference = NewReference();
        try
        {
            EnsureNotFlooded();
            var code = await _flow.CompleteAsync(
                Request.QueryString.Value ?? string.Empty,
                Binding(Request.Cookies[FlowCookie]),
                HttpContext.Connection.RemoteIpAddress,
                HttpContext.RequestAborted).ConfigureAwait(false);
            return Redirect($"{Request.PathBase}/{Plugin.RoutePrefix}/complete#h={Uri.EscapeDataString(code)}");
        }
        catch (Exception ex)
        {
            return RedirectToError(ex, reference);
        }
    }

    /// <summary>Exchanges the single-use code for a Jellyfin session.</summary>
    /// <param name="request">Code and device.</param>
    /// <returns>The session.</returns>
    [HttpPost("handoff")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AuthenticationResult>> Handoff([FromBody] HandoffRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reference = NewReference();
        Response.Headers.CacheControl = "no-store";
        try
        {
            EnsureNotFlooded();
            var device = new DeviceInfo(
                Limit(request.DeviceId, 256),
                Limit(string.IsNullOrWhiteSpace(request.DeviceName) ? "Web Browser" : request.DeviceName, 64),
                Limit(string.IsNullOrWhiteSpace(request.AppName) ? "Jellyfin Web" : request.AppName, 64),
                Limit(string.IsNullOrWhiteSpace(request.AppVersion) ? "0" : request.AppVersion, 32));
            var result = await _flow.RedeemAsync(request.Code, Binding(Request.Cookies[FlowCookie]), device, HttpContext.Connection.RemoteIpAddress).ConfigureAwait(false);
            _logger.LogInformation("OIDC [{Reference}]: session opened for {User}.", reference, result.User?.Name);
            return result;
        }
        catch (Exception ex)
        {
            var error = Classify(ex, reference);
            return StatusCode(error == LoginError.RateLimited ? StatusCodes.Status429TooManyRequests : StatusCodes.Status400BadRequest, new ErrorResponse(LoginException.ToPublicCode(error), reference));
        }
    }

    /// <summary>Page that collects the session, or shows an error.</summary>
    /// <returns>HTML page.</returns>
    [HttpGet("complete")]
    public IActionResult Complete()
    {
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return Embedded("Web.complete.html", "text/html; charset=utf-8");
    }

    /// <summary>Static files of the plugin.</summary>
    /// <param name="name">File name.</param>
    /// <returns>The file.</returns>
    [HttpGet("assets/{name}")]
    public IActionResult Asset([FromRoute] string name)
    {
        if (!Assets.TryGetValue(name, out var asset))
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-cache";
        Response.Headers.XContentTypeOptions = "nosniff";
        return Embedded(asset.Resource, asset.ContentType);
    }

    private static string NewReference() => Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];

    // Only a hash of the cookie is kept in memory.
    private static string? Binding(string? cookie) =>
        string.IsNullOrEmpty(cookie) ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cookie)));

    private string BaseUrl()
    {
        var configured = _config().PublicBaseUrl;
        return !string.IsNullOrWhiteSpace(configured)
            ? configured.Trim().TrimEnd('/')
            : $"{Request.Scheme}://{Request.Host}{Request.PathBase}".TrimEnd('/');
    }

    private string SetFlowCookie(bool secure)
    {
        var value = Request.Cookies[FlowCookie];
        if (string.IsNullOrEmpty(value) || value.Length < 40)
        {
            value = SecureKey.New();
        }

        Response.Cookies.Append(FlowCookie, value, new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Lax,
            Path = $"{Request.PathBase}/{Plugin.RoutePrefix}",
            MaxAge = LoginFlow.LoginLifetime + TimeSpan.FromMinutes(2),
            IsEssential = true,
        });
        return Binding(value)!;
    }

    private void EnsureNotFlooded()
    {
        if (!_rateLimiter.TryAcquire(HttpContext.Connection.RemoteIpAddress))
        {
            throw new LoginException(LoginError.RateLimited, $"More than {RateLimiter.Limit} requests per minute from {HttpContext.Connection.RemoteIpAddress}.");
        }
    }

    private RedirectResult RedirectToError(Exception ex, string reference)
    {
        var error = Classify(ex, reference);
        return Redirect($"{Request.PathBase}/{Plugin.RoutePrefix}/complete#e={LoginException.ToPublicCode(error)}&ref={reference}");
    }

    private LoginError Classify(Exception ex, string reference)
    {
        if (ex is LoginException login)
        {
            var level = login.Error is LoginError.Internal or LoginError.Unreachable ? LogLevel.Error : LogLevel.Warning;
#pragma warning disable CA2254 // The level varies, the template does not.
            _logger.Log(level, login.InnerException, "OIDC [{Reference}] {Code}: {Detail}", reference, login.PublicCode, login.Message);
#pragma warning restore CA2254
            return login.Error;
        }

        _logger.LogError(ex, "OIDC [{Reference}] unexpected error.", reference);
        return LoginError.Internal;
    }

    private IActionResult Embedded(string resource, string contentType)
    {
        var stream = typeof(Plugin).Assembly.GetManifestResourceStream($"{typeof(Plugin).Namespace}.{resource}");
        return stream is null ? NotFound() : File(stream, contentType);
    }
}
