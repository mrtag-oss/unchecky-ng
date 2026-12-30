using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;

namespace UncheckyNG.Core;

/// <summary>
/// Inspects and cleans Windows system-level execution locks (DisallowRun policy,
/// AppLocker publisher rules, Disallowed publisher certificates, Zone.Identifier)
/// for apps migrated into UncheckyNG's own app-blocking tab (e.g. Yandex and MAX).
/// </summary>
public static class SystemBlockCleaner
{
    private const string ExplorerPolicyPath = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    private const string DisallowRunSubPath = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\DisallowRun";
    private const string AppLockerPublisherRulesPath = @"SOFTWARE\Policies\Microsoft\Windows\AppLocker\PublisherRules";

    private static readonly string[] KnownTargetExeNames =
    [
        "Yandex.exe",
        "YandexWorking.exe",
        "browser.exe",
        "browser_proxy.exe",
        "max.exe",
        "max-service.exe"
    ];

    private static readonly string[] KnownPublisherTokens =
    [
        "YANDEX",
        "ЯНДЕКС",
        "COMMUNICATION PLATFORM"
    ];

    public static SystemBlocksStatus GetStatus(IEnumerable<BlockedAppRule>? rules = null)
    {
        var targetNames = BuildTargetExeSet(rules);
        var targetFiles = BuildTargetFileList(rules);

        var disallowEntries = new List<string>();
        InspectDisallowRun(Registry.CurrentUser, "HKCU", targetNames, disallowEntries);
        InspectDisallowRun(Registry.LocalMachine, "HKLM", targetNames, disallowEntries);

        var appLockerRules = new List<string>();
        InspectAppLockerPublisherRules(appLockerRules);

        var certs = new List<string>();
        InspectCertificates(StoreName.Disallowed, StoreLocation.LocalMachine, "LocalMachine\\Disallowed", certs);
        InspectCertificates(StoreName.Disallowed, StoreLocation.CurrentUser, "CurrentUser\\Disallowed", certs);
        InspectCertificates(StoreName.My, StoreLocation.CurrentUser, "CurrentUser\\My", certs);

        var zoneFiles = new List<string>();
        foreach (var file in targetFiles)
        {
            if (File.Exists(file) && File.Exists(file + ":Zone.Identifier"))
                zoneFiles.Add(file);
        }

        return new SystemBlocksStatus(disallowEntries, appLockerRules, certs, zoneFiles);
    }

    public static SystemBlocksCleanupResult RemoveAll(IEnumerable<BlockedAppRule>? rules = null)
    {
        var targetNames = BuildTargetExeSet(rules);
        var targetFiles = BuildTargetFileList(rules);
        var removed = 0;
        var denied = 0;
        var details = new List<string>();

        CleanDisallowRun(Registry.CurrentUser, "HKCU", targetNames, ref removed, ref denied, details);
        CleanDisallowRun(Registry.LocalMachine, "HKLM", targetNames, ref removed, ref denied, details);
        CleanAppLockerPublisherRules(ref removed, ref denied, details);
        CleanCertificates(StoreName.Disallowed, StoreLocation.LocalMachine, "LocalMachine\\Disallowed", ref removed, ref denied, details);
        CleanCertificates(StoreName.Disallowed, StoreLocation.CurrentUser, "CurrentUser\\Disallowed", ref removed, ref denied, details);
        CleanCertificates(StoreName.My, StoreLocation.CurrentUser, "CurrentUser\\My", ref removed, ref denied, details);
        CleanMakuYanHostsBlocks(ref removed, ref denied, details);

        foreach (var file in targetFiles)
        {
            var ads = file + ":Zone.Identifier";
            if (!File.Exists(file) || !File.Exists(ads))
                continue;
            try
            {
                File.Delete(ads);
                removed++;
                details.Add($"Removed Zone.Identifier: {file}");
            }
            catch (UnauthorizedAccessException)
            {
                denied++;
                details.Add($"Access denied removing Zone.Identifier: {file}");
            }
            catch (Exception ex)
            {
                details.Add($"Error removing Zone.Identifier ({file}): {ex.Message}");
            }
        }

        if (removed > 0)
            BroadcastPolicyChange();

        return new SystemBlocksCleanupResult(removed, denied, details);
    }

    private static HashSet<string> BuildTargetExeSet(IEnumerable<BlockedAppRule>? rules)
    {
        var set = new HashSet<string>(KnownTargetExeNames, StringComparer.OrdinalIgnoreCase);
        if (rules is null)
            return set;

        foreach (var r in rules)
        {
            foreach (var p in r.ProcessNames)
            {
                if (string.IsNullOrWhiteSpace(p)) continue;
                var name = p.Trim();
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    name += ".exe";
                set.Add(name);
            }
        }
        return set;
    }

    private static List<string> BuildTargetFileList(IEnumerable<BlockedAppRule>? rules)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        set.Add(Path.Combine(downloads, "Yandex.exe"));
        set.Add(Path.Combine(downloads, "MAX.msi"));

        if (rules is not null)
        {
            foreach (var r in rules)
            {
                foreach (var p in r.PathPatterns)
                {
                    if (string.IsNullOrWhiteSpace(p))
                        continue;
                    var trimmed = p.Trim();
                    if (Path.IsPathFullyQualified(trimmed) && !trimmed.EndsWith('\\'))
                        set.Add(trimmed);
                }
            }
        }

        return [.. set];
    }

    private static void InspectDisallowRun(RegistryKey hive, string hiveName, HashSet<string> targets, List<string> output)
    {
        try
        {
            using var key = hive.OpenSubKey(DisallowRunSubPath, writable: false);
            if (key is null)
                return;

            foreach (var valueName in key.GetValueNames())
            {
                if (key.GetValue(valueName) is string val && targets.Contains(val.Trim()))
                    output.Add($"{hiveName}\\DisallowRun[{valueName}] = {val}");
            }
        }
        catch { }
    }

    private static void CleanDisallowRun(
        RegistryKey hive, string hiveName, HashSet<string> targets,
        ref int removed, ref int denied, List<string> details)
    {
        try
        {
            using var readKey = hive.OpenSubKey(DisallowRunSubPath, writable: false);
            if (readKey is null)
                return;

            var toDelete = readKey.GetValueNames()
                .Select(vn => (Name: vn, Value: readKey.GetValue(vn) as string))
                .Where(x => !string.IsNullOrWhiteSpace(x.Value) && targets.Contains(x.Value!.Trim()))
                .ToList();

            if (toDelete.Count == 0)
                return;

            using var writeKey = hive.OpenSubKey(DisallowRunSubPath, writable: true);
            if (writeKey is null)
            {
                denied += toDelete.Count;
                details.Add($"Access denied: {hiveName}\\{DisallowRunSubPath}");
                return;
            }

            foreach (var item in toDelete)
            {
                writeKey.DeleteValue(item.Name, throwOnMissingValue: false);
                removed++;
                details.Add($"Removed {hiveName}\\DisallowRun[{item.Name}] = {item.Value}");
            }

            var remaining = writeKey.GetValueNames();
            if (remaining.Length == 0)
            {
                writeKey.Dispose();
                using var parent = hive.OpenSubKey(ExplorerPolicyPath, writable: true);
                parent?.DeleteSubKeyTree("DisallowRun", throwOnMissingSubKey: false);
                parent?.DeleteValue("DisallowRun", throwOnMissingValue: false);
                details.Add($"Removed empty {hiveName}\\DisallowRun policy");
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            denied++;
            details.Add($"Access denied (Administrator required): {hiveName}\\{DisallowRunSubPath}");
        }
        catch (Exception ex)
        {
            details.Add($"Error cleaning {hiveName}\\DisallowRun: {ex.Message}");
        }
    }

    private static void InspectAppLockerPublisherRules(List<string> output)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(AppLockerPublisherRulesPath, writable: false);
            if (key is null)
                return;

            foreach (var subName in key.GetSubKeyNames())
            {
                using var sub = key.OpenSubKey(subName, writable: false);
                var pub = sub?.GetValue("PublisherName") as string ?? string.Empty;
                var desc = sub?.GetValue("Description") as string ?? string.Empty;
                if (MatchesPublisherToken(pub) || MatchesPublisherToken(desc))
                    output.Add($"{subName}: {(!string.IsNullOrWhiteSpace(desc) ? desc : pub)}");
            }
        }
        catch { }
    }

    private static void CleanAppLockerPublisherRules(ref int removed, ref int denied, List<string> details)
    {
        try
        {
            using var readKey = Registry.LocalMachine.OpenSubKey(AppLockerPublisherRulesPath, writable: false);
            if (readKey is null)
                return;

            var toDelete = new List<(string SubName, string Label)>();
            foreach (var subName in readKey.GetSubKeyNames())
            {
                using var sub = readKey.OpenSubKey(subName, writable: false);
                var pub = sub?.GetValue("PublisherName") as string ?? string.Empty;
                var desc = sub?.GetValue("Description") as string ?? string.Empty;
                if (MatchesPublisherToken(pub) || MatchesPublisherToken(desc))
                    toDelete.Add((subName, !string.IsNullOrWhiteSpace(desc) ? desc : pub));
            }

            if (toDelete.Count == 0)
                return;

            using var writeKey = Registry.LocalMachine.OpenSubKey(AppLockerPublisherRulesPath, writable: true);
            if (writeKey is null)
            {
                denied += toDelete.Count;
                details.Add($"Access denied: HKLM\\{AppLockerPublisherRulesPath}");
                return;
            }

            foreach (var (subName, label) in toDelete)
            {
                writeKey.DeleteSubKeyTree(subName, throwOnMissingSubKey: false);
                removed++;
                details.Add($"Removed AppLocker publisher rule {subName} ({label})");
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            denied++;
            details.Add($"Access denied (Administrator required): HKLM\\{AppLockerPublisherRulesPath}");
        }
        catch (Exception ex)
        {
            details.Add($"Error cleaning AppLocker rules: {ex.Message}");
        }
    }

    private static void InspectCertificates(StoreName storeName, StoreLocation location, string label, List<string> output)
    {
        try
        {
            using var store = new X509Store(storeName, location);
            store.Open(OpenFlags.ReadOnly);
            var certs = store.Certificates;
            try
            {
                foreach (var cert in certs)
                {
                    if (MatchesPublisherToken(cert.Subject))
                        output.Add($"{label}: {cert.Subject} ({cert.Thumbprint})");
                }
            }
            finally
            {
                foreach (var cert in certs)
                    cert.Dispose();
            }
        }
        catch { }
    }

    private static void CleanCertificates(
        StoreName storeName, StoreLocation location, string label, ref int removed, ref int denied, List<string> details)
    {
        var matches = new List<X509Certificate2>();
        try
        {
            using (var readStore = new X509Store(storeName, location))
            {
                readStore.Open(OpenFlags.ReadOnly);
                var certs = readStore.Certificates;
                try
                {
                    foreach (var cert in certs)
                    {
                        if (MatchesPublisherToken(cert.Subject))
                            matches.Add(X509CertificateLoader.LoadCertificate(cert.RawData));
                    }
                }
                finally
                {
                    foreach (var cert in certs)
                        cert.Dispose();
                }
            }

            if (matches.Count == 0)
                return;

            using var writeStore = new X509Store(storeName, location);
            writeStore.Open(OpenFlags.ReadWrite);
            foreach (var cert in matches)
            {
                writeStore.Remove(cert);
                removed++;
                details.Add($"Removed {label} certificate: {cert.Subject} ({cert.Thumbprint})");
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or System.Security.Cryptography.CryptographicException)
        {
            denied++;
            details.Add($"Access denied (Administrator required): {label} certificate store");
        }
        catch (Exception ex)
        {
            details.Add($"Error cleaning {label} certs: {ex.Message}");
        }
        finally
        {
            foreach (var cert in matches)
                cert.Dispose();
        }
    }

    private static readonly (string Begin, string End)[] MakuYanHostsBlocks =
    [
        ("# --- MakuYan Start ---", "# --- End of MakuYan ---"),
        ("# --- MakuYanExtra Start ---", "# --- End of MakuYanExtra ---"),
        ("# --- MakuYanForMax Start ---", "# --- End of MakuYanForMax ---")
    ];

    private static void CleanMakuYanHostsBlocks(ref int removed, ref int denied, List<string> details)
    {
        var hostsPath = HostsManager.GetDefaultHostsPath();
        if (!File.Exists(hostsPath))
            return;

        try
        {
            var text = File.ReadAllText(hostsPath);
            if (!MakuYanHostsBlocks.Any(b => text.Contains(b.Begin, StringComparison.OrdinalIgnoreCase)))
                return;

            var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : Environment.NewLine;
            var lines = text.Replace("\r\n", "\n").Split('\n');
            var kept = new List<string>(lines.Length);
            string? activeEnd = null;
            var blocksRemoved = 0;

            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (activeEnd is null)
                {
                    var hit = MakuYanHostsBlocks.FirstOrDefault(b => string.Equals(trimmed, b.Begin, StringComparison.OrdinalIgnoreCase));
                    if (!string.IsNullOrEmpty(hit.Begin))
                    {
                        activeEnd = hit.End;
                        blocksRemoved++;
                        continue;
                    }
                    kept.Add(line);
                }
                else if (string.Equals(trimmed, activeEnd, StringComparison.OrdinalIgnoreCase))
                {
                    activeEnd = null;
                }
            }

            if (blocksRemoved == 0)
                return;

            var updated = string.Join(newline, kept);
            File.WriteAllText(hostsPath, updated, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            removed += blocksRemoved;
            details.Add($"Removed {blocksRemoved} MakuYan block(s) from hosts");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            denied++;
            details.Add("Access denied (Administrator required): hosts file MakuYan block");
        }
        catch (Exception ex)
        {
            details.Add($"Error cleaning MakuYan hosts blocks: {ex.Message}");
        }
    }

    private static bool MatchesPublisherToken(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        foreach (var token in KnownPublisherTokens)
        {
            if (text.Contains(token, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static void BroadcastPolicyChange()
    {
        try
        {
            SendMessageTimeoutW(HWND_BROADCAST, WM_SETTINGCHANGE, 0, "Policy", SMTO_ABORTIFHUNG, 1000, out _);
        }
        catch { }
    }

    private static readonly nint HWND_BROADCAST = (nint)0xFFFF;
    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint SMTO_ABORTIFHUNG = 0x0002;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeoutW(
        nint hWnd, uint msg, nint wParam, string lParam, uint fuFlags, uint uTimeout, out nint lpdwResult);
}
