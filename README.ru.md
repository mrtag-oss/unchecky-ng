# UncheckyNG

[English](README.md) | **Русский**

Clean-room защита установщиков Windows без DLL-инъекций на **C# / .NET 10** (Windows Forms + Windows UI Automation, **0 сторонних NuGet-пакетов**, **0 телеметрии**).

---

## Возможности

- **Без DLL-инъекций и глобальных хуков**:
  - Работает исключительно через штатные **Win32-сообщения с таймаутом** (`SendMessageTimeoutW`), out-of-context события окон (**`SetWinEventHook` / `WINEVENT_OUTOFCONTEXT`** для мгновенной реакции ~30–80 мс), официальный **Windows UI Automation API**, разрешение соседних подписей `Static`/`SysLink` и UIA-соседей (Zona, NSIS, WebView2), а также визуальный инспектор кастомных owner-drawn чекбоксов (Delphi **`TACLCheckBox`** в установщике **AIMP**, `TAxCheckBox`, `TRzCheckBox`) и скрытых через CSS чекбоксов WebView2 (`input[type=checkbox]{display:none}` + `<label>`, включая встроенное окно обновления **Zona — «Зона рекомендует»**).
- **Умное переключение, автоотклонение отдельных офферов и предупреждения**:
  - Автоматически снимает галочки навязанных предложений (панели инструментов, рекламные антивирусы, браузеры, стартовые страницы, телеметрия — EN/RU и ещё 30 языков) и переключает `Express / Typical / Быстрая` → `Custom / Выборочная`.
  - Автоматически нажимает **`Skip All`** (в приоритете) или **`Decline`** на отдельных рекламных экранах установщиков без чекбоксов (uTorrent/DotSetup, OpenCandy, IronSource, InstallCore — предложения McAfee WebAdvisor, Avast, CCleaner и т.д.), считывая как обычные Win32-элементы, так и встроенные `WebBrowser` (`Internet Explorer_Server`) / `WebView2` страницы через UIA `TextPattern`, а также автоматически пропускает такие экраны при возврате **«Назад» (`Back`)** на предыдущее окно мастера (нажимая `Back`, если кнопка есть на экране, или повторно пропуская оффер при повторном прохождении).
  - **Защита от ложных срабатываний**: строго защищает лицензионные соглашения самой программы (`EULA`, `Terms of Use`), ярлыки, `PATH`, отрицательные формулировки («Не устанавливать…», `No, thanks`) и собственный бренд установщика.
  - **Предупреждение при изменении выбора**: если ранее снятую галочку снова отметили или переключили `Custom` обратно на `Typical / Express`, UncheckyNG показывает одно системное уведомление Windows (клик по уведомлению сразу возвращает безопасный выбор, а закрытие `×` оставляет решение пользователя — без бесконечной «борьбы» и перекрывающихся окон).
- **Вкладка «Блокировки» и автоудаление ПО (нефиксированные имена `.exe` и `.msi`)**:
  - Блокировка нежелательных установщиков и приложений средствами самого UncheckyNG (встроенные правила: **Yandex**, **MAX**, **360 Total Security / 360 Secure Browser** + добавление любых `.exe`/`.msi`).
  - Поддержка **масок (`*`, `?`)** в именах процессов и **распознавания переименованных `.exe`** по PE-метаданным (`OriginalFilename`, `ProductName`, `CompanyName`) и цифровой подписи Authenticode (`crypt32.dll`, без сетевых запросов).
  - **Автоматическое полное удаление** (включено по умолчанию, переключается в «Настройках» и на вкладке «Блокировки» + кнопка **«Найти и удалить сейчас»**): запускает штатный деинсталлятор Windows в тихом режиме, безвозвратно удаляет папки установки (занятые системой файлы планирует через `MoveFileEx` при перезагрузке), очищает записи автозапуска `Run` и ярлыки, а также удаляет заблокированные установщики `.exe`/`.msi` с жёсткой защитой системных и корневых каталогов Windows.
  - Встроенный очиститель устаревших системных блокировок Windows (`DisallowRun`, `AppLocker\PublisherRules`, `Cert:\Disallowed`, `Zone.Identifier`).
- **Переключатель UAC (администратор по умолчанию), быстрое открытие и надёжный автозапуск**:
  - По умолчанию при новом запуске программа сразу запрашивает права администратора (UAC), но это можно в любой момент включить/отключить в **«Настройках» → «Запрашивать права администратора (UAC) по умолчанию»**. Постановка защиты на **паузу** и **возобновление** защиты требуют реального подтверждения **Windows UAC** (в том числе когда программа уже работает с правами администратора — через штатный Windows Desktop Shell COM, чтобы защиту нельзя было случайно или незаметно отключить).
  - Если UncheckyNG уже работает в трее, одиночный левый клик по значку в трее или запуск через ярлык на рабочем столе / в «Пуске» сразу открывает окно поверх остальных окон **без повторного UAC**.
  - Автозапуск при входе в систему в режиме администратора регистрируется через задачу Планировщика Windows с UTF-16 XML (`HighestAvailable`, работает и от батареи, без ограничения в 72 часа, задержка старта проводника + `ChangeWindowMessageFilterEx` для `TaskbarCreated`), поэтому после перезагрузки Windows программа стартует **без окна UAC** (а при выключенном UAC использует обычный `HKCU\Run`).
- **Опциональная блокировка `hosts`**:
  - Блок `# unchecky_ng_begin` ... `# unchecky_ng_end` (37 рекламных/бандл-CDN доменов) с автоматической резервной копией `hosts.unchecky_ng.bak` и безопасной записью на месте.
- **Полная локализация на все 32 языка из оригинального Unchecky**:
  - Встроенные переводы на все **32** языка оригинала (`Русский`, `English`, `Українська`, `Deutsch`, `Français`, `Español`, `Italiano`, `Português (Brasil/Portugal)`, `Polski`, `Nederlands`, `Čeština`, `Dansk`, `Svenska`, `Norsk bokmål`, `Suomi`, `Magyar`, `Română`, `Hrvatski`, `Català`, `Български`, `Eesti`, `Lietuvių`, `Ελληνικά`, `Türkçe`, `עברית` с поддержкой RTL, `Bahasa Indonesia`, `Tiếng Việt`, `日本語`, `한국어`, `简体中文`, `繁體中文`) с автоопределением языка Windows, мгновенным переключением на лету и мультиязычными правилами установщиков.
- **Автопроверка обновлений с автоскачиванием и проверкой SHA-256**:
  - При запуске (отключается в «Настройках») или по кнопке «Проверить обновления» (в «Настройках» и меню трея) проверяет последний релиз на GitHub Releases (`mrtag-oss/unchecky-ng/releases/latest`), уведомляет в трее при выходе новой версии, скачивает `UncheckyNG_Setup.msi` (или legacy `.exe`) и обязательно сверяет его **SHA-256** с файлом `SHA256SUMS.txt` из того же релиза перед запуском установщика (при несовпадении файл сразу удаляется).
- **Автономный нативный Windows Installer MSI (WiX Toolset v5)**:
  - `UncheckyNG_Setup.msi` собран как чистый автономный 64-битный пакет Windows Installer `.msi` на **WiX Toolset v5** со встроенным официальным **.NET 10 Desktop Runtime** (работает на любой чистой Windows 10/11 без предварительной установки `.NET` и без интернета, без встроенных C++ DLL, без неподписанных `.exe`-обёрток с `overlay`, **`0/62` на VirusTotal**, поддерживает мастер выбора компонентов, обновление поверх установленной версии, тихий режим `/qn` и штатное удаление Windows).

---

## Скачать

Готовый установщик **`UncheckyNG_Setup.msi`** доступен в разделе [GitHub Releases](https://github.com/mrtag-oss/unchecky-ng/releases).

Требуется Windows 10/11 (x64) — **отдельно устанавливать `.NET` не нужно** (`.NET 10 Desktop Runtime` уже включён в `.msi`).

---

## Структура проекта

- `src/UncheckyNG.Core` — движок сканирования (`WindowScanner`, `InstallerClassifier`, `CustomCheckBoxInspector`, `WinEventTrigger`), блокировщик и автоудаление ПО (`ProcessBlocker`, `BlockedAppRemover`, `BinaryMetadataInspector`, `SystemBlockCleaner`), модуль обновлений (`UpdateChecker`), менеджеры `hosts`, правил и автозапуска (`HostsManager`, `RulesStore`, `StartupManager`).
- `src/UncheckyNG.App` — GUI в системном трее (`MainForm`, `UpdateDialog`, `OfferWarningForm`, `Localization`, 32 встроенных языковых файла `Locales/*.json`) и CLI-режимы.
- `installer/UncheckyNG.wxs` — скрипт чистого нативного Windows Installer `.msi` (**WiX Toolset v5**: установка/обновление x64, выбор компонентов для ярлыка/автозапуска/`hosts`/очистки старых системных блокировок, штатное удаление, без C++ Custom Action DLL).
- `.github/workflows/release.yml` — GitHub Actions пайплайн сборки, тестов, подписи через SignPath Foundation и публикации релизов по тегам `v*`.
- `src/UncheckyNG.Setup` — библиотека установки и тестовый модуль (`SetupEngine`).
- `src/UncheckyNG.Tests` — автоматические unit- и живые e2e-тесты (Win32, UIA, Delphi `TACLCheckBox`, переименованный `.exe`, локализация, XML Планировщика).
- `build-installer.ps1` — скрипт сборки нативного установщика `release\UncheckyNG_Setup.msi`.
- `rules.default.json` — эталонная копия встроенных правил.

---

## Сборка, тесты и запуск

Требуется [.NET 10 SDK (Windows)](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
# Сборка решения
dotnet build UncheckyNG.slnx -c Release

# Запуск всех тестов (38 тестов: unit + live Win32 / UIA / TACLCheckBox / встроенный апдейтер Zona и скрытые WebView2-чекбоксы / подтверждение UAC для паузы и возобновления / автопропуск офферов вперёд и назад / WinEventTrigger / UAC-переключатель / UpdateChecker SHA-256 / BlockedAppRemover и защита junction / ротация ActivityLog / открытие из трея и ярлыка / renamed .exe / 32 языка)
dotnet run --project src\UncheckyNG.Tests -c Release

# Сборка автономного Windows Installer MSI (требуется WiX Toolset v5: dotnet tool install --global wix --version 5.0.2 ; wix extension add -g WixToolset.UI.wixext/5.0.2)
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1
# (Опционально: флаг -FrameworkDependent собирает компактный ~656 КБ MSI для ПК, где уже установлен .NET 10 Desktop Runtime x64)

# Тихая установка / удаление (Windows Installer MSI)
msiexec /i .\release\UncheckyNG_Setup.msi /qn /norestart
msiexec /x .\release\UncheckyNG_Setup.msi /qn /norestart

# Запуск GUI из исходников
dotnet run --project src\UncheckyNG.App -c Release

# CLI-режимы
UncheckyNG.exe --help
UncheckyNG.exe --scan-once --dry-run
UncheckyNG.exe --watch
UncheckyNG.exe --hosts-status
UncheckyNG.exe --blocks-status
UncheckyNG.exe --remove-system-blocks
UncheckyNG.exe --export-rules
```

---

## Цифровая подпись и безопасность

Текущие официальные релизы распространяются **без цифровой подписи Authenticode** и сопровождаются контрольными суммами `SHA256SUMS.txt`, собранными из открытых исходников через [`.github/workflows/release.yml`](.github/workflows/release.yml).

Подробная политика сборки, конфиденциальности (0 телеметрии) и планируемой подписи кода — в [CODE_SIGNING.md](CODE_SIGNING.md), политика безопасности — в [SECURITY.md](SECURITY.md).

## Лицензия

Проект распространяется под лицензией [MIT License](LICENSE).
