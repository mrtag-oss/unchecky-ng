# UncheckyNg

Clean-room, injection-free Windows installer offer guard written in **C# / .NET 10** (Windows Forms + Windows UI Automation, **0 third-party NuGet dependencies**, **0 telemetry**).

---

## Возможности / Features

- **Без DLL-инъекций и глобальных хуков (Injection-free)**:
  - Работает исключительно через штатные **Win32-сообщения с таймаутом** (`SendMessageTimeoutW`), официальный **Windows UI Automation API**, разрешение соседних подписей `Static`/`SysLink` (Zona, NSIS) и визуальный инспектор кастомных owner-drawn чекбоксов (включая Delphi **`TACLCheckBox`** в установщике **AIMP**, `TAxCheckBox`, `TRzCheckBox`).
- **Умное переключение и предупреждения**:
  - Автоматически снимает галочки навязанных предложений (панели инструментов, рекламные антивирусы, браузеры, стартовые страницы, телеметрия — EN/RU) и переключает `Express / Typical / Быстрая` → `Custom / Выборочная`.
  - **Защита от ложных срабатываний**: не трогает лицензионные соглашения (`EULA`, `Terms of Use`), ярлыки, `PATH`, отрицательные формулировки («Не устанавливать…», `No, thanks`) и собственный бренд установщика.
  - **Предупреждение при изменении выбора**: если ранее снятую галочку снова отметили или переключили `Custom` обратно на `Typical / Express`, показывает неблокирующее предупреждение поверх окон с кнопкой возврата в один клик (без бесконечной «борьбы» с пользователем).
- **Вкладка «Блокировки» / App Blocks (нефиксированные имена `.exe` и `.msi`)**:
  - Блокировка нежелательных установщиков и приложений средствами самого UncheckyNg (встроенные правила: **Yandex**, **MAX**, **360 Total Security / 360 Secure Browser** + добавление любых `.exe`/`.msi`).
  - Поддержка **масок (`*`, `?`)** в именах процессов и **распознавания переименованных `.exe`** по PE-метаданным (`OriginalFilename`, `ProductName`, `CompanyName`) и цифровой подписи Authenticode (`crypt32.dll`, без сетевых запросов).
  - Встроенный очиститель устаревших системных блокировок Windows (`DisallowRun`, `AppLocker\PublisherRules`, `Cert:\Disallowed`, `Zone.Identifier`).
- **Надёжный автозапуск и учёт UAC / UIPI**:
  - При включении автозапуска с правами администратора регистрируется задача Планировщика Windows через UTF-16 XML (`HighestAvailable`, работает и от батареи, без ограничения в 72 часа, задержка старта проводника + `ChangeWindowMessageFilterEx` для `TaskbarCreated`).
- **Опциональная блокировка `hosts`**:
  - Блок `# unchecky_ng_begin` ... `# unchecky_ng_end` (37 рекламных/бандл-CDN доменов) с автоматической резервной копией `hosts.unchecky_ng.bak` и безопасной записью на месте.
- **Полная локализация RU / EN** с мгновенным переключением на лету (основное приложение, предупреждения, установщик и деинсталлятор).
- **Единый установщик / деинсталлятор** (`UncheckyNg_Setup.exe`) с тихим режимом (`/S`) и обновлением поверх существующей установки.

---

## Структура проекта / Project Layout

- `src/UncheckyNg.Core` — движок сканирования (`WindowScanner`, `InstallerClassifier`, `CustomCheckBoxInspector`), блокировщик процессов (`ProcessBlocker`, `BinaryMetadataInspector`, `SystemBlockCleaner`), менеджеры `hosts`, правил и автозапуска (`HostsManager`, `RulesStore`, `StartupManager`).
- `src/UncheckyNg.App` — GUI в системном трее (`MainForm`, `OfferWarningForm`, `Localization`) и CLI-режимы.
- `src/UncheckyNg.Setup` — единый установщик и деинсталлятор (`SetupEngine`, `SetupForm`, `UninstallForm`).
- `src/UncheckyNg.Tests` — автоматические unit- и живые e2e-тесты (Win32, UIA, Delphi `TACLCheckBox`, переименованный `.exe`, локализация, XML Планировщика).
- `build-installer.ps1` — скрипт сборки однофайлового установщика `release\UncheckyNg_Setup.exe`.
- `rules.default.json` — эталонная копия встроенных правил.

---

## Сборка, тесты и запуск / Build & Usage

Требуется [.NET 10 SDK (Windows)](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
# Сборка решения
dotnet build UncheckyNg.slnx -c Release

# Запуск всех тестов (24 теста: unit + live Win32 / UIA / TACLCheckBox / renamed .exe / locale)
dotnet run --project src\UncheckyNg.Tests -c Release

# Сборка однофайлового установщика (release\UncheckyNg_Setup.exe)
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1

# Тихая установка / удаление
.\release\UncheckyNg_Setup.exe /S
.\release\UncheckyNg_Setup.exe /S /D="C:\Program Files\UncheckyNg" --apply-hosts
"C:\Program Files\UncheckyNg\Uninstall.exe" --uninstall /S

# Запуск GUI из исходников
dotnet run --project src\UncheckyNg.App -c Release

# CLI-режимы
UncheckyNg.exe --help
UncheckyNg.exe --scan-once --dry-run
UncheckyNg.exe --watch
UncheckyNg.exe --hosts-status
UncheckyNg.exe --blocks-status
UncheckyNg.exe --remove-system-blocks
UncheckyNg.exe --export-rules
```
