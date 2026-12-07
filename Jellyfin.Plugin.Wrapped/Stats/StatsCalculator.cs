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
        Func<Guid, string> nameLookup,
        Func<Guid, int?>? episodeCount = null)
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

        var timedRecords = timed.Select(x => x.Record).ToList();
        stats.Binge = FindBinge(timed);
        (stats.AverageReleaseYear, stats.Oldest) = FindTimeMachine(mine.Select(x => x.Record));
        stats.OnRepeat = FindOnRepeat(timedRecords);
        stats.LeftOnRead = FindLeftOnRead(usable.Where(x => x.Record.UserId == userId && !bulk.Contains(x.Record)).ToList(), year, episodeCount);
        stats.LateNight = FindLateNight(timed);
        if (includeLeaderboard)
        {
            stats.Twin = FindTwin(yearRows.Where(x => !bulk.Contains(x.Record)).Select(x => x.Record).ToList(), userId, nameLookup);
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

    private static Guid? ImageFor(PlayRecord r) => r.Kind == "Episode" ? r.SeriesId ?? r.ItemId : r.ItemId;

    private static string LabelFor(PlayRecord r)
        => r.Kind == "Episode" && !string.IsNullOrEmpty(r.SeriesName) ? $"{r.SeriesName}: {r.Title}" : r.Title;

    private static string ShowKey(PlayRecord r) => r.SeriesId?.ToString() ?? r.SeriesName ?? "Unknown show";

    private static Moment? FindBinge(List<(PlayRecord Record, DateTime Local)> timed)
    {
        var best = timed.Where(x => x.Record.Kind == "Episode")
            .GroupBy(x => (Show: ShowKey(x.Record), Day: x.Local.Date))
            .Select(g => (First: g.First().Record, Day: g.Key.Day, Episodes: g.Select(x => x.Record.ItemId).Distinct().Count()))
            .OrderByDescending(b => b.Episodes)
            .ThenBy(b => b.Day)
            .FirstOrDefault();
        if (best.First is null || best.Episodes < 3)
        {
            return null;
        }

        return new Moment
        {
            Name = best.First.SeriesName ?? "Unknown show",
            ImageItemId = best.First.SeriesId,
            Count = best.Episodes,
            Date = best.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };
    }

    private static (int? Average, Moment? Oldest) FindTimeMachine(IEnumerable<PlayRecord> records)
    {
        // One entry per film or show, so a long series doesn't drown everything out.
        var titles = records.Where(r => r.Kind != "Song" && r.ProductionYear is > 1880)
            .GroupBy(r => r.Kind == "Episode" ? ShowKey(r) : r.ItemId.ToString())
            .Select(g => g.OrderBy(r => r.ProductionYear).First())
            .ToList();
        if (titles.Count < 3)
        {
            return (null, null);
        }

        var average = (int)Math.Round(titles.Average(r => r.ProductionYear!.Value));
        var oldest = titles.OrderBy(r => r.ProductionYear).First();
        return (average, new Moment
        {
            Name = oldest.Kind == "Episode" ? oldest.SeriesName ?? oldest.Title : oldest.Title,
            ImageItemId = ImageFor(oldest),
            Year = oldest.ProductionYear
        });
    }

    private static Moment? FindOnRepeat(List<PlayRecord> records)
    {
        var best = records.Where(r => r.Kind is "Movie" or "Episode")
            .GroupBy(r => r.ItemId)
            .Select(g => (First: g.First(), Count: g.Count()))
            .OrderByDescending(x => x.Count)
            .FirstOrDefault();
        if (best.First is null || best.Count < 2)
        {
            return null;
        }

        return new Moment { Name = LabelFor(best.First), ImageItemId = ImageFor(best.First), Count = best.Count };
    }

    private static List<Moment> FindLeftOnRead(List<(PlayRecord Record, DateTime Local)> history, int year, Func<Guid, int?>? episodeCount)
    {
        var result = new List<Moment>();
        if (episodeCount is null)
        {
            return result;
        }

        var cutoff = DateTime.Now.AddDays(-21);
        var candidates = history.Where(x => x.Record.Kind == "Episode" && x.Record.SeriesId.HasValue)
            .GroupBy(x => x.Record.SeriesId!.Value)
            .Select(g => (
                SeriesId: g.Key,
                Name: g.First().Record.SeriesName ?? "Unknown show",
                Started: g.Min(x => x.Local),
                Last: g.Max(x => x.Local),
                Watched: g.Select(x => x.Record.ItemId).Distinct().Count()))
            .Where(c => c.Started.Year == year && c.Watched <= 2 && c.Last < cutoff)
            .OrderByDescending(c => c.Last)
            .Take(10);

        foreach (var c in candidates)
        {
            var total = episodeCount(c.SeriesId);
            if (total is null || total.Value < c.Watched + 2)
            {
                continue;
            }

            result.Add(new Moment
            {
                Name = c.Name,
                ImageItemId = c.SeriesId,
                Count = c.Watched,
                Total = total.Value,
                Date = c.Last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            });
            if (result.Count == 3)
            {
                break;
            }
        }

        return result;
    }

    private static Moment? FindLateNight(List<(PlayRecord Record, DateTime Local)> timed)
    {
        var late = timed.Where(x => x.Local.Hour < 5)
            .OrderByDescending(x => x.Local.TimeOfDay)
            .FirstOrDefault();
        if (late.Record is null)
        {
            return null;
        }

        return new Moment
        {
            Name = LabelFor(late.Record),
            ImageItemId = ImageFor(late.Record),
            Date = late.Local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Time = late.Local.ToString("HH:mm", CultureInfo.InvariantCulture)
        };
    }

    private static TwinStat? FindTwin(List<PlayRecord> yearRecords, Guid userId, Func<Guid, string> nameLookup)
    {
        static Dictionary<string, double> Genres(IEnumerable<PlayRecord> rs) => rs
            .SelectMany(r => r.Genres.Select(g => (Genre: g.ToLowerInvariant(), r.WatchedSeconds)))
            .GroupBy(t => t.Genre)
            .ToDictionary(g => g.Key, g => (double)g.Sum(t => t.WatchedSeconds));

        static Dictionary<string, (string Name, Guid? Image, double Seconds)> Titles(IEnumerable<PlayRecord> rs) => rs
            .Where(r => r.Kind is "Movie" or "Episode")
            .GroupBy(r => r.Kind == "Episode" ? ShowKey(r) : r.ItemId.ToString())
            .ToDictionary(
                g => g.Key,
                g => (g.First().Kind == "Episode" ? g.First().SeriesName ?? g.First().Title : g.First().Title, ImageFor(g.First()), (double)g.Sum(r => r.WatchedSeconds)));

        static double Cosine(Dictionary<string, double> a, Dictionary<string, double> b)
        {
            var dot = a.Where(kv => b.ContainsKey(kv.Key)).Sum(kv => kv.Value * b[kv.Key]);
            var na = Math.Sqrt(a.Values.Sum(v => v * v));
            var nb = Math.Sqrt(b.Values.Sum(v => v * v));
            return na > 0 && nb > 0 ? dot / (na * nb) : 0;
        }

        var byUser = yearRecords.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.ToList());
        if (!byUser.TryGetValue(userId, out var mine) || byUser.Count < 2)
        {
            return null;
        }

        var myGenres = Genres(mine);
        var myTitles = Titles(mine);
        TwinStat? best = null;
        double bestScore = 0;
        foreach (var (otherId, theirs) in byUser)
        {
            if (otherId == userId)
            {
                continue;
            }

            var theirTitles = Titles(theirs);
            var shared = myTitles.Keys.Intersect(theirTitles.Keys).ToList();
            var genreScore = Cosine(myGenres, Genres(theirs));
            var titleScore = myTitles.Count + theirTitles.Count - shared.Count > 0
                ? (double)shared.Count / (myTitles.Count + theirTitles.Count - shared.Count)
                : 0;
            var score = (0.7 * genreScore) + (0.3 * Math.Min(1, titleScore * 3));
            if (score <= bestScore)
            {
                continue;
            }

            bestScore = score;
            var top = shared.OrderByDescending(k => myTitles[k].Seconds + theirTitles[k].Seconds).FirstOrDefault();
            best = new TwinStat
            {
                Name = nameLookup(otherId),
                MatchPercent = (int)Math.Round(Math.Clamp(score, 0, 1) * 100),
                SharedTitle = top is null ? null : myTitles[top].Name,
                SharedItemId = top is null ? null : myTitles[top].Image
            };
        }

        return best is { MatchPercent: >= 10 } ? best : null;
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
