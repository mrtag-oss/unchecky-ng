using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace UncheckyNG.Core;

public sealed record UpdateReleaseInfo(
    string TagName,
    Version LatestVersion,
    Version CurrentVersion,
    bool IsUpdateAvailable,
    string ReleasePageUrl,
    string InstallerFileName,
    string? InstallerDownloadUrl,
    long InstallerSizeBytes,
    string? ChecksumsDownloadUrl,
    string ReleaseNotes
);

public sealed record UpdateCheckResult(
    bool Success,
    UpdateReleaseInfo? Release,
    string? ErrorMessage
);

public enum UpdateDownloadStage
{
    DownloadingChecksums,
    DownloadingInstaller,
    VerifyingSha256,
    Completed
}

public sealed record UpdateDownloadProgress(
    UpdateDownloadStage Stage,
    long BytesReceived,
    long? TotalBytes
);

public sealed record UpdateDownloadResult(
    bool Success,
    string? InstallerPath,
    string? ExpectedSha256,
    string? ActualSha256,
    bool ChecksumMismatch,
    string? ErrorMessage
);

/// <summary>
/// Checks official GitHub Releases for newer UncheckyNG versions, downloads the
/// installer from trusted GitHub HTTPS endpoints, and enforces strict SHA-256
/// verification against SHA256SUMS.txt from the same release before execution.
/// Zero third-party dependencies and zero telemetry.
/// </summary>
public static class UpdateChecker
{
    public const string RepoOwner = "mrtag-oss";
    public const string RepoName = "unchecky-ng";
    public const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
    public const string ReleasesPageUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases";
    public const string DefaultInstallerAssetName = "UncheckyNG_Setup.msi";
    public const string LegacyInstallerAssetName = "UncheckyNG_Setup.exe";
    public const string DefaultChecksumsAssetName = "SHA256SUMS.txt";

    private const long MaxChecksumsFileBytes = 64 * 1024;
    private const long MaxInstallerFileBytes = 100L * 1024 * 1024;

    private static readonly Lazy<HttpClient> SharedHttp = new(() => CreateHttpClient());

    public static Version GetCurrentAppVersion(Assembly? assembly = null)
    {
        var asm = assembly ?? Assembly.GetEntryAssembly() ?? typeof(UpdateChecker).Assembly;

        var infoAttr = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        if (infoAttr is not null && TryParseVersion(infoAttr.InformationalVersion, out var infoVersion))
            return infoVersion;

        var asmVer = asm.GetName().Version;
        if (asmVer is not null)
            return NormalizeVersion(asmVer);

        return new Version(1, 0, 0, 0);
    }

    public static string FormatVersion(Version version)
    {
        var norm = NormalizeVersion(version);
        return norm.Revision > 0
            ? $"{norm.Major}.{norm.Minor}.{norm.Build}.{norm.Revision}"
            : $"{norm.Major}.{norm.Minor}.{norm.Build}";
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0)
            return "—";
        if (bytes < 1024)
            return $"{bytes} B";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F1} MB";
    }

    public static bool TryParseVersion(string? raw, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V'))
            s = s[1..];

        // Strip SemVer pre-release (-rc.1) or build metadata (+gitsha)
        var cut = s.IndexOfAny(['-', '+', ' ']);
        if (cut >= 0)
            s = s[..cut];

        if (!Version.TryParse(s, out var parsed))
            return false;

        version = NormalizeVersion(parsed);
        return true;
    }

    public static Version NormalizeVersion(Version v) =>
        new(
            Math.Max(0, v.Major),
            Math.Max(0, v.Minor),
            Math.Max(0, v.Build),
            Math.Max(0, v.Revision));

    public static bool IsNewerVersion(Version current, Version latest) =>
        NormalizeVersion(latest) > NormalizeVersion(current);

    public static bool IsTrustedReleasePageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            return false;
        return uri.AbsolutePath.StartsWith($"/{RepoOwner}/{RepoName}/releases", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsTrustedAssetUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            return false;
        return uri.AbsolutePath.StartsWith($"/{RepoOwner}/{RepoName}/releases/download/", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsTrustedFinalDownloadUri(Uri? uri)
    {
        if (uri is null || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;

        var host = uri.Host;
        if (string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase))
            return uri.AbsolutePath.StartsWith($"/{RepoOwner}/{RepoName}/releases/download/", StringComparison.OrdinalIgnoreCase);

        return host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Parses GitHub's /releases/latest JSON response without performing any network I/O.
    /// </summary>
    public static UpdateCheckResult ParseLatestReleaseJson(string json, Version currentVersion)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new UpdateCheckResult(false, null, "Empty response from GitHub Releases API.");

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new UpdateCheckResult(false, null, "Unexpected GitHub Releases API response format.");

            if (root.TryGetProperty("draft", out var draftProp) && draftProp.ValueKind == JsonValueKind.True)
                return new UpdateCheckResult(false, null, "Latest release entry is marked as draft.");

            if (root.TryGetProperty("prerelease", out var preProp) && preProp.ValueKind == JsonValueKind.True)
                return new UpdateCheckResult(false, null, "Latest release entry is marked as prerelease.");

            var tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? string.Empty : string.Empty;
            if (!TryParseVersion(tagName, out var latestVersion))
                return new UpdateCheckResult(false, null, $"Could not parse release version tag '{tagName}'.");

            var htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : null;
            var releasePageUrl = IsTrustedReleasePageUrl(htmlUrl) ? htmlUrl! : ReleasesPageUrl;
            var releaseNotes = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? string.Empty : string.Empty;

            string? installerName = null;
            string? installerUrl = null;
            long installerSize = 0;
            string? legacyInstallerUrl = null;
            long legacyInstallerSize = 0;
            string? checksumsUrl = null;

            if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsProp.EnumerateArray())
                {
                    if (asset.ValueKind != JsonValueKind.Object)
                        continue;

                    var name = asset.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
                    var downloadUrl = asset.TryGetProperty("browser_download_url", out var dlProp) ? dlProp.GetString() : null;
                    var size = asset.TryGetProperty("size", out var sizeProp) && sizeProp.TryGetInt64(out var parsedSize) ? parsedSize : 0;

                    if (string.Equals(name, DefaultInstallerAssetName, StringComparison.OrdinalIgnoreCase) &&
                        IsTrustedAssetUrl(downloadUrl))
                    {
                        installerName = DefaultInstallerAssetName;
                        installerUrl = downloadUrl;
                        installerSize = size;
                    }
                    else if (string.Equals(name, LegacyInstallerAssetName, StringComparison.OrdinalIgnoreCase) &&
                             IsTrustedAssetUrl(downloadUrl))
                    {
                        legacyInstallerUrl = downloadUrl;
                        legacyInstallerSize = size;
                    }
                    else if (string.Equals(name, DefaultChecksumsAssetName, StringComparison.OrdinalIgnoreCase) &&
                             IsTrustedAssetUrl(downloadUrl))
                    {
                        checksumsUrl = downloadUrl;
                    }
                }
            }

            if (installerUrl is null && legacyInstallerUrl is not null)
            {
                installerName = LegacyInstallerAssetName;
                installerUrl = legacyInstallerUrl;
                installerSize = legacyInstallerSize;
            }

            var normCurrent = NormalizeVersion(currentVersion);
            var info = new UpdateReleaseInfo(
                TagName: tagName,
                LatestVersion: latestVersion,
                CurrentVersion: normCurrent,
                IsUpdateAvailable: IsNewerVersion(normCurrent, latestVersion),
                ReleasePageUrl: releasePageUrl,
                InstallerFileName: installerName ?? DefaultInstallerAssetName,
                InstallerDownloadUrl: installerUrl,
                InstallerSizeBytes: installerSize,
                ChecksumsDownloadUrl: checksumsUrl,
                ReleaseNotes: releaseNotes);

            return new UpdateCheckResult(true, info, null);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, null, ex.Message);
        }
    }

    /// <summary>
    /// Parses a standard SHA256SUMS.txt file (e.g. "&lt;64-hex&gt;  UncheckyNG_Setup.exe" or "*UncheckyNG_Setup.exe")
    /// and returns the expected 64-character uppercase hex digest for <paramref name="fileName"/>.
    /// </summary>
    public static bool TryParseExpectedSha256(string? checksumsText, string fileName, out string sha256Hex)
    {
        sha256Hex = string.Empty;
        if (string.IsNullOrWhiteSpace(checksumsText) || string.IsNullOrWhiteSpace(fileName))
            return false;

        var targetName = Path.GetFileName(fileName.Trim());
        var cleaned = checksumsText.TrimStart('\uFEFF');

        using var reader = new StringReader(cleaned);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.Length < 66 || trimmed.StartsWith('#'))
                continue;

            var sepIdx = trimmed.IndexOfAny([' ', '\t']);
            if (sepIdx != 64)
                continue;

            var hashPart = trimmed[..64];
            if (!IsValidSha256Hex(hashPart))
                continue;

            var rest = trimmed[(sepIdx + 1)..].Trim();
            if (rest.StartsWith('*'))
                rest = rest[1..].Trim();

            var entryName = Path.GetFileName(rest.Replace('/', '\\'));
            if (string.Equals(entryName, targetName, StringComparison.OrdinalIgnoreCase))
            {
                sha256Hex = hashPart.ToUpperInvariant();
                return true;
            }
        }

        return false;
    }

    public static bool IsValidSha256Hex(string? hex)
    {
        if (string.IsNullOrEmpty(hex) || hex.Length != 64)
            return false;

        foreach (var ch in hex)
        {
            var ok = (ch >= '0' && ch <= '9')
                  || (ch >= 'a' && ch <= 'f')
                  || (ch >= 'A' && ch <= 'F');
            if (!ok)
                return false;
        }
        return true;
    }

    public static bool VerifyFileSha256(string filePath, string expectedSha256Hex, out string actualSha256Hex)
    {
        actualSha256Hex = string.Empty;
        if (!File.Exists(filePath) || !IsValidSha256Hex(expectedSha256Hex))
            return false;

        using var stream = File.OpenRead(filePath);
        var actualBytes = SHA256.HashData(stream);
        actualSha256Hex = Convert.ToHexString(actualBytes);

        var expectedBytes = Convert.FromHexString(expectedSha256Hex);
        return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync(
        Version? currentVersion = null,
        HttpClient? httpClient = null,
        CancellationToken ct = default)
    {
        var current = currentVersion ?? GetCurrentAppVersion();
        var client = httpClient ?? SharedHttp.Value;

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            req.Headers.UserAgent.ParseAdd($"UncheckyNG/{FormatVersion(current)}");

            using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return new UpdateCheckResult(false, null, $"HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase})");

            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseLatestReleaseJson(json, current);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, null, ex.Message);
        }
    }

    /// <summary>
    /// Downloads SHA256SUMS.txt and the release installer (UncheckyNG_Setup.msi, or legacy UncheckyNG_Setup.exe)
    /// from official GitHub Release assets, verifies the installer's SHA-256 hash before committing the file,
    /// and deletes any unverified/corrupted download immediately on mismatch.
    /// </summary>
    public static async Task<UpdateDownloadResult> DownloadAndVerifyUpdateAsync(
        UpdateReleaseInfo release,
        IProgress<UpdateDownloadProgress>? progress = null,
        string? destinationDir = null,
        HttpClient? httpClient = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(release.InstallerDownloadUrl) || !IsTrustedAssetUrl(release.InstallerDownloadUrl))
        {
            return new UpdateDownloadResult(
                false, null, null, null, false,
                $"Official installer download URL ({DefaultInstallerAssetName}) was not found in this GitHub Release.");
        }

        if (string.IsNullOrWhiteSpace(release.ChecksumsDownloadUrl) || !IsTrustedAssetUrl(release.ChecksumsDownloadUrl))
        {
            return new UpdateDownloadResult(
                false, null, null, null, false,
                "Official SHA256SUMS.txt asset was not found in this GitHub Release; refusing unverified download.");
        }

        var client = httpClient ?? SharedHttp.Value;
        var outDir = destinationDir ?? Path.Combine(Path.GetTempPath(), "UncheckyNG-Updates");
        Directory.CreateDirectory(outDir);

        var safeTag = SanitizeTagForFileName(release.TagName);
        var ext = string.Equals(Path.GetExtension(release.InstallerFileName), ".msi", StringComparison.OrdinalIgnoreCase)
            ? ".msi"
            : ".exe";
        var finalPath = Path.Combine(outDir, $"UncheckyNG_Setup_{safeTag}{ext}");
        var partPath = finalPath + ".part";

        try
        {
            // 1. Download and parse SHA256SUMS.txt first
            progress?.Report(new UpdateDownloadProgress(UpdateDownloadStage.DownloadingChecksums, 0, null));
            string checksumsText;
            using (var req = new HttpRequestMessage(HttpMethod.Get, release.ChecksumsDownloadUrl))
            {
                req.Headers.UserAgent.ParseAdd($"UncheckyNG/{FormatVersion(release.CurrentVersion)}");
                using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    return new UpdateDownloadResult(false, null, null, null, false, $"Failed to download SHA256SUMS.txt (HTTP {(int)resp.StatusCode}).");
                if (!IsTrustedFinalDownloadUri(resp.RequestMessage?.RequestUri))
                    return new UpdateDownloadResult(false, null, null, null, false, "Untrusted redirect target while downloading SHA256SUMS.txt.");

                var len = resp.Content.Headers.ContentLength;
                if (len.HasValue && len.Value > MaxChecksumsFileBytes)
                    return new UpdateDownloadResult(false, null, null, null, false, "SHA256SUMS.txt exceeds maximum allowed size.");

                var bounded = await ReadTextWithLimitAsync(resp.Content, MaxChecksumsFileBytes, ct).ConfigureAwait(false);
                if (bounded is null)
                    return new UpdateDownloadResult(false, null, null, null, false, "SHA256SUMS.txt exceeds maximum allowed size.");
                checksumsText = bounded;
            }

            if (!TryParseExpectedSha256(checksumsText, release.InstallerFileName, out var expectedSha256))
            {
                return new UpdateDownloadResult(
                    false, null, null, null, false,
                    $"Could not find a valid SHA-256 entry for {release.InstallerFileName} in SHA256SUMS.txt.");
            }

            // 2. Download installer into staging .part file with progress
            if (File.Exists(partPath))
                File.Delete(partPath);

            using (var req = new HttpRequestMessage(HttpMethod.Get, release.InstallerDownloadUrl))
            {
                req.Headers.UserAgent.ParseAdd($"UncheckyNG/{FormatVersion(release.CurrentVersion)}");
                using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    return new UpdateDownloadResult(false, null, expectedSha256, null, false, $"Failed to download {release.InstallerFileName} (HTTP {(int)resp.StatusCode}).");
                if (!IsTrustedFinalDownloadUri(resp.RequestMessage?.RequestUri))
                    return new UpdateDownloadResult(false, null, expectedSha256, null, false, "Untrusted redirect target while downloading installer.");

                var totalBytes = resp.Content.Headers.ContentLength ?? (release.InstallerSizeBytes > 0 ? release.InstallerSizeBytes : null);
                if (totalBytes.HasValue && totalBytes.Value > MaxInstallerFileBytes)
                    return new UpdateDownloadResult(false, null, expectedSha256, null, false, "Installer asset exceeds maximum allowed size.");

                progress?.Report(new UpdateDownloadProgress(UpdateDownloadStage.DownloadingInstaller, 0, totalBytes));

                await using var netStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var fileStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await netStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    received += read;
                    if (received > MaxInstallerFileBytes)
                        throw new InvalidOperationException("Downloaded installer exceeded maximum allowed size.");

                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    progress?.Report(new UpdateDownloadProgress(UpdateDownloadStage.DownloadingInstaller, received, totalBytes));
                }

                await fileStream.FlushAsync(ct).ConfigureAwait(false);
            }

            // 3. Strictly verify SHA-256 before moving .part into place
            progress?.Report(new UpdateDownloadProgress(UpdateDownloadStage.VerifyingSha256, 0, null));
            var matches = VerifyFileSha256(partPath, expectedSha256, out var actualSha256);
            if (!matches)
            {
                SafeDelete(partPath);
                return new UpdateDownloadResult(
                    false,
                    null,
                    expectedSha256,
                    actualSha256,
                    ChecksumMismatch: true,
                    ErrorMessage: $"SHA-256 mismatch (expected {expectedSha256}, actual {actualSha256}).");
            }

            File.Move(partPath, finalPath, overwrite: true);
            progress?.Report(new UpdateDownloadProgress(UpdateDownloadStage.Completed, 0, null));

            return new UpdateDownloadResult(
                true,
                finalPath,
                expectedSha256,
                actualSha256,
                ChecksumMismatch: false,
                ErrorMessage: null);
        }
        catch (OperationCanceledException)
        {
            SafeDelete(partPath);
            throw;
        }
        catch (Exception ex)
        {
            SafeDelete(partPath);
            return new UpdateDownloadResult(false, null, null, null, false, ex.Message);
        }
    }

    private static async Task<string?> ReadTextWithLimitAsync(HttpContent content, long maxBytes, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes)
                return null;
            ms.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = TimeSpan.FromSeconds(20)
        };
        return new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromMinutes(3)
        };
    }

    private static string SanitizeTagForFileName(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return "latest";

        var sb = new StringBuilder(tag.Length);
        foreach (var ch in tag)
        {
            if (char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_')
                sb.Append(ch);
        }
        return sb.Length > 0 ? sb.ToString() : "latest";
    }

    private static void SafeDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }
}
