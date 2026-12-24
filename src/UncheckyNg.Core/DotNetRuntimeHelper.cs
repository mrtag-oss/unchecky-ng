using Microsoft.Win32;

namespace UncheckyNg.Core;

public sealed record DotNetRuntimeStatus(
    bool IsInstalled,
    string? InstalledVersion,
    string? InstallRoot,
    string DownloadUrl
);

/// <summary>
/// Detects installed Microsoft .NET Desktop Runtime (x64) versions and validates
/// official Microsoft download endpoints for automated runtime installation.
/// </summary>
public static class DotNetRuntimeHelper
{
    public const int RequiredMajorVersion = 10;
    public const string OfficialDesktopRuntimeX64Url =
        "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe";

    public static DotNetRuntimeStatus DetectDesktopRuntimeX64(int requiredMajor = RequiredMajorVersion)
    {
        var candidateRoots = new List<string>();
        var dotnetRootEnv = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (!string.IsNullOrWhiteSpace(dotnetRootEnv))
            candidateRoots.Add(dotnetRootEnv.Trim());

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
            candidateRoots.Add(Path.Combine(programFiles, "dotnet"));

        string? bestVersion = null;
        string? bestRoot = null;

        foreach (var root in candidateRoots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var desktopShared = Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App");
            var coreShared = Path.Combine(root, "shared", "Microsoft.NETCore.App");
            if (!Directory.Exists(desktopShared) || !Directory.Exists(coreShared))
                continue;

            var validDesktopVersions = new List<string>();
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(desktopShared))
                {
                    var name = Path.GetFileName(dir);
                    if (string.IsNullOrWhiteSpace(name))
                        continue;

                    // Verify actual runtime files exist (guards against empty leftover folders).
                    var hasMarker = File.Exists(Path.Combine(dir, "Microsoft.WindowsDesktop.App.deps.json")) ||
                                    File.Exists(Path.Combine(dir, "WindowsBase.dll")) ||
                                    File.Exists(Path.Combine(dir, "System.Windows.Forms.dll"));
                    if (hasMarker)
                        validDesktopVersions.Add(name);
                }
            }
            catch { }

            var coreVersions = new List<string>();
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(coreShared))
                {
                    var name = Path.GetFileName(dir);
                    if (!string.IsNullOrWhiteSpace(name))
                        coreVersions.Add(name);
                }
            }
            catch { }

            var desktopHit = FindHighestMatchingVersion(validDesktopVersions, requiredMajor);
            var coreHit = FindHighestMatchingVersion(coreVersions, requiredMajor);
            if (!string.IsNullOrEmpty(desktopHit) && !string.IsNullOrEmpty(coreHit))
            {
                if (bestVersion is null || CompareVersions(desktopHit, bestVersion) > 0)
                {
                    bestVersion = desktopHit;
                    bestRoot = root;
                }
            }
        }

        if (!string.IsNullOrEmpty(bestVersion))
            return new DotNetRuntimeStatus(true, bestVersion, bestRoot, OfficialDesktopRuntimeX64Url);

        // Fallback: check official .NET host registry entries (x64 writes under WOW6432Node on Windows).
        var regVersions = new List<string>();
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var sub = baseKey.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App", writable: false);
                if (sub is null)
                    continue;

                foreach (var name in sub.GetValueNames())
                {
                    if (!string.IsNullOrWhiteSpace(name))
                        regVersions.Add(name.Trim());
                }
            }
            catch { }
        }

        var regHit = FindHighestMatchingVersion(regVersions, requiredMajor);
        if (!string.IsNullOrEmpty(regHit))
            return new DotNetRuntimeStatus(true, regHit, null, OfficialDesktopRuntimeX64Url);

        return new DotNetRuntimeStatus(false, null, null, OfficialDesktopRuntimeX64Url);
    }

    public static string? FindHighestMatchingVersion(IEnumerable<string> versions, int requiredMajor)
    {
        string? bestStable = null;
        string? bestPrerelease = null;

        foreach (var raw in versions)
        {
            if (!TryParseSemVer(raw, out var major, out _, out _, out var isPrerelease))
                continue;
            if (major != requiredMajor)
                continue;

            if (!isPrerelease)
            {
                if (bestStable is null || CompareVersions(raw, bestStable) > 0)
                    bestStable = raw;
            }
            else
            {
                if (bestPrerelease is null || CompareVersions(raw, bestPrerelease) > 0)
                    bestPrerelease = raw;
            }
        }

        return bestStable ?? bestPrerelease;
    }

    public static bool IsOfficialMicrosoftDownloadHost(Uri? uri)
    {
        if (uri is null || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;

        var host = uri.Host;
        return string.Equals(host, "aka.ms", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(host, "microsoft.com", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".msecnd.net", StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryParseSemVer(string? versionText, out int major, out int minor, out int patch, out bool isPrerelease)
    {
        major = minor = patch = 0;
        isPrerelease = false;
        if (string.IsNullOrWhiteSpace(versionText))
            return false;

        var trimmed = versionText.Trim();
        var dashIdx = trimmed.IndexOf('-');
        if (dashIdx >= 0)
        {
            isPrerelease = true;
            trimmed = trimmed[..dashIdx];
        }

        var parts = trimmed.Split('.');
        if (parts.Length < 2)
            return false;

        if (!int.TryParse(parts[0], out major) || !int.TryParse(parts[1], out minor))
            return false;

        if (parts.Length >= 3 && !int.TryParse(parts[2], out patch))
            return false;

        return major >= 0 && minor >= 0 && patch >= 0;
    }

    private static int CompareVersions(string a, string b)
    {
        TryParseSemVer(a, out var aMaj, out var aMin, out var aPat, out var aPre);
        TryParseSemVer(b, out var bMaj, out var bMin, out var bPat, out var bPre);

        var cmp = aMaj.CompareTo(bMaj);
        if (cmp != 0) return cmp;
        cmp = aMin.CompareTo(bMin);
        if (cmp != 0) return cmp;
        cmp = aPat.CompareTo(bPat);
        if (cmp != 0) return cmp;
        // Stable ranks higher than prerelease of same numeric version.
        if (aPre != bPre) return aPre ? -1 : 1;
        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
