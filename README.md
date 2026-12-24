# UncheckyNg

**English** | [Русский](README.ru.md)

A clean-room, injection-free Windows installer offer guard built with **C# / .NET 10** (Windows Forms + Windows UI Automation, **0 third-party NuGet dependencies**, **0 telemetry**).

---

## Features

- **Zero DLL Injection & Zero Global Hooks**:
  - Uses standard timeout-guarded **Win32 window messages** (`SendMessageTimeoutW`), the official **Windows UI Automation API**, adjacent `Static`/`SysLink` label resolution (Zona, NSIS), and visual pixel inspection for custom owner-drawn checkboxes (including Delphi **`TACLCheckBox`** in the **AIMP** installer, `TAxCheckBox`, `TRzCheckBox`).
- **Smart Offer Removal & Re-check Warnings**:
  - Automatically unchecks bundled adware/PUP checkboxes (toolbars, bundled antiviruses, browsers, homepage/search changes, telemetry — EN/RU) and switches `Express / Typical` radio options to `Custom`.
  - **False-positive protection**: protects license agreements (`EULA`, `Terms of Use`), desktop/Start Menu shortcuts, `PATH` options, opt-out phrasing (`No, thanks`, `Do not install...`), and self-brand checkboxes.
  - **Re-check & Express/Typical revert warnings**: if a previously unchecked offer checkbox is checked again, or `Custom` setup is switched back to `Typical / Express`, UncheckyNg shows a non-blocking topmost warning popup with a one-click restore button (`Uncheck it again` / `Switch back to Custom`) instead of fighting the user in a loop.
- **App Blocks (Wildcards + Renamed `.exe` Detection)**:
  - Blocks unwanted installers and applications directly inside UncheckyNg (built-in rules for **Yandex**, **MAX**, and **360 Total Security / 360 Secure Browser**, plus custom `.exe` / `.msi` rules).
  - Supports `*` / `?` process-name wildcards and filename-independent **PE `VersionInfo` metadata + Authenticode publisher signature** detection (`crypt32.dll`, offline with zero network calls) so renamed `.exe` files are still caught.
  - Includes a built-in cleaner for legacy Windows system locks (`DisallowRun`, `AppLocker\PublisherRules`, `Cert:\Disallowed`, `Zone.Identifier`).
- **Reliable Elevated Autostart & UAC / UIPI Handling**:
  - Registers a UTF-16 Task Scheduler XML logon task (`HighestAvailable`, runs on AC and battery power, no 72-hour execution timeout, Explorer startup delay + `ChangeWindowMessageFilterEx` for `TaskbarCreated` tray reliability).
- **Optional `hosts` Adware CDN Blocking**:
  - Manages a bounded `# unchecky_ng_begin` ... `# unchecky_ng_end` section (37 known bundle/adware CDN domains) with automatic `hosts.unchecky_ng.bak` backup and safe in-place writes.
- **Full RU / EN Localization**:
  - Instant live language switching across the main app, warning popups, activity log, installer, and uninstaller.
- **Single-File Installer & Uninstaller with Automatic `.NET 10 Runtime` Bootstrapper**:
  - `UncheckyNg_Setup.exe` works even on clean Windows 10/11 machines without `.NET 10` installed — it automatically checks for **Microsoft .NET 10 Desktop Runtime (x64)**, downloads it from Microsoft's official endpoint, verifies its Authenticode signature (`Microsoft Corporation`), installs it silently, and launches setup. Supports GUI install/upgrade, silent mode (`/S`), and clean uninstall (`Uninstall.exe`).

---

## Download

Grab the latest **`UncheckyNg_Setup.exe`** from [GitHub Releases](https://github.com/mrtag-oss/unchecky-ng/releases).

Requires Windows 10/11 (x64). If [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) is missing, the installer automatically downloads, verifies, and installs it from Microsoft.

---

## Project Layout

- `src/UncheckyNg.Core` — scanning engine (`WindowScanner`, `InstallerClassifier`, `CustomCheckBoxInspector`), process blocker (`ProcessBlocker`, `BinaryMetadataInspector`, `SystemBlockCleaner`), `hosts`, rules, and Task Scheduler autostart managers (`HostsManager`, `RulesStore`, `StartupManager`).
- `src/UncheckyNg.App` — system-tray GUI (`MainForm`, `OfferWarningForm`, `Localization`) and CLI commands.
- `src/UncheckyNg.Setup` — single-file installer and uninstaller (`SetupEngine`, `SetupForm`, `UninstallForm`).
- `src/UncheckyNg.Bootstrapper` — zero-.NET-10-dependency bootstrapper (`.NET Framework 4.8` built into Windows) that checks, downloads, verifies Microsoft's signature, and installs `.NET 10 Desktop Runtime (x64)` when missing.
- `src/UncheckyNg.Tests` — automated unit and live end-to-end tests (Win32, UIA, Delphi `TACLCheckBox`, renamed `.exe`, localization, Task Scheduler XML).
- `build-installer.ps1` — builds `release\UncheckyNg_Setup.exe`.
- `rules.default.json` — reference copy of the built-in rules.

---

## Build, Test & CLI Usage

Requires [.NET 10 SDK (Windows)](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
# Build the solution
dotnet build UncheckyNg.slnx -c Release

# Run the full test suite (24 tests: unit + live Win32 / UIA / TACLCheckBox / renamed .exe / locale)
dotnet run --project src\UncheckyNg.Tests -c Release

# Build the single-file installer (release\UncheckyNg_Setup.exe)
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1

# Silent install / uninstall
.\release\UncheckyNg_Setup.exe /S
.\release\UncheckyNg_Setup.exe /S /D="C:\Program Files\UncheckyNg" --apply-hosts
"C:\Program Files\UncheckyNg\Uninstall.exe" --uninstall /S

# Launch GUI from source
dotnet run --project src\UncheckyNg.App -c Release

# CLI modes
UncheckyNg.exe --help
UncheckyNg.exe --scan-once --dry-run
UncheckyNg.exe --watch
UncheckyNg.exe --hosts-status
UncheckyNg.exe --blocks-status
UncheckyNg.exe --remove-system-blocks
UncheckyNg.exe --export-rules
```
