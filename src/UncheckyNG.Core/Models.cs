using System.Text.Json.Serialization;

namespace UncheckyNG.Core;

public enum WindowScanKind
{
    None,
    Installer,
    EmbeddedUpdater
}

public enum ControlKind
{
    Unknown,
    CheckBox,
    RadioButton,
    Button
}

public enum ControlAction
{
    None,
    Uncheck,
    SelectCustomOption,
    DeclineOffer,
    Warn,
    BlockProcess,
    RemoveBlockedApp,
    WarnRechecked,
    WarnCustomReverted
}

public enum RuleMatchSource
{
    None,
    OfferPhrase,
    SecondaryBrand,
    CustomInstallRadio,
    OptionalOfferDeclineButton,
    SuspiciousAcceptButton,
    BlockedApp
}

public sealed class BlockedAppRule
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("processNames")]
    public List<string> ProcessNames { get; set; } = [];

    [JsonPropertyName("pathPatterns")]
    public List<string> PathPatterns { get; set; } = [];

    [JsonPropertyName("commandLinePatterns")]
    public List<string> CommandLinePatterns { get; set; } = [];

    [JsonPropertyName("windowTitlePatterns")]
    public List<string> WindowTitlePatterns { get; set; } = [];

    [JsonPropertyName("publisherPatterns")]
    public List<string> PublisherPatterns { get; set; } = [];

    [JsonPropertyName("productPatterns")]
    public List<string> ProductPatterns { get; set; } = [];

    [JsonPropertyName("originalFileNames")]
    public List<string> OriginalFileNames { get; set; } = [];
}

public sealed record BinaryMetadata(
    string CompanyName,
    string ProductName,
    string FileDescription,
    string OriginalFileName,
    string SignerSubject
);

public sealed record ProcessCandidate(
    int ProcessId,
    string ProcessName,
    string ImagePath,
    string CommandLine,
    string MainWindowTitle = "",
    string MainWindowClass = "",
    BinaryMetadata? Metadata = null
);

public sealed record SystemBlocksStatus(
    IReadOnlyList<string> DisallowRunEntries,
    IReadOnlyList<string> AppLockerPublisherRules,
    IReadOnlyList<string> DisallowedCertificates,
    IReadOnlyList<string> ZoneBlockedFiles
)
{
    public int TotalCount =>
        DisallowRunEntries.Count +
        AppLockerPublisherRules.Count +
        DisallowedCertificates.Count +
        ZoneBlockedFiles.Count;
}

public sealed record SystemBlocksCleanupResult(
    int RemovedCount,
    int AccessDeniedCount,
    IReadOnlyList<string> Details
);

public sealed record WindowCandidate(
    nint Handle,
    int ProcessId,
    string ProcessName,
    string ClassName,
    string Title
);

public sealed record ControlCandidate(
    string Signature,
    ControlKind Kind,
    string Text,
    bool IsChecked,
    bool IsEnabled,
    bool IsVisible,
    nint Handle,
    string ClassName,
    IReadOnlyList<string> SiblingTexts,
    bool HasCheckedSiblingMatchingExpress
);

public sealed record ClassificationResult(
    ControlAction Action,
    RuleMatchSource Source,
    string Reason,
    string? MatchedRule
);

public sealed record ScanEvent(
    DateTimeOffset Timestamp,
    string ProcessName,
    int ProcessId,
    string WindowTitle,
    string ControlText,
    ControlAction Action,
    bool Applied,
    bool DryRun,
    string Reason,
    bool RequiresElevation = false,
    string? ControlKey = null,
    [property: JsonIgnore] long WindowHandle = 0,
    [property: JsonIgnore] string? TargetImagePath = null,
    [property: JsonIgnore] string? TargetMsiPath = null,
    [property: JsonIgnore] string? MatchedRuleId = null
);

public sealed class RulesConfig
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("installerWindowClasses")]
    public List<string> InstallerWindowClasses { get; set; } = [];

    [JsonPropertyName("installerTitlePatterns")]
    public List<string> InstallerTitlePatterns { get; set; } = [];

    [JsonPropertyName("installerProcessPatterns")]
    public List<string> InstallerProcessPatterns { get; set; } = [];

    [JsonPropertyName("embeddedUpdaterProcesses")]
    public List<string> EmbeddedUpdaterProcesses { get; set; } = [];

    [JsonPropertyName("excludedProcesses")]
    public List<string> ExcludedProcesses { get; set; } = [];

    [JsonPropertyName("excludedProcessPatterns")]
    public List<string> ExcludedProcessPatterns { get; set; } = [];

    [JsonPropertyName("licenseGuardPatterns")]
    public List<string> LicenseGuardPatterns { get; set; } = [];

    [JsonPropertyName("coreOptionGuardPatterns")]
    public List<string> CoreOptionGuardPatterns { get; set; } = [];

    [JsonPropertyName("optOutNegationPatterns")]
    public List<string> OptOutNegationPatterns { get; set; } = [];

    [JsonPropertyName("offerPhrasePatterns")]
    public List<string> OfferPhrasePatterns { get; set; } = [];

    [JsonPropertyName("secondaryBrandKeywords")]
    public List<string> SecondaryBrandKeywords { get; set; } = [];

    [JsonPropertyName("expressRadioPatterns")]
    public List<string> ExpressRadioPatterns { get; set; } = [];

    [JsonPropertyName("customRadioPatterns")]
    public List<string> CustomRadioPatterns { get; set; } = [];

    [JsonPropertyName("suspiciousAcceptButtonPatterns")]
    public List<string> SuspiciousAcceptButtonPatterns { get; set; } = [];

    [JsonPropertyName("offerSkipAllButtonPatterns")]
    public List<string> OfferSkipAllButtonPatterns { get; set; } = [];

    [JsonPropertyName("offerDeclineButtonPatterns")]
    public List<string> OfferDeclineButtonPatterns { get; set; } = [];

    [JsonPropertyName("offerAcceptButtonPatterns")]
    public List<string> OfferAcceptButtonPatterns { get; set; } = [];

    [JsonPropertyName("offerBackButtonPatterns")]
    public List<string> OfferBackButtonPatterns { get; set; } = [];

    [JsonPropertyName("offerPageContextPatterns")]
    public List<string> OfferPageContextPatterns { get; set; } = [];

    [JsonPropertyName("hostsBlockDomains")]
    public List<string> HostsBlockDomains { get; set; } = [];

    [JsonPropertyName("blockedApps")]
    public List<BlockedAppRule> BlockedApps { get; set; } = [];
}

public sealed class AppSettings
{
    public bool ProtectionEnabled { get; set; } = true;
    public bool DryRun { get; set; } = false;
    public bool ShowNotifications { get; set; } = true;
    public bool WarnOnRecheck { get; set; } = true;
    public bool StartMinimized { get; set; } = false;
    public bool StartWithWindows { get; set; } = false;
    public bool RunAsAdministrator { get; set; } = true;
    public bool AutoRemoveBlockedApps { get; set; } = true;
    public bool AutoCheckUpdates { get; set; } = true;
    public int ScanIntervalMs { get; set; } = 600;
    public string Language { get; set; } = GetDefaultLanguage();
    public List<string> UserExcludedProcesses { get; set; } = [];

    public static string GetDefaultLanguage() =>
        LanguageCatalog.DetectFromCulture();
}

public sealed record HostsStatus(
    string HostsPath,
    bool Exists,
    bool BlockPresent,
    int ManagedDomainCount,
    int ExpectedDomainCount,
    bool UpToDate,
    bool CanWrite,
    string? Error
);

public sealed record BlockedAppRemovalReport(
    int UninstalledAppsCount,
    int DeletedFilesAndDirsCount,
    int CleanedAutostartAndShortcutsCount,
    int ScheduledForRebootCount,
    bool DryRun,
    IReadOnlyList<string> Details,
    IReadOnlyList<ScanEvent> Events
)
{
    public int TotalActions =>
        UninstalledAppsCount +
        DeletedFilesAndDirsCount +
        CleanedAutostartAndShortcutsCount +
        ScheduledForRebootCount;
}
