using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace UncheckyNG.Core;

/// <summary>
/// Safe, injection-free installer scanner using Win32 window messages (with timeouts),
/// Windows UI Automation API, and visual inspection for custom owner-drawn checkboxes
/// (such as Delphi TACLCheckBox in AIMP).
/// </summary>
public sealed class WindowScanner
{
    private enum TrackedControlMode { Win32, Uia, OwnerDraw, Win32Radio, UiaRadio, WebVisual }

    private sealed record TrackedUncheckedControl(
        TrackedControlMode Mode,
        nint WindowHwnd,
        nint ControlHwnd,
        int ClickX,
        int ClickY,
        string? UiaRuntimeId,
        int StripX = 0,
        int StripY = 0,
        int StripW = 0,
        int StripH = 0
    );

    private sealed record OfferButtonCandidate(
        string Text,
        string NormalizedText,
        nint Hwnd,
        AutomationElement? UiaElement,
        string? UiaRuntimeId
    );

    private sealed class OfferWindowState
    {
        public bool CurrentlyOnOfferPage;
        public string? ActiveOfferKey;
        public bool AwaitingPostOfferPage;
        public bool LastForwardWasSkipAll;
        public string? SkipAllPostOfferHash;
        public bool IsSkippingBackward;
        public int TotalAutoOfferClicks;
        public string? LastNonOfferPageHash;
        public HashSet<string> PreviouslyDeclinedFingerprints { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> PreOfferPageHashes { get; } = new(StringComparer.Ordinal);
        public HashSet<string> PostOfferPageHashes { get; } = new(StringComparer.Ordinal);
    }

    private const int MaxAutoOfferClicksPerWindow = 24;

    private readonly InstallerClassifier _classifier;
    private readonly HashSet<string> _handledControls = new(StringComparer.Ordinal);
    private readonly HashSet<nint> _seenWindows = [];
    private readonly HashSet<string> _warnedUipiControls = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TrackedUncheckedControl> _uncheckedOfferControls = new(StringComparer.Ordinal);
    private readonly HashSet<string> _warnedRecheckedControls = new(StringComparer.Ordinal);
    private readonly Dictionary<nint, long> _offerClickCooldown = [];
    private readonly Dictionary<nint, OfferWindowState> _offerWindowStates = [];
    private readonly Dictionary<nint, long> _embeddedUpdaterLastScan = [];
    private readonly Lock _stateLock = new();
    private static readonly ConcurrentDictionary<int, (string Name, long TickMs)> ProcessNameCache = new();

    public WindowScanner(InstallerClassifier classifier)
    {
        _classifier = classifier;
    }

    public string? LastScanDiagnostic { get; private set; }

    /// <summary>
    /// Minimum delay between consecutive automatic Decline/Skip All clicks on the same installer window,
    /// preventing accidental double-clicks while a WebBrowser/MSHTML wizard transitions between offer pages.
    /// </summary>
    public int OfferClickCooldownMs { get; set; } = 700;

    /// <summary>
    /// Per-window UIA scan throttle for long-running apps in <see cref="RulesConfig.EmbeddedUpdaterProcesses"/>
    /// (such as Zona) so scrolling their main UI never causes excessive UIA tree walks.
    /// </summary>
    public int EmbeddedUpdaterScanCooldownMs { get; set; } = 450;

    public void ResetSessionState()
    {
        lock (_stateLock)
        {
            _handledControls.Clear();
            _seenWindows.Clear();
            _warnedUipiControls.Clear();
            _uncheckedOfferControls.Clear();
            _warnedRecheckedControls.Clear();
            _offerClickCooldown.Clear();
            _offerWindowStates.Clear();
            _embeddedUpdaterLastScan.Clear();
        }
    }

    /// <summary>
    /// Re-applies the safe state to a previously tracked offer checkbox or Custom radio button
    /// (invoked when the user clicks "Uncheck it again" or "Switch back to Custom" on a warning popup).
    /// </summary>
    public bool TryRestoreTrackedControl(string? controlKey) => TryUncheckTrackedControl(controlKey);

    public bool TryUncheckTrackedControl(string? controlKey)
    {
        if (string.IsNullOrWhiteSpace(controlKey))
            return false;

        TrackedUncheckedControl? target;
        lock (_stateLock)
        {
            if (!_uncheckedOfferControls.TryGetValue(controlKey, out target))
                return false;
        }

        var restoredOk = false;
        try
        {
            switch (target.Mode)
            {
                case TrackedControlMode.Win32:
                    if (target.ControlHwnd != 0 && IsWindowVisible(target.ControlHwnd) && IsWindowEnabled(target.ControlHwnd))
                    {
                        if (SendMessageInt(target.ControlHwnd, BM_GETCHECK, 0, 0) == BST_CHECKED)
                            restoredOk = TryUncheckWin32(target.ControlHwnd);
                        else
                            restoredOk = true;
                    }
                    break;

                case TrackedControlMode.Win32Radio:
                    if (target.ControlHwnd != 0 && IsWindowVisible(target.ControlHwnd) && IsWindowEnabled(target.ControlHwnd))
                    {
                        if (SendMessageInt(target.ControlHwnd, BM_GETCHECK, 0, 0) != BST_CHECKED)
                            restoredOk = TrySelectWin32Radio(target.ControlHwnd);
                        else
                            restoredOk = true;
                    }
                    break;

                case TrackedControlMode.OwnerDraw:
                    if (target.ControlHwnd != 0 && IsWindowVisible(target.ControlHwnd) && IsWindowEnabled(target.ControlHwnd))
                    {
                        var visual = CustomCheckBoxInspector.CaptureAndAnalyze(target.ControlHwnd, target.WindowHwnd);
                        if (visual.State == VisualCheckState.Checked)
                            restoredOk = TryUncheckCustomOwnerDrawn(target.ControlHwnd, target.WindowHwnd, visual.ClickX, visual.ClickY);
                        else if (visual.State == VisualCheckState.Unchecked)
                            restoredOk = true;
                    }
                    break;

                case TrackedControlMode.Uia:
                    restoredOk = TryUncheckUiaTracked(target);
                    break;

                case TrackedControlMode.UiaRadio:
                    restoredOk = TrySelectUiaRadioTracked(target);
                    break;

                case TrackedControlMode.WebVisual:
                    restoredOk = TryRestoreWebVisualTracked(target);
                    break;
            }
        }
        catch
        {
            restoredOk = false;
        }

        if (restoredOk)
            ClearRecheckWarning(controlKey);

        return restoredOk;
    }

    public IReadOnlyList<ScanEvent> ScanOnce(bool dryRun, IReadOnlyCollection<string>? userExcludedProcesses = null)
    {
        var results = new List<ScanEvent>();
        var currentHwnds = new HashSet<nint>();
        var procCache = new Dictionary<int, string>();
        var selfPid = Environment.ProcessId;

        var topWindows = EnumerateTopLevelWindows();
        foreach (var hwnd in topWindows)
        {
            currentHwnds.Add(hwnd);
            if (!IsWindowVisible(hwnd))
                continue;

            GetWindowThreadProcessId(hwnd, out var pidUint);
            var pid = (int)pidUint;
            if (pid == 0 || pid == selfPid)
                continue;

            if (!procCache.TryGetValue(pid, out var procName))
            {
                procName = TryGetProcessName(pid);
                procCache[pid] = procName;
            }

            var window = new WindowCandidate(
                hwnd,
                pid,
                procName,
                GetClassNameSafe(hwnd),
                GetWindowTextSafe(hwnd));

            var scanKind = _classifier.ClassifyWindow(window, userExcludedProcesses);
            if (scanKind == WindowScanKind.None)
                continue;

            ScanMatchedWindow(window, scanKind, dryRun, results);
        }

        // Prune tracking keys for closed windows so new windows with recycled HWNDs are fresh.
        lock (_stateLock)
        {
            _seenWindows.RemoveWhere(h => !currentHwnds.Contains(h));
            PruneKeySet(_handledControls, currentHwnds);
            PruneKeySet(_warnedUipiControls, currentHwnds);
            PruneKeySet(_warnedRecheckedControls, currentHwnds);
            PruneKeyDict(_uncheckedOfferControls, currentHwnds);
            foreach (var closedHwnd in _offerClickCooldown.Keys.Where(h => !currentHwnds.Contains(h)).ToList())
                _offerClickCooldown.Remove(closedHwnd);
            foreach (var closedHwnd in _offerWindowStates.Keys.Where(h => !currentHwnds.Contains(h)).ToList())
                _offerWindowStates.Remove(closedHwnd);
            foreach (var closedHwnd in _embeddedUpdaterLastScan.Keys.Where(h => !currentHwnds.Contains(h)).ToList())
                _embeddedUpdaterLastScan.Remove(closedHwnd);
        }

        return results;
    }

    public IReadOnlyList<ScanEvent> ScanSingleWindow(nint hwnd, bool dryRun, IReadOnlyCollection<string>? userExcludedProcesses = null) =>
        TryScanSingleWindow(hwnd, dryRun, userExcludedProcesses, out _);

    public IReadOnlyList<ScanEvent> TryScanSingleWindow(
        nint hwnd,
        bool dryRun,
        IReadOnlyCollection<string>? userExcludedProcesses,
        out bool matchedInstaller) =>
        TryScanSingleWindow(hwnd, dryRun, userExcludedProcesses, out matchedInstaller, out _);

    public IReadOnlyList<ScanEvent> TryScanSingleWindow(
        nint hwnd,
        bool dryRun,
        IReadOnlyCollection<string>? userExcludedProcesses,
        out bool matchedInstaller,
        out bool windowVisible)
    {
        matchedInstaller = false;
        windowVisible = IsWindowVisible(hwnd);
        var results = new List<ScanEvent>();
        if (!windowVisible)
            return results;

        GetWindowThreadProcessId(hwnd, out var pidUint);
        var pid = (int)pidUint;
        if (pid == 0)
            return results;

        var window = new WindowCandidate(
            hwnd,
            pid,
            TryGetProcessName(pid),
            GetClassNameSafe(hwnd),
            GetWindowTextSafe(hwnd));

        var scanKind = _classifier.ClassifyWindow(window, userExcludedProcesses);
        if (scanKind == WindowScanKind.None)
            return results;

        matchedInstaller = true;
        ScanMatchedWindow(window, scanKind, dryRun, results);
        return results;
    }

    private void ScanMatchedWindow(WindowCandidate window, WindowScanKind scanKind, bool dryRun, List<ScanEvent> results)
    {
        var isEmbeddedUpdater = scanKind == WindowScanKind.EmbeddedUpdater;
        if (isEmbeddedUpdater && !dryRun && EmbeddedUpdaterScanCooldownMs > 0)
        {
            var nowTick = Environment.TickCount64;
            lock (_stateLock)
            {
                if (_embeddedUpdaterLastScan.TryGetValue(window.Handle, out var lastTick) &&
                    (nowTick - lastTick) < EmbeddedUpdaterScanCooldownMs)
                {
                    return;
                }
                _embeddedUpdaterLastScan[window.Handle] = nowTick;
            }
        }

        var uipiBlocked = ProcessPrivilegeHelper.IsUipiBlocked(window.ProcessId);

        // Tier 1: Native Win32 buttons/checkboxes/radios (BM_GETCHECK / BM_CLICK).
        var (handledWin32, unhandledWin32, customOwnerDrawnCheckBoxes, labelCandidates, win32Buttons, allChildren, handledOfferTexts) =
            ScanWin32Controls(window, dryRun, uipiBlocked, results);

        // Fast-path: when Tier 1 already handled native Win32 buttons and there are zero interactive/container/custom
        // child windows left (only native Win32 buttons and pure leaf Static/Edit/SysLink labels), skip UIA tree walk.
        HashSet<nint> handledByUia;
        List<OfferButtonCandidate> uiaButtons;
        AutomationElement? rootUia;
        if (handledWin32.Count > 0 &&
            unhandledWin32.Count == 0 &&
            customOwnerDrawnCheckBoxes.Count == 0 &&
            !isEmbeddedUpdater)
        {
            handledByUia = [];
            uiaButtons = [];
            rootUia = null;
        }
        else
        {
            // Tier 2: Windows UI Automation (WPF, Electron, WebView2, WinForms owner-drawn, MSAA/UIA).
            (handledByUia, uiaButtons, rootUia) =
                ScanUiAutomationControls(
                    window,
                    dryRun,
                    uipiBlocked,
                    includeButtons: !isEmbeddedUpdater,
                    handledWin32,
                    unhandledWin32,
                    labelCandidates,
                    handledOfferTexts,
                    results);
        }

        // Tier 2b: CSS-hidden HTML/WebView2 checkboxes (e.g. input[type=checkbox]{display:none} + <label>
        // with SVG/CSS checkmark in Zona's in-app "Зона рекомендует" WebView2 modal or modern web installers)
        // and custom-painted canvases paired with native Static/Label captions.
        var webHosts = CollectVisibleWebHosts(allChildren);
        if (webHosts.Count > 0 || isEmbeddedUpdater)
        {
            ScanWebHiddenCheckBoxOffers(window, dryRun, uipiBlocked, webHosts, labelCandidates, rootUia, handledOfferTexts, results);
        }

        // Tier 3: Custom owner-drawn non-UIA checkboxes (e.g. Delphi TACLCheckBox in AIMP, TAxCheckBox, TRzCheckBox).
        ScanCustomOwnerDrawnCheckBoxes(window, dryRun, uipiBlocked, handledWin32, handledByUia, customOwnerDrawnCheckBoxes, labelCandidates, results);

        // Tier 4: Standalone optional-offer interstitial pages (e.g. uTorrent/DotSetup, OpenCandy, IronSource:
        // McAfee WebAdvisor, Avast, CCleaner) with Skip All / Decline + Accept push buttons (and Back-navigation skip).
        // Disabled on EmbeddedUpdaterProcesses so we never click normal UI buttons inside a running media/utility app.
        if (!isEmbeddedUpdater)
        {
            EvaluateOfferPageButtons(window, dryRun, uipiBlocked, win32Buttons, uiaButtons, labelCandidates, allChildren, rootUia, results);
        }
    }

    private (
        HashSet<nint> Handled,
        List<nint> Unhandled,
        List<nint> CustomCheckBoxes,
        List<AdjacentLabelCandidate> Labels,
        List<OfferButtonCandidate> Win32Buttons,
        List<nint> AllChildren,
        HashSet<string> HandledOfferTexts) ScanWin32Controls(
        WindowCandidate window,
        bool dryRun,
        bool uipiBlocked,
        List<ScanEvent> results)
    {
        var handledHwnds = new HashSet<nint>();
        var unhandledHwnds = new List<nint>();
        var customCheckBoxes = new List<nint>();
        var labelCandidates = new List<AdjacentLabelCandidate>();
        var win32Buttons = new List<OfferButtonCandidate>();
        var handledOfferTexts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var children = EnumerateChildWindows(window.Handle);
        if (children.Count == 0)
            return (handledHwnds, unhandledHwnds, customCheckBoxes, labelCandidates, win32Buttons, children, handledOfferTexts);

        // Group sibling radio buttons by parent window handle.
        var byParent = new Dictionary<nint, List<(nint Hwnd, ControlKind Kind, string Text, bool Checked, bool Enabled, bool Visible, string ClassName)>>();

        foreach (var child in children)
        {
            var cls = GetClassNameSafe(child);
            var isNativeBtnClass = IsNativeWin32ButtonClass(cls);
            var isCustomCbClass = IsCustomCheckBoxClassName(cls);
            var isCustomRbClass = IsCustomRadioButtonClassName(cls);

            if (!isNativeBtnClass && !isCustomCbClass && !isCustomRbClass)
            {
                if (IsWindowVisible(child))
                {
                    if (!IsPureNonToggleWin32Class(cls))
                        unhandledHwnds.Add(child);
                    TryCollectLabelCandidate(child, cls, labelCandidates);
                }
                continue;
            }

            var style = (uint)GetWindowLongPtrSafe(child, GWL_STYLE);
            var btnType = style & BS_TYPEMASK;

            ControlKind kind;
            if (btnType is BS_CHECKBOX or BS_AUTOCHECKBOX or BS_3STATE or BS_AUTO3STATE)
            {
                kind = ControlKind.CheckBox;
            }
            else if (btnType is BS_RADIOBUTTON or BS_AUTORADIOBUTTON)
            {
                kind = ControlKind.RadioButton;
            }
            else if (isNativeBtnClass && btnType is BS_PUSHBUTTON or BS_DEFPUSHBUTTON)
            {
                kind = ControlKind.Button;
            }
            else
            {
                // Owner-drawn or custom non-Win32-BUTTON control (e.g. WinForms FlatStyle.Standard BS_OWNERDRAW,
                // or Delphi TACLCheckBox / TAxCheckBox with style & 0xF == 0): defer to UIA and Tier 3 inspector.
                if (IsWindowVisible(child))
                {
                    unhandledHwnds.Add(child);
                    if (isCustomCbClass)
                        customCheckBoxes.Add(child);
                }
                continue;
            }

            handledHwnds.Add(child);
            var visible = IsWindowVisible(child);
            var enabled = IsWindowEnabled(child);
            var text = GetWindowTextSafe(child);
            var isChecked = false;
            if (kind is ControlKind.CheckBox or ControlKind.RadioButton)
                isChecked = SendMessageInt(child, BM_GETCHECK, 0, 0) == BST_CHECKED;
            else if (kind == ControlKind.Button && visible && enabled && !string.IsNullOrWhiteSpace(text))
                win32Buttons.Add(new OfferButtonCandidate(text, InstallerClassifier.NormalizeText(text), child, null, null));

            var parent = GetParent(child);
            if (!byParent.TryGetValue(parent, out var list))
            {
                list = [];
                byParent[parent] = list;
            }
            list.Add((child, kind, text, isChecked, enabled, visible, cls));
        }

        foreach (var (_, group) in byParent)
        {
            // Resolve adjacent Static/SysLink/RichEdit labels for empty-text checkboxes/radios
            // (used by Zona PartnerPageWithImage, NSIS nsDialogs, and custom Win32 wizards).
            var resolvedGroup = group.Select(c =>
            {
                var resolvedText = c.Text;
                if (string.IsNullOrWhiteSpace(resolvedText) &&
                    c.Visible &&
                    c.Kind is ControlKind.CheckBox or ControlKind.RadioButton &&
                    labelCandidates.Count > 0)
                {
                    resolvedText = FindAdjacentLabelText(c.Hwnd, labelCandidates);
                }
                return (c.Hwnd, c.Kind, Text: resolvedText, c.Checked, c.Enabled, c.Visible, c.ClassName);
            }).ToList();

            var checkedExpressRadio = resolvedGroup.FirstOrDefault(c =>
                c.Kind == ControlKind.RadioButton &&
                c.Checked &&
                _classifier.IsExpressRadioText(c.Text));
            var hasCheckedExpress = checkedExpressRadio.Hwnd != 0;
            var checkedExpressText = hasCheckedExpress ? InstallerClassifier.NormalizeText(checkedExpressRadio.Text) : string.Empty;
            var siblingTexts = resolvedGroup.Select(c => c.Text).ToList();

            foreach (var c in resolvedGroup)
            {
                var sig = $"win32:{c.Kind}:{c.Hwnd}";
                var normalizedText = InstallerClassifier.NormalizeText(c.Text);
                var sessionKey = $"{window.Handle}:{window.ProcessId}:{sig}:{normalizedText}";
                if (c.Kind == ControlKind.CheckBox && !string.IsNullOrWhiteSpace(normalizedText))
                    handledOfferTexts.Add(normalizedText);

                // If UncheckyNG previously unchecked this offer checkbox and it is currently unchecked,
                // reset the re-check warning latch so a future re-check will warn again cleanly.
                if (c.Kind == ControlKind.CheckBox && !c.Checked)
                {
                    ClearRecheckWarning(sessionKey);
                    continue;
                }

                // If UncheckyNG previously selected this Custom radio and it is currently selected,
                // reset the revert warning latch so switching back to Express/Typical warns again cleanly.
                if (c.Kind == ControlKind.RadioButton && c.Checked)
                {
                    ClearRecheckWarning(sessionKey);
                    continue;
                }

                var candidate = new ControlCandidate(
                    sig,
                    c.Kind,
                    c.Text,
                    c.Checked,
                    c.Enabled,
                    c.Visible,
                    c.Hwnd,
                    c.ClassName,
                    siblingTexts,
                    hasCheckedExpress);

                var decision = _classifier.ClassifyControl(window, candidate);
                if (decision.Action == ControlAction.None)
                    continue;

                if (uipiBlocked && !dryRun && decision.Action is ControlAction.Uncheck or ControlAction.SelectCustomOption)
                {
                    if (MarkUipiWarningIfNew(sessionKey))
                        results.Add(CreateUipiBlockedEvent(window, normalizedText, decision));
                    continue;
                }

                if (!MarkIfNew(sessionKey, dryRun))
                {
                    if (!dryRun &&
                        c.Kind == ControlKind.CheckBox &&
                        c.Checked &&
                        decision.Action == ControlAction.Uncheck &&
                        IsTrackedUncheckedOffer(sessionKey) &&
                        MarkRecheckWarningIfNew(sessionKey))
                    {
                        results.Add(CreateRecheckedWarningEvent(window, normalizedText, decision, sessionKey));
                    }
                    else if (!dryRun &&
                        c.Kind == ControlKind.RadioButton &&
                        !c.Checked &&
                        hasCheckedExpress &&
                        decision.Action == ControlAction.SelectCustomOption &&
                        IsTrackedUncheckedOffer(sessionKey) &&
                        MarkRecheckWarningIfNew(sessionKey))
                    {
                        results.Add(CreateCustomRevertedWarningEvent(window, checkedExpressText, normalizedText, decision, sessionKey));
                    }
                    continue;
                }

                var applied = false;
                if (!dryRun)
                {
                    applied = decision.Action switch
                    {
                        ControlAction.Uncheck => TryUncheckWin32(c.Hwnd),
                        ControlAction.SelectCustomOption => TrySelectWin32Radio(c.Hwnd),
                        _ => false
                    };
                    if (applied && decision.Action == ControlAction.Uncheck)
                    {
                        TrackUncheckedOffer(sessionKey, new TrackedUncheckedControl(
                            TrackedControlMode.Win32, window.Handle, c.Hwnd, 0, 0, null));
                    }
                    else if (applied && decision.Action == ControlAction.SelectCustomOption)
                    {
                        TrackUncheckedOffer(sessionKey, new TrackedUncheckedControl(
                            TrackedControlMode.Win32Radio, window.Handle, c.Hwnd, 0, 0, null));
                    }
                }

                results.Add(new ScanEvent(
                    DateTimeOffset.Now,
                    window.ProcessName,
                    window.ProcessId,
                    window.Title,
                    normalizedText,
                    decision.Action,
                    applied,
                    dryRun,
                    decision.Reason,
                    ControlKey: sessionKey));
            }
        }

        return (handledHwnds, unhandledHwnds, customCheckBoxes, labelCandidates, win32Buttons, children, handledOfferTexts);
    }

    private (HashSet<nint> Handled, List<OfferButtonCandidate> UiaButtons, AutomationElement? Root) ScanUiAutomationControls(
        WindowCandidate window,
        bool dryRun,
        bool uipiBlocked,
        bool includeButtons,
        HashSet<nint> handledWin32Hwnds,
        List<nint> unhandledChildHwnds,
        List<AdjacentLabelCandidate> labelCandidates,
        HashSet<string> handledOfferTexts,
        List<ScanEvent> results)
    {
        var handledByUia = new HashSet<nint>();
        var uiaButtons = new List<OfferButtonCandidate>();
        AutomationElement? root = null;

        try
        {
            LastScanDiagnostic = null;
            var candidateElements = new List<AutomationElement>();
            Condition condition = includeButtons
                ? new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                : new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton));

            // Pass 1: UIA tree descendants (finds windowless WPF/Electron/WebView2 controls).
            var pass1Count = 0;
            root = AutomationElement.FromHandle(window.Handle);
            if (root is not null)
            {
                var elements = root.FindAll(TreeScope.Descendants, condition);
                pass1Count = elements.Count;
                foreach (AutomationElement el in elements)
                    candidateElements.Add(el);
            }

            // Pass 2: Direct FromHandle on unhandled visible child HWNDs (works around UIA2
            // skipping nested owner-drawn WinForms/Delphi child HWNDs and ActiveX MSHTML hosts in FindAll).
            foreach (var childHwnd in unhandledChildHwnds)
            {
                try
                {
                    var childEl = AutomationElement.FromHandle(childHwnd);
                    if (childEl is null)
                        continue;

                    candidateElements.Add(childEl);

                    var childCls = GetClassNameSafe(childHwnd);
                    // Always descend into lightweight ActiveX MSHTML hosts; only descend into Chromium hosts
                    // if Pass 1 yielded nothing (avoids walking huge Electron/WebView2 DOMs twice).
                    if (string.Equals(childCls, "Internet Explorer_Server", StringComparison.OrdinalIgnoreCase) ||
                        (pass1Count == 0 && IsEmbeddedWebHostClass(childCls)))
                    {
                        var webElements = childEl.FindAll(TreeScope.Descendants, condition);
                        foreach (AutomationElement webEl in webElements)
                            candidateElements.Add(webEl);
                    }
                }
                catch { }
            }

            var seenRuntimeIds = new HashSet<string>(StringComparer.Ordinal);
            var radioGroups = new Dictionary<string, List<(AutomationElement El, string Text, bool Checked)>>();

            foreach (var el in candidateElements)
            {
                try
                {
                    var hwndInt = el.Current.NativeWindowHandle;
                    var cls = el.Current.ClassName ?? string.Empty;
                    // Skip only native Win32 button HWNDs already inspected in ScanWin32Controls.
                    if (hwndInt != 0 && handledWin32Hwnds.Contains(hwndInt))
                        continue;

                    var ct = el.Current.ControlType;
                    if (ct != ControlType.CheckBox && ct != ControlType.RadioButton && ct != ControlType.Button)
                        continue;

                    var name = el.Current.Name ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(name) && (ct == ControlType.CheckBox || ct == ControlType.RadioButton))
                    {
                        try
                        {
                            var labeledBy = el.Current.LabeledBy;
                            if (labeledBy is not null)
                                name = labeledBy.Current.Name ?? string.Empty;
                        }
                        catch { }

                        if (string.IsNullOrWhiteSpace(name) && hwndInt != 0 && labelCandidates.Count > 0)
                            name = FindAdjacentLabelText(hwndInt, labelCandidates);

                        if (string.IsNullOrWhiteSpace(name))
                            name = TryResolveUiaAdjacentLabel(el);
                    }

                    var enabled = el.Current.IsEnabled;
                    var visible = !el.Current.IsOffscreen;
                    if (!enabled || !visible || string.IsNullOrWhiteSpace(name))
                        continue;

                    var runtimeId = string.Join('.', el.GetRuntimeId());
                    if (!seenRuntimeIds.Add(runtimeId))
                        continue;

                    if (ct == ControlType.CheckBox)
                    {
                        if (!el.TryGetCurrentPattern(TogglePattern.Pattern, out var patObj) || patObj is not TogglePattern toggle)
                            continue;

                        if (hwndInt != 0)
                            handledByUia.Add(hwndInt);

                        var isChecked = toggle.Current.ToggleState == ToggleState.On;
                        var normalizedName = InstallerClassifier.NormalizeText(name);
                        handledOfferTexts.Add(normalizedName);
                        var sessionKey = $"{window.Handle}:{window.ProcessId}:uia:{runtimeId}:{normalizedName}";

                        if (!isChecked)
                        {
                            ClearRecheckWarning(sessionKey);
                            continue;
                        }

                        var candidate = new ControlCandidate(
                            $"uia:cb:{runtimeId}",
                            ControlKind.CheckBox,
                            name,
                            isChecked,
                            enabled,
                            visible,
                            hwndInt,
                            cls,
                            [],
                            false);

                        var decision = _classifier.ClassifyControl(window, candidate);
                        if (decision.Action == ControlAction.None)
                            continue;

                        if (uipiBlocked && !dryRun && decision.Action == ControlAction.Uncheck)
                        {
                            if (MarkUipiWarningIfNew(sessionKey))
                                results.Add(CreateUipiBlockedEvent(window, normalizedName, decision));
                            continue;
                        }

                        if (!MarkIfNew(sessionKey, dryRun))
                        {
                            if (!dryRun &&
                                decision.Action == ControlAction.Uncheck &&
                                IsTrackedUncheckedOffer(sessionKey) &&
                                MarkRecheckWarningIfNew(sessionKey))
                            {
                                results.Add(CreateRecheckedWarningEvent(window, normalizedName, decision, sessionKey));
                            }
                            continue;
                        }

                        var applied = false;
                        if (!dryRun && decision.Action == ControlAction.Uncheck)
                        {
                            applied = TryToggleUiaCheckBoxOff(el, toggle);
                            if (applied)
                            {
                                TrackUncheckedOffer(sessionKey, new TrackedUncheckedControl(
                                    TrackedControlMode.Uia, window.Handle, hwndInt, 0, 0, runtimeId));
                            }
                        }

                        results.Add(new ScanEvent(
                            DateTimeOffset.Now,
                            window.ProcessName,
                            window.ProcessId,
                            window.Title,
                            normalizedName,
                            decision.Action,
                            applied,
                            dryRun,
                            decision.Reason,
                            ControlKey: sessionKey));
                    }
                    else if (ct == ControlType.RadioButton)
                    {
                        if (hwndInt != 0)
                            handledByUia.Add(hwndInt);

                        var parentKey = "root";
                        try
                        {
                            var parent = TreeWalker.ControlViewWalker.GetParent(el);
                            if (parent is not null)
                                parentKey = string.Join('.', parent.GetRuntimeId());
                        }
                        catch { }

                        var selected = false;
                        if (el.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var spObj) && spObj is SelectionItemPattern sp)
                            selected = sp.Current.IsSelected;

                        if (!radioGroups.TryGetValue(parentKey, out var list))
                        {
                            list = [];
                            radioGroups[parentKey] = list;
                        }
                        list.Add((el, name, selected));
                    }
                    else if (ct == ControlType.Button)
                    {
                        var normalizedName = InstallerClassifier.NormalizeText(name);
                        uiaButtons.Add(new OfferButtonCandidate(name, normalizedName, hwndInt, el, runtimeId));

                        var candidate = new ControlCandidate(
                            $"uia:btn:{runtimeId}",
                            ControlKind.Button,
                            name,
                            false,
                            enabled,
                            visible,
                            hwndInt,
                            cls,
                            [],
                            false);

                        var decision = _classifier.ClassifyControl(window, candidate);
                        if (decision.Action != ControlAction.Warn)
                            continue;

                        var sessionKey = $"{window.Handle}:{window.ProcessId}:uia:{runtimeId}:{normalizedName}";
                        if (!MarkIfNew(sessionKey, dryRun))
                            continue;

                        results.Add(new ScanEvent(
                            DateTimeOffset.Now,
                            window.ProcessName,
                            window.ProcessId,
                            window.Title,
                            normalizedName,
                            decision.Action,
                            false,
                            dryRun,
                            decision.Reason));
                    }
                }
                catch (ElementNotAvailableException) { }
                catch (InvalidOperationException) { }
            }

            foreach (var (_, group) in radioGroups)
            {
                // Re-arm warning latch for any tracked Custom radio that is currently selected.
                foreach (var selectedRadio in group.Where(r => r.Checked))
                {
                    try
                    {
                        var selRid = string.Join('.', selectedRadio.El.GetRuntimeId());
                        var selText = InstallerClassifier.NormalizeText(selectedRadio.Text);
                        ClearRecheckWarning($"{window.Handle}:{window.ProcessId}:uia:{selRid}:{selText}");
                    }
                    catch { }
                }

                var checkedExpress = group.FirstOrDefault(r => r.Checked && _classifier.IsExpressRadioText(r.Text));
                if (checkedExpress.El is null)
                    continue;

                var checkedExpressText = InstallerClassifier.NormalizeText(checkedExpress.Text);
                var siblings = group.Select(r => r.Text).ToList();
                foreach (var r in group)
                {
                    if (r.Checked)
                        continue;

                    try
                    {
                        var runtimeId = string.Join('.', r.El.GetRuntimeId());
                        var hwndInt = r.El.Current.NativeWindowHandle;
                        var candidate = new ControlCandidate(
                            $"uia:rb:{runtimeId}",
                            ControlKind.RadioButton,
                            r.Text,
                            false,
                            r.El.Current.IsEnabled,
                            !r.El.Current.IsOffscreen,
                            hwndInt,
                            r.El.Current.ClassName ?? string.Empty,
                            siblings,
                            true);

                        var decision = _classifier.ClassifyControl(window, candidate);
                        if (decision.Action != ControlAction.SelectCustomOption)
                            continue;

                        var normalizedText = InstallerClassifier.NormalizeText(r.Text);
                        var sessionKey = $"{window.Handle}:{window.ProcessId}:uia:{runtimeId}:{normalizedText}";

                        if (uipiBlocked && !dryRun)
                        {
                            if (MarkUipiWarningIfNew(sessionKey))
                                results.Add(CreateUipiBlockedEvent(window, normalizedText, decision));
                            continue;
                        }

                        if (!MarkIfNew(sessionKey, dryRun))
                        {
                            if (!dryRun &&
                                IsTrackedUncheckedOffer(sessionKey) &&
                                MarkRecheckWarningIfNew(sessionKey))
                            {
                                results.Add(CreateCustomRevertedWarningEvent(window, checkedExpressText, normalizedText, decision, sessionKey));
                            }
                            continue;
                        }

                        var applied = false;
                        if (!dryRun && r.El.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var spObj) && spObj is SelectionItemPattern sp)
                        {
                            sp.Select();
                            applied = sp.Current.IsSelected;
                            if (applied)
                            {
                                TrackUncheckedOffer(sessionKey, new TrackedUncheckedControl(
                                    TrackedControlMode.UiaRadio, window.Handle, hwndInt, 0, 0, runtimeId));
                            }
                        }

                        results.Add(new ScanEvent(
                            DateTimeOffset.Now,
                            window.ProcessName,
                            window.ProcessId,
                            window.Title,
                            normalizedText,
                            decision.Action,
                            applied,
                            dryRun,
                            decision.Reason,
                            ControlKey: sessionKey));
                    }
                    catch (ElementNotAvailableException) { }
                    catch (InvalidOperationException) { }
                }
            }
        }
        catch (Exception ex)
        {
            LastScanDiagnostic = $"uiaException={ex.GetType().Name}: {ex.Message}";
            // UIA can throw COMException/ElementNotAvailableException if the installer closes mid-scan.
        }

        return (handledByUia, uiaButtons, root);
    }

    private void ScanWebHiddenCheckBoxOffers(
        WindowCandidate window,
        bool dryRun,
        bool uipiBlocked,
        List<nint> webHosts,
        List<AdjacentLabelCandidate> labelCandidates,
        AutomationElement? rootUia,
        HashSet<string> handledOfferTexts,
        List<ScanEvent> results)
    {
        const int maxTextElements = 350;
        var matchedLabels = new List<(AutomationElement? El, string NormalizedText, ClassificationResult Decision, System.Windows.Rect Rect)>();
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAddCandidate(AutomationElement? el, string? rawName, System.Windows.Rect rect)
        {
            if (string.IsNullOrWhiteSpace(rawName))
                return;

            var normalized = InstallerClassifier.NormalizeText(rawName);
            if (handledOfferTexts.Contains(normalized))
                return;

            if (!_classifier.IsHighConfidenceHiddenOfferLabel(window, normalized, out var decision))
                return;

            if (rect.IsEmpty || rect.Width < 50 || rect.Height < 10 || rect.Height > 85)
                return;

            var dedupKey = $"{normalized}|{(int)rect.Left / 4}|{(int)rect.Top / 4}";
            if (!seenKeys.Add(dedupKey))
                return;

            matchedLabels.Add((el, normalized, decision, rect));
        }

        try
        {
            var textCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
            var containers = new List<AutomationElement>();
            foreach (var webHwnd in webHosts)
            {
                try
                {
                    var webEl = AutomationElement.FromHandle(webHwnd);
                    if (webEl is not null)
                        containers.Add(webEl);
                }
                catch { }
            }

            if (containers.Count == 0)
            {
                var fallbackRoot = rootUia ?? AutomationElement.FromHandle(window.Handle);
                if (fallbackRoot is not null)
                    containers.Add(fallbackRoot);
            }

            var inspected = 0;

            void CollectFromContainer(AutomationElement container)
            {
                var elements = container.FindAll(TreeScope.Descendants, textCond);
                foreach (AutomationElement el in elements)
                {
                    if (++inspected > maxTextElements)
                        break;
                    try
                    {
                        if (!el.Current.IsEnabled || el.Current.IsOffscreen)
                            continue;

                        TryAddCandidate(el, el.Current.Name, el.Current.BoundingRectangle);
                    }
                    catch (ElementNotAvailableException) { }
                    catch (InvalidOperationException) { }
                }
            }

            foreach (var container in containers)
            {
                try { CollectFromContainer(container); }
                catch { }
            }

            // If direct web-host container yielded zero inspected text nodes, fall back once to rootUia.
            if (inspected == 0 && webHosts.Count > 0)
            {
                try
                {
                    var fallbackRoot = rootUia ?? AutomationElement.FromHandle(window.Handle);
                    if (fallbackRoot is not null)
                        CollectFromContainer(fallbackRoot);
                }
                catch { }
            }
        }
        catch { }

        // Also inspect native visible Static/Label child HWNDs (handles SWT/WinForms/Delphi painted
        // checkboxes paired with native text labels, and works around UIA2 skipping child HWNDs in FindAll).
        foreach (var lbl in labelCandidates)
        {
            var rect = new System.Windows.Rect(
                lbl.Rect.Left,
                lbl.Rect.Top,
                Math.Max(0, lbl.Rect.Right - lbl.Rect.Left),
                Math.Max(0, lbl.Rect.Bottom - lbl.Rect.Top));
            TryAddCandidate(null, lbl.Text, rect);
        }

        // Fast-exit: zero PrintWindow / GDI allocations unless an actual high-confidence offer label is visible.
        if (matchedLabels.Count == 0)
            return;

        var windowBuf = CustomCheckBoxInspector.CaptureWindowBuffer(window.Handle);
        if (windowBuf is null)
        {
            if (uipiBlocked && !dryRun)
            {
                foreach (var (_, normalized, decision, _) in matchedLabels)
                {
                    var uipiKey = $"{window.Handle}:{window.ProcessId}:webvis:{normalized}";
                    if (MarkUipiWarningIfNew(uipiKey))
                        results.Add(CreateUipiBlockedEvent(window, normalized, decision));
                }
            }
            return;
        }

        foreach (var (el, normalized, decision, rect) in matchedLabels)
        {
            var lineH = Math.Min((int)Math.Ceiling(rect.Height), 38);
            var centerY = (int)Math.Round(rect.Top + (lineH / 2.0));
            var stripH = Math.Clamp(lineH + 18, 28, 56);
            var stripY = centerY - (stripH / 2);
            var stripW = Math.Clamp((int)Math.Round(lineH * 2.6), 36, 64);

            // Strip A: checkbox rendered immediately to the left of the Text run (most common in Chromium/Zona).
            var stripAX = (int)Math.Floor(rect.Left) - stripW + 2;
            var visual = CustomCheckBoxInspector.AnalyzeCapturedRegion(windowBuf, stripAX, stripY, stripW, stripH);
            var usedStripX = stripAX;

            // Strip B: checkbox rendered inside the left padding of a <label> element.
            if (visual.State == VisualCheckState.Unknown)
            {
                var stripBX = (int)Math.Floor(rect.Left) - 4;
                var insideVisual = CustomCheckBoxInspector.AnalyzeCapturedRegion(windowBuf, stripBX, stripY, stripW, stripH);
                if (insideVisual.State != VisualCheckState.Unknown)
                {
                    visual = insideVisual;
                    usedStripX = stripBX;
                }
            }

            var sessionKey = $"{window.Handle}:{window.ProcessId}:webvis:{normalized}";
            if (visual.State == VisualCheckState.Unchecked)
            {
                ClearRecheckWarning(sessionKey);
                continue;
            }

            if (visual.State != VisualCheckState.Checked)
                continue;

            if (uipiBlocked && !dryRun)
            {
                if (MarkUipiWarningIfNew(sessionKey))
                    results.Add(CreateUipiBlockedEvent(window, normalized, decision));
                continue;
            }

            if (!MarkIfNew(sessionKey, dryRun))
            {
                if (!dryRun &&
                    IsTrackedUncheckedOffer(sessionKey) &&
                    MarkRecheckWarningIfNew(sessionKey))
                {
                    results.Add(CreateRecheckedWarningEvent(window, normalized, decision, sessionKey));
                }
                continue;
            }

            var applied = false;
            if (!dryRun)
            {
                var targetHwnd = ResolveClickTargetHwnd(window.Handle, webHosts, visual.ClickX, visual.ClickY);
                var fallbackLabelX = (int)Math.Floor(rect.Left) + Math.Min(24, Math.Max(8, (int)(rect.Width / 4)));
                applied = TryClickWebVisualCheckBox(
                    window.Handle,
                    targetHwnd,
                    el,
                    visual.ClickX,
                    visual.ClickY,
                    usedStripX,
                    stripY,
                    stripW,
                    stripH,
                    fallbackLabelX,
                    centerY,
                    out var refreshedBuf);

                if (refreshedBuf is not null)
                    windowBuf = refreshedBuf;

                if (applied)
                {
                    TrackUncheckedOffer(sessionKey, new TrackedUncheckedControl(
                        TrackedControlMode.WebVisual,
                        window.Handle,
                        targetHwnd,
                        visual.ClickX,
                        visual.ClickY,
                        null,
                        usedStripX,
                        stripY,
                        stripW,
                        stripH));
                }
            }

            results.Add(new ScanEvent(
                DateTimeOffset.Now,
                window.ProcessName,
                window.ProcessId,
                window.Title,
                normalized,
                ControlAction.Uncheck,
                applied,
                dryRun,
                $"{decision.Reason} [web visual]",
                ControlKey: sessionKey));
        }
    }

    private static bool TryToggleUiaCheckBoxOff(AutomationElement el, TogglePattern toggle)
    {
        try
        {
            if (toggle.Current.ToggleState == ToggleState.Off)
                return true;

            toggle.Toggle();
            if (toggle.Current.ToggleState == ToggleState.Off)
                return true;

            // Chromium / WebView2 executes TogglePattern asynchronously in the renderer process.
            for (var attempt = 0; attempt < 4; attempt++)
            {
                Thread.Sleep(25);
                if (toggle.Current.ToggleState == ToggleState.Off)
                    return true;
            }

            if (el.TryGetCurrentPattern(InvokePattern.Pattern, out var invObj) && invObj is InvokePattern invoke)
            {
                invoke.Invoke();
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    Thread.Sleep(25);
                    if (toggle.Current.ToggleState == ToggleState.Off)
                        return true;
                }
            }
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }
        return false;
    }

    private static string TryResolveUiaAdjacentLabel(AutomationElement el)
    {
        try
        {
            var walker = TreeWalker.ControlViewWalker;
            var elRect = el.Current.BoundingRectangle;

            // 1. Check up to two immediately following siblings (e.g. <input type="checkbox"><span>Offer...</span>).
            var sib = walker.GetNextSibling(el);
            for (var step = 0; step < 2 && sib is not null; step++)
            {
                try
                {
                    var sibCt = sib.Current.ControlType;
                    if (sibCt == ControlType.Text || sibCt == ControlType.Hyperlink ||
                        sibCt == ControlType.Group || sibCt == ControlType.Custom)
                    {
                        var sibName = InstallerClassifier.NormalizeText(sib.Current.Name);
                        if (sibName.Length is >= 2 and <= 260)
                        {
                            var sibRect = sib.Current.BoundingRectangle;
                            if (elRect.IsEmpty || elRect.Height <= 2 || sibRect.IsEmpty ||
                                Math.Abs(sibRect.Top - elRect.Top) <= Math.Max(elRect.Height, 40))
                            {
                                return sibName;
                            }
                        }
                    }
                }
                catch { }
                sib = walker.GetNextSibling(sib);
            }

            // 2. Check a tight wrapper parent (e.g. <label><input type="checkbox">Offer...</label>).
            var parent = walker.GetParent(el);
            if (parent is not null)
            {
                var pRect = parent.Current.BoundingRectangle;
                if (pRect.IsEmpty || pRect.Height <= 90)
                {
                    var parentName = InstallerClassifier.NormalizeText(parent.Current.Name);
                    if (parentName.Length is >= 2 and <= 260)
                        return parentName;

                    // Collect direct Text children only if this wrapper owns a single checkbox.
                    var sb = new StringBuilder(128);
                    var cbCount = 0;
                    var child = walker.GetFirstChild(parent);
                    var seenChildren = 0;
                    while (child is not null && ++seenChildren <= 8)
                    {
                        try
                        {
                            var cCt = child.Current.ControlType;
                            if (cCt == ControlType.CheckBox || cCt == ControlType.RadioButton)
                            {
                                if (++cbCount > 1)
                                    return string.Empty;
                            }
                            else if (cCt == ControlType.Text || cCt == ControlType.Hyperlink)
                            {
                                var part = InstallerClassifier.NormalizeText(child.Current.Name);
                                if (!string.IsNullOrEmpty(part))
                                {
                                    if (sb.Length > 0) sb.Append(' ');
                                    sb.Append(part);
                                }
                            }
                        }
                        catch { }
                        child = walker.GetNextSibling(child);
                    }

                    var combined = sb.ToString().Trim();
                    if (combined.Length is >= 2 and <= 260)
                        return combined;
                }
            }
        }
        catch { }
        return string.Empty;
    }

    private static List<nint> CollectVisibleWebHosts(List<nint> allChildren)
    {
        var hosts = new List<nint>();
        foreach (var child in allChildren)
        {
            if (IsWindowVisible(child) && IsEmbeddedWebHostClass(GetClassNameSafe(child)))
                hosts.Add(child);
        }
        return hosts;
    }

    private static nint ResolveClickTargetHwnd(nint windowHwnd, List<nint> webHosts, int screenX, int screenY)
    {
        foreach (var webHwnd in webHosts)
        {
            if (GetWindowRect(webHwnd, out var rc) &&
                screenX >= rc.Left && screenX < rc.Right &&
                screenY >= rc.Top && screenY < rc.Bottom)
            {
                return webHwnd;
            }
        }

        // Drill down through nested visible enabled child windows inside windowHwnd without crossing process boundaries.
        var current = windowHwnd;
        for (var depth = 0; depth < 8; depth++)
        {
            var pt = new POINT { X = screenX, Y = screenY };
            if (!ScreenToClient(current, ref pt))
                break;
            var child = ChildWindowFromPointEx(current, pt, CWP_SKIPINVISIBLE | CWP_SKIPDISABLED);
            if (child == 0 || child == current)
                break;
            current = child;
        }
        return current;
    }

    private static bool TryInvokeWebLabelOrParent(AutomationElement? el)
    {
        if (el is null)
            return false;

        try
        {
            if (el.TryGetCurrentPattern(InvokePattern.Pattern, out var patObj) && patObj is InvokePattern invoke)
            {
                invoke.Invoke();
                return true;
            }

            var parent = TreeWalker.ControlViewWalker.GetParent(el);
            if (parent is not null)
            {
                var pRect = parent.Current.BoundingRectangle;
                if (!pRect.IsEmpty && pRect.Height <= 72 &&
                    parent.TryGetCurrentPattern(InvokePattern.Pattern, out var pObj) &&
                    pObj is InvokePattern parentInvoke)
                {
                    parentInvoke.Invoke();
                    return true;
                }
            }
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }
        return false;
    }

    private static bool SendClientClickAtScreenPoint(nint targetHwnd, int screenX, int screenY)
    {
        if (targetHwnd == 0 || !IsWindowVisible(targetHwnd))
            return false;

        var pt = new POINT { X = screenX, Y = screenY };
        if (!ScreenToClient(targetHwnd, ref pt))
            return false;

        var lParam = (nint)(((pt.Y & 0xFFFF) << 16) | (pt.X & 0xFFFF));
        PostMessageW(targetHwnd, WM_MOUSEMOVE, 0, lParam);
        PostMessageW(targetHwnd, WM_LBUTTONDOWN, MK_LBUTTON, lParam);
        Thread.Sleep(15);
        PostMessageW(targetHwnd, WM_LBUTTONUP, 0, lParam);
        return true;
    }

    private static bool TryClickWebVisualCheckBox(
        nint topLevelHwnd,
        nint targetHwnd,
        AutomationElement? labelEl,
        int boxClickScreenX,
        int boxClickScreenY,
        int stripX,
        int stripY,
        int stripW,
        int stripH,
        int fallbackLabelScreenX,
        int fallbackLabelScreenY,
        out CapturedWindowBuffer? latestBuffer)
    {
        latestBuffer = null;

        VisualCheckState Reverify(out CapturedWindowBuffer? buf)
        {
            buf = CustomCheckBoxInspector.CaptureWindowBuffer(topLevelHwnd);
            if (buf is null)
                return VisualCheckState.Unknown;
            return CustomCheckBoxInspector.AnalyzeCapturedRegion(buf, stripX, stripY, stripW, stripH).State;
        }

        // Attempt 1: Official UIA InvokePattern on the <label> (or tight parent wrapper) — no mouse messages at all.
        if (TryInvokeWebLabelOrParent(labelEl))
        {
            Thread.Sleep(65);
            var afterInvoke = Reverify(out latestBuffer);
            if (afterInvoke == VisualCheckState.Unchecked)
                return true;
            if (afterInvoke != VisualCheckState.Checked)
                return false;
        }

        // Attempt 2: Direct client click centered on the detected checkbox square (no cursor jump, no focus theft).
        if (SendClientClickAtScreenPoint(targetHwnd, boxClickScreenX, boxClickScreenY))
        {
            Thread.Sleep(65);
            var afterBoxClick = Reverify(out latestBuffer);
            if (afterBoxClick == VisualCheckState.Unchecked)
                return true;
            if (afterBoxClick != VisualCheckState.Checked)
                return false;
        }

        // Attempt 3: Only if the box is still definitively Checked, click the label text itself
        // (covers CSS ::before icons styled with pointer-events: none where only the label receives clicks).
        if (fallbackLabelScreenX > 0 &&
            (Math.Abs(fallbackLabelScreenX - boxClickScreenX) >= 8 || Math.Abs(fallbackLabelScreenY - boxClickScreenY) >= 8) &&
            SendClientClickAtScreenPoint(targetHwnd, fallbackLabelScreenX, fallbackLabelScreenY))
        {
            Thread.Sleep(65);
            var afterLabelClick = Reverify(out latestBuffer);
            return afterLabelClick == VisualCheckState.Unchecked;
        }

        return false;
    }

    private static bool TryRestoreWebVisualTracked(TrackedUncheckedControl target)
    {
        if (target.WindowHwnd == 0 || !IsWindowVisible(target.WindowHwnd) || target.StripW < 14 || target.StripH < 14)
            return false;

        var buf = CustomCheckBoxInspector.CaptureWindowBuffer(target.WindowHwnd);
        if (buf is null)
            return false;

        var visual = CustomCheckBoxInspector.AnalyzeCapturedRegion(buf, target.StripX, target.StripY, target.StripW, target.StripH);
        if (visual.State == VisualCheckState.Unchecked)
            return true;
        if (visual.State != VisualCheckState.Checked)
            return false;

        var clickHwnd = target.ControlHwnd != 0 && IsWindowVisible(target.ControlHwnd)
            ? target.ControlHwnd
            : target.WindowHwnd;

        return TryClickWebVisualCheckBox(
            target.WindowHwnd,
            clickHwnd,
            labelEl: null,
            visual.ClickX,
            visual.ClickY,
            target.StripX,
            target.StripY,
            target.StripW,
            target.StripH,
            fallbackLabelScreenX: 0,
            fallbackLabelScreenY: 0,
            out _);
    }

    private void ScanCustomOwnerDrawnCheckBoxes(
        WindowCandidate window,
        bool dryRun,
        bool uipiBlocked,
        HashSet<nint> handledWin32Hwnds,
        HashSet<nint> handledByUiaHwnds,
        List<nint> customCheckBoxHwnds,
        List<AdjacentLabelCandidate> labelCandidates,
        List<ScanEvent> results)
    {
        foreach (var child in customCheckBoxHwnds)
        {
            if (handledWin32Hwnds.Contains(child) || handledByUiaHwnds.Contains(child))
                continue;

            if (!IsWindowVisible(child) || !IsWindowEnabled(child))
                continue;

            var text = GetWindowTextSafe(child);
            if (string.IsNullOrWhiteSpace(text) && labelCandidates.Count > 0)
                text = FindAdjacentLabelText(child, labelCandidates);
            if (string.IsNullOrWhiteSpace(text))
                continue;

            var cls = GetClassNameSafe(child);
            var sig = $"ownerdraw:cb:{child}";

            // First classify assuming checked=true so we never capture/touch safe checkboxes (EULA, shortcuts, etc.).
            var probe = new ControlCandidate(
                sig,
                ControlKind.CheckBox,
                text,
                IsChecked: true,
                IsEnabled: true,
                IsVisible: true,
                child,
                cls,
                [],
                false);

            var decision = _classifier.ClassifyControl(window, probe);
            if (decision.Action == ControlAction.None)
                continue;

            var normalizedText = InstallerClassifier.NormalizeText(text);
            var sessionKey = $"{window.Handle}:{window.ProcessId}:{sig}:{normalizedText}";

            if (decision.Action == ControlAction.Warn)
            {
                if (!MarkIfNew(sessionKey, dryRun))
                    continue;

                results.Add(new ScanEvent(
                    DateTimeOffset.Now,
                    window.ProcessName,
                    window.ProcessId,
                    window.Title,
                    normalizedText,
                    decision.Action,
                    false,
                    dryRun,
                    decision.Reason));
                continue;
            }

            // Visually confirm whether the owner-drawn checkbox glyph is actually checked before clicking.
            var visual = CustomCheckBoxInspector.CaptureAndAnalyze(child, window.Handle);
            if (visual.State != VisualCheckState.Checked)
            {
                if (visual.State == VisualCheckState.Unchecked)
                    ClearRecheckWarning(sessionKey);

                // If UIPI blocked PrintWindow too (so visual is Unknown) on an elevated installer,
                // still surface a single clear elevation warning for this matched offer checkbox.
                if (uipiBlocked && !dryRun && visual.State == VisualCheckState.Unknown && MarkUipiWarningIfNew(sessionKey))
                    results.Add(CreateUipiBlockedEvent(window, normalizedText, decision));
                continue;
            }

            if (uipiBlocked && !dryRun)
            {
                if (MarkUipiWarningIfNew(sessionKey))
                    results.Add(CreateUipiBlockedEvent(window, normalizedText, decision));
                continue;
            }

            if (!MarkIfNew(sessionKey, dryRun))
            {
                if (!dryRun &&
                    decision.Action == ControlAction.Uncheck &&
                    IsTrackedUncheckedOffer(sessionKey) &&
                    MarkRecheckWarningIfNew(sessionKey))
                {
                    results.Add(CreateRecheckedWarningEvent(window, normalizedText, decision, sessionKey));
                }
                continue;
            }

            var applied = false;
            if (!dryRun)
            {
                applied = TryUncheckCustomOwnerDrawn(child, window.Handle, visual.ClickX, visual.ClickY);
                if (applied && decision.Action == ControlAction.Uncheck)
                {
                    TrackUncheckedOffer(sessionKey, new TrackedUncheckedControl(
                        TrackedControlMode.OwnerDraw, window.Handle, child, visual.ClickX, visual.ClickY, null));
                }
            }

            results.Add(new ScanEvent(
                DateTimeOffset.Now,
                window.ProcessName,
                window.ProcessId,
                window.Title,
                normalizedText,
                decision.Action,
                applied,
                dryRun,
                $"{decision.Reason} [{cls} visual]",
                ControlKey: sessionKey));
        }
    }

    private void EvaluateOfferPageButtons(
        WindowCandidate window,
        bool dryRun,
        bool uipiBlocked,
        List<OfferButtonCandidate> win32Buttons,
        List<OfferButtonCandidate> uiaButtons,
        List<AdjacentLabelCandidate> labelCandidates,
        List<nint> allChildren,
        AutomationElement? rootUia,
        List<ScanEvent> results)
    {
        if (win32Buttons.Count == 0 && uiaButtons.Count == 0)
            return;

        // Merge UIA + Win32 push buttons, preferring UIA when both represent the same HWND.
        var combined = new List<OfferButtonCandidate>(uiaButtons.Count + win32Buttons.Count);
        var seenHwnds = new HashSet<nint>();
        foreach (var btn in uiaButtons)
        {
            if (string.IsNullOrWhiteSpace(btn.NormalizedText))
                continue;
            if (btn.Hwnd != 0)
                seenHwnds.Add(btn.Hwnd);
            combined.Add(btn);
        }
        foreach (var btn in win32Buttons)
        {
            if (string.IsNullOrWhiteSpace(btn.NormalizedText))
                continue;
            if (btn.Hwnd != 0 && !seenHwnds.Add(btn.Hwnd))
                continue;
            combined.Add(btn);
        }

        if (combined.Count == 0)
            return;

        // Fast-exit guard: zero UIA text-collection overhead unless BOTH an Accept-like button
        // AND a Skip All / Decline-like button are simultaneously visible on this page.
        var hasAccept = combined.Any(b => _classifier.IsOfferAcceptButtonText(b.NormalizedText));
        var hasDeclineOrSkip = combined.Any(b =>
            _classifier.IsOfferSkipAllButtonText(b.NormalizedText) ||
            _classifier.IsOfferDeclineButtonText(b.NormalizedText));
        if (combined.Count < 2 || !hasAccept || !hasDeclineOrSkip)
        {
            if (!dryRun)
                RecordNonOfferPage(window, combined, labelCandidates, allChildren, rootUia, knownPageText: null);
            return;
        }

        // Wait out brief transition cooldown before inspecting or clicking a subsequent offer page
        // on the same installer window (e.g. while MSHTML WebBrowser navigates between offers).
        if (!dryRun && IsOfferClickCoolingDown(window.Handle))
            return;

        var pageText = CollectOfferPageText(window.Handle, allChildren, rootUia);
        var buttonTexts = combined.Select(b => b.NormalizedText).ToList();
        var baseDecision = _classifier.ClassifyOfferPageButtons(window, buttonTexts, pageText, preferBackNavigation: false);
        if (baseDecision is null)
        {
            // Protected page (e.g. main app's own EULA with Decline + Accept): record as a normal non-offer page.
            if (!dryRun)
                RecordNonOfferPage(window, combined, labelCandidates, allChildren, rootUia, knownPageText: pageText);
            return;
        }

        // Determine whether the user navigated BACK from a post-offer wizard page onto an already-declined
        // offer screen; if so and a Back button exists on this offer page, click Back to skip past the offer
        // back to the previous window instead of bouncing the user forward again.
        bool preferBack;
        lock (_stateLock)
        {
            var st = GetOrCreateOfferStateLocked(window.Handle);
            var cameFromPostOffer =
                !string.IsNullOrEmpty(st.LastNonOfferPageHash) &&
                st.PostOfferPageHashes.Contains(st.LastNonOfferPageHash);
            var cameFromSkipAllPost =
                !string.IsNullOrEmpty(st.SkipAllPostOfferHash) &&
                string.Equals(st.LastNonOfferPageHash, st.SkipAllPostOfferHash, StringComparison.Ordinal);

            preferBack =
                st.IsSkippingBackward ||
                (cameFromPostOffer && st.PreviouslyDeclinedFingerprints.Contains(baseDecision.OfferFingerprint)) ||
                cameFromSkipAllPost;
        }

        var decision = preferBack
            ? (_classifier.ClassifyOfferPageButtons(window, buttonTexts, pageText, preferBackNavigation: true) ?? baseDecision)
            : baseDecision;

        var targetBtn = combined.FirstOrDefault(b =>
            string.Equals(b.NormalizedText, decision.TargetButtonText, StringComparison.OrdinalIgnoreCase));
        if (targetBtn is null)
            return;

        var pageVisitKey = $"{decision.OfferFingerprint}:{decision.TargetButtonText}";
        var sessionKey = $"{window.Handle}:{window.ProcessId}:offer:{pageVisitKey}";

        if (uipiBlocked && !dryRun)
        {
            if (MarkUipiWarningIfNew(sessionKey))
            {
                results.Add(CreateUipiBlockedEvent(
                    window,
                    decision.OfferDisplayLabel,
                    new ClassificationResult(
                        ControlAction.DeclineOffer,
                        RuleMatchSource.OptionalOfferDeclineButton,
                        decision.Reason,
                        decision.OfferFingerprint)));
            }
            return;
        }

        if (!dryRun)
        {
            lock (_stateLock)
            {
                var st = GetOrCreateOfferStateLocked(window.Handle);
                // Prevent re-clicking the exact same offer page while it is still on screen,
                // while still allowing re-skipping if the user leaves to another page and returns.
                if (st.CurrentlyOnOfferPage &&
                    string.Equals(st.ActiveOfferKey, pageVisitKey, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                if (st.TotalAutoOfferClicks >= MaxAutoOfferClicksPerWindow)
                    return;
            }
        }

        var applied = false;
        if (!dryRun)
        {
            applied = TryClickOfferButton(targetBtn);
            if (applied)
            {
                MarkOfferClickCooldown(window.Handle);
                lock (_stateLock)
                {
                    var st = GetOrCreateOfferStateLocked(window.Handle);
                    st.CurrentlyOnOfferPage = true;
                    st.ActiveOfferKey = pageVisitKey;
                    st.TotalAutoOfferClicks++;
                    st.PreviouslyDeclinedFingerprints.Add(decision.OfferFingerprint);

                    if (decision.IsBackNavigation)
                    {
                        st.IsSkippingBackward = true;
                        st.AwaitingPostOfferPage = false;
                        st.LastForwardWasSkipAll = false;
                        st.SkipAllPostOfferHash = null;
                    }
                    else
                    {
                        st.IsSkippingBackward = false;
                        st.AwaitingPostOfferPage = true;
                        st.LastForwardWasSkipAll = decision.IsSkipAll;
                        st.SkipAllPostOfferHash = null;
                        if (!string.IsNullOrEmpty(st.LastNonOfferPageHash) &&
                            !st.PostOfferPageHashes.Contains(st.LastNonOfferPageHash))
                        {
                            st.PreOfferPageHashes.Add(st.LastNonOfferPageHash);
                        }
                    }
                }
            }
        }

        results.Add(new ScanEvent(
            DateTimeOffset.Now,
            window.ProcessName,
            window.ProcessId,
            window.Title,
            decision.OfferDisplayLabel,
            ControlAction.DeclineOffer,
            applied,
            dryRun,
            decision.Reason,
            ControlKey: sessionKey,
            WindowHandle: (long)window.Handle));
    }

    private void RecordNonOfferPage(
        WindowCandidate window,
        List<OfferButtonCandidate> buttons,
        List<AdjacentLabelCandidate> labelCandidates,
        List<nint> allChildren,
        AutomationElement? rootUia,
        string? knownPageText)
    {
        bool needWebHostHash;
        lock (_stateLock)
        {
            // Only pay for deep web-host text hashing on windows that have actually transitioned through an offer screen.
            needWebHostHash =
                _offerWindowStates.TryGetValue(window.Handle, out var existing) &&
                (existing.AwaitingPostOfferPage || existing.IsSkippingBackward || existing.PreviouslyDeclinedFingerprints.Count > 0);
        }

        var pageHash = ComputeNonOfferPageHash(window, buttons, labelCandidates, allChildren, rootUia, knownPageText, needWebHostHash);

        lock (_stateLock)
        {
            var st = GetOrCreateOfferStateLocked(window.Handle);
            if (st.IsSkippingBackward)
            {
                // Landed back on a real non-offer page before the offer(s).
                if (!st.PostOfferPageHashes.Contains(pageHash))
                    st.PreOfferPageHashes.Add(pageHash);
                st.LastForwardWasSkipAll = false;
                st.SkipAllPostOfferHash = null;
            }
            else if (st.AwaitingPostOfferPage)
            {
                // Landed on the wizard page immediately following an offer decline / Skip All.
                if (!st.PreOfferPageHashes.Contains(pageHash))
                {
                    st.PostOfferPageHashes.Add(pageHash);
                    if (st.LastForwardWasSkipAll)
                        st.SkipAllPostOfferHash = pageHash;
                }
                st.AwaitingPostOfferPage = false;
                st.LastForwardWasSkipAll = false;
            }
            else if (!string.IsNullOrEmpty(st.LastNonOfferPageHash) &&
                     st.PostOfferPageHashes.Contains(st.LastNonOfferPageHash) &&
                     !st.PreOfferPageHashes.Contains(pageHash))
            {
                // Navigating further forward through post-offer wizard pages (e.g. Options -> Advanced).
                st.PostOfferPageHashes.Add(pageHash);
                if (!string.Equals(pageHash, st.SkipAllPostOfferHash, StringComparison.Ordinal))
                    st.SkipAllPostOfferHash = null;
            }

            st.CurrentlyOnOfferPage = false;
            st.ActiveOfferKey = null;
            st.IsSkippingBackward = false;
            st.LastNonOfferPageHash = pageHash;
        }
    }

    private static string ComputeNonOfferPageHash(
        WindowCandidate window,
        List<OfferButtonCandidate> buttons,
        List<AdjacentLabelCandidate> labelCandidates,
        List<nint> allChildren,
        AutomationElement? rootUia,
        string? knownPageText,
        bool allowWebHostDeepScan)
    {
        var sb = new StringBuilder(256);
        sb.Append(InstallerClassifier.NormalizeText(window.Title));
        sb.Append("|B:");
        foreach (var b in buttons.Select(x => x.NormalizedText).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append(b);
            sb.Append(';');
        }

        if (labelCandidates.Count > 0)
        {
            sb.Append("|L:");
            var labelCount = 0;
            foreach (var lbl in labelCandidates)
            {
                var norm = InstallerClassifier.NormalizeText(lbl.Text);
                if (norm.Length < 2)
                    continue;
                sb.Append(norm.Length <= 80 ? norm : norm[..80]);
                sb.Append(';');
                if (++labelCount >= 6)
                    break;
            }
        }
        else if (!string.IsNullOrWhiteSpace(knownPageText))
        {
            sb.Append("|T:");
            var norm = InstallerClassifier.NormalizeText(knownPageText);
            sb.Append(norm.Length <= 256 ? norm : norm[..256]);
        }
        else if (allowWebHostDeepScan)
        {
            // Only fall back to UIA text when there are no Win32 labels, an embedded web host exists,
            // and this window has already shown an optional-offer page.
            var hasWebHost = false;
            foreach (var child in allChildren)
            {
                if (IsWindowVisible(child) && IsEmbeddedWebHostClass(GetClassNameSafe(child)))
                {
                    hasWebHost = true;
                    break;
                }
            }

            if (hasWebHost)
            {
                var webText = CollectOfferPageText(window.Handle, allChildren, rootUia);
                if (!string.IsNullOrWhiteSpace(webText))
                {
                    sb.Append("|T:");
                    sb.Append(webText.Length <= 256 ? webText : webText[..256]);
                }
            }
        }

        unchecked
        {
            uint h = 2166136261;
            for (var i = 0; i < sb.Length; i++)
                h = (h ^ char.ToLowerInvariant(sb[i])) * 16777619;
            return h.ToString("X8");
        }
    }

    private OfferWindowState GetOrCreateOfferStateLocked(nint windowHwnd)
    {
        if (!_offerWindowStates.TryGetValue(windowHwnd, out var st))
        {
            st = new OfferWindowState();
            _offerWindowStates[windowHwnd] = st;
        }
        return st;
    }

    private static string CollectOfferPageText(nint windowHwnd, List<nint> allChildren, AutomationElement? rootUia)
    {
        const int maxTotalChars = 8192;
        var sb = new StringBuilder(1024);
        var seenChunks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AppendChunk(string? raw)
        {
            if (sb.Length >= maxTotalChars || string.IsNullOrWhiteSpace(raw))
                return;
            var cleaned = InstallerClassifier.NormalizeText(raw);
            if (cleaned.Length < 2 || !seenChunks.Add(cleaned))
                return;
            if (sb.Length > 0)
                sb.Append(' ');
            var remaining = maxTotalChars - sb.Length;
            sb.Append(cleaned.Length <= remaining ? cleaned : cleaned[..remaining]);
        }

        // 1. Native Win32 visible text controls (Static, SysLink, RichEdit, Label, Edit) — no height cap.
        var webHostHwnds = new List<nint>();
        foreach (var child in allChildren)
        {
            if (!IsWindowVisible(child))
                continue;

            var cls = GetClassNameSafe(child);
            if (IsEmbeddedWebHostClass(cls))
            {
                webHostHwnds.Add(child);
                continue;
            }

            if (IsLabelClassName(cls) ||
                string.Equals(cls, "Edit", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains(".EDIT.", StringComparison.OrdinalIgnoreCase))
            {
                AppendChunk(GetWindowTextSafe(child));
                if (sb.Length >= maxTotalChars)
                    break;
            }
        }

        // 2. Direct UIA inspection of embedded browser hosts (e.g. Internet Explorer_Server in uTorrent/DotSetup
        // WebBrowser, Chrome_RenderWidgetHostHWND in WebView2/Electron) using TextPattern.
        foreach (var webHwnd in webHostHwnds)
        {
            if (sb.Length >= maxTotalChars)
                break;
            try
            {
                var webEl = AutomationElement.FromHandle(webHwnd);
                if (webEl is not null)
                    ExtractUiaElementText(webEl, AppendChunk, maxElements: 40);
            }
            catch { }
        }

        // 3. Window-level UIA Document / Text / Hyperlink / Edit elements (WPF, Electron, WebBrowser, WinForms).
        if (sb.Length < maxTotalChars)
        {
            try
            {
                var root = rootUia ?? AutomationElement.FromHandle(windowHwnd);
                if (root is not null)
                    ExtractUiaElementText(root, AppendChunk, maxElements: 80);
            }
            catch { }
        }

        return sb.ToString();
    }

    private static void ExtractUiaElementText(AutomationElement container, Action<string?> appendChunk, int maxElements)
    {
        // First check if container itself exposes TextPattern (e.g. Internet Explorer_Server document root).
        TryReadTextPattern(container, appendChunk);

        var textCond = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));

        var elements = container.FindAll(TreeScope.Descendants, textCond);
        var count = 0;
        foreach (AutomationElement el in elements)
        {
            if (++count > maxElements)
                break;
            try
            {
                var ct = el.Current.ControlType;
                if (ct == ControlType.Document)
                {
                    TryReadTextPattern(el, appendChunk);
                    appendChunk(el.Current.Name);
                    continue;
                }

                if (el.Current.IsOffscreen)
                    continue;

                if (ct == ControlType.Edit)
                {
                    if (!TryReadTextPattern(el, appendChunk) &&
                        el.TryGetCurrentPattern(ValuePattern.Pattern, out var vpObj) &&
                        vpObj is ValuePattern vp)
                    {
                        appendChunk(vp.Current.Value);
                    }
                }

                appendChunk(el.Current.Name);
            }
            catch (ElementNotAvailableException) { }
            catch (InvalidOperationException) { }
        }
    }

    private static bool TryReadTextPattern(AutomationElement el, Action<string?> appendChunk)
    {
        try
        {
            if (el.TryGetCurrentPattern(TextPattern.Pattern, out var tpObj) && tpObj is TextPattern tp)
            {
                var docText = tp.DocumentRange?.GetText(4096);
                if (!string.IsNullOrWhiteSpace(docText))
                {
                    appendChunk(docText);
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    private bool IsOfferClickCoolingDown(nint windowHwnd)
    {
        var cooldown = OfferClickCooldownMs;
        if (cooldown <= 0)
            return false;

        lock (_stateLock)
        {
            return _offerClickCooldown.TryGetValue(windowHwnd, out var lastTick) &&
                   (Environment.TickCount64 - lastTick) < cooldown;
        }
    }

    private void MarkOfferClickCooldown(nint windowHwnd)
    {
        lock (_stateLock)
            _offerClickCooldown[windowHwnd] = Environment.TickCount64;
    }

    private static bool TryClickOfferButton(OfferButtonCandidate button)
    {
        // 1. Prefer UIA InvokePattern (works cleanly for WinForms FlatStyle.Flat, WPF, MSHTML/WebView2 DOM,
        // and native Win32 buttons without stealing focus or moving the mouse cursor).
        if (button.UiaElement is not null)
        {
            try
            {
                if (button.UiaElement.TryGetCurrentPattern(InvokePattern.Pattern, out var patObj) &&
                    patObj is InvokePattern invoke)
                {
                    invoke.Invoke();
                    return true;
                }
            }
            catch { }
        }

        if (button.Hwnd != 0 && IsWindowVisible(button.Hwnd) && IsWindowEnabled(button.Hwnd))
        {
            // 2. Try UIA InvokePattern via HWND (MSAA accDoDefaultAction works reliably even on inactive dialogs).
            try
            {
                var el = AutomationElement.FromHandle(button.Hwnd);
                if (el is not null &&
                    el.TryGetCurrentPattern(InvokePattern.Pattern, out var patObj) &&
                    patObj is InvokePattern invoke)
                {
                    invoke.Invoke();
                    return true;
                }
            }
            catch { }

            // 3. Fallback to Win32 BM_CLICK with timeout guard.
            if (SendMessageTimeoutW(button.Hwnd, BM_CLICK, 0, 0, SMTO_ABORTIFHUNG, 300, out _) != 0)
                return true;
        }

        return false;
    }

    private static ScanEvent CreateUipiBlockedEvent(WindowCandidate window, string controlText, ClassificationResult decision) =>
        new(
            DateTimeOffset.Now,
            window.ProcessName,
            window.ProcessId,
            window.Title,
            controlText,
            ControlAction.Warn,
            Applied: false,
            DryRun: false,
            Reason: $"UIPI blocked: installer runs as Administrator — restart UncheckyNG as Administrator ({decision.Reason})",
            RequiresElevation: true);

    private static ScanEvent CreateRecheckedWarningEvent(
        WindowCandidate window, string controlText, ClassificationResult decision, string sessionKey) =>
        new(
            DateTimeOffset.Now,
            window.ProcessName,
            window.ProcessId,
            window.Title,
            controlText,
            ControlAction.WarnRechecked,
            Applied: false,
            DryRun: false,
            Reason: $"Previously unchecked offer checkbox was re-checked ({decision.Reason})",
            RequiresElevation: false,
            ControlKey: sessionKey,
            WindowHandle: (long)window.Handle);

    private static ScanEvent CreateCustomRevertedWarningEvent(
        WindowCandidate window, string expressText, string customText, ClassificationResult decision, string sessionKey) =>
        new(
            DateTimeOffset.Now,
            window.ProcessName,
            window.ProcessId,
            window.Title,
            string.IsNullOrWhiteSpace(expressText) ? customText : expressText,
            ControlAction.WarnCustomReverted,
            Applied: false,
            DryRun: false,
            Reason: $"Switched back from '{customText}' to '{expressText}' ({decision.Reason})",
            RequiresElevation: false,
            ControlKey: sessionKey,
            WindowHandle: (long)window.Handle);

    private bool MarkIfNew(string sessionKey, bool dryRun)
    {
        if (dryRun)
            return true;

        lock (_stateLock)
            return _handledControls.Add(sessionKey);
    }

    private void TrackUncheckedOffer(string sessionKey, TrackedUncheckedControl target)
    {
        lock (_stateLock)
        {
            _uncheckedOfferControls[sessionKey] = target;
            _warnedRecheckedControls.Remove(sessionKey);
        }
    }

    private bool IsTrackedUncheckedOffer(string sessionKey)
    {
        lock (_stateLock)
            return _uncheckedOfferControls.ContainsKey(sessionKey);
    }

    private bool MarkRecheckWarningIfNew(string sessionKey)
    {
        lock (_stateLock)
            return _warnedRecheckedControls.Add(sessionKey);
    }

    private void ClearRecheckWarning(string sessionKey)
    {
        lock (_stateLock)
            _warnedRecheckedControls.Remove(sessionKey);
    }

    private bool MarkUipiWarningIfNew(string sessionKey)
    {
        lock (_stateLock)
            return _warnedUipiControls.Add(sessionKey);
    }

    private static bool TryUncheckUiaTracked(TrackedUncheckedControl target)
    {
        AutomationElement? el = null;
        if (target.ControlHwnd != 0)
        {
            try { el = AutomationElement.FromHandle(target.ControlHwnd); } catch { }
        }

        if (el is null && target.WindowHwnd != 0 && !string.IsNullOrEmpty(target.UiaRuntimeId))
        {
            try
            {
                var root = AutomationElement.FromHandle(target.WindowHwnd);
                if (root is not null)
                {
                    var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox);
                    foreach (AutomationElement candidate in root.FindAll(TreeScope.Descendants, cond))
                    {
                        try
                        {
                            if (string.Equals(string.Join('.', candidate.GetRuntimeId()), target.UiaRuntimeId, StringComparison.Ordinal))
                            {
                                el = candidate;
                                break;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        if (el is null)
            return false;

        if (!el.TryGetCurrentPattern(TogglePattern.Pattern, out var patObj) || patObj is not TogglePattern toggle)
            return false;

        if (toggle.Current.ToggleState == ToggleState.Off)
            return true;

        return TryToggleUiaCheckBoxOff(el, toggle);
    }

    private static bool TrySelectUiaRadioTracked(TrackedUncheckedControl target)
    {
        AutomationElement? el = null;
        if (target.ControlHwnd != 0)
        {
            try { el = AutomationElement.FromHandle(target.ControlHwnd); } catch { }
        }

        if (el is null && target.WindowHwnd != 0 && !string.IsNullOrEmpty(target.UiaRuntimeId))
        {
            try
            {
                var root = AutomationElement.FromHandle(target.WindowHwnd);
                if (root is not null)
                {
                    var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton);
                    foreach (AutomationElement candidate in root.FindAll(TreeScope.Descendants, cond))
                    {
                        try
                        {
                            if (string.Equals(string.Join('.', candidate.GetRuntimeId()), target.UiaRuntimeId, StringComparison.Ordinal))
                            {
                                el = candidate;
                                break;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        if (el is null)
            return false;

        if (!el.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var spObj) || spObj is not SelectionItemPattern sp)
            return false;

        if (sp.Current.IsSelected)
            return true;

        sp.Select();
        return sp.Current.IsSelected;
    }

    private static void PruneKeySet(HashSet<string> keys, HashSet<nint> currentHwnds)
    {
        keys.RemoveWhere(key =>
        {
            var sep = key.IndexOf(':');
            if (sep <= 0 || !long.TryParse(key.AsSpan(0, sep), out var hVal))
                return true;
            return !currentHwnds.Contains((nint)hVal);
        });
    }

    private static void PruneKeyDict<T>(Dictionary<string, T> dict, HashSet<nint> currentHwnds)
    {
        var toRemove = new List<string>();
        foreach (var key in dict.Keys)
        {
            var sep = key.IndexOf(':');
            if (sep <= 0 || !long.TryParse(key.AsSpan(0, sep), out var hVal) || !currentHwnds.Contains((nint)hVal))
                toRemove.Add(key);
        }
        foreach (var k in toRemove)
            dict.Remove(k);
    }

    private static bool TryUncheckWin32(nint hwnd)
    {
        // BM_CLICK triggers normal BN_CLICKED handlers in Inno/NSIS/MSI/Delphi installers.
        SendMessageInt(hwnd, BM_CLICK, 0, 0);
        if (SendMessageInt(hwnd, BM_GETCHECK, 0, 0) == BST_UNCHECKED)
            return true;

        // Fallback (also handles 3-state checkboxes landing on BST_INDETERMINATE):
        SendMessageInt(hwnd, BM_SETCHECK, BST_UNCHECKED, 0);
        var parent = GetParent(hwnd);
        var id = GetDlgCtrlID(hwnd);
        if (parent != 0)
            SendMessageInt(parent, WM_COMMAND, (nint)((BN_CLICKED << 16) | (id & 0xFFFF)), hwnd);

        return SendMessageInt(hwnd, BM_GETCHECK, 0, 0) == BST_UNCHECKED;
    }

    private static bool TrySelectWin32Radio(nint hwnd)
    {
        SendMessageInt(hwnd, BM_CLICK, 0, 0);
        return SendMessageInt(hwnd, BM_GETCHECK, 0, 0) == BST_CHECKED;
    }

    private static bool TryUncheckCustomOwnerDrawn(nint controlHwnd, nint topLevelHwnd, int clickX, int clickY)
    {
        // Send WM_MOUSEMOVE + WM_LBUTTONDOWN + WM_LBUTTONUP directly to the control's checkbox rect.
        // Works cleanly for Delphi TACLCheckBox (AIMP) and similar TCustomControl checkboxes without
        // moving the mouse cursor, stealing focus, or injecting DLLs.
        var lParam = (nint)(((clickY & 0xFFFF) << 16) | (clickX & 0xFFFF));
        PostMessageW(controlHwnd, WM_MOUSEMOVE, 0, lParam);
        PostMessageW(controlHwnd, WM_LBUTTONDOWN, MK_LBUTTON, lParam);
        Thread.Sleep(15);
        PostMessageW(controlHwnd, WM_LBUTTONUP, 0, lParam);
        Thread.Sleep(40);

        var after = CustomCheckBoxInspector.CaptureAndAnalyze(controlHwnd, topLevelHwnd);
        if (after.State == VisualCheckState.Unchecked)
            return true;

        // Only try BM_CLICK fallback if the box is still definitively checked.
        if (after.State == VisualCheckState.Checked)
        {
            SendMessageInt(controlHwnd, BM_CLICK, 0, 0);
            Thread.Sleep(40);
            var afterFallback = CustomCheckBoxInspector.CaptureAndAnalyze(controlHwnd, topLevelHwnd);
            return afterFallback.State == VisualCheckState.Unchecked;
        }

        return false;
    }

    private static bool IsPureNonToggleWin32Class(string cls) =>
        cls.Equals("Static", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("SysLink", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("ScrollBar", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("msctls_progress32", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("ToolTips_class32", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("SysHeader32", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("TNewStaticText", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("TBitmapImage", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("TBevel", StringComparison.OrdinalIgnoreCase) ||
        cls.Contains(".STATIC.", StringComparison.OrdinalIgnoreCase) ||
        cls.Contains(".EDIT.", StringComparison.OrdinalIgnoreCase) ||
        cls.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
        cls.StartsWith("RICHEDIT", StringComparison.OrdinalIgnoreCase);

    private static bool IsNativeWin32ButtonClass(string cls) =>
        string.Equals(cls, "Button", StringComparison.OrdinalIgnoreCase) ||
        cls.Contains(".BUTTON.", StringComparison.OrdinalIgnoreCase);

    private static bool IsCustomCheckBoxClassName(string cls) =>
        cls.Contains("CheckBox", StringComparison.OrdinalIgnoreCase) &&
        !cls.Contains("CheckList", StringComparison.OrdinalIgnoreCase);

    private static bool IsCustomRadioButtonClassName(string cls) =>
        cls.Contains("RadioButton", StringComparison.OrdinalIgnoreCase);

    private static bool IsLabelClassName(string cls) =>
        string.Equals(cls, "Static", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(cls, "SysLink", StringComparison.OrdinalIgnoreCase) ||
        cls.Contains(".STATIC.", StringComparison.OrdinalIgnoreCase) ||
        cls.Contains("RichEdit", StringComparison.OrdinalIgnoreCase) ||
        cls.Contains("Label", StringComparison.OrdinalIgnoreCase);

    private static bool IsEmbeddedWebHostClass(string cls) =>
        string.Equals(cls, "Internet Explorer_Server", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(cls, "Chrome_RenderWidgetHostHWND", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(cls, "Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase);

    private readonly record struct AdjacentLabelCandidate(nint Handle, RECT Rect, string Text);

    private static void TryCollectLabelCandidate(nint hwnd, string cls, List<AdjacentLabelCandidate> output)
    {
        if (!IsLabelClassName(cls))
            return;

        if (!GetWindowRect(hwnd, out var rc))
            return;

        var width = rc.Right - rc.Left;
        var height = rc.Bottom - rc.Top;
        // Skip tiny icons/separators and giant full-dialog container/banner frames.
        if (width < 20 || height < 10 || height > 150)
            return;

        var text = GetWindowTextSafe(hwnd);
        if (string.IsNullOrWhiteSpace(text))
            return;

        output.Add(new AdjacentLabelCandidate(hwnd, rc, text));
    }

    private static string FindAdjacentLabelText(nint controlHwnd, List<AdjacentLabelCandidate> labels)
    {
        if (!GetWindowRect(controlHwnd, out var cbRect))
            return string.Empty;

        var cbHeight = cbRect.Bottom - cbRect.Top;
        var cbWidth = cbRect.Right - cbRect.Left;
        if (cbWidth <= 0 || cbHeight <= 0)
            return string.Empty;

        var bestScore = int.MaxValue;
        var bestText = string.Empty;

        foreach (var lbl in labels)
        {
            if (lbl.Handle == controlHwnd)
                continue;

            var horizontalGap = lbl.Rect.Left - cbRect.Right;
            // Label must sit immediately to the right of the checkbox (allow slight overlap up to 48px gap for high DPI).
            if (horizontalGap < -8 || horizontalGap > 48)
                continue;

            var lblHeight = lbl.Rect.Bottom - lbl.Rect.Top;
            var overlapTop = Math.Max(cbRect.Top, lbl.Rect.Top);
            var overlapBottom = Math.Min(cbRect.Bottom, lbl.Rect.Bottom);
            var verticalOverlap = overlapBottom - overlapTop;
            if (verticalOverlap < Math.Min(cbHeight, lblHeight) * 0.35)
                continue;

            // Ensure top edges are reasonably aligned (handles single-line and multi-line labels aligned with checkbox).
            var topDelta = Math.Abs(cbRect.Top - lbl.Rect.Top);
            if (topDelta > Math.Max(cbHeight, 36))
                continue;

            var score = Math.Abs(horizontalGap) + (topDelta * 2);
            if (score < bestScore)
            {
                bestScore = score;
                bestText = lbl.Text;
            }
        }

        return bestText;
    }

    private static string TryGetProcessName(int pid)
    {
        var nowTick = Environment.TickCount64;
        if (ProcessNameCache.TryGetValue(pid, out var cached) && nowTick - cached.TickMs < 3000)
            return cached.Name;

        var name = ProcessPrivilegeHelper.TryGetProcessImageName(pid);
        if (string.IsNullOrWhiteSpace(name))
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                if (!string.IsNullOrWhiteSpace(proc.ProcessName))
                    name = proc.ProcessName;
            }
            catch { }
        }

        if (ProcessNameCache.Count > 512)
            ProcessNameCache.Clear();
        ProcessNameCache[pid] = (name, nowTick);
        return name;
    }

    private static List<nint> EnumerateTopLevelWindows()
    {
        var list = new List<nint>();
        EnumWindows((hwnd, _) =>
        {
            list.Add(hwnd);
            return true;
        }, 0);
        return list;
    }

    private static List<nint> EnumerateChildWindows(nint parent)
    {
        var list = new List<nint>();
        EnumChildWindows(parent, (hwnd, _) =>
        {
            list.Add(hwnd);
            return true;
        }, 0);
        return list;
    }

    private static string GetClassNameSafe(nint hwnd)
    {
        var sb = new StringBuilder(256);
        var len = GetClassNameW(hwnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString(0, len) : string.Empty;
    }

    private static string GetWindowTextSafe(nint hwnd)
    {
        var len = (int)SendMessageInt(hwnd, WM_GETTEXTLENGTH, 0, 0);
        if (len <= 0 || len > 4096)
            return string.Empty;

        var sb = new StringBuilder(len + 2);
        SendMessageTimeoutW(hwnd, WM_GETTEXT, sb.Capacity, sb, SMTO_ABORTIFHUNG, 150, out _);
        return sb.ToString();
    }

    private static nint SendMessageInt(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        SendMessageTimeoutW(hwnd, msg, wParam, lParam, SMTO_ABORTIFHUNG, 150, out var result);
        return result;
    }

    private static nint GetWindowLongPtrSafe(nint hwnd, int index) =>
        IntPtr.Size == 8 ? GetWindowLongPtrW(hwnd, index) : GetWindowLongW(hwnd, index);

    private const int GWL_STYLE = -16;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private const uint WM_GETTEXT = 0x000D;
    private const uint WM_GETTEXTLENGTH = 0x000E;
    private const uint WM_COMMAND = 0x0111;
    private const uint WM_MOUSEMOVE = 0x0200;
    private const uint WM_LBUTTONDOWN = 0x0201;
    private const uint WM_LBUTTONUP = 0x0202;
    private const nint MK_LBUTTON = 0x0001;
    private const uint BM_GETCHECK = 0x00F0;
    private const uint BM_SETCHECK = 0x00F1;
    private const uint BM_CLICK = 0x00F5;
    private const int BN_CLICKED = 0;
    private const int BST_UNCHECKED = 0;
    private const int BST_CHECKED = 1;
    private const uint BS_TYPEMASK = 0x000F;
    private const uint BS_PUSHBUTTON = 0x0000;
    private const uint BS_DEFPUSHBUTTON = 0x0001;
    private const uint BS_CHECKBOX = 0x0002;
    private const uint BS_AUTOCHECKBOX = 0x0003;
    private const uint BS_RADIOBUTTON = 0x0004;
    private const uint BS_3STATE = 0x0005;
    private const uint BS_AUTO3STATE = 0x0006;
    private const uint BS_AUTORADIOBUTTON = 0x0009;

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(nint hWndParent, EnumWindowsProc lpEnumFunc, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    private const uint CWP_SKIPINVISIBLE = 0x0001;
    private const uint CWP_SKIPDISABLED = 0x0002;

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(nint hWnd, ref POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern nint ChildWindowFromPointEx(nint hwndParent, POINT pt, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(nint hWnd);

    [DllImport("user32.dll")]
    private static extern nint GetParent(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int GetDlgCtrlID(nint hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessageW(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeoutW(
        nint hWnd, uint msg, nint wParam, nint lParam, uint fuFlags, uint uTimeout, out nint lpdwResult);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeoutW(
        nint hWnd, uint msg, nint wParam, StringBuilder lParam, uint fuFlags, uint uTimeout, out nint lpdwResult);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLongW(nint hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtrW(nint hWnd, int nIndex);
}
