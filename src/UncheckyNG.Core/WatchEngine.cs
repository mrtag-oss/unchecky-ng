namespace UncheckyNG.Core;

public sealed class WatchEngine : IDisposable
{
    private const int EventDebounceMs = 25;
    private const int MaxPendingHwnds = 64;
    private const int NonInstallerCooldownMs = 250;

    private readonly WindowScanner _scanner;
    private readonly ProcessBlocker? _blocker;
    private readonly ActivityLog _log;
    private readonly Func<AppSettings> _settingsProvider;
    private readonly bool _enableWinEventTrigger;
    private readonly bool _includeOwnProcessInWinEvents;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private WinEventTrigger? _winEvents;

    private readonly Lock _pendingLock = new();
    private readonly Dictionary<nint, bool> _pendingHwnds = [];
    private readonly Dictionary<nint, long> _nonInstallerCooldown = [];
    private readonly Dictionary<string, long> _removalCooldown = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _wakeSignal = new(0, 1);
    private const int RuleRemovalCooldownMs = 30_000;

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

    public WatchEngine(
        WindowScanner scanner,
        ActivityLog log,
        Func<AppSettings> settingsProvider,
        ProcessBlocker? blocker = null,
        bool enableWinEventTrigger = true,
        bool includeOwnProcessInWinEvents = false)
    {
        _scanner = scanner;
        _blocker = blocker;
        _log = log;
        _settingsProvider = settingsProvider;
        _enableWinEventTrigger = enableWinEventTrigger;
        _includeOwnProcessInWinEvents = includeOwnProcessInWinEvents;
    }

    public void Start()
    {
        lock (_lifecycleLock)
        {
            if (_loopTask is not null && !_loopTask.IsCompleted)
                return;

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            if (_enableWinEventTrigger)
            {
                _winEvents = new WinEventTrigger(OnWinEventWindowActivity, _includeOwnProcessInWinEvents);
                _winEvents.Start();
            }
            _loopTask = Task.Run(() => RunLoopAsync(token), token);
        }
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? cts;
        Task? loopTask;
        WinEventTrigger? winEvents;
        lock (_lifecycleLock)
        {
            cts = _cts;
            loopTask = _loopTask;
            winEvents = _winEvents;
            _cts = null;
            _loopTask = null;
            _winEvents = null;
        }

        try { winEvents?.Dispose(); } catch { }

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

    private void OnWinEventWindowActivity(nint rootHwnd, bool forceReclassify)
    {
        if (rootHwnd == 0)
            return;

        var shouldWake = false;
        lock (_pendingLock)
        {
            if (_pendingHwnds.TryGetValue(rootHwnd, out var existingForce))
            {
                if (forceReclassify && !existingForce)
                {
                    _pendingHwnds[rootHwnd] = true;
                    shouldWake = true;
                }
            }
            else if (_pendingHwnds.Count < MaxPendingHwnds)
            {
                _pendingHwnds[rootHwnd] = forceReclassify;
                shouldWake = true;
            }
        }

        if (shouldWake && _wakeSignal.CurrentCount == 0)
        {
            try { _wakeSignal.Release(); }
            catch (SemaphoreFullException) { }
            catch (ObjectDisposedException) { }
        }
    }

    private List<(nint Hwnd, bool ForceReclassify)> DrainPendingHwnds()
    {
        lock (_pendingLock)
        {
            if (_pendingHwnds.Count == 0)
                return [];
            var batch = new List<(nint Hwnd, bool ForceReclassify)>(_pendingHwnds.Count);
            foreach (var kv in _pendingHwnds)
                batch.Add((kv.Key, kv.Value));
            _pendingHwnds.Clear();
            return batch;
        }
    }

    private async Task RunLoopAsync(CancellationToken token)
    {
        var lastFullWindowScan = DateTimeOffset.MinValue;
        var lastBlockScan = DateTimeOffset.MinValue;

        while (!token.IsCancellationRequested)
        {
            var settings = _settingsProvider();
            var windowIntervalMs = Math.Clamp(settings.ScanIntervalMs, 100, 5000);
            var blockIntervalMs = _blocker is { HasActiveRules: true }
                ? Math.Min(200, windowIntervalMs)
                : windowIntervalMs;

            var dirtyHwnds = DrainPendingHwnds();
            var now = DateTimeOffset.UtcNow;

            if (settings.ProtectionEnabled)
            {
                // 1. Process blocker: runs on its 200ms cadence or immediately when a new window event arrives (50ms min gap).
                if (_blocker is { HasActiveRules: true } &&
                    ((now - lastBlockScan).TotalMilliseconds >= blockIntervalMs ||
                     (dirtyHwnds.Count > 0 && (now - lastBlockScan).TotalMilliseconds >= 50)))
                {
                    lastBlockScan = now;
                    try
                    {
                        var blockEvents = _blocker.ScanAndBlockOnce(settings.DryRun, deduplicateDryRun: true);
                        EmitEvents(blockEvents);
                        if (settings.AutoRemoveBlockedApps && !settings.DryRun && blockEvents.Count > 0)
                            ScheduleAutoRemovalForBlockedEvents(blockEvents, token);
                    }
                    catch (Exception ex)
                    {
                        ErrorOccurred?.Invoke(ex);
                    }
                }

                // 2. Full periodic sweep (safety net + closed-window state pruning).
                if ((now - lastFullWindowScan).TotalMilliseconds >= windowIntervalMs)
                {
                    lastFullWindowScan = now;
                    PruneCooldowns();
                    try
                    {
                        var events = _scanner.ScanOnce(settings.DryRun, settings.UserExcludedProcesses);
                        EmitEvents(events);
                    }
                    catch (Exception ex)
                    {
                        ErrorOccurred?.Invoke(ex);
                    }

                    // Also inspect own-process dirty windows when running in WinEvent test mode.
                    if (_includeOwnProcessInWinEvents && dirtyHwnds.Count > 0)
                        ScanDirtyWindows(dirtyHwnds, settings);
                }
                else if (dirtyHwnds.Count > 0)
                {
                    // 3. Fast event-driven targeted scan (~25-50 ms reaction without scanning the whole desktop).
                    ScanDirtyWindows(dirtyHwnds, settings);
                }
            }

            // Compute time until the next scheduled periodic sweep or process-block tick.
            var afterWork = DateTimeOffset.UtcNow;
            var msUntilWindow = Math.Max(10, windowIntervalMs - (int)(afterWork - lastFullWindowScan).TotalMilliseconds);
            var msUntilBlock = _blocker is { HasActiveRules: true }
                ? Math.Max(10, blockIntervalMs - (int)(afterWork - lastBlockScan).TotalMilliseconds)
                : msUntilWindow;
            var waitMs = Math.Min(msUntilWindow, msUntilBlock);

            try
            {
                var wokenByEvent = await _wakeSignal.WaitAsync(waitMs, token);
                if (wokenByEvent)
                {
                    // Short coalesce window: batches burst of 10-20 control creation events from one wizard page into a single scan.
                    await Task.Delay(EventDebounceMs, token);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
        }
    }

    private void ScanDirtyWindows(List<(nint Hwnd, bool ForceReclassify)> hwnds, AppSettings settings)
    {
        var nowTick = Environment.TickCount64;
        foreach (var (hwnd, forceReclassify) in hwnds)
        {
            if (!forceReclassify && _nonInstallerCooldown.TryGetValue(hwnd, out var cooldownUntil) && nowTick < cooldownUntil)
                continue;

            try
            {
                var events = _scanner.TryScanSingleWindow(
                    hwnd,
                    settings.DryRun,
                    settings.UserExcludedProcesses,
                    out var matchedInstaller,
                    out var windowVisible);

                if (!windowVisible)
                {
                    // Window is not visible yet (e.g. initial EVENT_OBJECT_CREATE before ShowWindow):
                    // never cache a negative cooldown so the subsequent EVENT_OBJECT_SHOW scans immediately.
                    _nonInstallerCooldown.Remove(hwnd);
                }
                else if (!matchedInstaller)
                {
                    _nonInstallerCooldown[hwnd] = nowTick + NonInstallerCooldownMs;
                }
                else
                {
                    _nonInstallerCooldown.Remove(hwnd);
                }

                EmitEvents(events);
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke(ex);
            }
        }
    }

    private void PruneCooldowns()
    {
        var nowTick = Environment.TickCount64;

        if (_nonInstallerCooldown.Count > 0)
        {
            var expired = _nonInstallerCooldown.Where(kv => kv.Value <= nowTick).Select(kv => kv.Key).ToList();
            foreach (var k in expired)
                _nonInstallerCooldown.Remove(k);
        }

        lock (_pendingLock)
        {
            if (_removalCooldown.Count > 0)
            {
                var expiredRemovals = _removalCooldown.Where(kv => kv.Value <= nowTick).Select(kv => kv.Key).ToList();
                foreach (var k in expiredRemovals)
                    _removalCooldown.Remove(k);
            }
        }
    }

    private void EmitEvents(IReadOnlyList<ScanEvent> events)
    {
        foreach (var ev in events)
        {
            _log.Add(ev);
            EventDetected?.Invoke(ev);
        }
    }

    private void ScheduleAutoRemovalForBlockedEvents(IReadOnlyList<ScanEvent> blockEvents, CancellationToken token)
    {
        if (_blocker is null)
            return;

        var nowTick = Environment.TickCount64;
        foreach (var ev in blockEvents)
        {
            if (ev.Action != ControlAction.BlockProcess || ev.DryRun || string.IsNullOrWhiteSpace(ev.MatchedRuleId))
                continue;
            // Run removal both when termination succeeded AND when elevated against a Windows service process
            // (so BlockedAppRemover can stop & delete the Windows Service + Scheduled Tasks first!).
            if (!ev.Applied && !ProcessPrivilegeHelper.IsCurrentProcessElevated)
                continue;

            var rule = _blocker.FindActiveRuleById(ev.MatchedRuleId);
            if (rule is null)
                continue;

            var dedupKey = $"{rule.Id}|{ev.TargetImagePath ?? ""}|{ev.TargetMsiPath ?? ""}";
            lock (_pendingLock)
            {
                if (_removalCooldown.TryGetValue(dedupKey, out var until) && nowTick < until)
                    continue;
                _removalCooldown[dedupKey] = nowTick + RuleRemovalCooldownMs;
            }

            var capturedRule = rule;
            var exePath = ev.TargetImagePath;
            var msiPath = ev.TargetMsiPath;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(300, token).ConfigureAwait(false);
                    if (token.IsCancellationRequested)
                        return;

                    var report = BlockedAppRemover.RemoveForRule(
                        capturedRule,
                        blockedExePath: exePath,
                        blockedMsiPath: msiPath,
                        dryRun: false);

                    if (report.Events.Count > 0)
                        EmitEvents(report.Events);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    ErrorOccurred?.Invoke(ex);
                }
            }, token);
        }
    }

    public void Dispose()
    {
        CancellationTokenSource? cts;
        Task? loopTask;
        WinEventTrigger? winEvents;
        lock (_lifecycleLock)
        {
            cts = _cts;
            loopTask = _loopTask;
            winEvents = _winEvents;
            _cts = null;
            _loopTask = null;
            _winEvents = null;
        }
        try { winEvents?.Dispose(); } catch { }
        try { cts?.Cancel(); } catch { }
        if (loopTask is not null)
        {
            try { loopTask.Wait(TimeSpan.FromMilliseconds(500)); } catch { }
        }
        try { cts?.Dispose(); } catch { }
        try { _wakeSignal.Dispose(); } catch { }
    }
}
