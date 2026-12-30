using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace UncheckyNG.Core;

/// <summary>
/// Blocks unwanted executables and MSI installers (such as Yandex.exe / Yandex Browser
/// and MAX.msi / MAX Messenger) directly inside UncheckyNG without Windows policy locks.
/// </summary>
public sealed class ProcessBlocker
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);
    private const RegexOptions RxOpts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

    private static readonly HashSet<string> ProtectedSystemProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "smss", "csrss", "wininit", "winlogon",
        "services", "lsass", "svchost", "dwm", "explorer", "fontdrvhost",
        "sihost", "taskhostw", "RuntimeBroker", "SearchHost", "ShellExperienceHost",
        "StartMenuExperienceHost", "UncheckyNG", "UncheckyNG.App", "UncheckyNG.Setup",
        "UncheckyNG_Setup", "UncheckyNG.Tests"
    };

    private static readonly HashSet<string> InstallerHostProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "msiexec"
    };

    private sealed class CompiledRule
    {
        public required BlockedAppRule Rule { get; init; }
        public required HashSet<string> ProcessNames { get; init; }
        public required (string Pattern, Regex Regex)[] ProcessWildcards { get; init; }
        public required string[] PathPatterns { get; init; }
        public required Regex[] CommandLineRegexes { get; init; }
        public required Regex[] WindowTitleRegexes { get; init; }
        public required string[] PublisherPatterns { get; init; }
        public required string[] ProductPatterns { get; init; }
        public required HashSet<string> OriginalFileNames { get; init; }
    }

    private readonly CompiledRule[] _rules;
    private readonly bool _hasAnyPathPattern;
    private readonly bool _hasAnyCommandLinePattern;
    private readonly bool _hasAnyWindowTitlePattern;
    private readonly bool _hasAnyMetadataRule;
    private readonly bool _hasAnyPublisherRule;
    private readonly HashSet<string> _reportedPids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _failedLogCooldown = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _stateLock = new();
    private const int FailedLogCooldownMs = 30_000;

    public ProcessBlocker(IEnumerable<BlockedAppRule> rules)
    {
        var compiled = new List<CompiledRule>();
        foreach (var r in rules)
        {
            if (!r.Enabled)
                continue;

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var wildcards = new List<(string Pattern, Regex Regex)>();
            foreach (var raw in r.ProcessNames)
            {
                var norm = InstallerClassifier.NormalizeProcessName(raw);
                if (string.IsNullOrWhiteSpace(norm))
                    continue;

                if (norm.IndexOfAny(['*', '?']) >= 0)
                {
                    if (TryCompileWildcard(norm, out var rx))
                        wildcards.Add((norm, rx));
                }
                else if (!ProtectedSystemProcesses.Contains(norm))
                {
                    names.Add(norm);
                }
            }

            var paths = r.PathPatterns
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .ToArray();

            var cmdRx = CompileRegexes(r.CommandLinePatterns);
            var winRx = CompileRegexes(r.WindowTitlePatterns);

            var publishers = (r.PublisherPatterns ?? [])
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .ToArray();

            var products = (r.ProductPatterns ?? [])
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .ToArray();

            var origNames = new HashSet<string>(
                (r.OriginalFileNames ?? [])
                    .Select(InstallerClassifier.NormalizeProcessName)
                    .Where(n => !string.IsNullOrWhiteSpace(n) && !ProtectedSystemProcesses.Contains(n)),
                StringComparer.OrdinalIgnoreCase);

            if (names.Count == 0 && wildcards.Count == 0 && paths.Length == 0 &&
                cmdRx.Length == 0 && winRx.Length == 0 &&
                publishers.Length == 0 && products.Length == 0 && origNames.Count == 0)
                continue;

            compiled.Add(new CompiledRule
            {
                Rule = r,
                ProcessNames = names,
                ProcessWildcards = [.. wildcards],
                PathPatterns = paths,
                CommandLineRegexes = cmdRx,
                WindowTitleRegexes = winRx,
                PublisherPatterns = publishers,
                ProductPatterns = products,
                OriginalFileNames = origNames
            });
        }

        _rules = [.. compiled];
        _hasAnyPathPattern = _rules.Any(r => r.PathPatterns.Length > 0);
        _hasAnyCommandLinePattern = _rules.Any(r => r.CommandLineRegexes.Length > 0);
        _hasAnyWindowTitlePattern = _rules.Any(r => r.WindowTitleRegexes.Length > 0);
        _hasAnyPublisherRule = _rules.Any(r => r.PublisherPatterns.Length > 0);
        _hasAnyMetadataRule = _rules.Any(r =>
            r.PublisherPatterns.Length > 0 ||
            r.ProductPatterns.Length > 0 ||
            r.OriginalFileNames.Count > 0);
    }

    public bool HasActiveRules => _rules.Length > 0;

    public BlockedAppRule? FindActiveRuleById(string? ruleId)
    {
        if (string.IsNullOrWhiteSpace(ruleId))
            return null;
        foreach (var cr in _rules)
        {
            if (string.Equals(cr.Rule.Id, ruleId, StringComparison.OrdinalIgnoreCase))
                return cr.Rule;
        }
        return null;
    }

    public void ResetSessionState()
    {
        lock (_stateLock)
        {
            _reportedPids.Clear();
            _failedLogCooldown.Clear();
        }
    }

    /// <summary>
    /// Pure classification helper for unit tests and live scanning.
    /// </summary>
    public (BlockedAppRule Rule, string MatchReason)? MatchProcess(ProcessCandidate proc)
    {
        if (_rules.Length == 0 || proc.ProcessId == Environment.ProcessId)
            return null;

        var normName = InstallerClassifier.NormalizeProcessName(proc.ProcessName);
        if (string.IsNullOrWhiteSpace(normName) || ProtectedSystemProcesses.Contains(normName))
            return null;

        var isInstallerHost = InstallerHostProcesses.Contains(normName);

        foreach (var cr in _rules)
        {
            if (cr.ProcessNames.Contains(normName))
                return (cr.Rule, $"Blocked process name: {normName}");

            foreach (var (wcPat, wcRx) in cr.ProcessWildcards)
            {
                try
                {
                    if (wcRx.IsMatch(normName))
                        return (cr.Rule, $"Blocked process wildcard '{wcPat}': {normName}");
                }
                catch (RegexMatchTimeoutException) { }
            }

            if (!string.IsNullOrWhiteSpace(proc.ImagePath))
            {
                foreach (var pathPat in cr.PathPatterns)
                {
                    if (proc.ImagePath.Contains(pathPat, StringComparison.OrdinalIgnoreCase))
                        return (cr.Rule, $"Blocked executable path: {pathPat}");
                }
            }

            // Filename-independent PE metadata & Authenticode publisher matching (catches renamed .exe files).
            if (proc.Metadata is { } meta)
            {
                if (cr.OriginalFileNames.Count > 0 && !string.IsNullOrWhiteSpace(meta.OriginalFileName))
                {
                    var normOrig = InstallerClassifier.NormalizeProcessName(meta.OriginalFileName);
                    if (cr.OriginalFileNames.Contains(normOrig))
                        return (cr.Rule, $"Blocked PE OriginalFilename: {meta.OriginalFileName}");
                }

                foreach (var prodPat in cr.ProductPatterns)
                {
                    if ((!string.IsNullOrWhiteSpace(meta.ProductName) &&
                         meta.ProductName.Contains(prodPat, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrWhiteSpace(meta.FileDescription) &&
                         meta.FileDescription.Contains(prodPat, StringComparison.OrdinalIgnoreCase)))
                        return (cr.Rule, $"Blocked PE ProductName/Description: {prodPat}");
                }

                foreach (var pubPat in cr.PublisherPatterns)
                {
                    if ((!string.IsNullOrWhiteSpace(meta.CompanyName) &&
                         meta.CompanyName.Contains(pubPat, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrWhiteSpace(meta.SignerSubject) &&
                         meta.SignerSubject.Contains(pubPat, StringComparison.OrdinalIgnoreCase)))
                        return (cr.Rule, $"Blocked PE Company/Publisher: {pubPat}");
                }
            }

            // Command-line matching is scoped to MSI/installer host processes (e.g. msiexec /i MAX.msi)
            // so viewing or editing files in PowerShell/Explorer/editors never triggers a false positive.
            if (isInstallerHost && !string.IsNullOrWhiteSpace(proc.CommandLine))
            {
                foreach (var pathPat in cr.PathPatterns)
                {
                    if (pathPat.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) &&
                        proc.CommandLine.Contains(pathPat, StringComparison.OrdinalIgnoreCase))
                        return (cr.Rule, $"Blocked MSI path in command line: {pathPat}");
                }

                foreach (var rx in cr.CommandLineRegexes)
                {
                    try
                    {
                        if (rx.IsMatch(proc.CommandLine))
                            return (cr.Rule, $"Blocked installer command line: {rx}");
                    }
                    catch (RegexMatchTimeoutException) { }
                }
            }

            if (isInstallerHost && !string.IsNullOrWhiteSpace(proc.MainWindowTitle))
            {
                var isMsiDialog = string.IsNullOrEmpty(proc.MainWindowClass) ||
                                  proc.MainWindowClass.StartsWith("MsiDialog", StringComparison.OrdinalIgnoreCase);
                if (isMsiDialog)
                {
                    var normTitle = InstallerClassifier.NormalizeText(proc.MainWindowTitle);
                    foreach (var rx in cr.WindowTitleRegexes)
                    {
                        try
                        {
                            if (rx.IsMatch(normTitle))
                                return (cr.Rule, $"Blocked MSI dialog title: {normTitle}");
                        }
                        catch (RegexMatchTimeoutException) { }
                    }
                }
            }
        }

        return null;
    }

    public IReadOnlyList<ScanEvent> ScanAndBlockOnce(bool dryRun, bool deduplicateDryRun = false)
    {
        var results = new List<ScanEvent>();
        if (_rules.Length == 0)
            return results;

        var selfPid = Environment.ProcessId;
        var activePids = new HashSet<int>();
        Dictionary<int, (string Title, string ClassName)>? msiWindows = null;

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch
        {
            return results;
        }

        try
        {
            foreach (var proc in processes)
            {
                var pid = 0;
                var procName = string.Empty;
                try
                {
                    pid = proc.Id;
                    activePids.Add(pid);
                    if (pid <= 4 || pid == selfPid)
                        continue;

                    procName = proc.ProcessName;
                    if (string.IsNullOrWhiteSpace(procName) || ProtectedSystemProcesses.Contains(procName))
                        continue;

                    var isInstallerHost = InstallerHostProcesses.Contains(procName);

                    // Fast path: check process name before doing any OpenProcess/NtQuery calls.
                    var quickMatch = MatchProcess(new ProcessCandidate(pid, procName, string.Empty, string.Empty));
                    (BlockedAppRule Rule, string MatchReason)? match = quickMatch;
                    var imagePath = string.Empty;
                    var cmdLine = string.Empty;
                    var winTitle = string.Empty;

                    if (match is null)
                    {
                        if (_hasAnyPathPattern || _hasAnyMetadataRule)
                            imagePath = ProcessPrivilegeHelper.TryGetProcessFullImagePath(pid);

                        if (isInstallerHost && _hasAnyCommandLinePattern)
                            cmdLine = ProcessPrivilegeHelper.TryGetProcessCommandLine(pid);

                        var winCls = string.Empty;
                        if (isInstallerHost && _hasAnyWindowTitlePattern)
                        {
                            msiWindows ??= EnumerateMsiDialogWindows();
                            if (msiWindows.TryGetValue(pid, out var w))
                            {
                                winTitle = w.Title;
                                winCls = w.ClassName;
                            }
                        }

                        BinaryMetadata? metadata = null;
                        if (_hasAnyMetadataRule && !isInstallerHost && !string.IsNullOrEmpty(imagePath))
                            metadata = BinaryMetadataInspector.Inspect(imagePath, includeAuthenticode: _hasAnyPublisherRule);

                        if (!string.IsNullOrEmpty(imagePath) || !string.IsNullOrEmpty(cmdLine) ||
                            !string.IsNullOrEmpty(winTitle) || metadata is not null)
                            match = MatchProcess(new ProcessCandidate(pid, procName, imagePath, cmdLine, winTitle, winCls, metadata));
                    }

                    if (match is null)
                        continue;

                    var (rule, reason) = match.Value;
                    var key = $"{pid}:{rule.Id}";
                    if ((!dryRun || deduplicateDryRun) && !MarkIfNew(key))
                        continue;

                    // Capture executable / MSI path BEFORE killing the process so auto-removal knows the exact file on disk.
                    if (!isInstallerHost && string.IsNullOrEmpty(imagePath))
                        imagePath = ProcessPrivilegeHelper.TryGetProcessFullImagePath(pid);
                    if (isInstallerHost && string.IsNullOrEmpty(cmdLine))
                        cmdLine = ProcessPrivilegeHelper.TryGetProcessCommandLine(pid);

                    var targetExePath = isInstallerHost || string.IsNullOrWhiteSpace(imagePath) ? null : imagePath;
                    var targetMsiPath = isInstallerHost ? BlockedAppRemover.ExtractMsiPathFromCommandLine(cmdLine) : null;

                    var displayTarget = !string.IsNullOrWhiteSpace(rule.Name)
                        ? $"{rule.Name} ({procName}.exe)"
                        : $"{procName}.exe";
                    if (!string.IsNullOrWhiteSpace(cmdLine) && isInstallerHost)
                        displayTarget = $"{rule.Name} ({ExtractShortMsiOrCmd(cmdLine, procName)})";

                    if (dryRun)
                    {
                        results.Add(new ScanEvent(
                            DateTimeOffset.Now,
                            procName,
                            pid,
                            winTitle,
                            displayTarget,
                            ControlAction.BlockProcess,
                            Applied: false,
                            DryRun: true,
                            Reason: reason,
                            TargetImagePath: targetExePath,
                            TargetMsiPath: targetMsiPath,
                            MatchedRuleId: rule.Id));
                        continue;
                    }

                    var (killed, needsAdmin) = TryTerminateProcess(proc, pid);
                    // Prevent log flooding when a protected service/PPL process respawns rapidly.
                    if (!killed && !ShouldLogFailedAttempt($"{procName}:{rule.Id}"))
                        continue;

                    var resultReason = needsAdmin
                        ? $"Access denied (elevation required to terminate {procName}.exe) — {reason}"
                        : !killed
                            ? $"Process resisted termination (Windows service/PPL protection; cleaning service) — {reason}"
                            : reason;

                    results.Add(new ScanEvent(
                        DateTimeOffset.Now,
                        procName,
                        pid,
                        winTitle,
                        displayTarget,
                        ControlAction.BlockProcess,
                        Applied: killed,
                        DryRun: false,
                        Reason: resultReason,
                        RequiresElevation: needsAdmin,
                        TargetImagePath: targetExePath,
                        TargetMsiPath: targetMsiPath,
                        MatchedRuleId: rule.Id));
                }
                catch
                {
                    // Process may exit mid-scan.
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        finally
        {
            PruneDeadPids(activePids);
        }

        return results;
    }

    private bool ShouldLogFailedAttempt(string key)
    {
        var now = Environment.TickCount64;
        lock (_stateLock)
        {
            if (_failedLogCooldown.TryGetValue(key, out var until) && now < until)
                return false;
            _failedLogCooldown[key] = now + FailedLogCooldownMs;
            return true;
        }
    }

    private static (bool Killed, bool NeedsAdmin) TryTerminateProcess(Process proc, int pid)
    {
        var isAdmin = ProcessPrivilegeHelper.IsCurrentProcessElevated;

        // When NOT running as Administrator, skip attempting to kill elevated/SYSTEM processes.
        // When ALREADY running as Administrator, UIPI does NOT prevent terminating SYSTEM processes
        // once SeDebugPrivilege is enabled!
        if (!isAdmin && ProcessPrivilegeHelper.IsUipiBlocked(pid))
            return (false, true);

        if (isAdmin)
            ProcessPrivilegeHelper.EnsureDebugPrivilegeEnabled();

        try
        {
            proc.Kill(entireProcessTree: true);
            proc.WaitForExit(350);
            return (true, false);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 5)
        {
            // Fall through to native SeDebugPrivilege TerminateProcess.
        }
        catch (UnauthorizedAccessException)
        {
            // Fall through to native SeDebugPrivilege TerminateProcess.
        }
        catch (InvalidOperationException)
        {
            // Already exited.
            return (true, false);
        }
        catch
        {
            try
            {
                proc.Kill();
                proc.WaitForExit(350);
                return (true, false);
            }
            catch (InvalidOperationException)
            {
                return (true, false);
            }
            catch { }
        }

        if (isAdmin)
        {
            var (nativeKilled, _) = ProcessPrivilegeHelper.TryTerminateProcessNative(pid);
            if (nativeKilled)
                return (true, false);

            // Already Administrator — do NOT report misleading "Need Admin" when blocked by service/PPL.
            return (false, false);
        }

        return (false, true);
    }

    private bool MarkIfNew(string key)
    {
        lock (_stateLock)
            return _reportedPids.Add(key);
    }

    private void PruneDeadPids(HashSet<int> activePids)
    {
        var nowTick = Environment.TickCount64;
        lock (_stateLock)
        {
            _reportedPids.RemoveWhere(key =>
            {
                var sep = key.IndexOf(':');
                if (sep <= 0 || !int.TryParse(key.AsSpan(0, sep), out var pid))
                    return true;
                return !activePids.Contains(pid);
            });

            if (_failedLogCooldown.Count > 0)
            {
                var expired = _failedLogCooldown.Where(kv => kv.Value <= nowTick).Select(kv => kv.Key).ToList();
                foreach (var k in expired)
                    _failedLogCooldown.Remove(k);
            }
        }
    }

    private static string ExtractShortMsiOrCmd(string cmdLine, string procName)
    {
        var m = Regex.Match(cmdLine, @"[^""\s\\/:]+\.msi\b", RegexOptions.IgnoreCase);
        return m.Success ? $"{m.Value} via {procName}.exe" : $"{procName}.exe";
    }

    private static bool TryCompileWildcard(string pattern, out Regex regex)
    {
        // Safety guard: require at least 2 literal (non-wildcard) characters so "*" or "*.exe" can never match everything.
        var literalCount = pattern.Count(c => c is not '*' and not '?');
        if (literalCount < 2)
        {
            regex = null!;
            return false;
        }

        try
        {
            var rxPattern = "^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
            regex = new Regex(rxPattern, RxOpts, RegexTimeout);
            return true;
        }
        catch (ArgumentException)
        {
            regex = null!;
            return false;
        }
    }

    private static Regex[] CompileRegexes(IEnumerable<string> patterns)
    {
        var list = new List<Regex>();
        foreach (var p in patterns)
        {
            if (string.IsNullOrWhiteSpace(p))
                continue;
            try
            {
                list.Add(new Regex(p, RxOpts, RegexTimeout));
            }
            catch (ArgumentException) { }
        }
        return [.. list];
    }

    private static Dictionary<int, (string Title, string ClassName)> EnumerateMsiDialogWindows()
    {
        var map = new Dictionary<int, (string Title, string ClassName)>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd))
                return true;

            var clsSb = new StringBuilder(128);
            var clsLen = GetClassNameW(hwnd, clsSb, clsSb.Capacity);
            if (clsLen <= 0)
                return true;

            var cls = clsSb.ToString(0, clsLen);
            if (!cls.StartsWith("MsiDialog", StringComparison.OrdinalIgnoreCase))
                return true;

            GetWindowThreadProcessId(hwnd, out var pidUint);
            var pid = (int)pidUint;
            if (pid == 0 || map.ContainsKey(pid))
                return true;

            SendMessageTimeoutW(hwnd, WM_GETTEXTLENGTH, 0, 0, SMTO_ABORTIFHUNG, 100, out var lenPtr);
            var len = (int)lenPtr;
            if (len <= 0 || len > 512)
                return true;

            var txtSb = new StringBuilder(len + 2);
            SendMessageTimeoutW(hwnd, WM_GETTEXT, txtSb.Capacity, txtSb, SMTO_ABORTIFHUNG, 100, out _);
            map[pid] = (txtSb.ToString(), cls);
            return true;
        }, 0);
        return map;
    }

    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private const uint WM_GETTEXT = 0x000D;
    private const uint WM_GETTEXTLENGTH = 0x000E;

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeoutW(
        nint hWnd, uint msg, nint wParam, nint lParam, uint fuFlags, uint uTimeout, out nint lpdwResult);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeoutW(
        nint hWnd, uint msg, nint wParam, StringBuilder lParam, uint fuFlags, uint uTimeout, out nint lpdwResult);
}
