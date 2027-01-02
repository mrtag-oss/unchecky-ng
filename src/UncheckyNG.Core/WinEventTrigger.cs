using System.Runtime.InteropServices;

namespace UncheckyNG.Core;

/// <summary>
/// Out-of-context WinEvent watcher (WINEVENT_OUTOFCONTEXT — zero DLL injection, zero global in-process hooks).
/// Listens for window creation, visibility, title/name, and checkbox/radio state changes on a dedicated
/// idle-sleeping Win32 message thread and emits the owning top-level window handle for instant targeted scanning.
/// </summary>
public sealed class WinEventTrigger : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_OBJECT_CREATE = 0x8000;
    private const uint EVENT_OBJECT_SHOW = 0x8002;
    private const uint EVENT_OBJECT_STATECHANGE = 0x800A;
    private const uint EVENT_OBJECT_NAMECHANGE = 0x800C;

    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    private const int OBJID_WINDOW = 0;
    private const int OBJID_CLIENT = -4;
    private const uint GA_ROOT = 2;
    private const uint WM_QUIT = 0x0012;

    private delegate void WinEventProc(
        nint hWinEventHook,
        uint eventType,
        nint hwnd,
        int idObject,
        int idChild,
        uint idEventThread,
        uint dwmsEventTime);

    private readonly bool _includeOwnProcess;
    private readonly Action<nint, bool> _onTopLevelWindowEvent;
    private readonly WinEventProc _callback; // pinned for native lifetime
    private readonly ManualResetEventSlim _ready = new(false);
    private Thread? _thread;
    private volatile uint _nativeThreadId;
    private int _disposed;

    public WinEventTrigger(Action<nint> onTopLevelWindowEvent, bool includeOwnProcess = false)
        : this((hwnd, _) => onTopLevelWindowEvent(hwnd), includeOwnProcess)
    {
    }

    public WinEventTrigger(Action<nint, bool> onTopLevelWindowEvent, bool includeOwnProcess = false)
    {
        _onTopLevelWindowEvent = onTopLevelWindowEvent;
        _includeOwnProcess = includeOwnProcess;
        _callback = OnWinEvent;
    }

    public void Start()
    {
        if (Volatile.Read(ref _disposed) != 0 || _thread is not null)
            return;

        _thread = new Thread(PumpLoop)
        {
            Name = "UncheckyNG.WinEventTrigger",
            IsBackground = true
        };
        _thread.Start();
        try { _ready.Wait(TimeSpan.FromSeconds(2)); }
        catch (ObjectDisposedException) { }
    }

    private void PumpLoop()
    {
        _nativeThreadId = GetCurrentThreadId();
        // Force creation of the thread message queue before signaling ready.
        PeekMessageW(out _, 0, 0, 0, 0);

        var flags = WINEVENT_OUTOFCONTEXT | (_includeOwnProcess ? 0u : WINEVENT_SKIPOWNPROCESS);
        var hooks = new List<nint>(5);

        void AddHook(uint evt)
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;
            var h = SetWinEventHook(evt, evt, 0, _callback, 0, 0, flags);
            if (h != 0)
                hooks.Add(h);
        }

        AddHook(EVENT_SYSTEM_FOREGROUND);
        AddHook(EVENT_OBJECT_CREATE);
        AddHook(EVENT_OBJECT_SHOW);
        AddHook(EVENT_OBJECT_STATECHANGE);
        AddHook(EVENT_OBJECT_NAMECHANGE);

        try { _ready.Set(); }
        catch (ObjectDisposedException) { }

        try
        {
            while (Volatile.Read(ref _disposed) == 0 && GetMessageW(out var msg, 0, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessageW(ref msg);
            }
        }
        finally
        {
            foreach (var h in hooks)
            {
                try { UnhookWinEvent(h); } catch { }
            }
        }
    }

    private void OnWinEvent(
        nint hWinEventHook,
        uint eventType,
        nint hwnd,
        int idObject,
        int idChild,
        uint idEventThread,
        uint dwmsEventTime)
    {
        if (Volatile.Read(ref _disposed) != 0 || hwnd == 0)
            return;

        if (idObject is not (OBJID_WINDOW or OBJID_CLIENT))
            return;

        var root = GetAncestor(hwnd, GA_ROOT);
        if (root == 0)
            root = hwnd;

        // Visibility, title, and foreground transitions can turn a previously ignored
        // (invisible or untitled) window into a matching installer, so bypass any negative cooldown.
        var forceReclassify = eventType is EVENT_OBJECT_SHOW or EVENT_OBJECT_NAMECHANGE or EVENT_SYSTEM_FOREGROUND;

        try
        {
            _onTopLevelWindowEvent(root, forceReclassify);
        }
        catch
        {
            // Never allow managed exceptions to unwind across native WinEvent callbacks.
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        var tid = _nativeThreadId;
        if (tid != 0)
        {
            try { PostThreadMessageW(tid, WM_QUIT, 0, 0); } catch { }
        }

        try { _thread?.Join(500); } catch { }
        try { _ready.Dispose(); } catch { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public nint hwnd;
        public uint message;
        public nint wParam;
        public nint lParam;
        public uint time;
        public POINT pt;
        public uint lPrivate;
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern nint SetWinEventHook(
        uint eventMin,
        uint eventMax,
        nint hmodWinEventProc,
        WinEventProc lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(nint hWinEventHook);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint hwnd, uint gaFlags);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(out MSG lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool PeekMessageW(out MSG lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern nint DispatchMessageW(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessageW(uint idThread, uint msg, nint wParam, nint lParam);
}
