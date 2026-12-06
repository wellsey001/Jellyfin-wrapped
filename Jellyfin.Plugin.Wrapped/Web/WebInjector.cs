using MediaBrowser.Controller;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Wrapped.Web;

/// <summary>
/// The banner is now added on the fly by <see cref="BannerInjectionMiddleware"/>.
/// This removes the script line that version 1.0.0 may have written into
/// index.html, so the web client's files are left untouched.
/// </summary>
public sealed class WebInjector : IHostedService
{
    private const string LegacyScriptTag = "<script plugin=\"JellyWrap\" defer=\"defer\" src=\"../Wrapped/banner.js\"></script>";

    private readonly IServerApplicationPaths _paths;
    private readonly ILogger<WebInjector> _logger;

    public WebInjector(IServerApplicationPaths paths, ILogger<WebInjector> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        Remove(_paths.WebPath, _logger);
        _logger.LogInformation("JellyWrap: home banner is served with the web client (banner {State})", Plugin.Instance?.Configuration.BannerEnabled ?? true ? "on" : "off");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public static void Remove(string? webPath, ILogger? logger)
    {
        if (string.IsNullOrEmpty(webPath))
        {
            return;
        }

        var index = Path.Combine(webPath, "index.html");
        if (!File.Exists(index))
        {
            return;
        }

        try
        {
            var html = File.ReadAllText(index);
            if (html.Contains(LegacyScriptTag, StringComparison.Ordinal))
            {
                File.WriteAllText(index, html.Replace(LegacyScriptTag, string.Empty, StringComparison.Ordinal));
                logger?.LogInformation("JellyWrap: removed the old banner line from {Index}", index);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            logger?.LogDebug("JellyWrap: couldn't tidy {Index}", index);
        }
    }
}
