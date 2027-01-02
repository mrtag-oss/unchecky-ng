using System.Text.Json;

namespace UncheckyNG.Core;

public static class RulesStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static string GetDefaultRulesPath()
    {
        var baseDir = AppContext.BaseDirectory;
        var besideExe = Path.Combine(baseDir, "rules.json");
        if (File.Exists(besideExe) && CanWriteFile(besideExe))
            return besideExe;

        return Path.Combine(SettingsStore.GetAppDataDir(), "rules.json");
    }

    private static bool CanWriteFile(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static RulesConfig LoadOrCreate(string? path = null)
    {
        var target = path ?? GetDefaultRulesPath();
        if (File.Exists(target))
        {
            var json = File.ReadAllText(target);
            var loaded = JsonSerializer.Deserialize<RulesConfig>(json, JsonOptions);
            if (loaded is not null)
            {
                if (loaded.SchemaVersion < DefaultRules.CurrentSchemaVersion)
                {
                    MigrateToCurrent(loaded);
                    try
                    {
                        Save(loaded, target);
                    }
                    catch
                    {
                        // Keep running with in-memory upgraded rules if target path is read-only.
                    }
                }
                return loaded;
            }
        }

        var defaults = DefaultRules.Create();
        try
        {
            Save(defaults, target);
        }
        catch
        {
            // Keep running with in-memory defaults if target path is read-only.
        }
        return defaults;
    }

    public static void Save(RulesConfig rules, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(rules, JsonOptions);
        File.WriteAllText(path, json);
    }

    private static void MigrateToCurrent(RulesConfig target)
    {
        var defaults = DefaultRules.Create();
        MergeUnique(target.InstallerWindowClasses, defaults.InstallerWindowClasses, StringComparer.OrdinalIgnoreCase);
        MergeUnique(target.InstallerTitlePatterns, defaults.InstallerTitlePatterns, StringComparer.Ordinal);
        MergeUnique(target.InstallerProcessPatterns, defaults.InstallerProcessPatterns, StringComparer.Ordinal);
        target.EmbeddedUpdaterProcesses ??= [];
        MergeUnique(target.EmbeddedUpdaterProcesses, defaults.EmbeddedUpdaterProcesses, StringComparer.OrdinalIgnoreCase);
        MergeUnique(target.ExcludedProcesses, defaults.ExcludedProcesses, StringComparer.OrdinalIgnoreCase);
        MergeUnique(target.ExcludedProcessPatterns, defaults.ExcludedProcessPatterns, StringComparer.Ordinal);
        MergeUnique(target.LicenseGuardPatterns, defaults.LicenseGuardPatterns, StringComparer.Ordinal);
        MergeUnique(target.CoreOptionGuardPatterns, defaults.CoreOptionGuardPatterns, StringComparer.Ordinal);
        MergeUnique(target.OptOutNegationPatterns, defaults.OptOutNegationPatterns, StringComparer.Ordinal);
        MergeUnique(target.OfferPhrasePatterns, defaults.OfferPhrasePatterns, StringComparer.Ordinal);
        MergeUnique(target.SecondaryBrandKeywords, defaults.SecondaryBrandKeywords, StringComparer.OrdinalIgnoreCase);
        MergeUnique(target.ExpressRadioPatterns, defaults.ExpressRadioPatterns, StringComparer.Ordinal);
        MergeUnique(target.CustomRadioPatterns, defaults.CustomRadioPatterns, StringComparer.Ordinal);
        MergeUnique(target.SuspiciousAcceptButtonPatterns, defaults.SuspiciousAcceptButtonPatterns, StringComparer.Ordinal);
        target.OfferSkipAllButtonPatterns ??= [];
        target.OfferDeclineButtonPatterns ??= [];
        target.OfferAcceptButtonPatterns ??= [];
        target.OfferBackButtonPatterns ??= [];
        target.OfferPageContextPatterns ??= [];
        MergeUnique(target.OfferSkipAllButtonPatterns, defaults.OfferSkipAllButtonPatterns, StringComparer.Ordinal);
        MergeUnique(target.OfferDeclineButtonPatterns, defaults.OfferDeclineButtonPatterns, StringComparer.Ordinal);
        MergeUnique(target.OfferAcceptButtonPatterns, defaults.OfferAcceptButtonPatterns, StringComparer.Ordinal);
        MergeUnique(target.OfferBackButtonPatterns, defaults.OfferBackButtonPatterns, StringComparer.Ordinal);
        MergeUnique(target.OfferPageContextPatterns, defaults.OfferPageContextPatterns, StringComparer.Ordinal);
        MergeUnique(target.HostsBlockDomains, defaults.HostsBlockDomains, StringComparer.OrdinalIgnoreCase);

        target.BlockedApps ??= [];
        var existingById = target.BlockedApps
            .Where(b => !string.IsNullOrWhiteSpace(b.Id))
            .GroupBy(b => b.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var defRule in defaults.BlockedApps)
        {
            if (existingById.TryGetValue(defRule.Id, out var existing))
            {
                MergeUnique(existing.ProcessNames, defRule.ProcessNames, StringComparer.OrdinalIgnoreCase);
                MergeUnique(existing.PathPatterns, defRule.PathPatterns, StringComparer.OrdinalIgnoreCase);
                MergeUnique(existing.CommandLinePatterns, defRule.CommandLinePatterns, StringComparer.Ordinal);
                MergeUnique(existing.WindowTitlePatterns, defRule.WindowTitlePatterns, StringComparer.Ordinal);
                existing.PublisherPatterns ??= [];
                existing.ProductPatterns ??= [];
                existing.OriginalFileNames ??= [];
                MergeUnique(existing.PublisherPatterns, defRule.PublisherPatterns, StringComparer.OrdinalIgnoreCase);
                MergeUnique(existing.ProductPatterns, defRule.ProductPatterns, StringComparer.OrdinalIgnoreCase);
                MergeUnique(existing.OriginalFileNames, defRule.OriginalFileNames, StringComparer.OrdinalIgnoreCase);
            }
            else
            {
                target.BlockedApps.Add(defRule);
            }
        }

        target.SchemaVersion = DefaultRules.CurrentSchemaVersion;
    }

    private static void MergeUnique(List<string> dest, List<string> defaults, StringComparer comparer)
    {
        var existing = new HashSet<string>(dest, comparer);
        foreach (var item in defaults)
        {
            if (existing.Add(item))
                dest.Add(item);
        }
    }
}
