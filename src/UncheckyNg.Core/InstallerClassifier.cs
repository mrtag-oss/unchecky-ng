using System.Text.RegularExpressions;

namespace UncheckyNg.Core;

public sealed class InstallerClassifier
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);
    private const RegexOptions RxOpts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

    private readonly HashSet<string> _installerClasses;
    private readonly HashSet<string> _excludedProcesses;
    private readonly Regex[] _installerTitleRx;
    private readonly Regex[] _installerProcessRx;
    private readonly Regex[] _excludedProcessRx;
    private readonly Regex[] _licenseGuardRx;
    private readonly Regex[] _coreOptionGuardRx;
    private readonly Regex[] _optOutNegationRx;
    private readonly Regex[] _offerPhraseRx;
    private readonly string[] _secondaryBrands;
    private readonly Regex[] _expressRadioRx;
    private readonly Regex[] _customRadioRx;
    private readonly Regex[] _suspiciousAcceptRx;

    public RulesConfig Rules { get; }

    public InstallerClassifier(RulesConfig rules)
    {
        Rules = rules;
        _installerClasses = new HashSet<string>(rules.InstallerWindowClasses, StringComparer.OrdinalIgnoreCase);
        _excludedProcesses = new HashSet<string>(
            rules.ExcludedProcesses.Select(NormalizeProcessName),
            StringComparer.OrdinalIgnoreCase);

        _installerTitleRx = CompileAll(rules.InstallerTitlePatterns);
        _installerProcessRx = CompileAll(rules.InstallerProcessPatterns);
        _excludedProcessRx = CompileAll(rules.ExcludedProcessPatterns);
        _licenseGuardRx = CompileAll(rules.LicenseGuardPatterns);
        _coreOptionGuardRx = CompileAll(rules.CoreOptionGuardPatterns);
        _optOutNegationRx = CompileAll(rules.OptOutNegationPatterns);
        _offerPhraseRx = CompileAll(rules.OfferPhrasePatterns);
        _secondaryBrands = rules.SecondaryBrandKeywords
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .ToArray();
        _expressRadioRx = CompileAll(rules.ExpressRadioPatterns);
        _customRadioRx = CompileAll(rules.CustomRadioPatterns);
        _suspiciousAcceptRx = CompileAll(rules.SuspiciousAcceptButtonPatterns);
    }

    public bool IsInstallerWindow(WindowCandidate window, IReadOnlyCollection<string>? userExcludedProcesses = null)
    {
        var proc = NormalizeProcessName(window.ProcessName);
        if (string.IsNullOrWhiteSpace(proc))
            return false;

        if (_excludedProcesses.Contains(proc))
            return false;

        if (userExcludedProcesses is not null &&
            userExcludedProcesses.Any(p => string.Equals(NormalizeProcessName(p), proc, StringComparison.OrdinalIgnoreCase)))
            return false;

        if (MatchAny(_excludedProcessRx, proc) is not null)
            return false;

        var title = NormalizeText(window.Title);
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(window.ClassName))
            return false;

        if (_installerClasses.Contains(window.ClassName))
            return true;

        // Generic dialog class (#32770) must also match title or process name to avoid touching arbitrary dialogs.
        var titleMatch = MatchAny(_installerTitleRx, title) is not null;
        var procMatch = MatchAny(_installerProcessRx, proc) is not null;

        if (string.Equals(window.ClassName, "#32770", StringComparison.Ordinal))
            return titleMatch || procMatch;

        return titleMatch || procMatch;
    }

    public bool IsExpressRadioText(string text) =>
        MatchAny(_expressRadioRx, NormalizeText(text)) is not null;

    public ClassificationResult ClassifyControl(WindowCandidate window, ControlCandidate control)
    {
        if (!control.IsVisible || !control.IsEnabled)
            return NoAction("Control is hidden or disabled");

        var text = NormalizeText(control.Text);
        if (string.IsNullOrWhiteSpace(text))
            return NoAction("Control has no text");

        return control.Kind switch
        {
            ControlKind.CheckBox => ClassifyCheckBox(window, control, text),
            ControlKind.RadioButton => ClassifyRadioButton(control, text),
            ControlKind.Button => ClassifyButton(text),
            _ => NoAction("Unsupported control kind")
        };
    }

    private ClassificationResult ClassifyCheckBox(WindowCandidate window, ControlCandidate control, string text)
    {
        if (!control.IsChecked)
            return NoAction("Already unchecked");

        // Never uncheck opt-out wording ("Do not install...", "Skip...", "Не устанавливать...").
        if (MatchAny(_optOutNegationRx, text) is not null)
            return NoAction("Opt-out wording detected");

        var hasLicenseGuard = MatchAny(_licenseGuardRx, text) is not null;
        var offerMatch = MatchAny(_offerPhraseRx, text);
        var brandMatch = FindSecondaryBrand(window, text);

        // If a single checkbox bundles EULA acceptance with an offer, warn only so setup can still proceed.
        if (hasLicenseGuard)
        {
            if (offerMatch is not null)
                return new(ControlAction.Warn, RuleMatchSource.OfferPhrase, "License checkbox also mentions an optional offer", offerMatch);
            return NoAction("Protected by license/EULA guard");
        }

        if (offerMatch is not null)
            return new(ControlAction.Uncheck, RuleMatchSource.OfferPhrase, $"Matched offer phrase: {offerMatch}", offerMatch);

        if (brandMatch is not null && !IsInstallCoreActionWithoutSecondaryHint(text))
            return new(ControlAction.Uncheck, RuleMatchSource.SecondaryBrand, $"Matched secondary brand offer: {brandMatch}", brandMatch);

        if (MatchAny(_coreOptionGuardRx, text) is not null)
            return NoAction("Protected by core installer option guard");

        return NoAction("No unwanted offer pattern matched");
    }

    private ClassificationResult ClassifyRadioButton(ControlCandidate control, string text)
    {
        if (control.IsChecked)
            return NoAction("Radio button already selected");

        if (!control.HasCheckedSiblingMatchingExpress)
            return NoAction("No checked express/recommended sibling radio button");

        var customMatch = MatchAny(_customRadioRx, text);
        if (customMatch is not null)
            return new(ControlAction.SelectCustomOption, RuleMatchSource.CustomInstallRadio, $"Preferring custom/advanced install over express ({customMatch})", customMatch);

        return NoAction("Not a custom/advanced install option");
    }

    private ClassificationResult ClassifyButton(string text)
    {
        var acceptMatch = MatchAny(_suspiciousAcceptRx, text);
        if (acceptMatch is not null)
            return new(ControlAction.Warn, RuleMatchSource.SuspiciousAcceptButton, $"Suspicious secondary offer accept button ({acceptMatch})", acceptMatch);

        return NoAction("Normal installer button");
    }

    private string? FindSecondaryBrand(WindowCandidate window, string text)
    {
        var windowContext = $"{NormalizeText(window.Title)} {NormalizeProcessName(window.ProcessName)}";
        foreach (var brand in _secondaryBrands)
        {
            if (!ContainsWholeTerm(text, brand))
                continue;

            // If the user appears to be installing this exact brand's own product, do not treat it as bundled PUP.
            if (ContainsWholeTerm(windowContext, brand))
                continue;

            return brand;
        }
        return null;
    }

    private static bool IsInstallCoreActionWithoutSecondaryHint(string text)
    {
        // Guard against unchecking things like "Create Yandex Desktop Shortcut" vs actual software offers.
        return Regex.IsMatch(text, @"\b(uninstall|remove|repair)\b|удалить|исправить", RxOpts, RegexTimeout);
    }

    private static bool ContainsWholeTerm(string haystack, string term)
    {
        var escaped = Regex.Escape(term);
        // Russian/Cyrillic brand nouns frequently appear in oblique cases (e.g. "Яндекса", "Яндексом", "Спутника").
        var suffix = term.Length >= 5 && ContainsCyrillic(term)
            ? @"(?:а|я|у|ю|е|и|ы|о|ом|ем|ой|ей|ов|ев|ам|ям|ах|ях)?"
            : string.Empty;
        return Regex.IsMatch(haystack, $@"(?<![\p{{L}}\p{{N}}]){escaped}{suffix}(?![\p{{L}}\p{{N}}])", RxOpts, RegexTimeout);
    }

    private static bool ContainsCyrillic(string value)
    {
        foreach (var ch in value)
        {
            if (ch is >= '\u0400' and <= '\u04FF')
                return true;
        }
        return false;
    }

    public static string NormalizeText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        // Strip Win32 mnemonic ampersands ("&Accept" -> "Accept", keep literal "&&" as "&").
        var cleaned = raw.Replace("&&", "\0").Replace("&", "").Replace("\0", "&");
        return Regex.Replace(cleaned, @"\s+", " ").Trim();
    }

    public static string NormalizeProcessName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var trimmed = name.Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^4];
        return trimmed;
    }

    private static Regex[] CompileAll(IEnumerable<string> patterns)
    {
        var list = new List<Regex>();
        foreach (var pattern in patterns)
        {
            if (string.IsNullOrWhiteSpace(pattern))
                continue;
            try
            {
                list.Add(new Regex(pattern, RxOpts, RegexTimeout));
            }
            catch (ArgumentException)
            {
                // Ignore invalid user-supplied regex rather than crashing the watcher.
            }
        }
        return [.. list];
    }

    private static string? MatchAny(Regex[] regexes, string text)
    {
        foreach (var rx in regexes)
        {
            try
            {
                if (rx.IsMatch(text))
                    return rx.ToString();
            }
            catch (RegexMatchTimeoutException)
            {
                // Skip slow pattern on extreme strings.
            }
        }
        return null;
    }

    private static ClassificationResult NoAction(string reason) =>
        new(ControlAction.None, RuleMatchSource.None, reason, null);
}
