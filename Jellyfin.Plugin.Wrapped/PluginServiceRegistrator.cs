using Jellyfin.Plugin.Wrapped.Data;
using Jellyfin.Plugin.Wrapped.Tracking;
using Jellyfin.Plugin.Wrapped.Web;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Wrapped;

public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<HistoryStore>();
        serviceCollection.AddHostedService<PlaybackTracker>();
        serviceCollection.AddHostedService<WebInjector>();
        serviceCollection.AddTransient<IStartupFilter, BannerStartupFilter>();
    }
}
