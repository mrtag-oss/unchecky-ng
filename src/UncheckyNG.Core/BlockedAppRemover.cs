using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace UncheckyNG.Core;

/// <summary>
/// Completely uninstalls and removes software matching enabled <see cref="BlockedAppRule"/> entries:
/// 1) Terminates active processes for the matched rule;
/// 2) Runs official Windows uninstallers silently (HKLM/HKCU Uninstall keys);
/// 3) Permanently removes matched installation directories (scheduling locked DLLs via MoveFileEx on reboot);
/// 4) Cleans matching autostart Run keys, Desktop/Start Menu shortcuts, and stale Uninstall registry entries;
/// 5) Permanently removes blocked installer files (.exe / .msi) including renamed .exe detected by PE metadata.
/// Hardened with strict protected-path guards so Windows, root directories, and unrelated software are never touched.
/// </summary>
public static class BlockedAppRemover
{
    private const uint MOVEFILE_DELAY_UNTIL_REBOOT = 0x00000004;
    private static readonly TimeSpan UninstallerTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    private static readonly HashSet<string> GenericExecutableNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "setup.exe", "install.exe", "installer.exe", "update.exe", "updater.exe",
        "uninstall.exe", "browser.exe", "launcher.exe", "app.exe", "client.exe",
        "main.exe", "run.exe", "start.exe", "helper.exe", "service.exe", "agent.exe"
    };

    private static readonly HashSet<string> RemovableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msi", ".msp", ".bat", ".cmd", ".lnk"
    };

    private static readonly string[] UninstallRegistryPaths =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    ];

    private static readonly string[] RunRegistryPaths =
    [
        @"Software\Microsoft\Windows\CurrentVersion\Run",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"
    ];

    public sealed class RemovalScanEnvironment
    {
        public IReadOnlyList<string>? InstallRoots { get; init; }
        public IReadOnlyList<string>? InstallerSearchDirs { get; init; }
        public IReadOnlyList<string>? ShortcutDirs { get; init; }
        public bool SkipRegistryUninstallAndRun { get; init; }
        public bool SkipProcessTermination { get; init; }
    }

    public static BlockedAppRemovalReport RemoveAllEnabled(
        IEnumerable<BlockedAppRule> rules,
        bool dryRun = false,
        RemovalScanEnvironment? env = null)
    {
        var enabledRules = rules.Where(r => r.Enabled).ToList();
        if (enabledRules.Count == 0)
            return new BlockedAppRemovalReport(0, 0, 0, 0, dryRun, [], []);

        var uninstalled = 0;
        var deletedFilesDirs = 0;
        var cleanedEntries = 0;
        var scheduledReboot = 0;
        var details = new List<string>();
        var events = new List<ScanEvent>();

        foreach (var rule in enabledRules)
        {
            var partial = RemoveForRule(rule, blockedExePath: null, blockedMsiPath: null, dryRun: dryRun, env: env);
            uninstalled += partial.UninstalledAppsCount;
            deletedFilesDirs += partial.DeletedFilesAndDirsCount;
            cleanedEntries += partial.CleanedAutostartAndShortcutsCount;
            scheduledReboot += partial.ScheduledForRebootCount;
            details.AddRange(partial.Details);
            events.AddRange(partial.Events);
        }

        return new BlockedAppRemovalReport(
            uninstalled,
            deletedFilesDirs,
            cleanedEntries,
            scheduledReboot,
            dryRun,
            details,
            events);
    }

    public static BlockedAppRemovalReport RemoveForRule(
        BlockedAppRule rule,
        string? blockedExePath = null,
        string? blockedMsiPath = null,
        bool dryRun = false,
        RemovalScanEnvironment? env = null)
    {
        var uninstalled = 0;
        var deletedFilesDirs = 0;
        var cleanedEntries = 0;
        var scheduledReboot = 0;
        var details = new List<string>();
        var events = new List<ScanEvent>();
        var removedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var removedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!rule.Enabled)
            return new BlockedAppRemovalReport(0, 0, 0, 0, dryRun, details, events);

        // 0. Discover candidate installation directories up front so we can stop & remove
        //    Windows Services and Scheduled Tasks FIRST (preventing SCM/Task Scheduler from
        //    respawning SYSTEM updaters like Yandex's service_update.exe while we clean up).
        var candidateDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in FindMatchingInstallDirectories(rule, env?.InstallRoots))
            candidateDirs.Add(dir);

        var matchedEntries = env?.SkipRegistryUninstallAndRun == true
            ? new List<UninstallEntry>()
            : FindMatchingUninstallEntries(rule);

        foreach (var entry in matchedEntries)
        {
            if (!string.IsNullOrWhiteSpace(entry.InstallLocation) &&
                IsSafeToDeleteDirectory(entry.InstallLocation))
            {
                candidateDirs.Add(NormalizeDirPath(entry.InstallLocation));
            }
        }

        // 1. Stop & remove matching Windows Services and Scheduled Tasks FIRST so they stop respawning.
        if (env?.SkipRegistryUninstallAndRun != true)
        {
            cleanedEntries += StopAndDeleteMatchingServices(rule, blockedExePath, candidateDirs, dryRun, details, events);
            cleanedEntries += DeleteMatchingScheduledTasks(rule, blockedExePath, candidateDirs, dryRun, details, events);
        }

        // 2. Ensure processes matching this rule (including SYSTEM updaters via SeDebugPrivilege) are terminated.
        if (!dryRun && env?.SkipProcessTermination != true)
        {
            try
            {
                var singleBlocker = new ProcessBlocker([rule]);
                var killed = singleBlocker.ScanAndBlockOnce(dryRun: false);
                if (killed.Count > 0)
                    Thread.Sleep(250);
            }
            catch { }
        }

        // 3. Run official Windows uninstallers from HKLM/HKCU Uninstall registry keys.
        if (env?.SkipRegistryUninstallAndRun != true)
        {
            foreach (var entry in matchedEntries)
            {
                if (dryRun)
                {
                    uninstalled++;
                    details.Add($"[Dry-run] Would uninstall: {entry.DisplayName}");
                    events.Add(MakeEvent(rule, entry.DisplayName, dryRun: true, applied: false, $"Dry-run matched installed app ({entry.RegistryKeyPath})"));
                    continue;
                }

                var cmd = BuildSilentUninstallCommand(entry.QuietUninstallString, entry.UninstallString);
                var ran = false;
                if (cmd is not null)
                    ran = TryRunUninstaller(cmd.Value.FileName, cmd.Value.Arguments);

                // Terminate any lingering processes spawned or left by the app/uninstaller.
                if (env?.SkipProcessTermination != true)
                {
                    try
                    {
                        var singleBlocker = new ProcessBlocker([rule]);
                        if (singleBlocker.ScanAndBlockOnce(dryRun: false).Count > 0)
                            Thread.Sleep(250);
                    }
                    catch { }
                }

                uninstalled++;
                details.Add(ran
                    ? $"Uninstalled: {entry.DisplayName}"
                    : $"Cleaned app entry (uninstaller unavailable/timed out): {entry.DisplayName}");
                events.Add(MakeEvent(rule, entry.DisplayName, dryRun: false, applied: true,
                    ran ? $"Ran silent uninstaller for {entry.DisplayName}" : $"Cleaned leftover uninstall entry for {entry.DisplayName}"));

                // Remove stale Uninstall registry key if still left behind.
                if (TryDeleteUninstallKey(entry.Hive, entry.ParentSubKey, entry.KeyName))
                    cleanedEntries++;
            }
        }

        // 4. Permanently delete matched installation folders (safest deepest-checked dirs only).
        foreach (var dir in candidateDirs.OrderByDescending(d => d.Length))
        {
            if (!Directory.Exists(dir) || !IsSafeToDeleteDirectory(dir))
                continue;

            if (dryRun)
            {
                deletedFilesDirs++;
                removedRoots.Add(dir);
                details.Add($"[Dry-run] Would delete folder: {dir}");
                events.Add(MakeEvent(rule, dir, dryRun: true, applied: false, "Dry-run matched blocked app folder"));
                continue;
            }

            var (deletedOk, rebootFiles) = TryDeleteDirectoryPermanently(dir);
            removedRoots.Add(dir);
            if (deletedOk)
            {
                deletedFilesDirs++;
                details.Add($"Deleted folder: {dir}");
                events.Add(MakeEvent(rule, dir, dryRun: false, applied: true, "Permanently deleted blocked app folder"));
            }
            else if (rebootFiles > 0)
            {
                scheduledReboot += rebootFiles;
                details.Add($"Scheduled locked files for deletion on reboot ({rebootFiles}): {dir}");
                events.Add(MakeEvent(rule, dir, dryRun: false, applied: true, $"Deleted unlocked files; {rebootFiles} locked file(s) scheduled on reboot"));
            }
        }

        // 5. Permanently delete exact blocked executable / MSI file and any matching installer files on disk.
        var candidateFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(blockedExePath) && IsSafeToDeleteFile(blockedExePath))
            candidateFiles.Add(Path.GetFullPath(blockedExePath));

        if (!string.IsNullOrWhiteSpace(blockedMsiPath) && IsSafeToDeleteFile(blockedMsiPath))
            candidateFiles.Add(Path.GetFullPath(blockedMsiPath));

        foreach (var file in FindMatchingInstallerFiles(rule, env?.InstallerSearchDirs))
            candidateFiles.Add(file);

        foreach (var file in candidateFiles)
        {
            if (!File.Exists(file) || !IsSafeToDeleteFile(file))
                continue;

            if (dryRun)
            {
                deletedFilesDirs++;
                removedFiles.Add(file);
                details.Add($"[Dry-run] Would delete file: {file}");
                events.Add(MakeEvent(rule, Path.GetFileName(file), dryRun: true, applied: false, $"Dry-run matched blocked file: {file}"));
                continue;
            }

            var (deleted, scheduled) = TryDeleteFilePermanently(file);
            if (deleted)
            {
                deletedFilesDirs++;
                removedFiles.Add(file);
                details.Add($"Deleted file: {file}");
                events.Add(MakeEvent(rule, Path.GetFileName(file), dryRun: false, applied: true, $"Permanently deleted blocked file: {file}"));
            }
            else if (scheduled)
            {
                scheduledReboot++;
                removedFiles.Add(file);
                details.Add($"Scheduled locked file for deletion on reboot: {file}");
                events.Add(MakeEvent(rule, Path.GetFileName(file), dryRun: false, applied: true, $"Locked file scheduled for deletion on reboot: {file}"));
            }
        }

        // 6. Clean autostart Run registry values and Desktop/Start Menu shortcuts pointing to removed software.
        if (env?.SkipRegistryUninstallAndRun != true && (removedRoots.Count > 0 || removedFiles.Count > 0))
        {
            cleanedEntries += CleanMatchingRunEntries(rule, removedRoots, removedFiles, dryRun, details);
        }

        if (removedRoots.Count > 0 || removedFiles.Count > 0)
        {
            cleanedEntries += CleanMatchingShortcuts(rule, removedRoots, removedFiles, env?.ShortcutDirs, dryRun, details);
        }

        return new BlockedAppRemovalReport(
            uninstalled,
            deletedFilesDirs,
            cleanedEntries,
            scheduledReboot,
            dryRun,
            details,
            events);
    }

    /// <summary>
    /// Extracts an explicit .msi file path from an msiexec command line (quoted or unquoted).
    /// </summary>
    public static string? ExtractMsiPathFromCommandLine(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
            return null;

        // Quoted path ending in .msi: "C:\Path With Spaces\MAX.msi"
        var quoted = Regex.Match(commandLine, @"""([^""]+\.msi)""", RegexOptions.IgnoreCase, RegexTimeout);
        if (quoted.Success)
        {
            var path = quoted.Groups[1].Value.Trim();
            if (Path.IsPathFullyQualified(path))
                return path;
        }

        // Unquoted rooted path ending in .msi: C:\Downloads\MAX.msi
        var unquoted = Regex.Match(commandLine, @"(?:^|\s|=)([A-Za-z]:\\[^\s""']+\.msi)(?=$|\s|"")", RegexOptions.IgnoreCase, RegexTimeout);
        if (unquoted.Success)
            return unquoted.Groups[1].Value.Trim();

        return null;
    }

    /// <summary>
    /// Converts a Windows Uninstall registry command into a non-interactive silent uninstaller invocation.
    /// </summary>
    public static (string FileName, string Arguments)? BuildSilentUninstallCommand(string? quietUninstallString, string? uninstallString)
    {
        var raw = !string.IsNullOrWhiteSpace(quietUninstallString)
            ? quietUninstallString.Trim()
            : uninstallString?.Trim();

        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var isAlreadyQuiet = !string.IsNullOrWhiteSpace(quietUninstallString);

        // Handle MSI uninstallers (MsiExec.exe /I{GUID} or /X{GUID})
        if (raw.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            var guidMatch = Regex.Match(raw, @"\{[0-9A-Fa-f\-]{36}\}", RegexOptions.None, RegexTimeout);
            if (guidMatch.Success)
                return ("msiexec.exe", $"/X{guidMatch.Value} /qn /norestart");
        }

        var (exe, args) = SplitCommandLine(raw);
        if (string.IsNullOrWhiteSpace(exe))
            return null;

        if (isAlreadyQuiet)
            return (exe, args);

        var fileName = Path.GetFileName(exe);
        if (fileName.StartsWith("unins", StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            // Inno Setup uninstaller
            var extra = args.Contains("/VERYSILENT", StringComparison.OrdinalIgnoreCase) ? "" : " /VERYSILENT /NORESTART /SUPPRESSMSGBOXES";
            return (exe, (args + extra).Trim());
        }

        if (args.Contains("--uninstall", StringComparison.OrdinalIgnoreCase))
        {
            // Chromium / Yandex Browser style uninstaller
            var extra = args.Contains("--force-uninstall", StringComparison.OrdinalIgnoreCase) ? "" : " --force-uninstall";
            return (exe, (args + extra).Trim());
        }

        if (fileName.Contains("uninstall", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(args))
            return (exe, "/S");

        return (exe, args);
    }

    /// <summary>
    /// Returns true if <paramref name="path"/> is a protected OS/system/user root folder that must NEVER be deleted.
    /// </summary>
    public static bool IsProtectedDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return true;

        string rawFull;
        try { rawFull = Path.GetFullPath(path.Trim().Trim('"')); }
        catch { return true; }

        // Drive roots (C:\, D:\) and UNC share roots
        var root = Path.GetPathRoot(rawFull);
        var full = rawFull.TrimEnd('\\', '/');
        if (string.IsNullOrEmpty(root) ||
            full.Length <= 2 ||
            string.Equals(full, root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            return true;

        // Windows directory and EVERYTHING inside it
        var winDir = NormalizeDirPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        if (!string.IsNullOrEmpty(winDir) &&
            (string.Equals(full, winDir, StringComparison.OrdinalIgnoreCase) ||
             full.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase)))
            return true;

        // UncheckyNG's own install directory and data directory
        var selfAppDir = NormalizeDirPath(AppContext.BaseDirectory);
        if (!string.IsNullOrEmpty(selfAppDir) &&
            (string.Equals(full, selfAppDir, StringComparison.OrdinalIgnoreCase) ||
             full.StartsWith(selfAppDir + "\\", StringComparison.OrdinalIgnoreCase)))
            return true;

        var selfDataDir = NormalizeDirPath(SettingsStore.GetAppDataDir());
        if (!string.IsNullOrEmpty(selfDataDir) &&
            (string.Equals(full, selfDataDir, StringComparison.OrdinalIgnoreCase) ||
             full.StartsWith(selfDataDir + "\\", StringComparison.OrdinalIgnoreCase)))
            return true;

        var userProfile = NormalizeDirPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var protectedExact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddProtected(string? candidate)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                try { protectedExact.Add(NormalizeDirPath(candidate)); }
                catch { }
            }
        }

        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.Programs));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu));
        AddProtected(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu));
        AddProtected(userProfile);
        AddProtected(Path.GetDirectoryName(userProfile)); // C:\Users
        AddProtected(Path.GetTempPath());

        if (!string.IsNullOrEmpty(userProfile))
        {
            AddProtected(Path.Combine(userProfile, "Downloads"));
            AddProtected(Path.Combine(userProfile, "AppData"));
            AddProtected(Path.Combine(userProfile, "AppData", "Local", "Programs"));
            AddProtected(Path.Combine(userProfile, "AppData", "LocalLow"));
        }

        return protectedExact.Contains(full);
    }

    public static bool IsSafeToDeleteDirectory(string? path)
    {
        if (IsProtectedDirectory(path))
            return false;

        try
        {
            var full = NormalizeDirPath(path!);
            // Require at least 2 path segments below drive root (e.g. C:\Program Files\Yandex)
            var segments = full.Split('\\', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 3)
                return false;

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsSafeToDeleteFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        string full;
        try { full = Path.GetFullPath(path.Trim().Trim('"')); }
        catch { return false; }

        var winDir = NormalizeDirPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        if (!string.IsNullOrEmpty(winDir) &&
            full.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase))
            return false;

        var selfAppDir = NormalizeDirPath(AppContext.BaseDirectory);
        if (!string.IsNullOrEmpty(selfAppDir) &&
            full.StartsWith(selfAppDir + "\\", StringComparison.OrdinalIgnoreCase))
            return false;

        var selfDataDir = NormalizeDirPath(SettingsStore.GetAppDataDir());
        if (!string.IsNullOrEmpty(selfDataDir) &&
            full.StartsWith(selfDataDir + "\\", StringComparison.OrdinalIgnoreCase))
            return false;

        var fileName = Path.GetFileName(full);
        if (fileName.StartsWith("UncheckyNG", StringComparison.OrdinalIgnoreCase) ||
            fileName.StartsWith("UncheckyNg", StringComparison.OrdinalIgnoreCase))
            return false;

        var ext = Path.GetExtension(full);
        return RemovableExtensions.Contains(ext);
    }

    private sealed record UninstallEntry(
        RegistryKey Hive,
        string ParentSubKey,
        string KeyName,
        string RegistryKeyPath,
        string DisplayName,
        string Publisher,
        string InstallLocation,
        string UninstallString,
        string QuietUninstallString,
        string DisplayIcon
    );

    private static List<UninstallEntry> FindMatchingUninstallEntries(BlockedAppRule rule)
    {
        var matches = new List<UninstallEntry>();
        var hives = new (RegistryKey Hive, string Name)[]
        {
            (Registry.LocalMachine, "HKLM"),
            (Registry.CurrentUser, "HKCU")
        };

        foreach (var (hive, hiveName) in hives)
        {
            foreach (var subPath in UninstallRegistryPaths)
            {
                // WOW6432Node is only under HKLM
                if (hive == Registry.CurrentUser && subPath.Contains("WOW6432Node", StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    using var rootKey = hive.OpenSubKey(subPath, writable: false);
                    if (rootKey is null)
                        continue;

                    foreach (var subName in rootKey.GetSubKeyNames())
                    {
                        try
                        {
                            using var appKey = rootKey.OpenSubKey(subName, writable: false);
                            if (appKey is null)
                                continue;

                            if (appKey.GetValue("SystemComponent") is int sc && sc == 1)
                                continue;

                            var displayName = (appKey.GetValue("DisplayName") as string)?.Trim() ?? string.Empty;
                            if (string.IsNullOrWhiteSpace(displayName) ||
                                displayName.Contains("UncheckyNG", StringComparison.OrdinalIgnoreCase))
                                continue;

                            var publisher = (appKey.GetValue("Publisher") as string)?.Trim() ?? string.Empty;
                            var installLoc = (appKey.GetValue("InstallLocation") as string)?.Trim().Trim('"') ?? string.Empty;
                            var uninstallStr = (appKey.GetValue("UninstallString") as string)?.Trim() ?? string.Empty;
                            var quietUninstall = (appKey.GetValue("QuietUninstallString") as string)?.Trim() ?? string.Empty;
                            var displayIcon = (appKey.GetValue("DisplayIcon") as string)?.Trim() ?? string.Empty;

                            if (MatchesUninstallEntry(rule, displayName, publisher, installLoc, uninstallStr, displayIcon))
                            {
                                matches.Add(new UninstallEntry(
                                    hive,
                                    subPath,
                                    subName,
                                    $@"{hiveName}\{subPath}\{subName}",
                                    displayName,
                                    publisher,
                                    installLoc,
                                    uninstallStr,
                                    quietUninstall,
                                    displayIcon));
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        return matches;
    }

    private static bool MatchesUninstallEntry(
        BlockedAppRule rule,
        string displayName,
        string publisher,
        string installLocation,
        string uninstallString,
        string displayIcon)
    {
        foreach (var prod in rule.ProductPatterns ?? [])
        {
            if (!string.IsNullOrWhiteSpace(prod) &&
                displayName.Contains(prod, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        foreach (var titlePat in rule.WindowTitlePatterns ?? [])
        {
            if (string.IsNullOrWhiteSpace(titlePat))
                continue;
            try
            {
                if (Regex.IsMatch(displayName, titlePat, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout))
                    return true;
            }
            catch { }
        }

        var pathHaystack = $"{installLocation} | {uninstallString} | {displayIcon}";
        foreach (var pat in rule.PathPatterns ?? [])
        {
            if (string.IsNullOrWhiteSpace(pat))
                continue;
            var trimmed = pat.Trim();
            // Folder patterns (ending with '\') or fully-qualified install paths
            if ((trimmed.EndsWith('\\') || Path.IsPathFullyQualified(trimmed)) &&
                !trimmed.Contains(@"\Downloads\", StringComparison.OrdinalIgnoreCase) &&
                pathHaystack.Contains(trimmed.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(publisher))
        {
            var pubMatch = (rule.PublisherPatterns ?? []).Any(p =>
                !string.IsNullOrWhiteSpace(p) &&
                publisher.Contains(p, StringComparison.OrdinalIgnoreCase));
            if (pubMatch)
            {
                // Confirm displayName or paths also relate to the rule's target app (avoid collateral removal).
                var nameMatch = (rule.ProcessNames ?? []).Any(pn =>
                {
                    var stem = InstallerClassifier.NormalizeProcessName(pn).Trim('*', '?');
                    return stem.Length >= 3 &&
                           !GenericExecutableNames.Contains(stem + ".exe") &&
                           displayName.Contains(stem, StringComparison.OrdinalIgnoreCase);
                });
                if (nameMatch)
                    return true;
            }
        }

        return false;
    }

    private static List<string> FindMatchingInstallDirectories(BlockedAppRule rule, IReadOnlyList<string>? customInstallRoots)
    {
        var results = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var roots = customInstallRoots is not null
            ? customInstallRoots.Where(Directory.Exists).ToList()
            : GetDefaultInstallRoots();

        foreach (var rawPat in rule.PathPatterns ?? [])
        {
            if (string.IsNullOrWhiteSpace(rawPat))
                continue;
            var pat = rawPat.Trim();
            if (!pat.EndsWith('\\'))
                continue;

            // Fully-qualified absolute directory pattern (e.g. C:\CustomApp\)
            if (Path.IsPathFullyQualified(pat))
            {
                var norm = NormalizeDirPath(pat);
                if (Directory.Exists(norm) && IsSafeToDeleteDirectory(norm))
                    results.Add(norm);
                continue;
            }

            // Relative folder pattern (e.g. \AppData\Local\Yandex\, \Program Files\Yandex\, \360\Total Security\)
            var rel = pat.Trim('\\');
            if (string.IsNullOrWhiteSpace(rel))
                continue;

            foreach (var baseRoot in roots)
            {
                // Try direct join (e.g. C:\Users\<user> + AppData\Local\Yandex)
                var direct = Path.Combine(baseRoot, rel);
                if (Directory.Exists(direct) && IsSafeToDeleteDirectory(direct))
                    results.Add(NormalizeDirPath(direct));

                // Also strip leading well-known folder prefix if baseRoot IS already that folder
                // e.g. baseRoot = C:\Program Files and rel = Program Files\Yandex -> C:\Program Files\Yandex
                var firstSep = rel.IndexOf('\\');
                if (firstSep > 0)
                {
                    var prefix = rel[..firstSep];
                    var suffix = rel[(firstSep + 1)..];
                    var rootName = Path.GetFileName(NormalizeDirPath(baseRoot));
                    if (string.Equals(rootName, prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        var joined = Path.Combine(baseRoot, suffix);
                        if (Directory.Exists(joined) && IsSafeToDeleteDirectory(joined))
                            results.Add(NormalizeDirPath(joined));
                    }

                    // Handle AppData\Local\<X> against %LocalAppData%
                    if (rel.StartsWith(@"AppData\Local\", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(rootName, "Local", StringComparison.OrdinalIgnoreCase))
                    {
                        var localSub = rel[@"AppData\Local\".Length..];
                        var joined = Path.Combine(baseRoot, localSub);
                        if (Directory.Exists(joined) && IsSafeToDeleteDirectory(joined))
                            results.Add(NormalizeDirPath(joined));
                    }
                }
            }
        }

        return [.. results];
    }

    private static List<string> FindMatchingInstallerFiles(BlockedAppRule rule, IReadOnlyList<string>? customSearchDirs)
    {
        var results = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Exact fully-qualified file paths explicitly listed in rule.PathPatterns (e.g. user-added custom file blocks)
        foreach (var rawPat in rule.PathPatterns ?? [])
        {
            if (string.IsNullOrWhiteSpace(rawPat))
                continue;
            var pat = rawPat.Trim();
            if (Path.IsPathFullyQualified(pat) && !pat.EndsWith('\\') && File.Exists(pat) && IsSafeToDeleteFile(pat))
                results.Add(Path.GetFullPath(pat));
        }

        // 2. Scan Downloads / Desktop (or customSearchDirs in tests) for installer .exe / .msi files matching this rule
        var searchDirs = customSearchDirs is not null
            ? customSearchDirs.Where(Directory.Exists).ToList()
            : GetDefaultInstallerSearchDirs();

        var hasMetadataMatchers =
            (rule.OriginalFileNames?.Count ?? 0) > 0 ||
            (rule.ProductPatterns?.Count ?? 0) > 0 ||
            (rule.PublisherPatterns?.Count ?? 0) > 0;

        foreach (var dir in searchDirs)
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly);
            }
            catch
            {
                continue;
            }

            foreach (var file in files)
            {
                if (!IsSafeToDeleteFile(file))
                    continue;

                var ext = Path.GetExtension(file);
                if (!string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ext, ".msi", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (FileMatchesBlockedRule(rule, file, hasMetadataMatchers))
                    results.Add(Path.GetFullPath(file));
            }
        }

        return [.. results];
    }

    private static bool FileMatchesBlockedRule(BlockedAppRule rule, string filePath, bool hasMetadataMatchers)
    {
        var fileName = Path.GetFileName(filePath);
        var isGenericName = GenericExecutableNames.Contains(fileName);

        // A. Direct PathPatterns file match (e.g. \Downloads\Yandex.exe, \Downloads\MAX.msi, \360TS_Setup)
        foreach (var pat in rule.PathPatterns ?? [])
        {
            if (string.IsNullOrWhiteSpace(pat) || pat.Trim().EndsWith('\\'))
                continue;
            if (filePath.Contains(pat.Trim(), StringComparison.OrdinalIgnoreCase))
                return true;
        }

        // B. Specific (non-generic) process name or wildcard match (e.g. Yandex*.exe, 360TS_Setup*.exe, MAXSetup*.exe)
        if (!isGenericName && fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            var normFile = InstallerClassifier.NormalizeProcessName(fileName);
            foreach (var rawProc in rule.ProcessNames ?? [])
            {
                var normRule = InstallerClassifier.NormalizeProcessName(rawProc);
                if (string.IsNullOrWhiteSpace(normRule))
                    continue;

                if (normRule.IndexOfAny(['*', '?']) >= 0)
                {
                    try
                    {
                        var rx = "^" + Regex.Escape(normRule).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
                        if (Regex.IsMatch(normFile, rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout))
                            return true;
                    }
                    catch (RegexMatchTimeoutException) { }
                }
                else if (string.Equals(normFile, normRule, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        // C. MSI command-line pattern match against filename (e.g. MAX.msi)
        if (fileName.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var cmdPat in rule.CommandLinePatterns ?? [])
            {
                if (string.IsNullOrWhiteSpace(cmdPat))
                    continue;
                try
                {
                    if (Regex.IsMatch(filePath, cmdPat, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout) ||
                        Regex.IsMatch(fileName, cmdPat, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout))
                        return true;
                }
                catch { }
            }
        }

        // D. Filename-independent PE VersionInfo metadata match for .exe files (catches renamed Yandex/360/MAX installers!)
        if (hasMetadataMatchers && fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            var meta = BinaryMetadataInspector.Inspect(filePath, includeAuthenticode: false);
            if (meta is not null)
            {
                if ((rule.OriginalFileNames ?? []).Any(o =>
                        !string.IsNullOrWhiteSpace(o) &&
                        string.Equals(
                            InstallerClassifier.NormalizeProcessName(meta.OriginalFileName),
                            InstallerClassifier.NormalizeProcessName(o),
                            StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }

                if ((rule.ProductPatterns ?? []).Any(p =>
                        !string.IsNullOrWhiteSpace(p) &&
                        ((!string.IsNullOrWhiteSpace(meta.ProductName) && meta.ProductName.Contains(p, StringComparison.OrdinalIgnoreCase)) ||
                         (!string.IsNullOrWhiteSpace(meta.FileDescription) && meta.FileDescription.Contains(p, StringComparison.OrdinalIgnoreCase)))))
                {
                    return true;
                }

                if ((rule.PublisherPatterns ?? []).Any(p =>
                        !string.IsNullOrWhiteSpace(p) &&
                        !string.IsNullOrWhiteSpace(meta.CompanyName) &&
                        meta.CompanyName.Contains(p, StringComparison.OrdinalIgnoreCase)))
                {
                    // Avoid removing unrelated tools from the same publisher unless generic check or installer-like
                    var normOrig = InstallerClassifier.NormalizeProcessName(meta.OriginalFileName);
                    if (!string.IsNullOrWhiteSpace(normOrig) &&
                        (normOrig.Contains("setup", StringComparison.OrdinalIgnoreCase) ||
                         normOrig.Contains("install", StringComparison.OrdinalIgnoreCase) ||
                         normOrig.Contains("browser", StringComparison.OrdinalIgnoreCase) ||
                         normOrig.Contains("yandex", StringComparison.OrdinalIgnoreCase) ||
                         normOrig.Contains("360", StringComparison.OrdinalIgnoreCase)))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static int CleanMatchingRunEntries(
        BlockedAppRule rule,
        HashSet<string> removedRoots,
        HashSet<string> removedFiles,
        bool dryRun,
        List<string> details)
    {
        var count = 0;
        var hives = new (RegistryKey Hive, string Label)[]
        {
            (Registry.CurrentUser, "HKCU"),
            (Registry.LocalMachine, "HKLM")
        };

        foreach (var (hive, label) in hives)
        {
            foreach (var subPath in RunRegistryPaths)
            {
                if (hive == Registry.CurrentUser && subPath.Contains("WOW6432Node", StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    using var key = hive.OpenSubKey(subPath, writable: !dryRun);
                    if (key is null)
                        continue;

                    foreach (var valName in key.GetValueNames())
                    {
                        if (string.Equals(valName, "UncheckyNG", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(valName, "UncheckyNg", StringComparison.OrdinalIgnoreCase))
                            continue;

                        var raw = key.GetValue(valName) as string;
                        if (string.IsNullOrWhiteSpace(raw))
                            continue;

                        if (!ReferencesRemovedTarget(raw, removedRoots, removedFiles))
                            continue;

                        if (dryRun)
                        {
                            count++;
                            details.Add($"[Dry-run] Would clean autostart {label}\\{subPath}\\{valName}");
                        }
                        else
                        {
                            try
                            {
                                key.DeleteValue(valName, throwOnMissingValue: false);
                                count++;
                                details.Add($"Cleaned autostart {label}\\{subPath}\\{valName}");
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
        }

        return count;
    }

    private static int CleanMatchingShortcuts(
        BlockedAppRule rule,
        HashSet<string> removedRoots,
        HashSet<string> removedFiles,
        IReadOnlyList<string>? customShortcutDirs,
        bool dryRun,
        List<string> details)
    {
        var count = 0;
        var dirs = customShortcutDirs is not null
            ? customShortcutDirs.Where(Directory.Exists).ToList()
            : GetDefaultShortcutDirs();

        var safeEnumOpts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };
        var lnkPaths = new List<string>();
        foreach (var dir in dirs)
        {
            try
            {
                foreach (var lnk in Directory.EnumerateFiles(dir, "*.lnk", safeEnumOpts))
                {
                    if (IsSafeToDeleteFile(lnk))
                        lnkPaths.Add(lnk);
                }
            }
            catch { }
        }

        if (lnkPaths.Count == 0)
            return 0;

        object? shellObj = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
                return 0;
            shellObj = Activator.CreateInstance(shellType);
            if (shellObj is null)
                return 0;

            foreach (var lnk in lnkPaths)
            {
                var target = TryResolveShortcutTarget(shellObj, lnk);
                if (string.IsNullOrWhiteSpace(target))
                    continue;

                if (!ReferencesRemovedTarget(target, removedRoots, removedFiles))
                    continue;

                if (dryRun)
                {
                    count++;
                    details.Add($"[Dry-run] Would delete shortcut: {lnk}");
                }
                else
                {
                    var (deleted, _) = TryDeleteFilePermanently(lnk);
                    if (deleted)
                    {
                        count++;
                        details.Add($"Deleted shortcut: {lnk}");
                    }
                }
            }
        }
        catch { }
        finally
        {
            if (shellObj is not null)
            {
                try { Marshal.FinalReleaseComObject(shellObj); } catch { }
            }
        }

        return count;
    }

    private static bool ReferencesRemovedTarget(string commandOrPath, HashSet<string> removedRoots, HashSet<string> removedFiles)
    {
        foreach (var dir in removedRoots)
        {
            if (commandOrPath.Contains(dir, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        foreach (var file in removedFiles)
        {
            if (commandOrPath.Contains(file, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string? TryResolveShortcutTarget(object shellObj, string lnkPath)
    {
        object? shortcutObj = null;
        try
        {
            dynamic shell = shellObj;
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            shortcutObj = shortcut;
            return shortcut.TargetPath as string;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (shortcutObj is not null)
            {
                try { Marshal.FinalReleaseComObject(shortcutObj); } catch { }
            }
        }
    }

    private static bool TryRunUninstaller(string fileName, string arguments)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            if (proc is null)
                return false;

            if (!proc.WaitForExit((int)UninstallerTimeout.TotalMilliseconds))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryDeleteUninstallKey(RegistryKey hive, string parentSubKey, string keyName)
    {
        try
        {
            using var parent = hive.OpenSubKey(parentSubKey, writable: true);
            if (parent is null)
                return false;
            using var probe = parent.OpenSubKey(keyName, writable: false);
            if (probe is null)
                return false;
            parent.DeleteSubKeyTree(keyName, throwOnMissingSubKey: false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static (bool Deleted, int RebootScheduledFiles) TryDeleteDirectoryPermanently(string dirPath)
    {
        var rebootCount = 0;
        var deleted = DeleteDirectoryTreeSafe(dirPath, ref rebootCount, depth: 0);
        return (deleted, rebootCount);
    }

    private static bool DeleteDirectoryTreeSafe(string dirPath, ref int rebootCount, int depth)
    {
        if (depth > 64)
            return false;

        try
        {
            var attrs = File.GetAttributes(dirPath);
            // Never traverse inside symlinks / NTFS junctions (either at root or nested): unlink only the reparse point itself.
            if ((attrs & FileAttributes.ReparsePoint) != 0)
            {
                try
                {
                    Directory.Delete(dirPath, recursive: false);
                    return true;
                }
                catch
                {
                    if (MoveFileExW(dirPath, null, MOVEFILE_DELAY_UNTIL_REBOOT))
                        rebootCount++;
                    return false;
                }
            }
        }
        catch
        {
            return !Directory.Exists(dirPath);
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(dirPath, "*", SearchOption.TopDirectoryOnly))
            {
                var (deleted, scheduled) = TryDeleteFilePermanently(file);
                if (!deleted && scheduled)
                    rebootCount++;
            }

            foreach (var sub in Directory.EnumerateDirectories(dirPath, "*", SearchOption.TopDirectoryOnly))
            {
                DeleteDirectoryTreeSafe(sub, ref rebootCount, depth + 1);
            }

            try
            {
                File.SetAttributes(dirPath, FileAttributes.Normal);
                Directory.Delete(dirPath, recursive: false);
                return true;
            }
            catch
            {
                if (MoveFileExW(dirPath, null, MOVEFILE_DELAY_UNTIL_REBOOT))
                    rebootCount = Math.Max(1, rebootCount);
                return false;
            }
        }
        catch
        {
            return false;
        }
    }

    private static (bool Deleted, bool ScheduledForReboot) TryDeleteFilePermanently(string filePath)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (!File.Exists(filePath))
                    return (true, false);

                File.SetAttributes(filePath, FileAttributes.Normal);
                File.Delete(filePath);
                return (true, false);
            }
            catch
            {
                if (attempt < 2)
                    Thread.Sleep(150);
            }
        }

        // File is still locked by OS/Explorer: schedule deletion on next reboot.
        var scheduled = MoveFileExW(filePath, null, MOVEFILE_DELAY_UNTIL_REBOOT);
        return (false, scheduled);
    }

    private static (string Exe, string Args) SplitCommandLine(string commandLine)
    {
        var trimmed = commandLine.Trim();
        if (trimmed.StartsWith('"'))
        {
            var endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1)
                return (trimmed[1..endQuote], trimmed[(endQuote + 1)..].Trim());
        }

        var exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx > 0)
        {
            var end = exeIdx + 4;
            return (trimmed[..end].Trim(), trimmed[end..].Trim());
        }

        var spaceIdx = trimmed.IndexOf(' ');
        if (spaceIdx > 0)
            return (trimmed[..spaceIdx], trimmed[(spaceIdx + 1)..].Trim());

        return (trimmed, string.Empty);
    }

    private static List<string> GetDefaultInstallRoots()
    {
        var list = new List<string>();
        void Add(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                list.Add(NormalizeDirPath(p));
        }

        Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));

        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<string> GetDefaultInstallerSearchDirs()
    {
        var list = new List<string>();
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            var downloads = Path.Combine(userProfile, "Downloads");
            if (Directory.Exists(downloads))
                list.Add(downloads);
        }

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!string.IsNullOrWhiteSpace(desktop) && Directory.Exists(desktop))
            list.Add(desktop);

        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<string> GetDefaultShortcutDirs()
    {
        var list = new List<string>();
        void Add(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                list.Add(p);
        }

        Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.Programs));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms));
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string NormalizeDirPath(string path) =>
        Path.GetFullPath(path.Trim().Trim('"')).TrimEnd('\\', '/');

    private static ScanEvent MakeEvent(BlockedAppRule rule, string target, bool dryRun, bool applied, string reason) =>
        new(
            Timestamp: DateTimeOffset.Now,
            ProcessName: string.IsNullOrWhiteSpace(rule.Id) ? "BlockedApp" : rule.Id,
            ProcessId: 0,
            WindowTitle: rule.Name,
            ControlText: $"{rule.Name} ({target})",
            Action: ControlAction.RemoveBlockedApp,
            Applied: applied,
            DryRun: dryRun,
            Reason: reason,
            MatchedRuleId: rule.Id);

    /// <summary>
    /// Strictly verifies whether a Windows Service ImagePath or Scheduled Task Exec command belongs
    /// to a blocked app rule while unconditionally protecting Windows/System32/svchost/drivers/UncheckyNG.
    /// </summary>
    public static bool ServiceOrTaskCommandMatchesBlockedRule(
        BlockedAppRule rule,
        string? rawCommand,
        string? blockedExePath,
        IReadOnlyCollection<string>? candidateDirs)
    {
        if (string.IsNullOrWhiteSpace(rawCommand))
            return false;

        var expanded = Environment.ExpandEnvironmentVariables(rawCommand.Trim());
        var (exePath, _) = SplitCommandLine(expanded);
        if (string.IsNullOrWhiteSpace(exePath))
            return false;

        var normExe = exePath.Trim().Trim('"').Replace('/', '\\');
        if (normExe.StartsWith(@"\??\", StringComparison.Ordinal))
            normExe = normExe[4..];
        if (normExe.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase) ||
            normExe.StartsWith(@"System32\", StringComparison.OrdinalIgnoreCase))
            return false;

        if (normExe.Contains(@"\Windows\", StringComparison.OrdinalIgnoreCase) ||
            normExe.Contains(@"\System32\", StringComparison.OrdinalIgnoreCase) ||
            normExe.Contains(@"\SysWOW64\", StringComparison.OrdinalIgnoreCase) ||
            normExe.Contains(@"\drivers\", StringComparison.OrdinalIgnoreCase) ||
            normExe.EndsWith(".sys", StringComparison.OrdinalIgnoreCase) ||
            normExe.Contains("svchost.exe", StringComparison.OrdinalIgnoreCase) ||
            normExe.Contains("UncheckyNG", StringComparison.OrdinalIgnoreCase) ||
            normExe.Contains("UncheckyNg", StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrWhiteSpace(blockedExePath) &&
            string.Equals(normExe, blockedExePath.Trim().Trim('"'), StringComparison.OrdinalIgnoreCase))
            return true;

        if (candidateDirs is not null)
        {
            foreach (var dir in candidateDirs)
            {
                if (!string.IsNullOrWhiteSpace(dir) &&
                    normExe.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        foreach (var rawPat in rule.PathPatterns ?? [])
        {
            if (string.IsNullOrWhiteSpace(rawPat))
                continue;
            var pat = rawPat.Trim();
            if (!pat.EndsWith('\\'))
                continue;
            if (pat.Contains(@"\Downloads\", StringComparison.OrdinalIgnoreCase))
                continue;

            if (normExe.Contains(pat, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static int StopAndDeleteMatchingServices(
        BlockedAppRule rule,
        string? blockedExePath,
        IReadOnlyCollection<string> candidateDirs,
        bool dryRun,
        List<string> details,
        List<ScanEvent> events)
    {
        var count = 0;
        var matchedServices = new List<(string ServiceName, string ImagePath)>();

        try
        {
            using var servicesRoot = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services", writable: false);
            if (servicesRoot is null)
                return 0;

            foreach (var svcName in servicesRoot.GetSubKeyNames())
            {
                if (string.IsNullOrWhiteSpace(svcName) ||
                    svcName.Contains("UncheckyNG", StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    using var svcKey = servicesRoot.OpenSubKey(svcName, writable: false);
                    if (svcKey is null)
                        continue;

                    // Only target Win32 user-mode services (Type 0x10 OwnProcess or 0x20 ShareProcess); never kernel drivers.
                    if (svcKey.GetValue("Type") is int svcType && (svcType & 0x30) == 0)
                        continue;

                    var imagePath = svcKey.GetValue("ImagePath") as string;
                    if (ServiceOrTaskCommandMatchesBlockedRule(rule, imagePath, blockedExePath, candidateDirs))
                        matchedServices.Add((svcName, imagePath!));
                }
                catch { }
            }
        }
        catch
        {
            return 0;
        }

        if (matchedServices.Count == 0)
            return 0;

        nint scm = 0;
        if (!dryRun)
            scm = OpenSCManagerW(null, null, SC_MANAGER_ALL_ACCESS);

        try
        {
            foreach (var (svcName, _) in matchedServices)
            {
                if (dryRun)
                {
                    count++;
                    details.Add($"[Dry-run] Would stop & delete Windows service: {svcName}");
                    events.Add(MakeEvent(rule, $"Service: {svcName}", dryRun: true, applied: false, $"Dry-run matched blocked Windows service '{svcName}'"));
                    continue;
                }

                var stoppedAndDeleted = false;
                if (scm != 0)
                {
                    var hSvc = OpenServiceW(scm, svcName, SERVICE_STOP | SERVICE_QUERY_STATUS | DELETE);
                    if (hSvc != 0)
                    {
                        try
                        {
                            ControlService(hSvc, SERVICE_CONTROL_STOP, out _);
                            Thread.Sleep(250);
                            stoppedAndDeleted = DeleteService(hSvc);
                        }
                        finally
                        {
                            CloseServiceHandle(hSvc);
                        }
                    }
                }

                if (stoppedAndDeleted)
                {
                    count++;
                    details.Add($"Stopped & deleted Windows service: {svcName}");
                    events.Add(MakeEvent(rule, $"Service: {svcName}", dryRun: false, applied: true, $"Stopped and deleted Windows service '{svcName}'"));
                }
            }
        }
        finally
        {
            if (scm != 0)
                CloseServiceHandle(scm);
        }

        return count;
    }

    private static int DeleteMatchingScheduledTasks(
        BlockedAppRule rule,
        string? blockedExePath,
        IReadOnlyCollection<string> candidateDirs,
        bool dryRun,
        List<string> details,
        List<ScanEvent> events)
    {
        var tasksDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "Tasks");
        if (!Directory.Exists(tasksDir))
            return 0;

        var matchedTaskNames = new List<string>();
        var safeEnumOpts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };
        IEnumerable<string> taskFiles;
        try
        {
            taskFiles = Directory.EnumerateFiles(tasksDir, "*", safeEnumOpts);
        }
        catch
        {
            return 0;
        }

        foreach (var file in taskFiles)
        {
            var rel = Path.GetRelativePath(tasksDir, file);
            // Never inspect Microsoft/Windows built-in tasks or UncheckyNG's own autostart task.
            if (rel.StartsWith(@"Microsoft\", StringComparison.OrdinalIgnoreCase) ||
                rel.Equals("UncheckyNG", StringComparison.OrdinalIgnoreCase) ||
                rel.Equals("UncheckyNg", StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                var doc = XDocument.Load(file);
                var commands = doc.Descendants()
                    .Where(e => string.Equals(e.Name.LocalName, "Command", StringComparison.OrdinalIgnoreCase))
                    .Select(e => e.Value);

                if (commands.Any(cmd => ServiceOrTaskCommandMatchesBlockedRule(rule, cmd, blockedExePath, candidateDirs)))
                    matchedTaskNames.Add("\\" + rel);
            }
            catch { }
        }

        var count = 0;
        foreach (var taskName in matchedTaskNames)
        {
            if (dryRun)
            {
                count++;
                details.Add($"[Dry-run] Would delete scheduled task: {taskName}");
                events.Add(MakeEvent(rule, $"Task: {taskName}", dryRun: true, applied: false, $"Dry-run matched blocked scheduled task '{taskName}'"));
                continue;
            }

            try
            {
                using var proc = Process.Start(new ProcessStartInfo("schtasks.exe", $"/Delete /TN \"{taskName}\" /F")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
                if (proc is not null)
                {
                    if (!proc.WaitForExit(5000))
                    {
                        try { proc.Kill(); } catch { }
                    }
                    else if (proc.ExitCode == 0)
                    {
                        count++;
                        details.Add($"Deleted scheduled task: {taskName}");
                        events.Add(MakeEvent(rule, $"Task: {taskName}", dryRun: false, applied: true, $"Deleted blocked scheduled task '{taskName}'"));
                    }
                }
            }
            catch { }
        }

        return count;
    }

    private const uint SC_MANAGER_ALL_ACCESS = 0xF003F;
    private const uint SERVICE_STOP = 0x0020;
    private const uint SERVICE_QUERY_STATUS = 0x0004;
    private const uint DELETE = 0x00010000;
    private const uint SERVICE_CONTROL_STOP = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenSCManagerW(string? lpMachineName, string? lpDatabaseName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenServiceW(nint hSCManager, string lpServiceName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool ControlService(nint hService, uint dwControl, out SERVICE_STATUS lpServiceStatus);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DeleteService(nint hService);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(nint hSCObject);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool MoveFileExW(string lpExistingFileName, string? lpNewFileName, uint dwFlags);
}
