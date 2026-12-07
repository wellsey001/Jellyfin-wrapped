using System.Globalization;
using Jellyfin.Plugin.Wrapped.Data;

namespace Jellyfin.Plugin.Wrapped.Stats;

public static class StatsCalculator
{
    private const int TopCount = 5;
    private const double MinutesPerDay = 24 * 60;

    public static WrappedStats Build(
        IReadOnlyList<PlayRecord> all,
        Guid userId,
        string userName,
        int year,
        bool includeImported,
        bool includeLeaderboard,
        Func<Guid, string> nameLookup)
    {
        var usable = all.Where(r => includeImported || !r.Imported)
            .Select(r => (Record: r, Local: ToLocal(r.PlayedAtUtc)))
            .ToList();

        // Imported plays that were really "mark as played" in bulk: they don't
        // count as viewing time, only as titles watched.
        var bulk = FindBulkMarked(usable.Select(x => x.Record));
        double Mins(IEnumerable<PlayRecord> records) => records.Where(r => !bulk.Contains(r)).Sum(r => r.WatchedSeconds) / 60.0;

        var yearRows = usable.Where(x => x.Local.Year == year).ToList();
        var mine = yearRows.Where(x => x.Record.UserId == userId).ToList();
        var timed = mine.Where(x => !bulk.Contains(x.Record)).ToList();

        var stats = new WrappedStats
        {
            Year = year,
            UserId = userId,
            UserName = userName,
            IncludesImported = mine.Any(x => x.Record.Imported),
            BulkMarked = mine.Count(x => bulk.Contains(x.Record)),
            AvailableYears = usable.Where(x => x.Record.UserId == userId)
                .Select(x => x.Local.Year)
                .Append(DateTime.Now.Year)
                .Distinct()
                .OrderByDescending(y => y)
                .ToList()
        };

        foreach (var (r, local) in timed)
        {
            var minutes = r.WatchedSeconds / 60.0;
            stats.TotalMinutes += minutes;
            stats.MinutesByMonth[local.Month - 1] += minutes;
            stats.MinutesByWeekday[((int)local.DayOfWeek + 6) % 7] += minutes;
            stats.MinutesByHour[local.Hour] += minutes;
            if (r.Kind == "Song")
            {
                stats.MusicMinutes += minutes;
            }
            else
            {
                stats.VideoMinutes += minutes;
            }
        }

        stats.Plays = mine.Count;
        stats.DistinctTitles = mine.Select(x => x.Record.ItemId).Distinct().Count();
        stats.Movies = mine.Where(x => x.Record.Kind == "Movie").Select(x => x.Record.ItemId).Distinct().Count();
        stats.Episodes = mine.Where(x => x.Record.Kind == "Episode").Select(x => x.Record.ItemId).Distinct().Count();
        stats.Songs = mine.Count(x => x.Record.Kind == "Song");

        var episodes = mine.Where(x => x.Record.Kind == "Episode").Select(x => x.Record).ToList();
        var shows = episodes
            .GroupBy(r => r.SeriesId?.ToString() ?? r.SeriesName ?? "Unknown show")
            .Select(g => new NamedStat
            {
                Name = g.First().SeriesName ?? "Unknown show",
                ImageItemId = g.First().SeriesId,
                Minutes = Mins(g),
                Plays = g.Select(r => r.ItemId).Distinct().Count()
            })
            .OrderByDescending(s => s.Minutes)
            .ThenByDescending(s => s.Plays)
            .ToList();
        stats.ShowsWatched = shows.Count;
        stats.TopShows = shows.Take(TopCount).ToList();

        stats.TopMovies = mine.Where(x => x.Record.Kind == "Movie")
            .Select(x => x.Record)
            .GroupBy(r => r.ItemId)
            .Select(g => new NamedStat
            {
                Name = g.First().Title,
                ImageItemId = g.Key,
                Minutes = Mins(g),
                Plays = g.Count()
            })
            .OrderByDescending(s => s.Plays)
            .ThenByDescending(s => s.Minutes)
            .Take(TopCount)
            .ToList();

        stats.TopArtists = mine.Where(x => x.Record.Kind == "Song")
            .SelectMany(x => x.Record.Artists.Select(a => (Artist: a, x.Record)))
            .GroupBy(t => t.Artist, StringComparer.OrdinalIgnoreCase)
            .Select(g => new NamedStat
            {
                Name = g.First().Artist,
                Minutes = Mins(g.Select(t => t.Record)),
                Plays = g.Count()
            })
            .OrderByDescending(s => s.Minutes)
            .ThenByDescending(s => s.Plays)
            .Take(TopCount)
            .ToList();

        stats.TopGenres = mine
            .SelectMany(x => x.Record.Genres.Select(genre => (Genre: genre, x.Record)))
            .GroupBy(t => t.Genre, StringComparer.OrdinalIgnoreCase)
            .Select(g => new NamedStat
            {
                Name = g.First().Genre,
                Minutes = Mins(g.Select(t => t.Record)),
                Plays = g.Count()
            })
            .OrderByDescending(s => s.Minutes)
            .ThenByDescending(s => s.Plays)
            .Take(TopCount)
            .ToList();

        // A day can't hold more than 24 hours, whatever the data says
        // (e.g. two devices playing at once).
        var byDay = timed.GroupBy(x => x.Local.Date)
            .Select(g => (Date: g.Key, Minutes: Math.Min(MinutesPerDay, g.Sum(x => x.Record.WatchedSeconds) / 60.0)))
            .OrderBy(d => d.Date)
            .ToList();
        stats.DaysWatched = byDay.Count;
        if (byDay.Count > 0)
        {
            var busiest = byDay.MaxBy(d => d.Minutes);
            stats.BusiestDay = busiest.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            stats.BusiestDayMinutes = busiest.Minutes;

            int best = 1, run = 1;
            for (var i = 1; i < byDay.Count; i++)
            {
                run = (byDay[i].Date - byDay[i - 1].Date).Days == 1 ? run + 1 : 1;
                best = Math.Max(best, run);
            }

            stats.LongestStreakDays = best;

            var first = timed.MinBy(x => x.Local);
            stats.FirstTitle = first.Record.Kind == "Episode" && !string.IsNullOrEmpty(first.Record.SeriesName)
                ? $"{first.Record.SeriesName}: {first.Record.Title}"
                : first.Record.Title;
            stats.FirstDate = first.Local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        (stats.Personality, stats.PersonalityBlurb) = PickPersonality(stats);

        if (includeLeaderboard)
        {
            var board = yearRows.GroupBy(x => x.Record.UserId)
                .Select(g => new LeaderboardEntry
                {
                    Name = nameLookup(g.Key),
                    Minutes = Mins(g.Select(x => x.Record)),
                    Plays = g.Count(),
                    IsYou = g.Key == userId
                })
                .OrderByDescending(e => e.Minutes)
                .ToList();
            for (var i = 0; i < board.Count; i++)
            {
                board[i].Rank = i + 1;
            }

            stats.Leaderboard = board;
            stats.YourRank = board.FirstOrDefault(e => e.IsYou)?.Rank;
        }

        return stats;
    }

    /// <summary>
    /// Finds imported plays that can't have been real viewing. Jellyfin only
    /// remembers when each item was last marked played, so marking a season
    /// as watched gives every episode the same moment. Two plays whose end
    /// times are closer together than half the later item's runtime would
    /// have to overlap, so both count as bulk marks.
    /// </summary>
    internal static HashSet<PlayRecord> FindBulkMarked(IEnumerable<PlayRecord> records)
    {
        var bulk = new HashSet<PlayRecord>();
        foreach (var user in records.Where(r => r.Imported).GroupBy(r => r.UserId))
        {
            var list = user.OrderBy(r => r.PlayedAtUtc).ToList();
            for (var i = 1; i < list.Count; i++)
            {
                var gapSeconds = (list[i].PlayedAtUtc - list[i - 1].PlayedAtUtc).TotalSeconds;
                if (list[i].WatchedSeconds > 0 && gapSeconds < list[i].WatchedSeconds * 0.5)
                {
                    bulk.Add(list[i - 1]);
                    bulk.Add(list[i]);
                }
            }
        }

        return bulk;
    }

    private static DateTime ToLocal(DateTime utc)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.Local);

    private static (string Name, string Blurb) PickPersonality(WrappedStats s)
    {
        if (s.Plays == 0 || s.TotalMinutes <= 0)
        {
            return ("The Ghost", "Nothing logged this year. Either you've got a life, or you've been watching at someone else's house.");
        }

        var total = s.TotalMinutes;
        var night = s.MinutesByHour.Where((_, h) => h >= 22 || h < 4).Sum();
        var weekend = s.MinutesByWeekday[5] + s.MinutesByWeekday[6];
        var topShowShare = s.TopShows.Count > 0 && s.VideoMinutes > 0 ? s.TopShows[0].Minutes / s.VideoMinutes : 0;
        var movieMinutes = s.TopMovies.Sum(m => m.Minutes);

        if (s.BusiestDayMinutes >= 360)
        {
            return ("Binge Merchant", $"You once put away {s.BusiestDayMinutes / 60:0.#} hours in a single day. Respect. Sort of.");
        }

        if (night / total > 0.35)
        {
            return ("Night Owl", $"{night / total:P0} of your viewing happened after 10pm. Bedtime is a social construct, apparently.");
        }

        if (topShowShare > 0.4 && s.TopShows.Count > 0)
        {
            return ("Superfan", $"{s.TopShows[0].Name} was {topShowShare:P0} of everything you watched. Bit obsessed, aren't we?");
        }

        if (s.MusicMinutes > s.VideoMinutes)
        {
            return ("Jukebox Hero", "You used a media server mostly as a very fancy radio. Fair enough.");
        }

        if (s.Movies > 0 && movieMinutes > total * 0.5)
        {
            return ("Film Buff", $"{s.Movies} films this year. Popcorn shares must be through the roof.");
        }

        if (weekend / total > 0.5)
        {
            return ("Weekend Warrior", "Most of your telly happened on Saturdays and Sundays. Very sensible. Very boring.");
        }

        return ("Sofa Regular", "Steady, consistent, a little bit every day. The telly's favourite customer.");
    }
}
