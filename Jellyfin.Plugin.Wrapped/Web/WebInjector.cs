using MediaBrowser.Controller;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Wrapped.Web;

/// <summary>
/// Adds the JellyWrap banner script to Jellyfin's web client (index.html) at
/// startup, and removes it again when the plugin is uninstalled.
/// </summary>
public sealed class WebInjector : IHostedService
{
    public const string ScriptTag = "<script plugin=\"JellyWrap\" defer=\"defer\" src=\"../Wrapped/banner.js\"></script>";

    private readonly IServerApplicationPaths _paths;
    private readonly ILogger<WebInjector> _logger;

    public WebInjector(IServerApplicationPaths paths, ILogger<WebInjector> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var enabled = Plugin.Instance?.Configuration.BannerEnabled ?? true;
        if (enabled)
        {
            Inject(_paths.WebPath, _logger);
        }
        else
        {
            Remove(_paths.WebPath, _logger);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public static void Inject(string? webPath, ILogger logger)
    {
        var index = IndexPath(webPath);
        if (index is null)
        {
            logger.LogWarning("JellyWrap: couldn't find the web client's index.html, so the home banner isn't installed");
            return;
        }

        try
        {
            var html = File.ReadAllText(index);
            if (html.Contains("plugin=\"JellyWrap\"", StringComparison.Ordinal))
            {
                return;
            }

            var at = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                logger.LogWarning("JellyWrap: index.html has no </body>, banner not installed");
                return;
            }

            File.WriteAllText(index, html.Insert(at, ScriptTag));
            logger.LogInformation("JellyWrap: home banner added to {Index}", index);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            logger.LogWarning(
                "JellyWrap: no permission to edit {Index}, so the home banner isn't installed automatically. Add this line just before </body> in that file yourself: {Tag}",
                index,
                ScriptTag);
        }
    }

    public static void Remove(string? webPath, ILogger? logger)
    {
        var index = IndexPath(webPath);
        if (index is null)
        {
            return;
        }

        try
        {
            var html = File.ReadAllText(index);
            if (html.Contains(ScriptTag, StringComparison.Ordinal))
            {
                File.WriteAllText(index, html.Replace(ScriptTag, string.Empty, StringComparison.Ordinal));
                logger?.LogInformation("JellyWrap: home banner removed from {Index}", index);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            logger?.LogWarning("JellyWrap: couldn't remove the banner from {Index}", index);
        }
    }

    private static string? IndexPath(string? webPath)
    {
        if (string.IsNullOrEmpty(webPath))
        {
            return null;
        }

        var index = Path.Combine(webPath, "index.html");
        return File.Exists(index) ? index : null;
    }
}
