namespace UncheckyNg.Core;

public sealed class WatchEngine : IDisposable
{
    private readonly WindowScanner _scanner;
    private readonly ProcessBlocker? _blocker;
    private readonly ActivityLog _log;
    private readonly Func<AppSettings> _settingsProvider;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    public event Action<ScanEvent>? EventDetected;
    public event Action<Exception>? ErrorOccurred;

    private readonly Lock _lifecycleLock = new();

    public bool IsRunning
    {
        get
        {
            lock (_lifecycleLock)
                return _loopTask is not null && !_loopTask.IsCompleted;
        }
    }

    public WatchEngine(WindowScanner scanner, ActivityLog log, Func<AppSettings> settingsProvider, ProcessBlocker? blocker = null)
    {
        _scanner = scanner;
        _blocker = blocker;
        _log = log;
        _settingsProvider = settingsProvider;
    }

    public void Start()
    {
        lock (_lifecycleLock)
        {
            if (_loopTask is not null && !_loopTask.IsCompleted)
                return;

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _loopTask = Task.Run(() => RunLoopAsync(token), token);
        }
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? cts;
        Task? loopTask;
        lock (_lifecycleLock)
        {
            cts = _cts;
            loopTask = _loopTask;
            _cts = null;
            _loopTask = null;
        }

        if (cts is null)
            return;

        try
        {
            await cts.CancelAsync();
        }
        catch (ObjectDisposedException) { }

        if (loopTask is not null)
        {
            try { await loopTask; }
            catch (OperationCanceledException) { }
        }

        try { cts.Dispose(); }
        catch (ObjectDisposedException) { }
    }

    private async Task RunLoopAsync(CancellationToken token)
    {
        var lastWindowScan = DateTimeOffset.MinValue;

        while (!token.IsCancellationRequested)
        {
            var settings = _settingsProvider();
            var windowIntervalMs = Math.Clamp(settings.ScanIntervalMs, 250, 5000);
            var tickDelayMs = _blocker is { HasActiveRules: true }
                ? Math.Min(200, windowIntervalMs)
                : windowIntervalMs;

            if (settings.ProtectionEnabled)
            {
                if (_blocker is { HasActiveRules: true })
                {
                    try
                    {
                        var blockEvents = _blocker.ScanAndBlockOnce(settings.DryRun, deduplicateDryRun: true);
                        foreach (var ev in blockEvents)
                        {
                            _log.Add(ev);
                            EventDetected?.Invoke(ev);
                        }
                    }
                    catch (Exception ex)
                    {
                        ErrorOccurred?.Invoke(ex);
                    }
                }

                var now = DateTimeOffset.UtcNow;
                if ((now - lastWindowScan).TotalMilliseconds >= windowIntervalMs)
                {
                    lastWindowScan = now;
                    try
                    {
                        var events = _scanner.ScanOnce(settings.DryRun, settings.UserExcludedProcesses);
                        foreach (var ev in events)
                        {
                            _log.Add(ev);
                            EventDetected?.Invoke(ev);
                        }
                    }
                    catch (Exception ex)
                    {
                        ErrorOccurred?.Invoke(ex);
                    }
                }
            }

            try
            {
                await Task.Delay(tickDelayMs, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public void Dispose()
    {
        CancellationTokenSource? cts;
        lock (_lifecycleLock)
        {
            cts = _cts;
            _cts = null;
            _loopTask = null;
        }
        try
        {
            cts?.Cancel();
            cts?.Dispose();
        }
        catch { }
    }
}
