using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using AudioItem = MediaBrowser.Controller.Entities.Audio.Audio;

namespace Jellyfin.Plugin.Wrapped.Data;

internal static class RecordFactory
{
    /// <summary>Builds a record for a playable item, or null for things we don't track (live TV, folders...).</summary>
    public static PlayRecord? Create(BaseItem item, Guid userId, DateTime playedAtUtc, double seconds, bool imported)
    {
        var record = new PlayRecord
        {
            UserId = userId,
            ItemId = item.Id,
            PlayedAtUtc = DateTime.SpecifyKind(playedAtUtc, DateTimeKind.Utc),
            WatchedSeconds = (long)Math.Round(seconds),
            Title = string.IsNullOrWhiteSpace(item.Name) ? "Unknown" : item.Name,
            Imported = imported,
            ProductionYear = item.ProductionYear,
            Genres = item.Genres ?? Array.Empty<string>()
        };

        switch (item)
        {
            case Episode episode:
                record.Kind = "Episode";
                record.SeriesId = episode.SeriesId == Guid.Empty ? null : episode.SeriesId;
                record.SeriesName = episode.SeriesName;
                if (record.Genres.Length == 0 && episode.Series?.Genres is { Length: > 0 } seriesGenres)
                {
                    record.Genres = seriesGenres;
                }

                break;
            case Movie:
                record.Kind = "Movie";
                break;
            case AudioItem audio:
                record.Kind = "Song";
                record.Album = audio.Album;
                var artists = audio.Artists is { Count: > 0 } ? audio.Artists : audio.AlbumArtists;
                record.Artists = artists?.ToArray() ?? Array.Empty<string>();
                break;
            case Video:
                record.Kind = "Video";
                break;
            default:
                return null;
        }

        return record;
    }
}
