using System.Text.Json;

namespace UncheckyNg.Core;

public sealed class ActivityLog
{
    private readonly Lock _lock = new();
    private readonly List<ScanEvent> _events = [];
    private readonly string _logPath;
    private const int MaxInMemory = 500;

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
                var dir = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                var line = JsonSerializer.Serialize(entry) + Environment.NewLine;
                File.AppendAllText(_logPath, line);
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
            try
            {
                if (File.Exists(_logPath))
                    File.Delete(_logPath);
            }
            catch { }
        }
    }

    private void LoadRecent()
    {
        if (!File.Exists(_logPath))
            return;

        try
        {
            var lines = File.ReadAllLines(_logPath);
            for (var i = lines.Length - 1; i >= 0 && _events.Count < MaxInMemory; i--)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                    continue;
                var ev = JsonSerializer.Deserialize<ScanEvent>(lines[i]);
                if (ev is not null)
                    _events.Add(ev);
            }
        }
        catch
        {
            // Ignore corrupted log lines.
        }
    }
}
