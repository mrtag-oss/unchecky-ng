using System.Runtime.InteropServices;

namespace UncheckyNg.App;

/// <summary>
/// Coordinates single-instance activation so launching UncheckyNg via a Desktop or Start Menu
/// shortcut when it is already running in the tray immediately opens and focuses the existing
/// window instead of displaying an "already running" dialog.
/// </summary>
public sealed class SingleInstanceActivator : IDisposable
{
    public const string DefaultActivateEventName = @"Local\UncheckyNg.ActivateWindow";
    public const string ShowWindowMessageName = "UncheckyNg.ShowExistingWindow";

    private const uint ASFW_ANY = 0xFFFFFFFF;
    private static readonly nint HWND_BROADCAST = new(0xFFFF);

    public static readonly int WmShowExistingWindow = RegisterWindowMessage(ShowWindowMessageName);

    private readonly EventWaitHandle _activateEvent;
    private readonly RegisteredWaitHandle _waitHandle;
    private int _disposed;

    public SingleInstanceActivator(Action onActivateRequested, string eventName = DefaultActivateEventName)
    {
        ArgumentNullException.ThrowIfNull(onActivateRequested);
        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, eventName);
        _waitHandle = ThreadPool.RegisterWaitForSingleObject(
            _activateEvent,
            (_, timedOut) =>
            {
                if (!timedOut && Volatile.Read(ref _disposed) == 0)
                    onActivateRequested();
            },
            state: null,
            millisecondsTimeOutInterval: Timeout.Infinite,
            executeOnlyOnce: false);
    }

    /// <summary>
    /// Signals an already-running UncheckyNg instance to restore and focus its main window.
    /// Returns true if an activation signal was delivered.
    /// </summary>
    public static bool SignalExistingInstance(string eventName = DefaultActivateEventName, bool allowBroadcastFallback = true)
    {
        try { AllowSetForegroundWindow(ASFW_ANY); } catch { }

        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (EventWaitHandle.TryOpenExisting(eventName, out var existing))
                {
                    using (existing)
                    {
                        existing.Set();
                        return true;
                    }
                }
            }
            catch
            {
                // Fall through to WM broadcast (e.g. integrity level / ACL boundary).
                break;
            }

            if (attempt == 0)
                Thread.Sleep(150);
        }

        if (allowBroadcastFallback && WmShowExistingWindow != 0)
        {
            try
            {
                if (PostMessage(HWND_BROADCAST, (uint)WmShowExistingWindow, 0, 0))
                    return true;
            }
            catch { }
        }

        return false;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        try { _waitHandle.Unregister(null); } catch { }
        try { _activateEvent.Dispose(); } catch { }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);
}
