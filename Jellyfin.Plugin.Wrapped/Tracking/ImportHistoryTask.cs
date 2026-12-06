using Jellyfin.Plugin.Wrapped.Data;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Wrapped.Tracking;

/// <summary>
/// One-off backfill from Jellyfin's own "played" data. Jellyfin only keeps the
/// last time each item was played, so each played item becomes a single play
/// at that date, counted at its full runtime. Safe to run more than once.
/// </summary>
public class ImportHistoryTask : IScheduledTask
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserDataManager _userDataManager;
    private readonly HistoryStore _store;
    private readonly ILogger<ImportHistoryTask> _logger;

    public ImportHistoryTask(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IUserDataManager userDataManager,
        HistoryStore store,
        ILogger<ImportHistoryTask> logger)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _userDataManager = userDataManager;
        _store = store;
        _logger = logger;
    }

    public string Name => "Import existing watch history";

    public string Key => "WrappedImportHistory";

    public string Description => "Backfills Wrapped from Jellyfin's 'last played' data so plays from before the plugin was installed show up (approximate: one play per item).";

    public string Category => "Wrapped";

    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var users = _userManager.GetUsers().ToList();
        var includeMusic = Plugin.Instance?.Configuration.IncludeMusic ?? true;
        var added = 0;

        for (var i = 0; i < users.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var user = users[i];
            var items = _libraryManager.GetItemList(new InternalItemsQuery(user)
            {
                IsPlayed = true,
                IsFolder = false,
                Recursive = true
            });

            var batch = new List<PlayRecord>();
            foreach (var item in items)
            {
                var data = _userDataManager.GetUserData(user, item);
                if (data?.LastPlayedDate is not { } lastPlayed)
                {
                    continue;
                }

                var runtimeSeconds = item.RunTimeTicks.HasValue
                    ? TimeSpan.FromTicks(item.RunTimeTicks.Value).TotalSeconds
                    : 0;
                var record = RecordFactory.Create(item, user.Id, lastPlayed, runtimeSeconds, imported: true);
                if (record is null || (record.Kind == "Song" && !includeMusic))
                {
                    continue;
                }

                batch.Add(record);
            }

            added += _store.AddRange(batch, skipDuplicates: true);
            progress.Report(100.0 * (i + 1) / users.Count);
        }

        _logger.LogInformation("Wrapped: imported {Count} plays from existing history", added);
        return Task.CompletedTask;
    }

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => Array.Empty<TaskTriggerInfo>();
}
