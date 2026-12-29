using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using UncheckyNG.Core;

namespace UncheckyNG.App;

public sealed record UiStrings(
    string AppTitle,
    string TabOverview,
    string TabBlocks,
    string TabHosts,
    string TabRules,
    string TabSettings,
    string StatusActive,
    string StatusActiveAdmin,
    string StatusLimitedNoAdmin,
    string StatusPaused,
    string StatusDryRun,
    string BtnPause,
    string BtnResume,
    string BtnScanNow,
    string BtnClearLog,
    string BtnRestartAdmin,
    string ColTime,
    string ColProcess,
    string ColAction,
    string ColControl,
    string ColResult,
    string HostsDescription,
    string HostsStatusFormat,
    string HostsStateUpToDate,
    string HostsStateOutdated,
    string HostsStateNotInstalled,
    string HostsWriteYes,
    string HostsWriteNoAdmin,
    string HostsErrorPrefix,
    string HostsApply,
    string HostsRemove,
    string HostsRefresh,
    string HostsPreview,
    string HostsAdminNeeded,
    string HostsWriteBlockedAdmin,
    string HostsUpdated,
    string HostsRemoved,
    string RulesHint,
    string RulesOpenFile,
    string RulesReload,
    string RulesExportDefault,
    string RulesReloaded,
    string ChkDryRun,
    string ChkNotifications,
    string ChkWarnOnRecheck,
    string ChkStartMinimized,
    string ChkStartWithWindows,
    string ChkRunAsAdmin,
    string ChkAutoRemoveBlocked,
    string ChkAutoCheckUpdates,
    string LblInterval,
    string LblLanguage,
    string LblExclusions,
    string BtnSaveSettings,
    string SettingsSaved,
    string LblVersionFormat,
    string BtnCheckUpdates,
    string TrayOpen,
    string TrayCheckUpdates,
    string TrayRestartAdmin,
    string TrayExit,
    string UpdateChecking,
    string UpdateUpToDateFormat,
    string UpdateCheckFailedFormat,
    string UpdateBalloonFormat,
    string UpdateDialogTitle,
    string UpdateAvailableHeaderFormat,
    string UpdateAvailableBodyFormat,
    string UpdateBtnDownloadInstall,
    string UpdateBtnOpenGitHub,
    string UpdateBtnCancel,
    string UpdateStatusDownloadingChecksums,
    string UpdateStatusDownloadingInstallerFormat,
    string UpdateStatusVerifyingSha256,
    string UpdateStatusVerifiedLaunching,
    string UpdateChecksumMismatchFormat,
    string UpdateDownloadFailedFormat,
    string BalloonTitle,
    string BalloonUnchecked,
    string BalloonCustom,
    string BalloonDeclinedOffer,
    string BalloonWarn,
    string BalloonRechecked,
    string BalloonCustomReverted,
    string BalloonClickToUncheck,
    string BalloonClickToRestoreCustom,
    string BalloonNeedAdmin,
    string BalloonBlocked,
    string BalloonRemoved,
    string RecheckWarnTitle,
    string RecheckWarnHeader,
    string RecheckWarnBodyFormat,
    string RecheckBtnUncheck,
    string RecheckBtnKeep,
    string CustomRevertWarnHeader,
    string CustomRevertWarnBodyFormat,
    string CustomRevertBtnRestore,
    string CustomRevertBtnKeep,
    string ResultApplied,
    string ResultDryRun,
    string ResultWarnOnly,
    string ResultNeedAdmin,
    string ResultSkipped,
    string AlreadyRunning,
    string ActionUncheck,
    string ActionCustom,
    string ActionDeclineOffer,
    string ActionWarn,
    string ActionWarnRechecked,
    string ActionWarnCustomReverted,
    string ActionBlock,
    string ActionRemoveApp,
    string StatHandledPrefix,
    string ScanNoMatches,
    string ScanDoneFormat,
    string BlocksDescription,
    string BlocksColName,
    string BlocksColProcesses,
    string BlocksColPaths,
    string BlocksAddFile,
    string BlocksAddFileTitle,
    string BlocksFileDialogFilter,
    string BlocksRemoveRule,
    string BlocksRemoveNow,
    string BlocksRemovingNow,
    string BlocksRemoveConfirm,
    string BlocksRemoveNoneFound,
    string BlocksRemoveDoneFormat,
    string BlocksRemoveDryRunFormat,
    string BlocksCleanSystem,
    string BlocksRefreshSystem,
    string BlocksSysCleanNone,
    string BlocksSysFoundHeader,
    string BlocksSysDoneFormat,
    string BlocksSysAdminNeeded,
    string BuiltInBlockYandexName,
    string BuiltInBlockMaxName,
    string BuiltInBlock360Name
)
{
    private const string ResourcePrefix = "UncheckyNG.App.Locales.";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly ConcurrentDictionary<string, UiStrings> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Lazy<HashSet<string>> AllBuiltInYandexNames = new(() => CollectBuiltInNames(s => s.BuiltInBlockYandexName));
    private static readonly Lazy<HashSet<string>> AllBuiltInMaxNames = new(() => CollectBuiltInNames(s => s.BuiltInBlockMaxName));
    private static readonly Lazy<HashSet<string>> AllBuiltIn360Names = new(() => CollectBuiltInNames(s => s.BuiltInBlock360Name));

    public static UiStrings English => For("en");
    public static UiStrings Russian => For("ru");

    public static UiStrings For(string? lang)
    {
        var code = LanguageCatalog.Normalize(lang);
        return Cache.GetOrAdd(code, LoadLocale);
    }

    public string FormatBlockedRuleName(BlockedAppRule rule)
    {
        if (string.Equals(rule.Id, "yandex-browser", StringComparison.OrdinalIgnoreCase) &&
            IsDefaultBuiltInName(rule.Name, AllBuiltInYandexNames.Value))
            return BuiltInBlockYandexName;

        if (string.Equals(rule.Id, "max-messenger", StringComparison.OrdinalIgnoreCase) &&
            IsDefaultBuiltInName(rule.Name, AllBuiltInMaxNames.Value))
            return BuiltInBlockMaxName;

        if (string.Equals(rule.Id, "360-total-security", StringComparison.OrdinalIgnoreCase) &&
            IsDefaultBuiltInName(rule.Name, AllBuiltIn360Names.Value))
            return BuiltInBlock360Name;

        return rule.Name;
    }

    public string FormatEventControlText(ScanEvent ev)
    {
        if (ev.Action is not (ControlAction.BlockProcess or ControlAction.RemoveBlockedApp) ||
            string.IsNullOrWhiteSpace(ev.ControlText))
            return ev.ControlText;

        var text = ev.ControlText;
        text = ReplaceBuiltInRulePrefix(text, AllBuiltInYandexNames.Value, BuiltInBlockYandexName);
        text = ReplaceBuiltInRulePrefix(text, AllBuiltInMaxNames.Value, BuiltInBlockMaxName);
        text = ReplaceBuiltInRulePrefix(text, AllBuiltIn360Names.Value, BuiltInBlock360Name);
        return text;
    }

    /// <summary>
    /// Formats a native Windows tray toast message for re-check / Express-revert warnings
    /// within the Win32 NOTIFYICONDATA.szInfo 255-character limit so the click-to-restore hint is never clipped.
    /// </summary>
    public string FormatWarningBalloonText(ScanEvent ev)
    {
        const int maxTotalChars = 250;
        var prefix = ev.Action == ControlAction.WarnCustomReverted
            ? BalloonCustomReverted
            : BalloonRechecked;
        var hint = ev.Action == ControlAction.WarnCustomReverted
            ? BalloonClickToRestoreCustom
            : BalloonClickToUncheck;
        var controlText = FormatEventControlText(ev);
        var suffix = "\n" + hint;

        var budget = maxTotalChars - prefix.Length - suffix.Length;
        if (budget <= 4)
        {
            var combined = $"{prefix}{controlText}{suffix}";
            return combined.Length <= maxTotalChars ? combined : combined[..(maxTotalChars - 1)] + "…";
        }

        var trimmedControl = controlText.Length <= budget
            ? controlText
            : controlText[..(budget - 1)].TrimEnd() + "…";

        return $"{prefix}{trimmedControl}{suffix}";
    }

    public string FormatUpdateBalloonText(UpdateReleaseInfo release)
    {
        const int maxTotalChars = 250;
        var latest = UpdateChecker.FormatVersion(release.LatestVersion);
        var current = UpdateChecker.FormatVersion(release.CurrentVersion);
        var text = string.Format(UpdateBalloonFormat, latest, current);
        return text.Length <= maxTotalChars ? text : text[..(maxTotalChars - 1)].TrimEnd() + "…";
    }

    private static HashSet<string> CollectBuiltInNames(Func<UiStrings, string> selector)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var info in LanguageCatalog.Supported)
        {
            var value = selector(For(info.Code));
            if (!string.IsNullOrWhiteSpace(value))
                set.Add(value);
        }
        return set;
    }

    private static bool IsDefaultBuiltInName(string? name, HashSet<string> knownNames) =>
        string.IsNullOrWhiteSpace(name) || knownNames.Contains(name);

    private static string ReplaceBuiltInRulePrefix(string text, HashSet<string> knownNames, string targetName)
    {
        foreach (var candidate in knownNames)
        {
            if (text.StartsWith(candidate, StringComparison.OrdinalIgnoreCase))
                return targetName + text[candidate.Length..];
        }
        return text;
    }

    private static UiStrings LoadLocale(string normalizedCode)
    {
        var baseFallback = string.Equals(normalizedCode, "en", StringComparison.OrdinalIgnoreCase)
            ? EmbeddedEnglishFallback
            : For("en");

        var asm = typeof(UiStrings).Assembly;
        var resourceName = $"{ResourcePrefix}{normalizedCode}.json";
        using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream is null)
            return baseFallback;

        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(stream, JsonOptions);
        if (map is null || map.Count == 0)
            return baseFallback;

        var lookup = new Dictionary<string, string>(map, StringComparer.OrdinalIgnoreCase);
        string Get(string key, string fallback) =>
            lookup.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val) ? val : fallback;

        return new UiStrings(
            AppTitle: Get(nameof(AppTitle), baseFallback.AppTitle),
            TabOverview: Get(nameof(TabOverview), baseFallback.TabOverview),
            TabBlocks: Get(nameof(TabBlocks), baseFallback.TabBlocks),
            TabHosts: Get(nameof(TabHosts), baseFallback.TabHosts),
            TabRules: Get(nameof(TabRules), baseFallback.TabRules),
            TabSettings: Get(nameof(TabSettings), baseFallback.TabSettings),
            StatusActive: Get(nameof(StatusActive), baseFallback.StatusActive),
            StatusActiveAdmin: Get(nameof(StatusActiveAdmin), baseFallback.StatusActiveAdmin),
            StatusLimitedNoAdmin: Get(nameof(StatusLimitedNoAdmin), baseFallback.StatusLimitedNoAdmin),
            StatusPaused: Get(nameof(StatusPaused), baseFallback.StatusPaused),
            StatusDryRun: Get(nameof(StatusDryRun), baseFallback.StatusDryRun),
            BtnPause: Get(nameof(BtnPause), baseFallback.BtnPause),
            BtnResume: Get(nameof(BtnResume), baseFallback.BtnResume),
            BtnScanNow: Get(nameof(BtnScanNow), baseFallback.BtnScanNow),
            BtnClearLog: Get(nameof(BtnClearLog), baseFallback.BtnClearLog),
            BtnRestartAdmin: Get(nameof(BtnRestartAdmin), baseFallback.BtnRestartAdmin),
            ColTime: Get(nameof(ColTime), baseFallback.ColTime),
            ColProcess: Get(nameof(ColProcess), baseFallback.ColProcess),
            ColAction: Get(nameof(ColAction), baseFallback.ColAction),
            ColControl: Get(nameof(ColControl), baseFallback.ColControl),
            ColResult: Get(nameof(ColResult), baseFallback.ColResult),
            HostsDescription: Get(nameof(HostsDescription), baseFallback.HostsDescription),
            HostsStatusFormat: Get(nameof(HostsStatusFormat), baseFallback.HostsStatusFormat),
            HostsStateUpToDate: Get(nameof(HostsStateUpToDate), baseFallback.HostsStateUpToDate),
            HostsStateOutdated: Get(nameof(HostsStateOutdated), baseFallback.HostsStateOutdated),
            HostsStateNotInstalled: Get(nameof(HostsStateNotInstalled), baseFallback.HostsStateNotInstalled),
            HostsWriteYes: Get(nameof(HostsWriteYes), baseFallback.HostsWriteYes),
            HostsWriteNoAdmin: Get(nameof(HostsWriteNoAdmin), baseFallback.HostsWriteNoAdmin),
            HostsErrorPrefix: Get(nameof(HostsErrorPrefix), baseFallback.HostsErrorPrefix),
            HostsApply: Get(nameof(HostsApply), baseFallback.HostsApply),
            HostsRemove: Get(nameof(HostsRemove), baseFallback.HostsRemove),
            HostsRefresh: Get(nameof(HostsRefresh), baseFallback.HostsRefresh),
            HostsPreview: Get(nameof(HostsPreview), baseFallback.HostsPreview),
            HostsAdminNeeded: Get(nameof(HostsAdminNeeded), baseFallback.HostsAdminNeeded),
            HostsWriteBlockedAdmin: Get(nameof(HostsWriteBlockedAdmin), baseFallback.HostsWriteBlockedAdmin),
            HostsUpdated: Get(nameof(HostsUpdated), baseFallback.HostsUpdated),
            HostsRemoved: Get(nameof(HostsRemoved), baseFallback.HostsRemoved),
            RulesHint: Get(nameof(RulesHint), baseFallback.RulesHint),
            RulesOpenFile: Get(nameof(RulesOpenFile), baseFallback.RulesOpenFile),
            RulesReload: Get(nameof(RulesReload), baseFallback.RulesReload),
            RulesExportDefault: Get(nameof(RulesExportDefault), baseFallback.RulesExportDefault),
            RulesReloaded: Get(nameof(RulesReloaded), baseFallback.RulesReloaded),
            ChkDryRun: Get(nameof(ChkDryRun), baseFallback.ChkDryRun),
            ChkNotifications: Get(nameof(ChkNotifications), baseFallback.ChkNotifications),
            ChkWarnOnRecheck: Get(nameof(ChkWarnOnRecheck), baseFallback.ChkWarnOnRecheck),
            ChkStartMinimized: Get(nameof(ChkStartMinimized), baseFallback.ChkStartMinimized),
            ChkStartWithWindows: Get(nameof(ChkStartWithWindows), baseFallback.ChkStartWithWindows),
            ChkRunAsAdmin: Get(nameof(ChkRunAsAdmin), baseFallback.ChkRunAsAdmin),
            ChkAutoRemoveBlocked: Get(nameof(ChkAutoRemoveBlocked), baseFallback.ChkAutoRemoveBlocked),
            ChkAutoCheckUpdates: Get(nameof(ChkAutoCheckUpdates), baseFallback.ChkAutoCheckUpdates),
            LblInterval: Get(nameof(LblInterval), baseFallback.LblInterval),
            LblLanguage: Get(nameof(LblLanguage), baseFallback.LblLanguage),
            LblExclusions: Get(nameof(LblExclusions), baseFallback.LblExclusions),
            BtnSaveSettings: Get(nameof(BtnSaveSettings), baseFallback.BtnSaveSettings),
            SettingsSaved: Get(nameof(SettingsSaved), baseFallback.SettingsSaved),
            LblVersionFormat: Get(nameof(LblVersionFormat), baseFallback.LblVersionFormat),
            BtnCheckUpdates: Get(nameof(BtnCheckUpdates), baseFallback.BtnCheckUpdates),
            TrayOpen: Get(nameof(TrayOpen), baseFallback.TrayOpen),
            TrayCheckUpdates: Get(nameof(TrayCheckUpdates), baseFallback.TrayCheckUpdates),
            TrayRestartAdmin: Get(nameof(TrayRestartAdmin), baseFallback.TrayRestartAdmin),
            TrayExit: Get(nameof(TrayExit), baseFallback.TrayExit),
            UpdateChecking: Get(nameof(UpdateChecking), baseFallback.UpdateChecking),
            UpdateUpToDateFormat: Get(nameof(UpdateUpToDateFormat), baseFallback.UpdateUpToDateFormat),
            UpdateCheckFailedFormat: Get(nameof(UpdateCheckFailedFormat), baseFallback.UpdateCheckFailedFormat),
            UpdateBalloonFormat: Get(nameof(UpdateBalloonFormat), baseFallback.UpdateBalloonFormat),
            UpdateDialogTitle: Get(nameof(UpdateDialogTitle), baseFallback.UpdateDialogTitle),
            UpdateAvailableHeaderFormat: Get(nameof(UpdateAvailableHeaderFormat), baseFallback.UpdateAvailableHeaderFormat),
            UpdateAvailableBodyFormat: Get(nameof(UpdateAvailableBodyFormat), baseFallback.UpdateAvailableBodyFormat),
            UpdateBtnDownloadInstall: Get(nameof(UpdateBtnDownloadInstall), baseFallback.UpdateBtnDownloadInstall),
            UpdateBtnOpenGitHub: Get(nameof(UpdateBtnOpenGitHub), baseFallback.UpdateBtnOpenGitHub),
            UpdateBtnCancel: Get(nameof(UpdateBtnCancel), baseFallback.UpdateBtnCancel),
            UpdateStatusDownloadingChecksums: Get(nameof(UpdateStatusDownloadingChecksums), baseFallback.UpdateStatusDownloadingChecksums),
            UpdateStatusDownloadingInstallerFormat: Get(nameof(UpdateStatusDownloadingInstallerFormat), baseFallback.UpdateStatusDownloadingInstallerFormat),
            UpdateStatusVerifyingSha256: Get(nameof(UpdateStatusVerifyingSha256), baseFallback.UpdateStatusVerifyingSha256),
            UpdateStatusVerifiedLaunching: Get(nameof(UpdateStatusVerifiedLaunching), baseFallback.UpdateStatusVerifiedLaunching),
            UpdateChecksumMismatchFormat: Get(nameof(UpdateChecksumMismatchFormat), baseFallback.UpdateChecksumMismatchFormat),
            UpdateDownloadFailedFormat: Get(nameof(UpdateDownloadFailedFormat), baseFallback.UpdateDownloadFailedFormat),
            BalloonTitle: Get(nameof(BalloonTitle), baseFallback.BalloonTitle),
            BalloonUnchecked: Get(nameof(BalloonUnchecked), baseFallback.BalloonUnchecked),
            BalloonCustom: Get(nameof(BalloonCustom), baseFallback.BalloonCustom),
            BalloonDeclinedOffer: Get(nameof(BalloonDeclinedOffer), baseFallback.BalloonDeclinedOffer),
            BalloonWarn: Get(nameof(BalloonWarn), baseFallback.BalloonWarn),
            BalloonRechecked: Get(nameof(BalloonRechecked), baseFallback.BalloonRechecked),
            BalloonCustomReverted: Get(nameof(BalloonCustomReverted), baseFallback.BalloonCustomReverted),
            BalloonClickToUncheck: Get(nameof(BalloonClickToUncheck), baseFallback.BalloonClickToUncheck),
            BalloonClickToRestoreCustom: Get(nameof(BalloonClickToRestoreCustom), baseFallback.BalloonClickToRestoreCustom),
            BalloonNeedAdmin: Get(nameof(BalloonNeedAdmin), baseFallback.BalloonNeedAdmin),
            BalloonBlocked: Get(nameof(BalloonBlocked), baseFallback.BalloonBlocked),
            BalloonRemoved: Get(nameof(BalloonRemoved), baseFallback.BalloonRemoved),
            RecheckWarnTitle: Get(nameof(RecheckWarnTitle), baseFallback.RecheckWarnTitle),
            RecheckWarnHeader: Get(nameof(RecheckWarnHeader), baseFallback.RecheckWarnHeader),
            RecheckWarnBodyFormat: Get(nameof(RecheckWarnBodyFormat), baseFallback.RecheckWarnBodyFormat),
            RecheckBtnUncheck: Get(nameof(RecheckBtnUncheck), baseFallback.RecheckBtnUncheck),
            RecheckBtnKeep: Get(nameof(RecheckBtnKeep), baseFallback.RecheckBtnKeep),
            CustomRevertWarnHeader: Get(nameof(CustomRevertWarnHeader), baseFallback.CustomRevertWarnHeader),
            CustomRevertWarnBodyFormat: Get(nameof(CustomRevertWarnBodyFormat), baseFallback.CustomRevertWarnBodyFormat),
            CustomRevertBtnRestore: Get(nameof(CustomRevertBtnRestore), baseFallback.CustomRevertBtnRestore),
            CustomRevertBtnKeep: Get(nameof(CustomRevertBtnKeep), baseFallback.CustomRevertBtnKeep),
            ResultApplied: Get(nameof(ResultApplied), baseFallback.ResultApplied),
            ResultDryRun: Get(nameof(ResultDryRun), baseFallback.ResultDryRun),
            ResultWarnOnly: Get(nameof(ResultWarnOnly), baseFallback.ResultWarnOnly),
            ResultNeedAdmin: Get(nameof(ResultNeedAdmin), baseFallback.ResultNeedAdmin),
            ResultSkipped: Get(nameof(ResultSkipped), baseFallback.ResultSkipped),
            AlreadyRunning: Get(nameof(AlreadyRunning), baseFallback.AlreadyRunning),
            ActionUncheck: Get(nameof(ActionUncheck), baseFallback.ActionUncheck),
            ActionCustom: Get(nameof(ActionCustom), baseFallback.ActionCustom),
            ActionDeclineOffer: Get(nameof(ActionDeclineOffer), baseFallback.ActionDeclineOffer),
            ActionWarn: Get(nameof(ActionWarn), baseFallback.ActionWarn),
            ActionWarnRechecked: Get(nameof(ActionWarnRechecked), baseFallback.ActionWarnRechecked),
            ActionWarnCustomReverted: Get(nameof(ActionWarnCustomReverted), baseFallback.ActionWarnCustomReverted),
            ActionBlock: Get(nameof(ActionBlock), baseFallback.ActionBlock),
            ActionRemoveApp: Get(nameof(ActionRemoveApp), baseFallback.ActionRemoveApp),
            StatHandledPrefix: Get(nameof(StatHandledPrefix), baseFallback.StatHandledPrefix),
            ScanNoMatches: Get(nameof(ScanNoMatches), baseFallback.ScanNoMatches),
            ScanDoneFormat: Get(nameof(ScanDoneFormat), baseFallback.ScanDoneFormat),
            BlocksDescription: Get(nameof(BlocksDescription), baseFallback.BlocksDescription),
            BlocksColName: Get(nameof(BlocksColName), baseFallback.BlocksColName),
            BlocksColProcesses: Get(nameof(BlocksColProcesses), baseFallback.BlocksColProcesses),
            BlocksColPaths: Get(nameof(BlocksColPaths), baseFallback.BlocksColPaths),
            BlocksAddFile: Get(nameof(BlocksAddFile), baseFallback.BlocksAddFile),
            BlocksAddFileTitle: Get(nameof(BlocksAddFileTitle), baseFallback.BlocksAddFileTitle),
            BlocksFileDialogFilter: Get(nameof(BlocksFileDialogFilter), baseFallback.BlocksFileDialogFilter),
            BlocksRemoveRule: Get(nameof(BlocksRemoveRule), baseFallback.BlocksRemoveRule),
            BlocksRemoveNow: Get(nameof(BlocksRemoveNow), baseFallback.BlocksRemoveNow),
            BlocksRemovingNow: Get(nameof(BlocksRemovingNow), baseFallback.BlocksRemovingNow),
            BlocksRemoveConfirm: Get(nameof(BlocksRemoveConfirm), baseFallback.BlocksRemoveConfirm),
            BlocksRemoveNoneFound: Get(nameof(BlocksRemoveNoneFound), baseFallback.BlocksRemoveNoneFound),
            BlocksRemoveDoneFormat: Get(nameof(BlocksRemoveDoneFormat), baseFallback.BlocksRemoveDoneFormat),
            BlocksRemoveDryRunFormat: Get(nameof(BlocksRemoveDryRunFormat), baseFallback.BlocksRemoveDryRunFormat),
            BlocksCleanSystem: Get(nameof(BlocksCleanSystem), baseFallback.BlocksCleanSystem),
            BlocksRefreshSystem: Get(nameof(BlocksRefreshSystem), baseFallback.BlocksRefreshSystem),
            BlocksSysCleanNone: Get(nameof(BlocksSysCleanNone), baseFallback.BlocksSysCleanNone),
            BlocksSysFoundHeader: Get(nameof(BlocksSysFoundHeader), baseFallback.BlocksSysFoundHeader),
            BlocksSysDoneFormat: Get(nameof(BlocksSysDoneFormat), baseFallback.BlocksSysDoneFormat),
            BlocksSysAdminNeeded: Get(nameof(BlocksSysAdminNeeded), baseFallback.BlocksSysAdminNeeded),
            BuiltInBlockYandexName: Get(nameof(BuiltInBlockYandexName), baseFallback.BuiltInBlockYandexName),
            BuiltInBlockMaxName: Get(nameof(BuiltInBlockMaxName), baseFallback.BuiltInBlockMaxName),
            BuiltInBlock360Name: Get(nameof(BuiltInBlock360Name), baseFallback.BuiltInBlock360Name)
        );
    }

    private static readonly UiStrings EmbeddedEnglishFallback = new(
        AppTitle: "UncheckyNG — Installer Guard",
        TabOverview: "Overview & Log",
        TabBlocks: "App Blocks",
        TabHosts: "Hosts Blocking",
        TabRules: "Rules",
        TabSettings: "Settings",
        StatusActive: "Protection active (Win32 + UIA + Owner-Draw, no DLL injection)",
        StatusActiveAdmin: "Protection active (Administrator • Win32 + UIA + Owner-Draw)",
        StatusLimitedNoAdmin: "Not Administrator: UAC-elevated installers (AIMP, Inno, MSI) are blocked by UIPI — click 'Restart as Admin'",
        StatusPaused: "Protection paused",
        StatusDryRun: "Dry-run mode active (no clicks performed)",
        BtnPause: "Pause",
        BtnResume: "Resume",
        BtnScanNow: "Scan now",
        BtnClearLog: "Clear log",
        BtnRestartAdmin: "Restart as Admin",
        ColTime: "Time",
        ColProcess: "Process",
        ColAction: "Action",
        ColControl: "Control",
        ColResult: "Result",
        HostsDescription: "Optional blocking of known adware/bundle CDNs in the hosts file between # unchecky_ng_begin and # unchecky_ng_end. A backup hosts.unchecky_ng.bak is created before the first write.",
        HostsStatusFormat: "File: {0}\r\nUncheckyNG block: {1}\r\nManaged domains: {2} / {3}\r\nWrite access: {4}{5}",
        HostsStateUpToDate: "Active (up to date)",
        HostsStateOutdated: "Active (outdated)",
        HostsStateNotInstalled: "Not installed",
        HostsWriteYes: "Yes",
        HostsWriteNoAdmin: "No (Admin required)",
        HostsErrorPrefix: "Error: ",
        HostsApply: "Apply block",
        HostsRemove: "Remove block",
        HostsRefresh: "Refresh status",
        HostsPreview: "Preview",
        HostsAdminNeeded: "Run UncheckyNG as Administrator to modify the hosts file.",
        HostsWriteBlockedAdmin: "Could not write to the hosts file even as Administrator (may be locked by Windows Defender / antivirus or the original Unchecky service).\r\n\r\nDetails: ",
        HostsUpdated: "Hosts block applied successfully.",
        HostsRemoved: "UncheckyNG block removed from hosts file.",
        RulesHint: "Rules are stored in editable JSON. You can reset to built-in defaults at any time.",
        RulesOpenFile: "Open rules.json",
        RulesReload: "Reload rules",
        RulesExportDefault: "Reset to defaults",
        RulesReloaded: "Rules reloaded.",
        ChkDryRun: "Dry-run mode (log detections only, do not uncheck)",
        ChkNotifications: "Show tray notifications",
        ChkWarnOnRecheck: "Warn when an unchecked offer or Custom setup choice is changed back",
        ChkStartMinimized: "Start minimized to tray",
        ChkStartWithWindows: "Start with Windows (minimized to tray)",
        ChkRunAsAdmin: "Request Administrator privileges (UAC) by default",
        ChkAutoRemoveBlocked: "Automatically remove blocked software and installers from PC",
        ChkAutoCheckUpdates: "Automatically check for updates on startup",
        LblInterval: "Scan interval (ms):",
        LblLanguage: "Interface language:",
        LblExclusions: "Excluded processes (one name per line, without .exe):",
        BtnSaveSettings: "Save settings",
        SettingsSaved: "Settings saved.",
        LblVersionFormat: "Current version: {0}",
        BtnCheckUpdates: "Check for updates",
        TrayOpen: "Open UncheckyNG",
        TrayCheckUpdates: "Check for updates",
        TrayRestartAdmin: "Restart as Administrator",
        TrayExit: "Exit",
        UpdateChecking: "Checking for updates...",
        UpdateUpToDateFormat: "You are using the latest version of UncheckyNG ({0}).",
        UpdateCheckFailedFormat: "Failed to check for updates:\r\n{0}",
        UpdateBalloonFormat: "New version {0} is available (current: {1}).\nClick to download and install.",
        UpdateDialogTitle: "UncheckyNG — Update Available",
        UpdateAvailableHeaderFormat: "New version {0} is available! (Current: {1})",
        UpdateAvailableBodyFormat: "UncheckyNG will download {0} ({1}) from official GitHub Releases and automatically verify its SHA-256 checksum against SHA256SUMS.txt before launching the installer.",
        UpdateBtnDownloadInstall: "Download and install",
        UpdateBtnOpenGitHub: "Open GitHub",
        UpdateBtnCancel: "Cancel",
        UpdateStatusDownloadingChecksums: "Downloading SHA256SUMS.txt...",
        UpdateStatusDownloadingInstallerFormat: "Downloading installer... {0}",
        UpdateStatusVerifyingSha256: "Verifying SHA-256 checksum...",
        UpdateStatusVerifiedLaunching: "SHA-256 verified! Launching installer...",
        UpdateChecksumMismatchFormat: "Security check failed! SHA-256 checksum mismatch — the downloaded file has been deleted.\r\n\r\nExpected: {0}\r\nActual: {1}",
        UpdateDownloadFailedFormat: "Update download failed:\r\n{0}",
        BalloonTitle: "UncheckyNG",
        BalloonUnchecked: "Unchecked unwanted offer: ",
        BalloonCustom: "Selected custom install: ",
        BalloonDeclinedOffer: "Declined optional offer: ",
        BalloonWarn: "Potential unwanted offer detected: ",
        BalloonRechecked: "Warning! Previously unchecked offer was re-checked: ",
        BalloonCustomReverted: "Warning! Express/Typical install was re-selected: ",
        BalloonClickToUncheck: "Click this notification to uncheck it again.",
        BalloonClickToRestoreCustom: "Click this notification to switch back to Custom.",
        BalloonNeedAdmin: "Installer runs as Administrator (click to restart UncheckyNG elevated): ",
        BalloonBlocked: "Blocked launch: ",
        BalloonRemoved: "Removed blocked software: ",
        RecheckWarnTitle: "UncheckyNG — Warning",
        RecheckWarnHeader: "Unchecked offer was re-checked!",
        RecheckWarnBodyFormat: "In installer \"{0}\", a potentially unwanted offer checkbox that UncheckyNG previously unchecked has been checked again:\r\n\r\n\"{1}\"\r\n\r\nIf you checked it accidentally (or the installer re-checked it), click 'Uncheck it again'.",
        RecheckBtnUncheck: "Uncheck it again",
        RecheckBtnKeep: "Keep checked",
        CustomRevertWarnHeader: "Express/Typical setup was re-selected!",
        CustomRevertWarnBodyFormat: "In installer \"{0}\", Express/Typical setup (\"{1}\") was selected again instead of the Custom option that UncheckyNG previously chose.\r\n\r\nExpress/Typical mode may install hidden unwanted offers. Click 'Switch back to Custom' to restore Custom setup.",
        CustomRevertBtnRestore: "Switch back to Custom",
        CustomRevertBtnKeep: "Keep selected",
        ResultApplied: "Applied",
        ResultDryRun: "Dry-run",
        ResultWarnOnly: "Warning",
        ResultNeedAdmin: "Need Admin",
        ResultSkipped: "Not changed",
        AlreadyRunning: "UncheckyNG is already running (check the system tray).",
        ActionUncheck: "Uncheck",
        ActionCustom: "Custom install",
        ActionDeclineOffer: "Declined offer",
        ActionWarn: "Warning",
        ActionWarnRechecked: "Offer re-checked",
        ActionWarnCustomReverted: "Reverted to Express",
        ActionBlock: "Blocked launch",
        ActionRemoveApp: "Removed app",
        StatHandledPrefix: "Logged events: ",
        ScanNoMatches: "No unwanted offers or blocked processes found.",
        ScanDoneFormat: "Scan complete. Events found: {0}",
        BlocksDescription: "Block selected installers (.exe / .msi) and their installed executables inside UncheckyNG (supports * wildcards and PE metadata / publisher matching even when an .exe is renamed). Uncheck an item to temporarily allow it.",
        BlocksColName: "Rule",
        BlocksColProcesses: "Processes (.exe / wildcards)",
        BlocksColPaths: "Paths / MSI / PE Metadata",
        BlocksAddFile: "Add file (.exe / .msi)...",
        BlocksAddFileTitle: "Select file to block",
        BlocksFileDialogFilter: "Installers & Programs (*.exe;*.msi)|*.exe;*.msi|All files (*.*)|*.*",
        BlocksRemoveRule: "Remove rule",
        BlocksRemoveNow: "Find and remove now",
        BlocksRemovingNow: "Searching and removing...",
        BlocksRemoveConfirm: "UncheckyNG will permanently uninstall enabled blocked software and permanently delete its folders and installer files (.exe / .msi).\r\n\r\nContinue?",
        BlocksRemoveNoneFound: "No installed blocked software or installer files were found on this PC (clean).",
        BlocksRemoveDoneFormat: "Removal complete.\r\nUninstalled apps: {0}\r\nDeleted files/folders: {1}\r\nCleaned autostart/shortcuts: {2}\r\nScheduled on reboot (locked): {3}",
        BlocksRemoveDryRunFormat: "Dry-run scan complete (nothing deleted).\r\nFound apps: {0}\r\nFound files/folders: {1}\r\nFound autostart/shortcuts: {2}",
        BlocksCleanSystem: "Remove Windows system blocks",
        BlocksRefreshSystem: "Check system blocks",
        BlocksSysCleanNone: "No Windows system blocks detected for Yandex / MAX (clean).",
        BlocksSysFoundHeader: "Detected Windows system blocks ({0}):",
        BlocksSysDoneFormat: "Removed system blocks: {0}. Access denied (Admin required): {1}.",
        BlocksSysAdminNeeded: "Administrator privileges are required to remove Windows system policies (Policies\\DisallowRun, AppLocker, LocalMachine\\Disallowed). Click 'Restart as Admin' and try again.",
        BuiltInBlockYandexName: "Yandex (Yandex.exe and browser)",
        BuiltInBlockMaxName: "MAX (MAX.msi and app)",
        BuiltInBlock360Name: "360 Total Security (360TS_Setup_Mini.exe and 360 installers)"
    );
}
