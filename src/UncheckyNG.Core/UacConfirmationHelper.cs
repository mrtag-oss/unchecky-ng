using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace UncheckyNG.Core;

public enum UacConfirmationStatus
{
    Confirmed,
    Cancelled,
    Failed
}

public sealed record UacConfirmationResult(
    UacConfirmationStatus Status,
    int ErrorCode = 0,
    string? ErrorMessage = null
);

/// <summary>
/// Displays a genuine Windows UAC consent prompt before pausing or resuming protection.
/// Uses standard managed <see cref="Process.Start(ProcessStartInfo)"/> with <c>Verb = "runas"</c>
/// when un-elevated, and standard Windows Desktop Shell COM (<c>ShellWindows</c> / <c>IShellDispatch2</c>)
/// to delegate the prompt through Explorer when already running elevated as Administrator —
/// avoiding token-duplication Win32 APIs completely while cryptographically verifying UAC approval
/// via a High-Integrity named <see cref="EventWaitHandle"/>.
/// </summary>
public static class UacConfirmationHelper
{
    public const string ConfirmArg = "--uac-confirm";
    public const string BridgeArg = "--uac-prompt-bridge";
    public const string IdArgPrefix = "--uac-id=";
    public const string ResumeProtectionArg = "--resume-protection";
    public const int ErrorCancelled = 1223;

    private const int ConfirmWaitTimeoutMs = 15_000;
    private const int BridgeWaitTimeoutMs = 130_000;

    private static readonly Guid ClsidShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private static readonly Guid SidTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IidIShellBrowser = new("000214E2-0000-0000-C000-000000000046");
    private static readonly Guid IidIDispatch = new("00020400-0000-0000-C000-000000000046");

    private const int SwcDesktop = 8;
    private const int SwfoNeedDispatch = 1;
    private const uint SvgioBackground = 0;

    public static bool IsHelperArg(string arg) =>
        string.Equals(arg, ConfirmArg, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(arg, BridgeArg, StringComparison.OrdinalIgnoreCase);

    public static bool IsValidNonce(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length != 32)
            return false;
        foreach (var ch in value)
        {
            var isHex = (ch is >= '0' and <= '9') || (ch is >= 'a' and <= 'f') || (ch is >= 'A' and <= 'F');
            if (!isHex)
                return false;
        }
        return true;
    }

    public static string? TryParseNonceArg(string[] args)
    {
        foreach (var arg in args)
        {
            if (arg.StartsWith(IdArgPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var raw = arg[IdArgPrefix.Length..].Trim();
                if (IsValidNonce(raw))
                    return raw.ToUpperInvariant();
            }
        }
        return null;
    }

    public static string BuildOkEventName(string nonce) =>
        $@"Local\UncheckyNG.UacOk.{nonce.ToUpperInvariant()}";

    public static string GetCancelMarkerPath(string nonce) =>
        Path.Combine(Path.GetTempPath(), $"UncheckyNG_uac_{nonce.ToUpperInvariant()}.cancel");

    /// <summary>
    /// Requests a genuine Windows UAC confirmation dialog. Safe to call from a background thread.
    /// </summary>
    public static UacConfirmationResult RequestUacConfirmation(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return new UacConfirmationResult(UacConfirmationStatus.Failed, 2, "Executable path not found.");

        if (!ProcessPrivilegeHelper.IsCurrentProcessElevated)
            return RunManagedRunAs(exePath, ConfirmArg, waitForExit: true);

        return RequestViaDesktopShellBridge(exePath);
    }

    /// <summary>
    /// Prompts UAC via <c>runas</c> to launch a long-lived elevated process (for example, resuming
    /// protection from an un-elevated instance directly into an elevated Administrator instance).
    /// </summary>
    public static UacConfirmationResult TryLaunchElevatedProcess(string exePath, string arguments)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return new UacConfirmationResult(UacConfirmationStatus.Failed, 2, "Executable path not found.");

        return RunManagedRunAs(exePath, arguments, waitForExit: false);
    }

    /// <summary>
    /// Entry point for the elevated <c>--uac-confirm</c> child process.
    /// Signals the parent's High-Integrity confirmation event when a valid nonce is present.
    /// </summary>
    public static int RunElevatedConfirm(string[] args)
    {
        var nonce = TryParseNonceArg(args);
        if (!string.IsNullOrEmpty(nonce))
        {
            try
            {
                using var okEvent = EventWaitHandle.OpenExisting(BuildOkEventName(nonce));
                okEvent.Set();
            }
            catch
            {
                // Parent may have timed out or closed.
            }
        }
        return 0;
    }

    /// <summary>
    /// Entry point for the short-lived Medium-Integrity <c>--uac-prompt-bridge</c> process launched
    /// through Explorer. Launches ONLY its own executable path with <c>--uac-confirm</c>.
    /// </summary>
    public static int RunMediumIntegrityBridge(string[] args)
    {
        var selfPath = Environment.ProcessPath;
        var nonce = TryParseNonceArg(args);
        if (string.IsNullOrWhiteSpace(selfPath) || !File.Exists(selfPath))
        {
            TryWriteCancelMarker(nonce, "2");
            return 2;
        }

        var confirmArgs = string.IsNullOrEmpty(nonce)
            ? ConfirmArg
            : $"{ConfirmArg} {IdArgPrefix}{nonce}";

        var res = RunManagedRunAs(selfPath, confirmArgs, waitForExit: true);
        if (res.Status == UacConfirmationStatus.Confirmed)
            return 0;

        TryWriteCancelMarker(nonce, res.Status == UacConfirmationStatus.Cancelled ? "CANCEL" : $"ERR:{res.ErrorCode}");
        return res.Status == UacConfirmationStatus.Cancelled
            ? ErrorCancelled
            : (res.ErrorCode != 0 ? res.ErrorCode : 1);
    }

    private static UacConfirmationResult RequestViaDesktopShellBridge(string exePath)
    {
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var cancelPath = GetCancelMarkerPath(nonce);
        TryDeleteFileQuiet(cancelPath);

        // Created by the elevated parent with its default High-Integrity DACL, so an un-elevated
        // process cannot open or spoof it — only the genuinely UAC-elevated --uac-confirm child can.
        using var okEvent = new EventWaitHandle(false, EventResetMode.ManualReset, BuildOkEventName(nonce));
        try
        {
            var bridgeArgs = $"{BridgeArg} {IdArgPrefix}{nonce}";
            var launched = LaunchViaDesktopShellSta(exePath, bridgeArgs, out var shellError);
            if (!launched)
                return new UacConfirmationResult(UacConfirmationStatus.Failed, 1, shellError ?? "Failed to request UAC prompt via Windows desktop shell.");

            var deadline = Environment.TickCount64 + BridgeWaitTimeoutMs;
            while (Environment.TickCount64 < deadline)
            {
                if (okEvent.WaitOne(50))
                    return new UacConfirmationResult(UacConfirmationStatus.Confirmed);

                if (File.Exists(cancelPath))
                {
                    var marker = TryReadMarkerQuiet(cancelPath);
                    if (marker.StartsWith("ERR:", StringComparison.OrdinalIgnoreCase) &&
                        int.TryParse(marker[4..], out var errCode) && errCode != ErrorCancelled)
                    {
                        return new UacConfirmationResult(UacConfirmationStatus.Failed, errCode, new Win32Exception(errCode).Message);
                    }
                    return new UacConfirmationResult(UacConfirmationStatus.Cancelled, ErrorCancelled);
                }
            }

            return new UacConfirmationResult(UacConfirmationStatus.Cancelled, ErrorCancelled);
        }
        finally
        {
            TryDeleteFileQuiet(cancelPath);
        }
    }

    private static UacConfirmationResult RunManagedRunAs(string exePath, string arguments, bool waitForExit)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            return RunManagedRunAsSta(exePath, arguments, waitForExit);

        UacConfirmationResult? result = null;
        var sta = new Thread(() => result = RunManagedRunAsSta(exePath, arguments, waitForExit))
        {
            IsBackground = true,
            Name = "UncheckyNG-UAC-STA"
        };
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        return result ?? new UacConfirmationResult(UacConfirmationStatus.Failed, 1, "UAC prompt did not return a result.");
    }

    private static UacConfirmationResult RunManagedRunAsSta(string exePath, string arguments, bool waitForExit)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(exePath, arguments)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty,
                WindowStyle = ProcessWindowStyle.Hidden
            });

            if (proc is null)
                return new UacConfirmationResult(UacConfirmationStatus.Failed, 1, "Failed to start elevated helper process.");

            if (!waitForExit)
                return new UacConfirmationResult(UacConfirmationStatus.Confirmed);

            if (!proc.WaitForExit(ConfirmWaitTimeoutMs))
                return new UacConfirmationResult(UacConfirmationStatus.Failed, 1460, "Timed out waiting for UAC confirmation helper.");

            return proc.ExitCode == 0
                ? new UacConfirmationResult(UacConfirmationStatus.Confirmed)
                : new UacConfirmationResult(UacConfirmationStatus.Failed, proc.ExitCode, $"Confirmation helper exited with code {proc.ExitCode}.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return new UacConfirmationResult(UacConfirmationStatus.Cancelled, ErrorCancelled);
        }
        catch (Win32Exception ex)
        {
            return new UacConfirmationResult(UacConfirmationStatus.Failed, ex.NativeErrorCode, ex.Message);
        }
        catch (Exception ex)
        {
            return new UacConfirmationResult(UacConfirmationStatus.Failed, 1, ex.Message);
        }
    }

    private static bool LaunchViaDesktopShellSta(string exePath, string arguments, out string? errorMessage)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            return LaunchViaDesktopShellCore(exePath, arguments, out errorMessage);

        var ok = false;
        string? err = null;
        var sta = new Thread(() => ok = LaunchViaDesktopShellCore(exePath, arguments, out err))
        {
            IsBackground = true,
            Name = "UncheckyNG-ShellBridge-STA"
        };
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        errorMessage = err;
        return ok;
    }

    private static bool LaunchViaDesktopShellCore(string exePath, string arguments, out string? errorMessage)
    {
        errorMessage = null;
        object? shellWindowsObj = null;
        object? desktopDispatch = null;
        IShellBrowser? shellBrowser = null;
        IShellView? shellView = null;
        object? folderViewObj = null;
        object? shellDispatchObj = null;

        try
        {
            var swType = Type.GetTypeFromCLSID(ClsidShellWindows);
            if (swType is null)
            {
                errorMessage = "Windows ShellWindows COM class is unavailable.";
                return false;
            }

            shellWindowsObj = Activator.CreateInstance(swType);
            if (shellWindowsObj is not IShellWindows shellWindows)
            {
                errorMessage = "Failed to initialize Windows ShellWindows interface.";
                return false;
            }

            object empty1 = Type.Missing;
            object empty2 = Type.Missing;
            desktopDispatch = shellWindows.FindWindowSW(ref empty1, ref empty2, SwcDesktop, out _, SwfoNeedDispatch);
            if (desktopDispatch is not IServiceProvider serviceProvider)
            {
                errorMessage = "Windows desktop shell (explorer.exe) is not available.";
                return false;
            }

            var sid = SidTopLevelBrowser;
            var iidBrowser = IidIShellBrowser;
            var hr = serviceProvider.QueryService(ref sid, ref iidBrowser, out var browserPtr);
            if (hr != 0 || browserPtr == 0)
            {
                errorMessage = $"Unable to query Windows desktop shell browser (0x{hr:X8}).";
                return false;
            }

            try
            {
                shellBrowser = (IShellBrowser)Marshal.GetObjectForIUnknown(browserPtr);
            }
            finally
            {
                Marshal.Release(browserPtr);
            }

            hr = shellBrowser.QueryActiveShellView(out shellView);
            if (hr != 0 || shellView is null)
            {
                errorMessage = $"Unable to query active desktop shell view (0x{hr:X8}).";
                return false;
            }

            var iidDisp = IidIDispatch;
            hr = shellView.GetItemObject(SvgioBackground, ref iidDisp, out folderViewObj);
            if (hr != 0 || folderViewObj is not IShellFolderViewDual folderView)
            {
                errorMessage = $"Unable to acquire desktop shell view dispatch (0x{hr:X8}).";
                return false;
            }

            shellDispatchObj = folderView.Application;
            if (shellDispatchObj is not IShellDispatch2 shellDispatch)
            {
                errorMessage = "Unable to acquire IShellDispatch2 from Windows desktop shell.";
                return false;
            }

            var workDir = Path.GetDirectoryName(exePath) ?? string.Empty;
            shellDispatch.ShellExecute(exePath, arguments, workDir, "open", 0);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
        finally
        {
            ReleaseComQuiet(shellDispatchObj);
            ReleaseComQuiet(folderViewObj);
            ReleaseComQuiet(shellView);
            ReleaseComQuiet(shellBrowser);
            ReleaseComQuiet(desktopDispatch);
            ReleaseComQuiet(shellWindowsObj);
        }
    }

    private static void ReleaseComQuiet(object? obj)
    {
        if (obj is not null && Marshal.IsComObject(obj))
        {
            try { Marshal.ReleaseComObject(obj); } catch { }
        }
    }

    private static void TryWriteCancelMarker(string? nonce, string content)
    {
        if (string.IsNullOrEmpty(nonce))
            return;
        try
        {
            File.WriteAllText(GetCancelMarkerPath(nonce), content);
        }
        catch { }
    }

    private static string TryReadMarkerQuiet(string path)
    {
        try { return File.ReadAllText(path).Trim(); }
        catch { return string.Empty; }
    }

    private static void TryDeleteFileQuiet(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    [ComImport]
    [Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IShellWindows
    {
        [DispId(0x60020008)]
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object FindWindowSW(
            [In] ref object pvarLoc,
            [In] ref object pvarLocRoot,
            [In] int swClass,
            out int pHWND,
            [In] int swfwOptions);
    }

    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(ref Guid guidService, ref Guid riid, out nint ppvObject);
    }

    [ComImport]
    [Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        [PreserveSig] int GetWindow(out nint phwnd);
        [PreserveSig] int ContextSensitiveHelp(bool fEnterMode);
        [PreserveSig] int InsertMenusSB(nint hmenuShared, nint lpMenuWidths);
        [PreserveSig] int SetMenuSB(nint hmenuShared, nint holemenuRes, nint hwndActiveObject);
        [PreserveSig] int RemoveMenusSB(nint hmenuShared);
        [PreserveSig] int SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string? pszStatusText);
        [PreserveSig] int EnableModelessSB(bool fEnable);
        [PreserveSig] int TranslateAcceleratorSB(nint pmsg, ushort wID);
        [PreserveSig] int BrowseObject(nint pidl, uint wFlags);
        [PreserveSig] int GetViewStateStream(uint grfMode, out nint ppStrm);
        [PreserveSig] int GetControlWindow(uint id, out nint lphwnd);
        [PreserveSig] int SendControlMsg(uint id, uint uMsg, nint wParam, nint lParam, out nint pret);
        [PreserveSig] int QueryActiveShellView(out IShellView ppshv);
    }

    [ComImport]
    [Guid("000214E3-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView
    {
        [PreserveSig] int GetWindow(out nint phwnd);
        [PreserveSig] int ContextSensitiveHelp(bool fEnterMode);
        [PreserveSig] int TranslateAccelerator(nint pmsg);
        [PreserveSig] int EnableModeless(bool fEnable);
        [PreserveSig] int UIActivate(uint uState);
        [PreserveSig] int Refresh();
        [PreserveSig] int CreateViewWindow(nint psvPrevious, nint pfs, nint psb, nint prcView, out nint phWnd);
        [PreserveSig] int DestroyViewWindow();
        [PreserveSig] int GetCurrentInfo(nint pfs);
        [PreserveSig] int AddPropertySheetPages(uint dwReserved, nint pfn, nint lparam);
        [PreserveSig] int SaveViewState();
        [PreserveSig] int SelectItem(nint pidlItem, uint uFlags);
        [PreserveSig] int GetItemObject(uint uItem, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    }

    [ComImport]
    [Guid("E7A1AF80-4D96-11CF-960C-0080C7F4EE85")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IShellFolderViewDual
    {
        [DispId(0x60020000)]
        object Application { [return: MarshalAs(UnmanagedType.IDispatch)] get; }
    }

    [ComImport]
    [Guid("A4C6892C-3BA9-11D2-9DEA-00C04FB16162")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IShellDispatch2
    {
        [DispId(0x60030001)]
        void ShellExecute(
            [In, MarshalAs(UnmanagedType.BStr)] string File,
            [In] object vArgs,
            [In] object vDir,
            [In] object vOperation,
            [In] object vShow);
    }
}
