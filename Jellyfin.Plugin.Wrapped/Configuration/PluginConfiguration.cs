using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Wrapped.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Plays shorter than this (in seconds of actual watching) are ignored.</summary>
    public int MinimumSecondsToCount { get; set; } = 60;

    /// <summary>Let every user see the server leaderboard (admins always can).</summary>
    public bool ShowLeaderboardToEveryone { get; set; } = true;

    /// <summary>Track and show music listening as well as video.</summary>
    public bool IncludeMusic { get; set; } = true;

    /// <summary>Include history imported from Jellyfin's "last played" data in the stats.</summary>
    public bool CountImportedHistory { get; set; } = true;

    /// <summary>Show the "Your JellyWrap is ready!" banner on the Jellyfin home page.</summary>
    public bool BannerEnabled { get; set; } = true;

    /// <summary>
    /// Month the banner starts appearing (1-12). It stays up until the end of January,
    /// which shows the year just finished.
    /// </summary>
    public int BannerStartMonth { get; set; } = 12;
}
