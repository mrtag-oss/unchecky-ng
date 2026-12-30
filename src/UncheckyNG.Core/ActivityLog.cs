using System.Text.Json;

namespace UncheckyNG.Core;

public sealed class ActivityLog
{
    private readonly Lock _lock = new();
    private readonly List<ScanEvent> _events = [];
    private readonly string _logPath;
    private bool _dirEnsured;
    private int _appendsSinceTrimCheck;
    private const int MaxInMemory = 500;
    private const long MaxLogFileBytes = 512 * 1024;
    private const int TrimCheckInterval = 64;

    public event Action<ScanEvent>? EntryAdded;

    public ActivityLog(string? logPath = null)
    {
        _logPath = logPath ?? Path.Combine(SettingsStore.GetAppDataDir(), "activity.jsonl");
        LoadRecent();
    }

    public string LogPath => _logPath;

    public IReadOnlyList<ScanEvent> GetEvents()
    {
        lock (_lock)
            return [.. _events];
    }

    public void Add(ScanEvent entry)
    {
        lock (_lock)
        {
            _events.Insert(0, entry);
            if (_events.Count > MaxInMemory)
                _events.RemoveRange(MaxInMemory, _events.Count - MaxInMemory);

            try
            {
                if (!_dirEnsured)
                {
                    var dir = Path.GetDirectoryName(_logPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);
                    _dirEnsured = true;
                }

                var line = JsonSerializer.Serialize(entry) + Environment.NewLine;
                File.AppendAllText(_logPath, line);

                if (++_appendsSinceTrimCheck >= TrimCheckInterval)
                {
                    _appendsSinceTrimCheck = 0;
                    TrimDiskLogIfOversizedLocked();
                }
            }
            catch
            {
                // Ignore disk logging failure to keep monitoring alive.
            }
        }

        EntryAdded?.Invoke(entry);
    }

    public void Clear()
    {
        lock (_lock)
        {
            _events.Clear();
            _appendsSinceTrimCheck = 0;
            try
            {
                if (File.Exists(_logPath))
                    File.Delete(_logPath);
            }
            catch { }
        }
    }

    private void TrimDiskLogIfOversizedLocked(bool force = false)
    {
        try
        {
            var fi = new FileInfo(_logPath);
            if (!fi.Exists || (!force && fi.Length <= MaxLogFileBytes))
                return;

            // Rewrite with the most recent in-memory entries in chronological order.
            var tmpPath = _logPath + ".tmp";
            using (var sw = new StreamWriter(tmpPath, append: false))
            {
                for (var i = _events.Count - 1; i >= 0; i--)
                    sw.WriteLine(JsonSerializer.Serialize(_events[i]));
            }
            File.Move(tmpPath, _logPath, overwrite: true);
        }
        catch { }
    }

    private void LoadRecent()
    {
        if (!File.Exists(_logPath))
            return;

        try
        {
            // Stream line-by-line into a bounded ring buffer so even a huge legacy log file
            // never spikes memory during startup.
            var tail = new Queue<string>(MaxInMemory + 1);
            var totalLines = 0;
            using (var sr = new StreamReader(_logPath))
            {
                string? line;
                while ((line = sr.ReadLine()) is not null)
                {
                    if (string.IsNullOrWhiteSpace(line))
                        continue;
                    totalLines++;
                    if (tail.Count >= MaxInMemory)
                        tail.Dequeue();
                    tail.Enqueue(line);
                }
            }

            var recentLines = tail.ToArray();
            for (var i = recentLines.Length - 1; i >= 0 && _events.Count < MaxInMemory; i--)
            {
                try
                {
                    var ev = JsonSerializer.Deserialize<ScanEvent>(recentLines[i]);
                    if (ev is not null)
                        _events.Add(ev);
                }
                catch
                {
                    // Skip individual corrupted lines instead of discarding the rest of the log.
                }
            }

            if (totalLines > MaxInMemory * 2)
                TrimDiskLogIfOversizedLocked(force: true);
        }
        catch
        {
            // Ignore unreadable log file.
        }
    }
}
