// SPDX-License-Identifier: GPL-3.0-or-later
//
// Request-time injection into index.html, on the model of DylanLatapie/jellyfin-plugin-sso-login
// and n00bcodr/Jellyfin-Enhanced (GPL-3.0): nothing is written to the web folder, and any failure
// serves the original page.

using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace Jellyfin.Plugin.Oidc.LoginPage;

/// <summary>
/// Adds the login button script to the web client's index.html.
/// </summary>
public static class IndexHtmlInjector
{
    /// <summary>Attribute that marks the injected tag.</summary>
    public const string Marker = "data-jellyfin-oidc";

    /// <summary>Adds the script tag before &lt;/body&gt;.</summary>
    /// <param name="html">Original page.</param>
    /// <param name="version">Plugin version, for cache busting.</param>
    /// <returns>The new page, or null when nothing must change.</returns>
    public static string? Inject(string html, string version)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (html.Contains(Marker, StringComparison.Ordinal))
        {
            return null;
        }

        var index = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return null;
        }

        var tag = $"<script {Marker} defer src=\"../{Plugin.RoutePrefix}/assets/login.js?v={Uri.EscapeDataString(version)}\"></script>";
        return string.Concat(html.AsSpan(0, index), tag, html.AsSpan(index));
    }

    /// <summary>Gets whether a path is the web client's index page.</summary>
    /// <param name="path">Request path.</param>
    /// <returns>True for /web/, /web and /web/index.html.</returns>
    public static bool IsIndexPath(string? path) =>
        path is not null
        && (path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/web", StringComparison.OrdinalIgnoreCase));
}

/// <summary>Registers the middleware in front of Jellyfin's pipeline.</summary>
internal sealed class IndexHtmlInjectionStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.UseMiddleware<IndexHtmlInjectionMiddleware>();
        next(app);
    };
}

/// <summary>Rewrites index.html on the fly.</summary>
internal sealed class IndexHtmlInjectionMiddleware
{
    private static readonly string Version = typeof(IndexHtmlInjectionMiddleware).Assembly.GetName().Version?.ToString() ?? "0";

    private readonly RequestDelegate _next;
    private readonly ILogger<IndexHtmlInjectionMiddleware> _logger;

    public IndexHtmlInjectionMiddleware(RequestDelegate next, ILogger<IndexHtmlInjectionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!HttpMethods.IsGet(context.Request.Method) || !IndexHtmlInjector.IsIndexPath(context.Request.Path.Value))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        // Ask for a complete, uncompressed body.
        var headers = context.Request.Headers;
        headers.Remove(HeaderNames.AcceptEncoding);
        headers.Remove(HeaderNames.Range);
        headers.Remove(HeaderNames.IfRange);
        headers.Remove(HeaderNames.IfNoneMatch);
        headers.Remove(HeaderNames.IfModifiedSince);

        var originalBody = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await _next(context).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = originalBody;
        }

        var bytes = buffer.ToArray();
        try
        {
            if (context.Response.StatusCode == StatusCodes.Status200OK
                && (context.Response.ContentType ?? string.Empty).StartsWith("text/html", StringComparison.OrdinalIgnoreCase)
                && !context.Response.Headers.ContainsKey(HeaderNames.ContentEncoding))
            {
                var injected = IndexHtmlInjector.Inject(Encoding.UTF8.GetString(bytes), Version);
                if (injected is not null)
                {
                    bytes = Encoding.UTF8.GetBytes(injected);
                    context.Response.Headers.Remove(HeaderNames.ETag);
                    context.Response.Headers.Remove(HeaderNames.LastModified);
                    context.Response.Headers.Remove(HeaderNames.AcceptRanges);
                    context.Response.Headers.CacheControl = "no-cache";
                }
            }
        }
#pragma warning disable CA1031 // Never break the web client.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _logger.LogError(ex, "OIDC: could not add the login button to index.html; serving it unchanged.");
            bytes = buffer.ToArray();
        }

        if (!context.Response.HasStarted)
        {
            context.Response.ContentLength = bytes.Length;
        }

        await originalBody.WriteAsync(bytes, context.RequestAborted).ConfigureAwait(false);
    }
}
