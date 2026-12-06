using System.Collections.Concurrent;
using Jellyfin.Plugin.Wrapped.Configuration;
using Jellyfin.Plugin.Wrapped.Data;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Wrapped.Tracking;

/// <summary>
/// Listens to playback events and records how long each user actually watched
/// (pauses excluded), writing one record when playback stops.
/// </summary>
public sealed class PlaybackTracker : IHostedService
{
    // Progress reports arrive roughly every 10s; anything much longer is a gap, not watching.
    private const double MaxGapSeconds = 120;

    private readonly ISessionManager _sessionManager;
    private readonly HistoryStore _store;
    private readonly ILogger<PlaybackTracker> _logger;
    private readonly ConcurrentDictionary<string, Tracked> _active = new();

    public PlaybackTracker(ISessionManager sessionManager, HistoryStore store, ILogger<PlaybackTracker> logger)
    {
        _sessionManager = sessionManager;
        _store = store;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sessionManager.PlaybackStart += OnPlaybackStart;
        _sessionManager.PlaybackProgress += OnPlaybackProgress;
        _sessionManager.PlaybackStopped += OnPlaybackStopped;
        _logger.LogInformation("Wrapped: tracking playback, history at {Path}", _store.FilePath);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _sessionManager.PlaybackStart -= OnPlaybackStart;
        _sessionManager.PlaybackProgress -= OnPlaybackProgress;
        _sessionManager.PlaybackStopped -= OnPlaybackStopped;
        return Task.CompletedTask;
    }

    private static string Key(PlaybackProgressEventArgs e)
        => $"{e.Session?.Id ?? e.DeviceId}|{e.Item?.Id}";

    private static void Accumulate(Tracked tracked, DateTime now)
    {
        if (!tracked.Paused)
        {
            var delta = (now - tracked.LastUtc).TotalSeconds;
            if (delta > 0)
            {
                tracked.Seconds += Math.Min(delta, MaxGapSeconds);
            }
        }

        tracked.LastUtc = now;
    }

    private void OnPlaybackStart(object? sender, PlaybackProgressEventArgs e)
    {
        if (e.Item is null)
        {
            return;
        }

        _active[Key(e)] = new Tracked { LastUtc = DateTime.UtcNow, Paused = e.IsPaused };
    }

    private void OnPlaybackProgress(object? sender, PlaybackProgressEventArgs e)
    {
        if (e.Item is null)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var tracked = _active.GetOrAdd(Key(e), _ => new Tracked { LastUtc = now, Paused = e.IsPaused });
        lock (tracked)
        {
            Accumulate(tracked, now);
            tracked.Paused = e.IsPaused;
        }
    }

    private void OnPlaybackStopped(object? sender, PlaybackStopEventArgs e)
    {
        try
        {
            if (e.Item is null || !_active.TryRemove(Key(e), out var tracked))
            {
                return;
            }

            var now = DateTime.UtcNow;
            double seconds;
            lock (tracked)
            {
                Accumulate(tracked, now);
                seconds = tracked.Seconds;
            }

            var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
            if (seconds < config.MinimumSecondsToCount)
            {
                return;
            }

            var records = new List<PlayRecord>();
            foreach (var user in e.Users)
            {
                var record = RecordFactory.Create(e.Item, user.Id, now, seconds, imported: false);
                if (record is null || (record.Kind == "Song" && !config.IncludeMusic))
                {
                    continue;
                }

                records.Add(record);
            }

            _store.AddRange(records);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Wrapped: failed to record playback");
        }
    }

    private sealed class Tracked
    {
        public DateTime LastUtc { get; set; }

        public double Seconds { get; set; }

        public bool Paused { get; set; }
    }
}
