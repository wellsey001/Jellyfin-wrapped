using System.Text.Json;
using MediaBrowser.Controller;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Wrapped.Data;

/// <summary>
/// Append-only play history kept as JSON lines in Jellyfin's data folder
/// (/config/data/wrapped/history.jsonl in Docker), so it survives plugin updates.
/// </summary>
public sealed class HistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly object _lock = new();
    private readonly string _path;
    private readonly ILogger<HistoryStore> _logger;
    private List<PlayRecord>? _records;
    private HashSet<string>? _keys;

    public HistoryStore(IServerApplicationPaths paths, ILogger<HistoryStore> logger)
    {
        _logger = logger;
        var dir = Path.Combine(paths.DataPath, "wrapped");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "history.jsonl");
    }

    public string FilePath => _path;

    public int AddRange(IEnumerable<PlayRecord> records, bool skipDuplicates = false)
    {
        lock (_lock)
        {
            EnsureLoaded();
            var lines = new List<string>();
            foreach (var record in records)
            {
                var key = record.DedupeKey();
                if (skipDuplicates && _keys!.Contains(key))
                {
                    continue;
                }

                _keys!.Add(key);
                _records!.Add(record);
                lines.Add(JsonSerializer.Serialize(record, JsonOptions));
            }

            if (lines.Count > 0)
            {
                File.AppendAllLines(_path, lines);
            }

            return lines.Count;
        }
    }

    public IReadOnlyList<PlayRecord> GetAll()
    {
        lock (_lock)
        {
            EnsureLoaded();
            return _records!.ToList();
        }
    }

    public int RemoveImported()
    {
        lock (_lock)
        {
            EnsureLoaded();
            var removed = _records!.RemoveAll(r => r.Imported);
            if (removed > 0)
            {
                var tmp = _path + ".tmp";
                File.WriteAllLines(tmp, _records!.Select(r => JsonSerializer.Serialize(r, JsonOptions)));
                File.Move(tmp, _path, true);
                _keys = _records!.Select(r => r.DedupeKey()).ToHashSet();
            }

            return removed;
        }
    }

    private void EnsureLoaded()
    {
        if (_records is not null)
        {
            return;
        }

        _records = new List<PlayRecord>();
        _keys = new HashSet<string>();
        if (!File.Exists(_path))
        {
            return;
        }

        var bad = 0;
        foreach (var line in File.ReadLines(_path))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                var record = JsonSerializer.Deserialize<PlayRecord>(line, JsonOptions);
                if (record is not null)
                {
                    _records.Add(record);
                    _keys.Add(record.DedupeKey());
                }
            }
            catch (JsonException)
            {
                bad++;
            }
        }

        if (bad > 0)
        {
            _logger.LogWarning("Wrapped: skipped {Count} unreadable lines in {Path}", bad, _path);
        }
    }
}
