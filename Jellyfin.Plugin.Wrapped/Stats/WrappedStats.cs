namespace Jellyfin.Plugin.Wrapped.Stats;

public sealed class NamedStat
{
    public string Name { get; set; } = string.Empty;

    public Guid? ImageItemId { get; set; }

    public double Minutes { get; set; }

    public int Plays { get; set; }
}

public sealed class LeaderboardEntry
{
    public int Rank { get; set; }

    public string Name { get; set; } = string.Empty;

    public double Minutes { get; set; }

    public int Plays { get; set; }

    public bool IsYou { get; set; }
}

public sealed class UserOption
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;
}

public sealed class WrappedStats
{
    public int Year { get; set; }

    public Guid UserId { get; set; }

    public string UserName { get; set; } = string.Empty;

    public double TotalMinutes { get; set; }

    public int Plays { get; set; }

    public int DistinctTitles { get; set; }

    public int Movies { get; set; }

    public int Episodes { get; set; }

    public int Songs { get; set; }

    public int ShowsWatched { get; set; }

    public double VideoMinutes { get; set; }

    public double MusicMinutes { get; set; }

    public List<NamedStat> TopShows { get; set; } = new();

    public List<NamedStat> TopMovies { get; set; } = new();

    public List<NamedStat> TopArtists { get; set; } = new();

    public List<NamedStat> TopGenres { get; set; } = new();

    public double[] MinutesByMonth { get; set; } = new double[12];

    /// <summary>Monday first.</summary>
    public double[] MinutesByWeekday { get; set; } = new double[7];

    public double[] MinutesByHour { get; set; } = new double[24];

    public string? BusiestDay { get; set; }

    public double BusiestDayMinutes { get; set; }

    public int LongestStreakDays { get; set; }

    public int DaysWatched { get; set; }

    public string? FirstTitle { get; set; }

    public string? FirstDate { get; set; }

    public string Personality { get; set; } = string.Empty;

    public string PersonalityBlurb { get; set; } = string.Empty;

    public List<LeaderboardEntry>? Leaderboard { get; set; }

    public int? YourRank { get; set; }

    public bool IncludesImported { get; set; }

    /// <summary>Imported items that were marked as played in bulk: counted as titles, not as time.</summary>
    public int BulkMarked { get; set; }

    public List<int> AvailableYears { get; set; } = new();

    /// <summary>Only filled in for admins, so they can view anyone's Wrapped.</summary>
    public List<UserOption>? Users { get; set; }
}
