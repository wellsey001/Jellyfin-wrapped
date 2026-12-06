using Jellyfin.Plugin.Wrapped.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Wrapped;

/// <summary>
/// Wrapped: a yearly viewing recap for every Jellyfin user.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public const string PluginGuid = "c5882123-52b0-48a1-9601-71c8faed3e87";

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => "JellyWrap";

    public override string Description => "Spotify Wrapped-style yearly recap of what everyone watched and listened to.";

    public override Guid Id => Guid.Parse(PluginGuid);

    public override void OnUninstalling()
    {
        Web.WebInjector.Remove(ApplicationPaths.WebPath, null);
        base.OnUninstalling();
    }

    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = "JellyWrap",
            EmbeddedResourcePath = "Jellyfin.Plugin.Wrapped.Configuration.configPage.html"
        };
    }
}
