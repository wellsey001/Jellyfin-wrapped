namespace Jellyfin.Plugin.Wrapped.Data;

/// <summary>
/// One play of one item by one user. Metadata is snapshotted at play time so
/// stats still work if the item is later deleted from the library.
/// </summary>
public sealed class PlayRecord
{
    public Guid UserId { get; set; }

    public Guid ItemId { get; set; }

    public DateTime PlayedAtUtc { get; set; }

    public long WatchedSeconds { get; set; }

    /// <summary>Movie, Episode, Song or Video.</summary>
    public string Kind { get; set; } = "Video";

    public string Title { get; set; } = string.Empty;

    public Guid? SeriesId { get; set; }

    public string? SeriesName { get; set; }

    public string? Album { get; set; }

    public string[] Artists { get; set; } = Array.Empty<string>();

    public string[] Genres { get; set; } = Array.Empty<string>();

    public int? ProductionYear { get; set; }

    /// <summary>True when this came from the one-off import rather than live tracking.</summary>
    public bool Imported { get; set; }

    public string DedupeKey() => $"{UserId:N}|{ItemId:N}|{PlayedAtUtc:O}|{Imported}";
}
