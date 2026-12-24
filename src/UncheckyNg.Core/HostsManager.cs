using System.Text;
using System.Text.RegularExpressions;

namespace UncheckyNg.Core;

public static class HostsManager
{
    public const string BeginMarker = "# unchecky_ng_begin";
    public const string EndMarker = "# unchecky_ng_end";
    private const string HeaderComment = "# These entries were added by UncheckyNg to block known adware/PUP installer CDNs.";

    private static readonly Regex DomainRegex = new(
        @"^(?=.{1,253}$)(?:[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?\.)+[a-zA-Z]{2,63}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string GetDefaultHostsPath()
    {
        var sysDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
        return Path.Combine(sysDir, "drivers", "etc", "hosts");
    }

    public static IReadOnlyList<string> SanitizeDomains(IEnumerable<string> rawDomains)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var item in rawDomains)
        {
            var trimmed = item?.Trim().ToLowerInvariant() ?? string.Empty;
            if (DomainRegex.IsMatch(trimmed) && seen.Add(trimmed))
                result.Add(trimmed);
        }
        return result;
    }

    public static HostsStatus GetStatus(IEnumerable<string> expectedDomains, string? hostsPath = null)
    {
        var path = hostsPath ?? GetDefaultHostsPath();
        var expected = SanitizeDomains(expectedDomains);

        if (!File.Exists(path))
            return new HostsStatus(path, false, false, 0, expected.Count, false, CanOpenForWrite(path), "hosts file not found");

        try
        {
            var content = File.ReadAllText(path);
            var block = ExtractManagedDomains(content);
            var upToDate = block.Present &&
                           block.Domains.Count == expected.Count &&
                           expected.All(d => block.Domains.Contains(d, StringComparer.OrdinalIgnoreCase));

            return new HostsStatus(
                path,
                true,
                block.Present,
                block.Domains.Count,
                expected.Count,
                upToDate,
                CanOpenForWrite(path),
                null);
        }
        catch (Exception ex)
        {
            return new HostsStatus(path, true, false, 0, expected.Count, false, false, ex.Message);
        }
    }

    public static string BuildUpdatedContent(string existingContent, IEnumerable<string> rawDomains)
    {
        var domains = SanitizeDomains(rawDomains);
        var newline = existingContent.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : Environment.NewLine;
        var stripped = BuildRemovedContent(existingContent).TrimEnd('\r', '\n');

        var sb = new StringBuilder();
        if (stripped.Length > 0)
        {
            sb.Append(stripped);
            sb.Append(newline);
            sb.Append(newline);
        }

        sb.Append(BeginMarker).Append(newline);
        sb.Append(HeaderComment).Append(newline);
        foreach (var domain in domains)
            sb.Append("0.0.0.0 ").Append(domain).Append(newline);
        sb.Append(EndMarker).Append(newline);
        return sb.ToString();
    }

    public static string BuildRemovedContent(string existingContent)
    {
        var newline = existingContent.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : Environment.NewLine;
        var lines = existingContent.Replace("\r\n", "\n").Split('\n');
        var kept = new List<string>(lines.Length);
        var insideBlock = false;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (string.Equals(trimmed, BeginMarker, StringComparison.OrdinalIgnoreCase))
            {
                insideBlock = true;
                continue;
            }
            if (string.Equals(trimmed, EndMarker, StringComparison.OrdinalIgnoreCase))
            {
                insideBlock = false;
                continue;
            }
            if (!insideBlock)
                kept.Add(line);
        }

        // Collapse trailing blank lines left behind by removal.
        while (kept.Count > 0 && string.IsNullOrWhiteSpace(kept[^1]))
            kept.RemoveAt(kept.Count - 1);

        return kept.Count == 0 ? string.Empty : string.Join(newline, kept) + newline;
    }

    public static void Apply(IEnumerable<string> rawDomains, string? hostsPath = null)
    {
        var path = hostsPath ?? GetDefaultHostsPath();
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var existing = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        if (File.Exists(path))
        {
            var backupPath = path + ".unchecky_ng.bak";
            if (!File.Exists(backupPath))
                File.Copy(path, backupPath, overwrite: false);
        }

        var updated = BuildUpdatedContent(existing, rawDomains);
        WriteSafe(path, updated);
    }

    public static void Remove(string? hostsPath = null)
    {
        var path = hostsPath ?? GetDefaultHostsPath();
        if (!File.Exists(path))
            return;

        var existing = File.ReadAllText(path);
        var updated = BuildRemovedContent(existing);
        if (string.Equals(existing, updated, StringComparison.Ordinal))
            return;

        WriteSafe(path, updated);
    }

    private static (bool Present, List<string> Domains) ExtractManagedDomains(string content)
    {
        var lines = content.Replace("\r\n", "\n").Split('\n');
        var inside = false;
        var foundBegin = false;
        var foundEnd = false;
        var domains = new List<string>();

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (string.Equals(trimmed, BeginMarker, StringComparison.OrdinalIgnoreCase))
            {
                inside = true;
                foundBegin = true;
                continue;
            }
            if (string.Equals(trimmed, EndMarker, StringComparison.OrdinalIgnoreCase))
            {
                inside = false;
                foundEnd = true;
                continue;
            }
            if (!inside || trimmed.StartsWith('#') || trimmed.Length == 0)
                continue;

            var parts = trimmed.Split((char[]?)[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[0] == "0.0.0.0" && DomainRegex.IsMatch(parts[1]))
                domains.Add(parts[1].ToLowerInvariant());
        }

        return (foundBegin && foundEnd, domains);
    }

    private static bool CanOpenForWrite(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                return true;
            }
            var dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return false;
            var probe = Path.Combine(dir, $".unchecky_ng_probe_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void WriteSafe(string path, string content)
    {
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content);

        if (File.Exists(path))
        {
            // Clear ReadOnly attribute if set (common on Windows hosts files).
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);

            // Write in-place rather than MoveFileEx/replace-existing:
            // Windows Dnscache and Defender (MpFilter) frequently deny delete/rename-over on System32\drivers\etc\hosts
            // even for Administrator, whereas in-place write preserves NTFS ACLs and works cleanly.
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            fs.SetLength(0);
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(flushToDisk: true);
            return;
        }

        var tmp = path + $".tmp.{Environment.ProcessId}";
        try
        {
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            throw;
        }
    }
}
