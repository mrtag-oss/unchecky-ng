using System.Globalization;

namespace UncheckyNg.Core;

public sealed record LanguageInfo(
    string Code,
    string NativeName,
    string EnglishName,
    bool IsRightToLeft = false,
    string? InnoLanguageName = null
)
{
    public string DisplayName =>
        string.Equals(NativeName, EnglishName, StringComparison.OrdinalIgnoreCase) ||
        NativeName.Contains('(')
            ? NativeName
            : $"{NativeName} ({EnglishName})";

    public override string ToString() => DisplayName;
}

/// <summary>
/// Authoritative catalog of all 32 interface languages supported by UncheckyNg
/// (matching the full language set of the original Unchecky project).
/// </summary>
public static class LanguageCatalog
{
    public const string DefaultCode = "en";

    public static readonly IReadOnlyList<LanguageInfo> Supported =
    [
        new("bg",    "Български",          "Bulgarian",             InnoLanguageName: "bulgarian"),
        new("ca",    "Català",             "Catalan",               InnoLanguageName: "catalan"),
        new("zh-CN", "简体中文",             "Chinese (Simplified)"),
        new("zh-TW", "繁體中文",             "Chinese (Traditional)"),
        new("hr",    "Hrvatski",           "Croatian"),
        new("cs",    "Čeština",            "Czech",                 InnoLanguageName: "czech"),
        new("da",    "Dansk",              "Danish",                InnoLanguageName: "danish"),
        new("nl",    "Nederlands",         "Dutch",                 InnoLanguageName: "dutch"),
        new("en",    "English",            "English",               InnoLanguageName: "english"),
        new("et",    "Eesti",              "Estonian"),
        new("fi",    "Suomi",              "Finnish",               InnoLanguageName: "finnish"),
        new("fr",    "Français",           "French",                InnoLanguageName: "french"),
        new("de",    "Deutsch",            "German",                InnoLanguageName: "german"),
        new("el",    "Ελληνικά",           "Greek"),
        new("he",    "עברית",              "Hebrew",                IsRightToLeft: true, InnoLanguageName: "hebrew"),
        new("hu",    "Magyar",             "Hungarian",             InnoLanguageName: "hungarian"),
        new("id",    "Bahasa Indonesia",   "Indonesian"),
        new("it",    "Italiano",           "Italian",               InnoLanguageName: "italian"),
        new("ja",    "日本語",               "Japanese",              InnoLanguageName: "japanese"),
        new("ko",    "한국어",               "Korean",                InnoLanguageName: "korean"),
        new("lt",    "Lietuvių",           "Lithuanian"),
        new("nb",    "Norsk bokmål",       "Norwegian (Bokmål)",    InnoLanguageName: "norwegian"),
        new("pl",    "Polski",             "Polish",                InnoLanguageName: "polish"),
        new("pt-BR", "Português (Brasil)", "Portuguese (Brazil)",   InnoLanguageName: "brazilianportuguese"),
        new("pt-PT", "Português (Portugal)","Portuguese (Portugal)",InnoLanguageName: "portuguese"),
        new("ro",    "Română",             "Romanian"),
        new("ru",    "Русский",            "Russian",               InnoLanguageName: "russian"),
        new("es",    "Español",            "Spanish",               InnoLanguageName: "spanish"),
        new("sv",    "Svenska",            "Swedish",               InnoLanguageName: "swedish"),
        new("tr",    "Türkçe",             "Turkish",               InnoLanguageName: "turkish"),
        new("uk",    "Українська",         "Ukrainian",             InnoLanguageName: "ukrainian"),
        new("vi",    "Tiếng Việt",         "Vietnamese")
    ];

    private static readonly Dictionary<string, LanguageInfo> ByCode =
        Supported.ToDictionary(l => l.Code, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, LanguageInfo> ByInnoName =
        Supported
            .Where(l => !string.IsNullOrEmpty(l.InnoLanguageName))
            .ToDictionary(l => l.InnoLanguageName!, StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> InnoNonEnglishCodes =
        Supported
            .Where(l => !string.IsNullOrEmpty(l.InnoLanguageName) && !string.Equals(l.Code, "en", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static LanguageInfo GetInfo(string? code)
    {
        var normalized = Normalize(code);
        return ByCode[normalized];
    }

    public static bool IsRightToLeft(string? code) => GetInfo(code).IsRightToLeft;

    public static string Normalize(string? raw, string fallback = DefaultCode)
    {
        var safeFallback = ByCode.TryGetValue(fallback, out var fbInfo) ? fbInfo.Code : DefaultCode;
        if (string.IsNullOrWhiteSpace(raw))
            return safeFallback;

        var token = raw.Trim().Replace('_', '-');

        if (ByCode.TryGetValue(token, out var exact))
            return exact.Code;

        if (ByInnoName.TryGetValue(token, out var inno))
            return inno.Code;

        var lower = token.ToLowerInvariant();

        // Chinese script / region disambiguation
        if (lower is "zh" or "zh-cn" or "zh-sg" or "zh-chs" or "cn" ||
            lower.StartsWith("zh-hans", StringComparison.Ordinal))
            return "zh-CN";

        if (lower is "zh-tw" or "zh-hk" or "zh-mo" or "zh-cht" or "tw" ||
            lower.StartsWith("zh-hant", StringComparison.Ordinal))
            return "zh-TW";

        // Portuguese regional disambiguation
        if (lower == "pt-br" || lower.StartsWith("pt-br-", StringComparison.Ordinal))
            return "pt-BR";
        if (lower == "pt" || lower.StartsWith("pt-", StringComparison.Ordinal))
            return "pt-PT";

        // Norwegian Bokmål / Nynorsk / generic
        if (lower is "no" or "nb" or "nn" ||
            lower.StartsWith("no-", StringComparison.Ordinal) ||
            lower.StartsWith("nb-", StringComparison.Ordinal) ||
            lower.StartsWith("nn-", StringComparison.Ordinal))
            return "nb";

        // Legacy ISO 639-1 codes & common country-code aliases
        var primary = lower.Split('-')[0];
        var aliased = primary switch
        {
            "iw" => "he",
            "in" => "id",
            "ua" => "uk",
            "cz" => "cs",
            "jp" => "ja",
            "kr" => "ko",
            "gr" => "el",
            "dk" => "da",
            "se" => "sv",
            _ => primary
        };

        if (ByCode.TryGetValue(aliased, out var primaryMatch))
            return primaryMatch.Code;

        return safeFallback;
    }

    public static string DetectFromCulture(CultureInfo? culture = null)
    {
        var c = culture ?? CultureInfo.CurrentUICulture;
        if (c is null || string.IsNullOrWhiteSpace(c.Name))
            return DefaultCode;

        // First try full culture name (preserves zh-CN/zh-TW/zh-Hans/zh-Hant/pt-BR/pt-PT)
        if (ByCode.TryGetValue(c.Name, out var exact))
            return exact.Code;

        var normalized = Normalize(c.Name, DefaultCode);
        if (!string.Equals(normalized, DefaultCode, StringComparison.OrdinalIgnoreCase) ||
            c.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase))
            return normalized;

        return Normalize(c.TwoLetterISOLanguageName, DefaultCode);
    }

    /// <summary>
    /// Resolves the language argument passed by the Inno Setup installer (--init-language=...).
    /// "english-fallback" preserves explicit English selection when the OS language already had
    /// a dedicated Inno Setup locale, while auto-detecting the 9 UI languages not bundled in Inno Setup.
    /// </summary>
    public static string ResolveInstallerLanguage(string? installerArg, CultureInfo? culture = null)
    {
        if (string.IsNullOrWhiteSpace(installerArg) ||
            string.Equals(installerArg.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
            return DetectFromCulture(culture);

        if (string.Equals(installerArg.Trim(), "english-fallback", StringComparison.OrdinalIgnoreCase))
        {
            var detected = DetectFromCulture(culture);
            return InnoNonEnglishCodes.Contains(detected) ? "en" : detected;
        }

        return Normalize(installerArg, DetectFromCulture(culture));
    }
}
