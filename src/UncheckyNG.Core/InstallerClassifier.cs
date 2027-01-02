using System.Text.RegularExpressions;

namespace UncheckyNG.Core;

public sealed class InstallerClassifier
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);
    private const RegexOptions RxOpts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

    private static readonly Regex HiddenOfferActionHintRx = new(
        @"\b(install|download|add|set|make|enable|try|get|launch|activate|update|browser|search|toolbar|extension|plugin|antivirus|service|companion)\b|установ\w*|загруз\w*|скача\w*|добав\w*|включ\w*|сдела\w*|назнач\w*|использ\w*|браузер\w*|поиск\w*|расширен\w*|сервис\w*|антивирус\w*|панел\w*",
        RxOpts,
        RegexTimeout);

    private readonly HashSet<string> _installerClasses;
    private readonly HashSet<string> _embeddedUpdaterProcesses;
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
    private readonly Regex[] _offerSkipAllBtnRx;
    private readonly Regex[] _offerDeclineBtnRx;
    private readonly Regex[] _offerAcceptBtnRx;
    private readonly Regex[] _offerBackBtnRx;
    private readonly Regex[] _offerPageContextRx;

    public sealed record OfferButtonDecision(
        string TargetButtonText,
        bool IsSkipAll,
        string OfferFingerprint,
        string OfferDisplayLabel,
        string Reason,
        bool IsBackNavigation = false
    );

    public RulesConfig Rules { get; }

    public InstallerClassifier(RulesConfig rules)
    {
        Rules = rules;
        _installerClasses = new HashSet<string>(rules.InstallerWindowClasses, StringComparer.OrdinalIgnoreCase);
        _embeddedUpdaterProcesses = new HashSet<string>(
            (rules.EmbeddedUpdaterProcesses ?? []).Select(NormalizeProcessName).Where(s => !string.IsNullOrWhiteSpace(s)),
            StringComparer.OrdinalIgnoreCase);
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
        _offerSkipAllBtnRx = CompileAll(rules.OfferSkipAllButtonPatterns ?? []);
        _offerDeclineBtnRx = CompileAll(rules.OfferDeclineButtonPatterns ?? []);
        _offerAcceptBtnRx = CompileAll(rules.OfferAcceptButtonPatterns ?? []);
        _offerBackBtnRx = CompileAll(rules.OfferBackButtonPatterns ?? []);
        _offerPageContextRx = CompileAll(rules.OfferPageContextPatterns ?? []);
    }

    private bool IsExcludedProcess(string proc, IReadOnlyCollection<string>? userExcludedProcesses)
    {
        if (string.IsNullOrWhiteSpace(proc))
            return true;

        if (_excludedProcesses.Contains(proc))
            return true;

        if (userExcludedProcesses is not null &&
            userExcludedProcesses.Any(p => string.Equals(NormalizeProcessName(p), proc, StringComparison.OrdinalIgnoreCase)))
            return true;

        return MatchAny(_excludedProcessRx, proc) is not null;
    }

    public WindowScanKind ClassifyWindow(WindowCandidate window, IReadOnlyCollection<string>? userExcludedProcesses = null)
    {
        if (IsInstallerWindow(window, userExcludedProcesses))
            return WindowScanKind.Installer;
        if (IsEmbeddedUpdaterWindow(window, userExcludedProcesses))
            return WindowScanKind.EmbeddedUpdater;
        return WindowScanKind.None;
    }

    public bool IsEmbeddedUpdaterWindow(WindowCandidate window, IReadOnlyCollection<string>? userExcludedProcesses = null)
    {
        var proc = NormalizeProcessName(window.ProcessName);
        if (IsExcludedProcess(proc, userExcludedProcesses))
            return false;

        return _embeddedUpdaterProcesses.Contains(proc);
    }

    public bool IsInstallerWindow(WindowCandidate window, IReadOnlyCollection<string>? userExcludedProcesses = null)
    {
        var proc = NormalizeProcessName(window.ProcessName);
        if (IsExcludedProcess(proc, userExcludedProcesses))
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

    /// <summary>
    /// High-confidence offer check for windowless HTML/WebView2 text labels that may back a
    /// CSS-hidden checkbox (<c>input[type=checkbox]{display:none}</c> + <c>&lt;label&gt;</c>).
    /// Rejects bare brand names (such as a movie title or corner logo badge) and long paragraphs.
    /// </summary>
    public bool IsHighConfidenceHiddenOfferLabel(WindowCandidate window, string? text, out ClassificationResult decision)
    {
        var normalized = NormalizeText(text);
        if (normalized.Length < 6 || normalized.Length > 260)
        {
            decision = NoAction("Text length outside checkbox label range");
            return false;
        }

        var probe = new ControlCandidate(
            "web:hidden-label",
            ControlKind.CheckBox,
            normalized,
            IsChecked: true,
            IsEnabled: true,
            IsVisible: true,
            Handle: 0,
            ClassName: string.Empty,
            SiblingTexts: [],
            HasCheckedSiblingMatchingExpress: false);

        decision = ClassifyControl(window, probe);
        if (decision.Action != ControlAction.Uncheck)
            return false;

        if (decision.Source == RuleMatchSource.OfferPhrase)
            return true;

        if (decision.Source == RuleMatchSource.SecondaryBrand)
        {
            try
            {
                return HiddenOfferActionHintRx.IsMatch(normalized);
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }

        return false;
    }

    public bool IsExpressRadioText(string text) =>
        MatchAny(_expressRadioRx, NormalizeText(text)) is not null;

    public bool IsOfferSkipAllButtonText(string? text) =>
        MatchAny(_offerSkipAllBtnRx, NormalizeText(text)) is not null;

    public bool IsOfferDeclineButtonText(string? text) =>
        MatchAny(_offerDeclineBtnRx, NormalizeText(text)) is not null;

    public bool IsOfferAcceptButtonText(string? text) =>
        MatchAny(_offerAcceptBtnRx, NormalizeText(text)) is not null;

    public bool IsOfferBackButtonText(string? text) =>
        MatchAny(_offerBackBtnRx, NormalizeText(text)) is not null;

    /// <summary>
    /// Detects standalone optional-offer interstitial screens (such as uTorrent/DotSetup,
    /// OpenCandy, IronSource, InstallCore: McAfee WebAdvisor, Avast, CCleaner) and selects
    /// "Skip All" (preferred) or "Decline" — or "Back" when skipping back past an already-declined
    /// offer page to return to the previous wizard window — while strictly protecting the main app's EULA.
    /// </summary>
    public OfferButtonDecision? ClassifyOfferPageButtons(
        WindowCandidate window,
        IReadOnlyList<string> buttonTexts,
        string? pageText,
        bool preferBackNavigation = false)
    {
        if (buttonTexts.Count < 2)
            return null;

        var normalizedButtons = buttonTexts
            .Select(NormalizeText)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (normalizedButtons.Count < 2)
            return null;

        // Require a paired Accept / Agree / Install button so we never touch unrelated dialogs.
        if (!normalizedButtons.Any(IsOfferAcceptButtonText))
            return null;

        var normPage = NormalizeText(pageText);
        var brandMatch = string.IsNullOrWhiteSpace(normPage) ? null : FindSecondaryBrand(window, normPage);
        var contextMatch = string.IsNullOrWhiteSpace(normPage) ? null : MatchAny(_offerPageContextRx, normPage);
        var backBtn = preferBackNavigation ? normalizedButtons.FirstOrDefault(IsOfferBackButtonText) : null;

        // Priority 1: Unambiguous offer-only button ("Skip All", "Decline Offer", "No, thanks").
        // A main app's EULA never has a "Skip All" / "Decline Offer" button alongside "Accept".
        var skipAllBtn = normalizedButtons.FirstOrDefault(IsOfferSkipAllButtonText);
        if (skipAllBtn is not null)
        {
            var fp = !string.IsNullOrWhiteSpace(brandMatch)
                ? $"brand:{brandMatch.ToLowerInvariant()}"
                : !string.IsNullOrWhiteSpace(contextMatch)
                    ? $"ctx:{ComputeShortTextHash(normPage)}"
                    : "skip-all";

            if (backBtn is not null)
            {
                var backLabel = !string.IsNullOrWhiteSpace(brandMatch) ? $"{backBtn} ({brandMatch})" : backBtn;
                var backReason = !string.IsNullOrWhiteSpace(brandMatch)
                    ? $"Skipped optional offer page ({brandMatch}) while navigating back via '{backBtn}'"
                    : $"Skipped optional offer page while navigating back via '{backBtn}'";
                return new OfferButtonDecision(backBtn, IsSkipAll: false, fp, backLabel, backReason, IsBackNavigation: true);
            }

            var label = !string.IsNullOrWhiteSpace(brandMatch)
                ? $"{skipAllBtn} ({brandMatch})"
                : skipAllBtn;
            var reason = !string.IsNullOrWhiteSpace(brandMatch)
                ? $"Auto-clicked '{skipAllBtn}' on optional offer page ({brandMatch})"
                : $"Auto-clicked unambiguous offer skip button '{skipAllBtn}'";
            return new OfferButtonDecision(skipAllBtn, IsSkipAll: true, fp, label, reason);
        }

        // Priority 2: Generic "Decline" / "Skip" button — STRICTLY requires positive proof in page text
        // (either a secondary third-party brand like McAfee/Avast/CCleaner OR explicit "OPTIONAL OFFER" /
        // "Additional Offers" / third-party installation wording) so we NEVER decline the main app's own EULA!
        var declineBtn = normalizedButtons.FirstOrDefault(IsOfferDeclineButtonText);
        if (declineBtn is null || string.IsNullOrWhiteSpace(normPage))
            return null;

        if (brandMatch is null && contextMatch is null)
            return null;

        // Extra EULA guard #1: if an explicit "installation of \"Product\"" sentence is present,
        // verify the quoted product name is NOT the installer's own title/process.
        var quotedProduct = Regex.Match(
            normPage,
            @"installation\s+of\s+[""'«]([^""'»]{2,60})[""'»]",
            RxOpts,
            RegexTimeout);
        if (quotedProduct.Success)
        {
            var prod = quotedProduct.Groups[1].Value.Trim();
            var windowCtx = $"{NormalizeText(window.Title)} {NormalizeProcessName(window.ProcessName)}";
            if (!string.IsNullOrWhiteSpace(prod) && ContainsWholeTerm(windowCtx, prod))
                return null;
        }

        // Extra EULA guard #2: when only a brand keyword matched WITHOUT explicit offer-page context
        // ("OPTIONAL OFFER", "Additional Offers", "When you click Accept, you agree to the installation of..."),
        // ensure we aren't looking at a long main-app legal EULA that incidentally mentions an open-source
        // component (e.g. "Chromium" in an Electron app's EULA / third-party licenses).
        if (contextMatch is null && brandMatch is not null)
        {
            var hasOfferPhrase = MatchAny(_offerPhraseRx, normPage) is not null;
            if (string.Equals(brandMatch, "chromium", StringComparison.OrdinalIgnoreCase) && !hasOfferPhrase)
                return null;

            if (LooksLikeMainAppLegalEula(normPage) && !hasOfferPhrase)
                return null;
        }

        var declineFp = !string.IsNullOrWhiteSpace(brandMatch)
            ? $"brand:{brandMatch.ToLowerInvariant()}"
            : $"ctx:{ComputeShortTextHash(normPage)}";

        if (backBtn is not null)
        {
            var backLabel = !string.IsNullOrWhiteSpace(brandMatch) ? $"{backBtn} ({brandMatch})" : backBtn;
            var backReason = !string.IsNullOrWhiteSpace(brandMatch)
                ? $"Skipped optional offer page ({brandMatch}) while navigating back via '{backBtn}'"
                : $"Skipped optional offer page ({contextMatch}) while navigating back via '{backBtn}'";
            return new OfferButtonDecision(backBtn, IsSkipAll: false, declineFp, backLabel, backReason, IsBackNavigation: true);
        }

        var declineLabel = !string.IsNullOrWhiteSpace(brandMatch)
            ? $"{declineBtn} ({brandMatch})"
            : declineBtn;
        var declineReason = !string.IsNullOrWhiteSpace(brandMatch)
            ? $"Auto-declined optional offer page ({brandMatch}) via '{declineBtn}'"
            : $"Auto-declined optional offer page ({contextMatch}) via '{declineBtn}'";
        return new OfferButtonDecision(declineBtn, IsSkipAll: false, declineFp, declineLabel, declineReason);
    }

    private static bool LooksLikeMainAppLegalEula(string normPage)
    {
        if (normPage.Length < 450)
            return false;

        return Regex.IsMatch(
            normPage,
            @"\b(grant\s+of\s+licen[cs]e|warranty\s+disclaimer|as\s+is\s+without\s+warranty|limitation\s+of\s+liability|indemnif(y|ication)|redistribution\s+and\s+use|third[\s-]party\s+(notices|licen[cs]es)|apache\s+licen[cs]e|mit\s+licen[cs]e|gnu\s+general\s+public)\b",
            RxOpts,
            RegexTimeout);
    }

    private static string ComputeShortTextHash(string text)
    {
        unchecked
        {
            uint h = 2166136261;
            var len = Math.Min(text.Length, 512);
            for (var i = 0; i < len; i++)
                h = (h ^ char.ToLowerInvariant(text[i])) * 16777619;
            return h.ToString("X8");
        }
    }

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
