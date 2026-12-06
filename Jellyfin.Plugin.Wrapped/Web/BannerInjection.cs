using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.Wrapped.Web;

/// <summary>
/// Puts <see cref="BannerInjectionMiddleware"/> at the front of Jellyfin's web pipeline.
/// </summary>
public sealed class BannerStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.UseMiddleware<BannerInjectionMiddleware>();
            next(app);
        };
    }
}

/// <summary>
/// Adds the JellyWrap banner script to the web client's index.html as it is
/// served. Nothing on disk is changed, so it works in read-only Docker images
/// and survives Jellyfin updates.
/// </summary>
public sealed class BannerInjectionMiddleware
{
    public const string ScriptTag = "<script plugin=\"JellyWrap\" defer=\"defer\" src=\"../Wrapped/banner.js\"></script>";

    private readonly RequestDelegate _next;

    public BannerInjectionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!IsIndexRequest(context))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        // Ask for the plain, full page so it can be edited.
        context.Request.Headers.Remove("Accept-Encoding");
        context.Request.Headers.Remove("If-None-Match");
        context.Request.Headers.Remove("If-Modified-Since");

        var original = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await _next(context).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = original;
        }

        var isHtml = context.Response.StatusCode == StatusCodes.Status200OK
            && (context.Response.ContentType?.Contains("text/html", StringComparison.OrdinalIgnoreCase) ?? false)
            && !context.Response.Headers.ContainsKey("Content-Encoding");

        if (!isHtml)
        {
            buffer.Position = 0;
            await buffer.CopyToAsync(original).ConfigureAwait(false);
            return;
        }

        var html = Encoding.UTF8.GetString(buffer.ToArray());
        if (!html.Contains("plugin=\"JellyWrap\"", StringComparison.Ordinal))
        {
            var at = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
            {
                html = html.Insert(at, ScriptTag);
            }
        }

        var bytes = Encoding.UTF8.GetBytes(html);
        context.Response.ContentLength = bytes.Length;
        await original.WriteAsync(bytes).ConfigureAwait(false);
    }

    private static bool IsIndexRequest(HttpContext context)
    {
        if (!HttpMethods.IsGet(context.Request.Method))
        {
            return false;
        }

        if (!(Plugin.Instance?.Configuration.BannerEnabled ?? true))
        {
            return false;
        }

        var path = context.Request.Path.Value ?? string.Empty;
        return path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase);
    }
}
