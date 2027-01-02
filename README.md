# UncheckyNG

**English** | [Русский](README.ru.md)

A clean-room, injection-free Windows installer offer guard built with **C# / .NET 10** (Windows Forms + Windows UI Automation, **0 third-party NuGet dependencies**, **0 telemetry**).

---

## Features

- **Zero DLL Injection & Zero Global Hooks**:
  - Uses standard timeout-guarded **Win32 window messages** (`SendMessageTimeoutW`), **out-of-context WinEvents** (`SetWinEventHook` / `WINEVENT_OUTOFCONTEXT` for ~30–80 ms event-driven reaction), the official **Windows UI Automation API**, adjacent `Static`/`SysLink` and UIA sibling label resolution (Zona, NSIS, WebView2), and visual pixel inspection for custom owner-drawn checkboxes (Delphi **`TACLCheckBox`** in **AIMP**, `TAxCheckBox`, `TRzCheckBox`) as well as CSS-hidden HTML/WebView2 checkboxes (`input[type=checkbox]{display:none}` + `<label>` in in-app updaters such as **Zona**'s `"Зона рекомендует"` dialog).
- **Smart Offer Removal, Standalone Offer Auto-Decline & Re-check Warnings**:
  - Automatically unchecks bundled adware/PUP checkboxes (toolbars, bundled antiviruses, browsers, homepage/search changes, telemetry — EN/RU/multilingual) and switches `Express / Typical` radio options to `Custom`.
  - Automatically clicks **`Skip All`** (preferred) or **`Decline`** on standalone optional-offer interstitial pages (such as uTorrent/DotSetup, OpenCandy, IronSource, and InstallCore screens offering McAfee WebAdvisor, Avast, CCleaner, etc.), reading both Win32 controls and embedded `WebBrowser` (`Internet Explorer_Server`) / `WebView2` documents via UIA `TextPattern`, and also skips past those offer screens when navigating **Back** to a previous wizard window (clicking `Back` when present, or re-skipping if revisited).
  - **False-positive protection**: strictly protects main-app license agreements (`EULA`, `Terms of Use`), desktop/Start Menu shortcuts, `PATH` options, opt-out phrasing (`No, thanks`, `Do not install...`), and self-brand checkboxes or EULAs.
  - **Re-check & Express/Typical revert warnings**: if a previously unchecked offer checkbox is checked again, or `Custom` setup is switched back to `Typical / Express`, UncheckyNG shows a single native Windows notification (click it to uncheck the offer / switch back to Custom, or dismiss it to keep your choice) instead of fighting the user in a loop.
- **App Blocks & Automatic Removal (Wildcards + Renamed `.exe` Detection)**:
  - Blocks unwanted installers and applications directly inside UncheckyNG (built-in rules for **Yandex**, **MAX**, and **360 Total Security / 360 Secure Browser**, plus custom `.exe` / `.msi` rules).
  - Supports `*` / `?` process-name wildcards and filename-independent **PE `VersionInfo` metadata + Authenticode publisher signature** detection (`crypt32.dll`, offline with zero network calls) so renamed `.exe` files are still caught.
  - **Automatic permanent removal** (enabled by default, toggleable in Settings & App Blocks + on-demand **Find and remove now** button): runs official Windows uninstallers silently, removes leftover installation folders (scheduling OS-locked files via `MoveFileEx` on reboot), cleans matching autostart `Run` keys and Desktop/Start Menu shortcuts, and deletes blocked `.exe` / `.msi` installers — hardened with strict protected-system-directory guards.
  - Includes a built-in cleaner for legacy Windows system locks (`DisallowRun`, `AppLocker\PublisherRules`, `Cert:\Disallowed`, `Zone.Identifier`).
- **Configurable UAC Elevation (Admin by Default), Instant Tray/Shortcut Open & Reliable Autostart**:
  - Requests Administrator privileges via Windows UAC **by default** when launched fresh (can be toggled on/off anytime in **Settings → Request Administrator privileges (UAC) by default**), and requires **real Windows UAC confirmation** both when **pausing** and when **resuming** protection (delegating through standard Windows Desktop Shell COM when already running as Administrator, so protection cannot be silently or accidentally disabled).
  - Single left-click on the system tray icon or re-launching the Desktop/Start Menu shortcut immediately brings the existing window to the foreground with **zero UAC prompt**.
  - Logon autostart registers a UTF-16 Task Scheduler XML task (`HighestAvailable`, runs on AC and battery power, no 72-hour execution timeout, Explorer startup delay + `ChangeWindowMessageFilterEx` for `TaskbarCreated` tray reliability) when Admin mode is enabled (or standard `HKCU\Run` when disabled), keeping startup after reboot completely UAC-free.
- **Optional `hosts` Adware CDN Blocking**:
  - Manages a bounded `# unchecky_ng_begin` ... `# unchecky_ng_end` section (37 known bundle/adware CDN domains) with automatic `hosts.unchecky_ng.bak` backup and safe in-place writes.
- **Full 32-Language Localization (All Original Unchecky Languages)**:
  - Embedded native translations for all **32** languages from the original Unchecky (`English`, `Russian`, `Ukrainian`, `German`, `French`, `Spanish`, `Italian`, `Portuguese (Brazil/Portugal)`, `Polish`, `Dutch`, `Czech`, `Danish`, `Swedish`, `Norwegian`, `Finnish`, `Hungarian`, `Romanian`, `Croatian`, `Catalan`, `Bulgarian`, `Estonian`, `Lithuanian`, `Greek`, `Turkish`, `Hebrew` with RTL layout, `Indonesian`, `Vietnamese`, `Japanese`, `Korean`, `Chinese Simplified & Traditional`) with automatic Windows locale detection, instant live switching, multilingual installer rules, and 23 localized Inno Setup installer languages.
- **Automatic Update Check with SHA-256 Verification**:
  - Checks official GitHub Releases (`mrtag-oss/unchecky-ng/releases/latest`) on startup (toggleable in Settings) or on demand from Settings / system tray, notifies via Windows tray notification when a newer version is out, downloads `UncheckyNG_Setup.exe`, and strictly verifies its **SHA-256** checksum against `SHA256SUMS.txt` from the same release before launching the installer (any mismatched download is immediately deleted).
- **Standard Native Installer & Uninstaller (Inno Setup 6) with Automatic `.NET 10 Runtime` Download**:
  - `UncheckyNG_Setup.exe` is built as a standard native Win32 **Inno Setup 6** installer (works on clean Windows 10/11 machines without `.NET 10` pre-installed, automatically checks for **Microsoft .NET 10 Desktop Runtime (x64)** and downloads/installs it from Microsoft's official endpoint, supports GUI install/upgrade, `/VERYSILENT` mode, and clean Windows uninstall).

---

## Download

Grab the latest **`UncheckyNG_Setup.exe`** from [GitHub Releases](https://github.com/mrtag-oss/unchecky-ng/releases).

Requires Windows 10/11 (x64). If [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) is missing, the installer automatically downloads, verifies, and installs it from Microsoft.

---

## Project Layout

- `src/UncheckyNG.Core` — scanning engine (`WindowScanner`, `InstallerClassifier`, `CustomCheckBoxInspector`, `WinEventTrigger`), process blocker & remover (`ProcessBlocker`, `BlockedAppRemover`, `BinaryMetadataInspector`, `SystemBlockCleaner`), updater (`UpdateChecker`), `hosts`, rules, and Task Scheduler autostart managers (`HostsManager`, `RulesStore`, `StartupManager`).
- `src/UncheckyNG.App` — system-tray GUI (`MainForm`, `UpdateDialog`, `OfferWarningForm`, `Localization`, 32 embedded `Locales/*.json` packs) and CLI commands.
- `installer/UncheckyNG.iss` — native Win32 **Inno Setup 6** installer script (23-language wizard + auto-detection for all 32 app languages, automatic `.NET 10 Desktop Runtime` x64 check & download, clean uninstall).
- `.github/workflows/release.yml` — GitHub Actions CI/release workflow (builds, runs tests, submits binaries and Inno Setup 6 installer to SignPath Foundation, and publishes GitHub Releases on `v*` tags).
- `src/UncheckyNG.Setup` — optional standalone C# setup library & test harness (`SetupEngine`).
- `src/UncheckyNG.Tests` — automated unit and live end-to-end tests (Win32, UIA, Delphi `TACLCheckBox`, renamed `.exe`, localization, Task Scheduler XML).
- `build-installer.ps1` — builds `release\UncheckyNG_Setup.exe`.
- `rules.default.json` — reference copy of the built-in rules.

---

## Build, Test & CLI Usage

Requires [.NET 10 SDK (Windows)](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
# Build the solution
dotnet build UncheckyNG.slnx -c Release

# Run the full test suite (38 tests: unit + live Win32 / UIA / TACLCheckBox / Zona in-app WebView2 hidden checkboxes / UAC pause & resume confirmation / optional-offer forward & back auto-skip / WinEventTrigger / UAC toggle / UpdateChecker SHA-256 / BlockedAppRemover & junction guard / ActivityLog rotation / tray & shortcut activation / renamed .exe / 32-language locale)
dotnet run --project src\UncheckyNG.Tests -c Release

# Build the native Inno Setup 6 installer (requires Inno Setup 6: winget install JRSoftware.InnoSetup)
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1

# Silent install / uninstall (Inno Setup)
.\release\UncheckyNG_Setup.exe /VERYSILENT /NORESTART
.\release\UncheckyNG_Setup.exe /VERYSILENT /DIR="C:\Program Files\UncheckyNG" /TASKS="desktopicon,autostart,hostsblock"
"C:\Program Files\UncheckyNG\unins000.exe" /VERYSILENT /NORESTART

# Launch GUI from source
dotnet run --project src\UncheckyNG.App -c Release

# CLI modes
UncheckyNG.exe --help
UncheckyNG.exe --scan-once --dry-run
UncheckyNG.exe --watch
UncheckyNG.exe --hosts-status
UncheckyNG.exe --blocks-status
UncheckyNG.exe --remove-system-blocks
UncheckyNG.exe --export-rules
```

---

## Code Signing & Security

Official releases are currently **unsigned** (no Authenticode certificate yet) and include `SHA256SUMS.txt` checksums built transparently from public source via [`.github/workflows/release.yml`](.github/workflows/release.yml).

See [CODE_SIGNING.md](CODE_SIGNING.md) for the build provenance policy, privacy policy (zero telemetry), and planned Authenticode signing process, and [SECURITY.md](SECURITY.md) for vulnerability reporting.

## License

Released under the [MIT License](LICENSE).
