using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using UncheckyNG.App;
using UncheckyNG.Core;
using UncheckyNG.Setup;

namespace UncheckyNG.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    [STAThread]
    private static int Main()
    {
        var rules = DefaultRules.Create();
        var classifier = new InstallerClassifier(rules);

        Console.WriteLine("=== UncheckyNG.Tests ===");

        Test("Installer window matching", () =>
        {
            AssertTrue(classifier.IsInstallerWindow(new(1, 100, "foo", "TWizardForm", "MyApp")), "Inno TWizardForm");
            AssertTrue(classifier.IsInstallerWindow(new(2, 101, "msiexec", "MsiDialogCloseClass", "Tool")), "MSI dialog");
            AssertTrue(classifier.IsInstallerWindow(new(3, 102, "app_setup", "#32770", "Welcome")), "#32770 with setup process");
            AssertTrue(classifier.IsInstallerWindow(new(4, 103, "foo", "#32770", "MyApp Setup")), "#32770 with Setup title");
            AssertTrue(classifier.IsInstallerWindow(new(5, 104, "foo", "#32770", "Установка MyApp")), "#32770 with RU title");
            AssertFalse(classifier.IsInstallerWindow(new(6, 105, "notepad", "#32770", "Save As")), "Notepad Save As dialog");
            AssertFalse(classifier.IsInstallerWindow(new(7, 106, "chrome", "Chrome_WidgetWin_1", "Download Setup - Google Chrome")), "Browser excluded");
            AssertFalse(classifier.IsInstallerWindow(new(8, 107, "uninstall", "TWizardForm", "Uninstall MyApp")), "Uninstaller excluded");
            AssertFalse(classifier.IsInstallerWindow(new(10, 109, "UncheckyNG_Setup", "WindowsForms10.Window.8.app.0", "Установка UncheckyNG 1.0.0")), "Own setup excluded");
            AssertFalse(classifier.IsInstallerWindow(new(9, 108, "my_setup", "TWizardForm", "MyApp Setup"), ["my_setup.exe"]), "User exclusion honored");
        });

        Test("SetupEngine isolated install and uninstall round-trip", () =>
        {
            var tmpRoot = Path.Combine(Path.GetTempPath(), $"UncheckyNGSetupTest_{Guid.NewGuid():N}");
            var payloadSrc = Path.Combine(tmpRoot, "src");
            var payloadZip = Path.Combine(tmpRoot, "payload.zip");
            var installDir = Path.Combine(tmpRoot, "installed");
            Directory.CreateDirectory(payloadSrc);
            try
            {
                File.WriteAllBytes(Path.Combine(payloadSrc, "UncheckyNG.exe"), [0x4D, 0x5A, 0x90, 0x00]);
                File.WriteAllText(Path.Combine(payloadSrc, "rules.default.json"), "{}");
                File.WriteAllText(Path.Combine(payloadSrc, "README.md"), "# UncheckyNG");
                ZipFile.CreateFromDirectory(payloadSrc, payloadZip);

                var res = SetupEngine.Install(new InstallOptions
                {
                    InstallDir = installDir,
                    ExternalPayloadZip = payloadZip,
                    CreateStartMenuShortcut = false,
                    CreateDesktopShortcut = false,
                    EnableAutostart = false,
                    ApplyHostsBlock = false,
                    CleanLegacySystemBlocks = false,
                    LaunchAfterInstall = false,
                    RegisterInWindows = false,
                    StopRunningInstances = false
                });

                AssertEq(3, res.FilesExtracted, "Extracted all 3 payload files");
                AssertTrue(File.Exists(Path.Combine(installDir, "UncheckyNG.exe")), "UncheckyNG.exe installed");
                AssertTrue(File.Exists(Path.Combine(installDir, "rules.default.json")), "rules.default.json installed");
                AssertTrue(File.Exists(Path.Combine(installDir, "Uninstall.exe")), "Uninstall.exe created");

                var ures = SetupEngine.Uninstall(new UninstallOptions
                {
                    InstallDir = installDir,
                    RemoveHostsBlock = false,
                    RemoveUserData = false,
                    UnregisterFromWindows = false,
                    RemoveShortcuts = false,
                    RemoveAutostart = false,
                    StopRunningInstances = false,
                    ScheduleSelfDelete = false
                });

                AssertEq(0, ures.Warnings.Count, "Uninstall produced zero warnings");
                AssertFalse(File.Exists(Path.Combine(installDir, "UncheckyNG.exe")), "UncheckyNG.exe removed");
                AssertFalse(File.Exists(Path.Combine(installDir, "rules.default.json")), "rules.default.json removed");
            }
            finally
            {
                try { Directory.Delete(tmpRoot, recursive: true); } catch { }
            }
        });

        Test("Safety guards protect EULA, core options, and opt-outs", () =>
        {
            var win = new WindowCandidate(10, 200, "app_setup", "TWizardForm", "Demo App Setup");

            AssertAction(classifier, win, CheckBox("&I accept the terms of the License Agreement"), ControlAction.None, "EN EULA");
            AssertAction(classifier, win, CheckBox("Я принимаю условия лицензионного соглашения"), ControlAction.None, "RU EULA");
            AssertAction(classifier, win, CheckBox("Create a desktop shortcut"), ControlAction.None, "EN desktop shortcut");
            AssertAction(classifier, win, CheckBox("Создать ярлык на рабочем столе"), ControlAction.None, "RU desktop shortcut");
            AssertAction(classifier, win, CheckBox("Add DemoApp to system PATH"), ControlAction.None, "Add to PATH");
            AssertAction(classifier, win, CheckBox("No, thanks — do not install Foo Toolbar"), ControlAction.None, "EN opt-out negation");
            AssertAction(classifier, win, CheckBox("Не устанавливать Яндекс.Браузер"), ControlAction.None, "RU opt-out negation");
            AssertAction(classifier, win, CheckBox("I agree to the terms of use and install Foo Toolbar"), ControlAction.Warn, "Bundled EULA+offer warns only");
        });

        Test("Offer phrases and secondary brand detection (EN/RU)", () =>
        {
            var win = new WindowCandidate(11, 201, "video_setup", "TWizardForm", "VideoPlayer Setup");

            AssertAction(classifier, win, CheckBox("Install the free Ask Toolbar"), ControlAction.Uncheck, "Toolbar offer");
            AssertAction(classifier, win, CheckBox("Set Yahoo as my default search engine and homepage"), ControlAction.Uncheck, "Homepage/search offer");
            AssertAction(classifier, win, CheckBox("Yes, I would like to install optional sponsored software"), ControlAction.Uncheck, "Sponsored offer");
            AssertAction(classifier, win, CheckBox("Установить панель инструментов и сделать стартовой страницей"), ControlAction.Uncheck, "RU toolbar/startpage");
            AssertAction(classifier, win, CheckBox("Рекомендуем установить дополнительную программу"), ControlAction.Uncheck, "RU recommended offer");
            AssertAction(classifier, win, CheckBox("Отправлять анонимную статистику использования"), ControlAction.Uncheck, "RU telemetry");
            AssertAction(classifier, win, CheckBox("Установить Яндекс.Браузер"), ControlAction.Uncheck, "Secondary brand inside other setup");
            AssertAction(classifier, win, CheckBox("Install optional toolbar", isChecked: false), ControlAction.None, "Already unchecked");

            var yandexOwnWin = new WindowCandidate(12, 202, "yandex_setup", "TWizardForm", "Установка Яндекс.Браузер");
            AssertAction(classifier, yandexOwnWin, CheckBox("Установить Яндекс.Браузер"), ControlAction.None, "Self-brand not unchecked");
            var yandexServicesWin = new WindowCandidate(12, 202, "yandex_setup", "TWizardForm", "Установка сервисов Яндекса");
            AssertAction(classifier, yandexServicesWin, CheckBox("Загрузить и установить Яндекс.Браузер"), ControlAction.None, "Inflected self-brand not unchecked");
        });

        Test("AIMP Yandex addons page checkboxes (all 3 offers + safe options)", () =>
        {
            var aimpWin = new WindowCandidate(15, 205, "aimp_5.40.2731_w32", "TWizardForm", "Установка AIMP");
            AssertTrue(classifier.IsInstallerWindow(aimpWin), "AIMP TWizardForm recognized as installer");

            AssertAction(classifier, aimpWin, CheckBox("Загрузить и установить Яндекс.Браузер"), ControlAction.Uncheck, "AIMP CB1 Yandex Browser");
            AssertAction(classifier, aimpWin, CheckBox("Загрузить и установить расширения Яндекса для браузеров"), ControlAction.Uncheck, "AIMP CB2 Yandex extensions");
            AssertAction(classifier, aimpWin, CheckBox("Загрузить и установить настройки быстрого доступа к поиску и сервисам Яндекса"), ControlAction.Uncheck, "AIMP CB3 Yandex quick search/services");

            AssertAction(classifier, aimpWin, CheckBox("Создать ярлык на рабочем столе"), ControlAction.None, "AIMP desktop shortcut safe");
            AssertAction(classifier, aimpWin, CheckBox("Ассоциировать файлы с AIMP"), ControlAction.None, "AIMP file associations safe");
            AssertAction(classifier, aimpWin, CheckBox("Я принимаю условия лицензионного соглашения"), ControlAction.None, "AIMP EULA safe");
            AssertAction(classifier, aimpWin, CheckBox("Не устанавливать расширения Яндекса для браузеров"), ControlAction.None, "AIMP opt-out wording safe");
        });

        Test("Zona installer 360 Total Security offer + self-brand protection", () =>
        {
            var zonaWin = new WindowCandidate(16, 206, "ZonaSetup64[WEG0D]", "InstallerWindowClass", "Installing Zona");
            AssertTrue(classifier.IsInstallerWindow(zonaWin), "Zona InstallerWindowClass recognized");
            AssertAction(
                classifier,
                zonaWin,
                CheckBox("Install 360 Total Security - reliable protection. Antivirus + cleaning and acceleration of your PC!"),
                ControlAction.Uncheck,
                "Zona 360 Total Security offer");

            var own360Win = new WindowCandidate(17, 207, "360TS_Setup", "Q360InstallerMainWnd", "360 Total Security Setup");
            AssertTrue(classifier.IsInstallerWindow(own360Win), "Q360InstallerMainWnd recognized as installer");
            AssertTrue(classifier.IsInstallerWindow(new(18, 208, "setup", "360se6_Install_Frame_Wnd", "360安全浏览器")), "360se6_Install_Frame_Wnd recognized as installer");
            AssertAction(classifier, own360Win, CheckBox("Install 360 Total Security"), ControlAction.None, "360 Total Security self-brand safe");
            AssertAction(classifier, own360Win, CheckBox("Install 360 Extreme Browser"), ControlAction.Uncheck, "360 Extreme Browser bundle unchecked");
            AssertAction(classifier, own360Win, CheckBox("Install 360 Secure Browser"), ControlAction.Uncheck, "360 Secure Browser bundle unchecked");
            AssertAction(classifier, own360Win, CheckBox("Install 360 Desktop"), ControlAction.Uncheck, "360 Desktop bundle unchecked");
        });

        Test("RulesStore v1 -> v2 migration preserves user edits and adds new rules", () =>
        {
            var tmpDir = Path.Combine(Path.GetTempPath(), $"UncheckyNGMig_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpDir);
            try
            {
                var rulesPath = Path.Combine(tmpDir, "rules.json");
                var v1 = DefaultRules.Create();
                v1.SchemaVersion = 1;
                v1.ExcludedProcesses.Add("my_custom_tool");
                v1.InstallerWindowClasses.Remove("TSetupForm");
                v1.OfferPhrasePatterns.RemoveAll(p => p.Contains("быстрого"));
                RulesStore.Save(v1, rulesPath);

                var migrated = RulesStore.LoadOrCreate(rulesPath);
                AssertEq(DefaultRules.CurrentSchemaVersion, migrated.SchemaVersion, "Schema upgraded to latest");
                AssertTrue(migrated.ExcludedProcesses.Contains("my_custom_tool"), "User exclusion preserved");
                AssertTrue(migrated.InstallerWindowClasses.Contains("TSetupForm"), "New window class merged");
                AssertTrue(migrated.OfferPhrasePatterns.Any(p => p.Contains("быстрого")), "New RU offer phrase merged");
                AssertTrue(migrated.BlockedApps.Any(b => b.Id == "yandex-browser"), "Default Yandex block rule merged");
                AssertTrue(migrated.BlockedApps.Any(b => b.Id == "max-messenger"), "Default MAX block rule merged");
                AssertTrue(migrated.BlockedApps.Any(b => b.Id == "360-total-security"), "Default 360 Total Security block rule merged");
                AssertTrue(migrated.BlockedApps.Single(b => b.Id == "360-total-security").PublisherPatterns.Contains("Beijing Qihu"), "360 PE publisher metadata merged");
                AssertTrue(migrated.BlockedApps.Single(b => b.Id == "360-total-security").ProcessNames.Contains("360se*.exe"), "360 wildcard process pattern merged");
                AssertTrue(migrated.InstallerWindowClasses.Contains("Q360InstallerMainWnd"), "Q360InstallerMainWnd merged");
                AssertTrue(migrated.InstallerWindowClasses.Contains("360se6_Install_Frame_Wnd"), "360se6_Install_Frame_Wnd merged");
            }
            finally
            {
                try { Directory.Delete(tmpDir, recursive: true); } catch { }
            }
        });

        Test("ProcessBlocker rules match Yandex.exe, MAX.msi, and installed launch binaries safely", () =>
        {
            var blocker = new ProcessBlocker(rules.BlockedApps);

            // Yandex installer & installed binaries
            AssertTrue(blocker.MatchProcess(new(1001, "Yandex", @"C:\Users\TestUser\Downloads\Yandex.exe", "")).HasValue, "Downloads\\Yandex.exe blocked");
            AssertTrue(blocker.MatchProcess(new(1002, "YandexWorking", @"C:\Users\TestUser\AppData\Local\Temp\YandexWorking.exe", "")).HasValue, "YandexWorking.exe blocked");
            AssertTrue(blocker.MatchProcess(new(1003, "browser", @"C:\Users\TestUser\AppData\Local\Yandex\YandexBrowser\Application\browser.exe", "")).HasValue, "browser.exe blocked");
            AssertTrue(blocker.MatchProcess(new(1004, "browser_proxy", @"C:\Users\TestUser\AppData\Local\Yandex\YandexBrowser\Application\browser_proxy.exe", "")).HasValue, "browser_proxy.exe blocked");
            AssertTrue(blocker.MatchProcess(new(1005, "service_update", @"C:\Users\TestUser\AppData\Local\Yandex\YandexBrowser\Application\service_update.exe", "")).HasValue, "YandexBrowser path blocked");

            // MAX installer (.msi via msiexec) & installed binaries
            AssertTrue(blocker.MatchProcess(new(2001, "msiexec", @"C:\Windows\System32\msiexec.exe", @"C:\Windows\System32\msiexec.exe /i ""C:\Users\TestUser\Downloads\MAX.msi""")).HasValue, "MAX.msi via msiexec command line blocked");
            AssertTrue(blocker.MatchProcess(new(2002, "msiexec", @"C:\Windows\System32\msiexec.exe", @"msiexec.exe /V", "MAX Setup", "MsiDialogCloseClass")).HasValue, "MAX MSI dialog fallback blocked");
            AssertTrue(blocker.MatchProcess(new(2003, "max", @"C:\Users\TestUser\AppData\Local\Programs\MAX\max.exe", "")).HasValue, "max.exe blocked");
            AssertTrue(blocker.MatchProcess(new(2004, "max-service", @"C:\Users\TestUser\AppData\Local\Programs\MAX\max-service.exe", "")).HasValue, "max-service.exe blocked");

            // 360 Total Security mini stub, downloaded full setup, companion browser, and installed binaries
            AssertTrue(blocker.MatchProcess(new(2501, "360TS_Setup_Mini", @"C:\Users\TestUser\Downloads\360TS_Setup_Mini.exe", "")).HasValue, "360TS_Setup_Mini.exe blocked");
            AssertTrue(blocker.MatchProcess(new(2502, "360TS_Setup_12.0.0.1252", @"C:\Users\TestUser\AppData\Local\Temp\360TS_Setup_12.0.0.1252.exe", "")).HasValue, "360TS_Setup_12.0.0.1252.exe blocked via path pattern");
            AssertTrue(blocker.MatchProcess(new(2503, "360Installer", @"C:\Temp\360Installer.exe", "")).HasValue, "360Installer.exe blocked");
            AssertTrue(blocker.MatchProcess(new(2504, "360extremebrowser_Setup", @"C:\Temp\360extremebrowser_Setup.exe", "")).HasValue, "360extremebrowser_Setup.exe blocked");
            AssertTrue(blocker.MatchProcess(new(2505, "QHSafeTray", @"C:\Program Files (x86)\360\Total Security\QHSafeTray.exe", "")).HasValue, "QHSafeTray.exe blocked");
            AssertTrue(blocker.MatchProcess(new(2506, "360se11.1.1068.0", @"C:\Users\TestUser\Downloads\360se11.1.1068.0.exe", "")).HasValue, "360se11.1.1068.0.exe blocked");
            AssertTrue(blocker.MatchProcess(new(2507, "setup", @"C:\Users\TestUser\AppData\Local\Temp\360se6CR_4812\setup.exe", "")).HasValue, "Unpacked 360se6CR setup.exe blocked");
            AssertTrue(blocker.MatchProcess(new(2508, "360secore", @"C:\Users\TestUser\AppData\Roaming\360se6\Application\360secore.exe", "")).HasValue, "360secore.exe blocked");

            // Wildcard process names work for arbitrary versioned filenames in any folder
            AssertTrue(blocker.MatchProcess(new(2601, "360se15.9.9999.0", @"D:\RandomFolder\360se15.9.9999.0.exe", "")).HasValue, "Wildcard 360se*.exe matches arbitrary version");
            AssertTrue(blocker.MatchProcess(new(2602, "Yandex (2)", @"D:\RandomFolder\Yandex (2).exe", "")).HasValue, "Wildcard Yandex*.exe matches browser download copy");
            AssertTrue(blocker.MatchProcess(new(2603, "360TS_Setup_99.1", @"D:\RandomFolder\360TS_Setup_99.1.exe", "")).HasValue, "Wildcard 360TS_Setup*.exe matches future setup");

            // Renamed .exe with completely arbitrary filename still caught via PE metadata / Authenticode publisher
            var renamed360MiniMeta = new BinaryMetadata("Qihoo 360 Technology Co. Ltd.", "360 Total Security Online Installer", "", "360Installer.exe", "CN=\"Beijing Qihu Technology Co., Ltd.\"");
            AssertTrue(blocker.MatchProcess(new(2701, "totally_random_123", @"D:\Misc\totally_random_123.exe", "", Metadata: renamed360MiniMeta)).HasValue, "Renamed 360TS_Setup_Mini.exe caught via PE metadata");

            var renamed360SeMeta = new BinaryMetadata("360.cn", "360安全浏览器", "360安全浏览器", "", "CN=\"Beijing Qihu Technology Co., Ltd.\"");
            AssertTrue(blocker.MatchProcess(new(2702, "my_browser_99", @"D:\Misc\my_browser_99.exe", "", Metadata: renamed360SeMeta)).HasValue, "Renamed 360se11.1.1068.0.exe caught via PE metadata/signer");

            var renamedYandexMeta = new BinaryMetadata("YANDEX LLC", "Yandex", "Yandex", "", "CN=YANDEX LLC");
            AssertTrue(blocker.MatchProcess(new(2703, "dl_file_777", @"D:\Misc\dl_file_777.exe", "", Metadata: renamedYandexMeta)).HasValue, "Renamed Yandex.exe caught via PE Company/Signer");

            var renamedMaxMeta = new BinaryMetadata("Communication Platform", "MAX Messenger", "", "max.exe", "");
            AssertTrue(blocker.MatchProcess(new(2704, "chat_client", @"D:\Misc\chat_client.exe", "", Metadata: renamedMaxMeta)).HasValue, "Renamed max.exe caught via PE OriginalFilename/Publisher");

            var benignMeta = new BinaryMetadata("Contoso Ltd", "Contoso Utility", "Helper", "contoso.exe", "CN=Contoso Ltd");
            AssertFalse(blocker.MatchProcess(new(2705, "contoso", @"D:\Tools\contoso.exe", "", Metadata: benignMeta)).HasValue, "Benign app metadata never matched");

            // Overly broad wildcards ("*", "*.exe", "?") must be rejected safely
            var dangerousWildcardBlocker = new ProcessBlocker([new BlockedAppRule { Id = "bad", Name = "Bad", Enabled = true, ProcessNames = ["*", "*.exe", "?", "a*"] }]);
            AssertFalse(dangerousWildcardBlocker.MatchProcess(new(2801, "notepad", @"C:\Windows\notepad.exe", "")).HasValue, "Broad wildcard rejected safely");

            // Safety checks: never touch unrelated installers, shells inspecting MAX.msi, or system processes
            AssertFalse(blocker.MatchProcess(new(3001, "msiexec", @"C:\Windows\System32\msiexec.exe", @"msiexec.exe /i ""C:\Users\TestUser\Downloads\7z2409-x64.msi""")).HasValue, "Unrelated MSI safe");
            AssertFalse(blocker.MatchProcess(new(3002, "powershell", @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", @"powershell.exe -Command Get-Item C:\Users\TestUser\Downloads\MAX.msi")).HasValue, "PowerShell inspecting MAX.msi safe");
            AssertFalse(blocker.MatchProcess(new(3003, "explorer", @"C:\Windows\explorer.exe", "")).HasValue, "explorer.exe protected");
            AssertFalse(blocker.MatchProcess(new(3004, "chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", "")).HasValue, "chrome.exe safe");

            // Disabled rule must not match
            var disabledBlocker = new ProcessBlocker([new BlockedAppRule { Id = "off", Name = "Off", Enabled = false, ProcessNames = ["Yandex.exe"] }]);
            AssertFalse(disabledBlocker.MatchProcess(new(1001, "Yandex", @"C:\Users\TestUser\Downloads\Yandex.exe", "")).HasValue, "Disabled rule ignored");
        });

        Test("WatchEngine concurrent StopAsync is thread-safe (no NullReferenceException)", () =>
        {
            var tmpLog = Path.Combine(Path.GetTempPath(), $"UncheckyNGEngine_{Guid.NewGuid():N}.jsonl");
            try
            {
                using var engine = new WatchEngine(
                    new WindowScanner(classifier),
                    new ActivityLog(tmpLog),
                    () => new AppSettings { ProtectionEnabled = false, ScanIntervalMs = 250 });
                engine.Start();
                Thread.Sleep(50);
                // Invoke StopAsync concurrently from two tasks (reproduces the WinForms ItemChecked race).
                Task.WaitAll([engine.StopAsync(), engine.StopAsync()]);
                AssertFalse(engine.IsRunning, "Engine stopped cleanly without exception");
            }
            finally
            {
                try { if (File.Exists(tmpLog)) File.Delete(tmpLog); } catch { }
            }
        });

        Test("Live ProcessBlocker dry-run, NtQueryInformationProcess command line, and termination", () =>
        {
            var selfCmd = ProcessPrivilegeHelper.TryGetProcessCommandLine(Environment.ProcessId);
            AssertTrue(!string.IsNullOrWhiteSpace(selfCmd), "NtQueryInformationProcess reads own command line");

            using var dummy = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "findstr.exe",
                Arguments = "unchecky_ng_block_test_sentinel",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            })!;
            try
            {
                var dummyCmd = ProcessPrivilegeHelper.TryGetProcessCommandLine(dummy.Id);
                AssertTrue(dummyCmd.Contains("unchecky_ng_block_test_sentinel", StringComparison.OrdinalIgnoreCase), $"Child command line readable ('{dummyCmd}')");

                var dummyBlocker = new ProcessBlocker([
                    new BlockedAppRule
                    {
                        Id = "test-findstr",
                        Name = "Test Findstr Block",
                        Enabled = true,
                        ProcessNames = ["findstr.exe"]
                    }
                ]);

                var dryEvents = dummyBlocker.ScanAndBlockOnce(dryRun: true);
                AssertTrue(dryEvents.Any(e => e.Action == ControlAction.BlockProcess && e.ProcessId == dummy.Id && e.DryRun && !e.Applied), "Dry-run detected blocked process");
                AssertFalse(dummy.HasExited, "Dry-run did not kill process");

                var liveEvents = dummyBlocker.ScanAndBlockOnce(dryRun: false);
                AssertTrue(liveEvents.Any(e => e.Action == ControlAction.BlockProcess && e.ProcessId == dummy.Id && e.Applied), "Live scan terminated blocked process");
                AssertTrue(dummy.WaitForExit(1000), "Dummy process exited cleanly after block");
            }
            finally
            {
                if (!dummy.HasExited)
                {
                    try { dummy.Kill(); } catch { }
                }
            }
        });

        Test("Live renamed .exe blocked purely by PE OriginalFilename metadata (non-fixed exe name)", () =>
        {
            var srcExe = Path.Combine(Environment.SystemDirectory, "findstr.exe");
            var randomExe = Path.Combine(Path.GetTempPath(), $"renamed_nonfixed_{Guid.NewGuid():N}.exe");
            File.Copy(srcExe, randomExe, overwrite: true);
            try
            {
                var meta = BinaryMetadataInspector.Inspect(randomExe, includeAuthenticode: false);
                AssertTrue(meta is not null && meta.OriginalFileName.Contains("findstr", StringComparison.OrdinalIgnoreCase),
                    $"PE OriginalFilename extracted from renamed exe ('{meta?.OriginalFileName}')");

                using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = randomExe,
                    Arguments = "unchecky_ng_renamed_exe_sentinel",
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                })!;
                try
                {
                    // Empty ProcessNames & empty PathPatterns — ONLY OriginalFileNames!
                    var metaBlocker = new ProcessBlocker([
                        new BlockedAppRule
                        {
                            Id = "test-renamed-findstr",
                            Name = "Renamed Findstr",
                            Enabled = true,
                            ProcessNames = [],
                            PathPatterns = [],
                            OriginalFileNames = ["findstr.exe"]
                        }
                    ]);

                    var dry = metaBlocker.ScanAndBlockOnce(dryRun: true);
                    AssertTrue(dry.Any(e => e.Action == ControlAction.BlockProcess && e.ProcessId == proc.Id && !e.Applied),
                        "Dry-run detected renamed exe purely via PE OriginalFilename");
                    AssertFalse(proc.HasExited, "Dry-run kept renamed exe alive");

                    var live = metaBlocker.ScanAndBlockOnce(dryRun: false);
                    AssertTrue(live.Any(e => e.Action == ControlAction.BlockProcess && e.ProcessId == proc.Id && e.Applied),
                        "Live scan terminated renamed exe purely via PE OriginalFilename");
                    AssertTrue(proc.WaitForExit(1500), "Renamed exe terminated cleanly");
                }
                finally
                {
                    if (!proc.HasExited)
                    {
                        try { proc.Kill(); } catch { }
                    }
                }
            }
            finally
            {
                try { File.Delete(randomExe); } catch { }
            }
        });

        Test("CustomCheckBoxInspector visual detection across light, dark, accent, and 3D themes", () =>
        {
            // Light theme (AIMP style): white bg, dark grey 1px border, dark checkmark
            var lightChecked = RenderSyntheticCheckBox(180, 24, Color.White, Color.FromArgb(64, 64, 64), Color.FromArgb(64, 64, 64), Color.White, Color.FromArgb(40, 40, 40), checkedGlyph: true);
            var lightUnchecked = RenderSyntheticCheckBox(180, 24, Color.White, Color.FromArgb(64, 64, 64), Color.FromArgb(64, 64, 64), Color.White, Color.FromArgb(40, 40, 40), checkedGlyph: false);
            AssertEq(VisualCheckState.Checked, CustomCheckBoxInspector.AnalyzePixels(lightChecked, 180, 24).State, "Light theme checked");
            AssertEq(VisualCheckState.Unchecked, CustomCheckBoxInspector.AnalyzePixels(lightUnchecked, 180, 24).State, "Light theme unchecked");

            // Dark theme (AIMP Dark style): dark bg, light grey border, light checkmark
            var darkBg = Color.FromArgb(43, 43, 43);
            var darkChecked = RenderSyntheticCheckBox(180, 24, darkBg, Color.FromArgb(145, 145, 145), Color.FromArgb(145, 145, 145), darkBg, Color.FromArgb(235, 235, 235), checkedGlyph: true);
            var darkUnchecked = RenderSyntheticCheckBox(180, 24, darkBg, Color.FromArgb(145, 145, 145), Color.FromArgb(145, 145, 145), darkBg, Color.FromArgb(235, 235, 235), checkedGlyph: false);
            AssertEq(VisualCheckState.Checked, CustomCheckBoxInspector.AnalyzePixels(darkChecked, 180, 24).State, "Dark theme checked");
            AssertEq(VisualCheckState.Unchecked, CustomCheckBoxInspector.AnalyzePixels(darkUnchecked, 180, 24).State, "Dark theme unchecked");

            // Fluent accent-filled theme: blue box + white checkmark when checked; hollow border when unchecked
            var accent = Color.FromArgb(0, 120, 215);
            var accentChecked = RenderSyntheticCheckBox(180, 24, Color.White, accent, accent, accent, Color.White, checkedGlyph: true);
            var accentUnchecked = RenderSyntheticCheckBox(180, 24, Color.White, Color.FromArgb(110, 110, 110), Color.FromArgb(110, 110, 110), Color.White, Color.White, checkedGlyph: false);
            AssertEq(VisualCheckState.Checked, CustomCheckBoxInspector.AnalyzePixels(accentChecked, 180, 24).State, "Accent theme checked");
            AssertEq(VisualCheckState.Unchecked, CustomCheckBoxInspector.AnalyzePixels(accentUnchecked, 180, 24).State, "Accent theme unchecked");

            // Classic 3D beveled theme: grey dialog bg, dark top/left, light bottom/right, white interior, black checkmark
            var classicBg = Color.FromArgb(240, 240, 240);
            var classicChecked = RenderSyntheticCheckBox(180, 24, classicBg, Color.FromArgb(110, 110, 110), Color.White, Color.White, Color.Black, checkedGlyph: true);
            var classicUnchecked = RenderSyntheticCheckBox(180, 24, classicBg, Color.FromArgb(110, 110, 110), Color.White, Color.White, Color.Black, checkedGlyph: false);
            AssertEq(VisualCheckState.Checked, CustomCheckBoxInspector.AnalyzePixels(classicChecked, 180, 24).State, "Classic 3D checked");
            AssertEq(VisualCheckState.Unchecked, CustomCheckBoxInspector.AnalyzePixels(classicUnchecked, 180, 24).State, "Classic 3D unchecked");

            // Blank control (no checkbox square) must return Unknown
            var blank = new byte[180 * 24 * 4];
            Array.Fill(blank, (byte)255);
            AssertEq(VisualCheckState.Unknown, CustomCheckBoxInspector.AnalyzePixels(blank, 180, 24).State, "Blank image returns Unknown");
        });

        Test("ProcessPrivilegeHelper and ActivityLog backward compatibility", () =>
        {
            var selfInt = ProcessPrivilegeHelper.GetProcessIntegrityLevel(Environment.ProcessId);
            AssertTrue(selfInt >= ProcessPrivilegeHelper.IntegrityLow, $"Self integrity readable (0x{selfInt:X})");
            AssertFalse(ProcessPrivilegeHelper.IsUipiBlocked(Environment.ProcessId), "Self process never UIPI blocked");

            // Deserialize legacy activity.jsonl entry missing RequiresElevation field
            const string legacyJson = """{"Timestamp":"2026-12-20T12:00:00+00:00","ProcessName":"setup","ProcessId":42,"WindowTitle":"Setup","ControlText":"Offer","Action":1,"Applied":true,"DryRun":false,"Reason":"legacy"}""";
            var parsed = JsonSerializer.Deserialize<ScanEvent>(legacyJson);
            AssertTrue(parsed is not null && !parsed.RequiresElevation && parsed.Applied, "Legacy ScanEvent deserializes cleanly");

            // Legacy settings.json missing RunAsAdministrator / AutoRemoveBlockedApps must default both to true
            var legacySettings = JsonSerializer.Deserialize<AppSettings>("""{"DryRun":false,"Language":"en"}""");
            AssertTrue(legacySettings is not null && legacySettings.RunAsAdministrator, "Legacy settings.json defaults RunAsAdministrator to true");
            AssertTrue(legacySettings is not null && legacySettings.AutoRemoveBlockedApps, "Legacy settings.json defaults AutoRemoveBlockedApps to true");
        });

        Test("Radio button Express -> Custom selection", () =>
        {
            var win = new WindowCandidate(13, 203, "demo_setup", "TWizardForm", "Demo Setup");
            var customWithExpress = new ControlCandidate("r1", ControlKind.RadioButton, "&Custom install", false, true, true, 1, "Button", ["&Express install (recommended)", "&Custom install"], true);
            var customRu = new ControlCandidate("r2", ControlKind.RadioButton, "Выборочная установка", false, true, true, 2, "Button", ["Быстрая установка", "Выборочная установка"], true);
            var customAlone = new ControlCandidate("r3", ControlKind.RadioButton, "Custom", false, true, true, 3, "Button", ["Option A", "Custom"], false);

            AssertEq(ControlAction.SelectCustomOption, classifier.ClassifyControl(win, customWithExpress).Action, "EN custom over express");
            AssertEq(ControlAction.SelectCustomOption, classifier.ClassifyControl(win, customRu).Action, "RU custom over express");
            AssertEq(ControlAction.None, classifier.ClassifyControl(win, customAlone).Action, "Custom without express sibling untouched");
        });

        Test("Suspicious accept buttons warn only", () =>
        {
            var win = new WindowCandidate(14, 204, "demo_setup", "TWizardForm", "Demo Setup");
            AssertAction(classifier, win, Button("&Accept offer"), ControlAction.Warn, "EN accept offer");
            AssertAction(classifier, win, Button("Принять предложение"), ControlAction.Warn, "RU accept offer");
            AssertAction(classifier, win, Button("&Next >"), ControlAction.None, "Normal Next button");
        });

        Test("HostsManager sanitize, idempotent apply, backup, and remove", () =>
        {
            var sanitized = HostsManager.SanitizeDomains(["0.0.0.0", "CDN.OpenCandy.com", "cdn.opencandy.com", "not a domain!", "cdn.bisrv.com"]);
            AssertEq(2, sanitized.Count, "Sanitized domain count");
            AssertEq("cdn.opencandy.com", sanitized[0], "Lowercased domain");

            var tmpDir = Path.Combine(Path.GetTempPath(), $"UncheckyNGTests_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpDir);
            try
            {
                var hostsPath = Path.Combine(tmpDir, "hosts");
                const string original = "127.0.0.1 localhost\r\n::1 localhost\r\n";
                File.WriteAllText(hostsPath, original);

                HostsManager.Apply(rules.HostsBlockDomains, hostsPath);
                AssertTrue(File.Exists(hostsPath + ".unchecky_ng.bak"), "Backup created");
                var st = HostsManager.GetStatus(rules.HostsBlockDomains, hostsPath);
                AssertTrue(st.BlockPresent && st.UpToDate, "Block present and up to date");
                AssertEq(rules.HostsBlockDomains.Count, st.ManagedDomainCount, "Domain count matches");

                var afterFirst = File.ReadAllText(hostsPath);
                HostsManager.Apply(rules.HostsBlockDomains, hostsPath);
                var afterSecond = File.ReadAllText(hostsPath);
                AssertEq(afterFirst, afterSecond, "Apply is idempotent");
                AssertTrue(afterSecond.Contains("127.0.0.1 localhost", StringComparison.Ordinal), "Existing entry preserved");

                HostsManager.Remove(hostsPath);
                var afterRemove = File.ReadAllText(hostsPath);
                AssertEq(original, afterRemove, "Remove restores original cleanly");
                AssertFalse(HostsManager.GetStatus(rules.HostsBlockDomains, hostsPath).BlockPresent, "Status reports block removed");

                // ReadOnly hosts file must still be updatable in-place without UnauthorizedAccessException
                File.SetAttributes(hostsPath, FileAttributes.ReadOnly);
                HostsManager.Apply(rules.HostsBlockDomains, hostsPath);
                AssertTrue(HostsManager.GetStatus(rules.HostsBlockDomains, hostsPath).BlockPresent, "Apply succeeds on ReadOnly hosts file");
                HostsManager.Remove(hostsPath);
                HostsManager.Remove(hostsPath); // no-op when already removed
                AssertEq(original, File.ReadAllText(hostsPath), "Repeated Remove leaves original intact");
            }
            finally
            {
                try { Directory.Delete(tmpDir, recursive: true); } catch { }
            }
        });

        Test("RulesStore, SettingsStore, and ActivityLog round-trip", () =>
        {
            var tmpDir = Path.Combine(Path.GetTempPath(), $"UncheckyNGStore_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpDir);
            try
            {
                var rulesPath = Path.Combine(tmpDir, "rules.json");
                var loadedRules = RulesStore.LoadOrCreate(rulesPath);
                AssertTrue(File.Exists(rulesPath), "rules.json created");
                AssertEq(rules.HostsBlockDomains.Count, loadedRules.HostsBlockDomains.Count, "Hosts domains round-tripped");

                var settingsPath = Path.Combine(tmpDir, "settings.json");
                SettingsStore.Save(new AppSettings { DryRun = true, ScanIntervalMs = 900, Language = "en", UserExcludedProcesses = ["foo"] }, settingsPath);
                var loadedSettings = SettingsStore.Load(settingsPath);
                AssertTrue(loadedSettings.DryRun, "DryRun round-tripped");
                AssertEq(900, loadedSettings.ScanIntervalMs, "Interval round-tripped");
                AssertEq("en", loadedSettings.Language, "Language round-tripped");

                var logPath = Path.Combine(tmpDir, "activity.jsonl");
                var log = new ActivityLog(logPath);
                log.Add(new ScanEvent(DateTimeOffset.Now, "setup", 1, "Setup", "Offer", ControlAction.Uncheck, true, false, "test"));
                var reloaded = new ActivityLog(logPath);
                AssertEq(1, reloaded.GetEvents().Count, "ActivityLog persisted");
            }
            finally
            {
                try { Directory.Delete(tmpDir, recursive: true); } catch { }
            }
        });

        Test("Live Win32 Form dry-run, uncheck, radio switch, and user-override respect", () =>
        {
            var testRules = DefaultRules.Create();
            testRules.ExcludedProcesses.Remove("UncheckyNG.Tests");
            var scanner = new WindowScanner(new InstallerClassifier(testRules));

            using var form = new Form
            {
                Text = "FakeApp Setup Wizard",
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-2000, -2000),
                Size = new Size(420, 320),
                ShowInTaskbar = false
            };
            // Classic Win32 buttons (FlatStyle.System) match Inno/NSIS/MSI dialogs directly.
            var cbEula = new CheckBox { Text = "&I accept the terms of the License Agreement", Checked = true, FlatStyle = FlatStyle.System, Location = new Point(10, 10), Width = 380 };
            var cbShortcut = new CheckBox { Text = "Create a desktop shortcut", Checked = true, FlatStyle = FlatStyle.System, Location = new Point(10, 40), Width = 380 };
            var cbOptOut = new CheckBox { Text = "Не устанавливать рекламную панель", Checked = true, FlatStyle = FlatStyle.System, Location = new Point(10, 70), Width = 380 };
            var cbOffer = new CheckBox { Text = "Yes, install optional Foo Toolbar", Checked = true, FlatStyle = FlatStyle.System, Location = new Point(10, 100), Width = 380 };
            var panel = new Panel { Location = new Point(10, 140), Size = new Size(380, 70) };
            var rbExpress = new RadioButton { Text = "&Express install (recommended)", Checked = true, FlatStyle = FlatStyle.System, Location = new Point(0, 0), Width = 360 };
            var rbCustom = new RadioButton { Text = "&Custom install", Checked = false, FlatStyle = FlatStyle.System, Location = new Point(0, 30), Width = 360 };
            panel.Controls.AddRange([rbExpress, rbCustom]);
            form.Controls.AddRange([cbEula, cbShortcut, cbOptOut, cbOffer, panel]);

            form.Show();
            Application.DoEvents();

            // Dry-run detects both without changing state
            var dryEvents = scanner.ScanSingleWindow(form.Handle, dryRun: true);
            AssertTrue(dryEvents.Any(e => e.Action == ControlAction.Uncheck && e.ControlText.Contains("Foo Toolbar")), "Dry-run found offer checkbox");
            AssertTrue(dryEvents.Any(e => e.Action == ControlAction.SelectCustomOption && e.ControlText.Contains("Custom install")), "Dry-run found custom radio");
            AssertTrue(cbOffer.Checked, "Dry-run left checkbox checked");
            AssertTrue(rbExpress.Checked, "Dry-run left express selected");

            // Live scan applies changes while protecting EULA, shortcut, and opt-out
            var liveEvents = scanner.ScanSingleWindow(form.Handle, dryRun: false);
            Application.DoEvents();
            AssertTrue(liveEvents.Any(e => e.Action == ControlAction.Uncheck && e.Applied), "Live uncheck applied");
            AssertFalse(cbOffer.Checked, "Offer checkbox unchecked");
            AssertTrue(cbEula.Checked, "EULA stayed checked");
            AssertTrue(cbShortcut.Checked, "Shortcut stayed checked");
            AssertTrue(cbOptOut.Checked, "Opt-out stayed checked");
            AssertTrue(rbCustom.Checked, "Custom radio selected");

            // Respect user manually re-checking the offer checkbox, emit a single WarnRechecked warning, and support one-click re-uncheck
            cbOffer.Checked = true;
            Application.DoEvents();
            var secondPass = scanner.ScanSingleWindow(form.Handle, dryRun: false);
            Application.DoEvents();
            AssertEq(1, secondPass.Count, "Second pass emits single re-check warning");
            AssertEq(ControlAction.WarnRechecked, secondPass[0].Action, "Second pass action is WarnRechecked");
            AssertFalse(secondPass[0].Applied, "WarnRechecked does not forcibly fight the user");
            AssertTrue(cbOffer.Checked, "User override stayed checked");

            // Third pass while still checked must not spam duplicate warnings
            var thirdPass = scanner.ScanSingleWindow(form.Handle, dryRun: false);
            AssertEq(0, thirdPass.Count, "Third pass does not spam duplicate warnings");

            // Clicking 'Uncheck it again' re-unchecks the tracked Win32 checkbox and re-arms the warning
            AssertTrue(scanner.TryUncheckTrackedControl(secondPass[0].ControlKey), "TryUncheckTrackedControl re-unchecked Win32 offer");
            Application.DoEvents();
            AssertFalse(cbOffer.Checked, "Offer checkbox unchecked again via warning action");

            cbOffer.Checked = true;
            Application.DoEvents();
            var fourthPass = scanner.ScanSingleWindow(form.Handle, dryRun: false);
            AssertEq(1, fourthPass.Count(e => e.Action == ControlAction.WarnRechecked), "Warning re-fires if re-checked again later");

            // Switching Custom radio back to Express/Typical emits a single WarnCustomReverted warning and supports one-click restore
            rbExpress.Checked = true;
            Application.DoEvents();
            var radioRevertPass = scanner.ScanSingleWindow(form.Handle, dryRun: false);
            Application.DoEvents();
            var revertEv = radioRevertPass.SingleOrDefault(e => e.Action == ControlAction.WarnCustomReverted);
            AssertTrue(revertEv is not null && !revertEv.Applied, "Reverting Custom -> Express emits WarnCustomReverted");
            AssertTrue(rbExpress.Checked, "Express radio choice preserved without forcing");

            var radioNoSpam = scanner.ScanSingleWindow(form.Handle, dryRun: false);
            AssertEq(0, radioNoSpam.Count(e => e.Action == ControlAction.WarnCustomReverted), "Radio revert warning does not spam");

            AssertTrue(scanner.TryRestoreTrackedControl(revertEv!.ControlKey), "TryRestoreTrackedControl switches back to Custom radio");
            Application.DoEvents();
            AssertTrue(rbCustom.Checked && !rbExpress.Checked, "Custom radio restored cleanly");

            // Re-reverting to Express after restoring Custom re-fires the warning
            rbExpress.Checked = true;
            Application.DoEvents();
            var radioSecondRevert = scanner.ScanSingleWindow(form.Handle, dryRun: false);
            AssertEq(1, radioSecondRevert.Count(e => e.Action == ControlAction.WarnCustomReverted), "Radio revert warning re-fires cleanly");

            form.Close();
        });

        Test("Owner-drawn UIA CheckBox uncheck (background thread)", () =>
        {
            var testRules = DefaultRules.Create();
            testRules.ExcludedProcesses.Remove("UncheckyNG.Tests");
            var scanner = new WindowScanner(new InstallerClassifier(testRules));

            using var form = new Form
            {
                Text = "ModernApp Setup Wizard",
                StartPosition = FormStartPosition.Manual,
                Location = new Point(20, 20),
                Size = new Size(420, 140),
                ShowInTaskbar = false,
                Opacity = 0.01
            };
            var cbOffer = new CheckBox { Text = "Install optional Search Toolbar", Checked = true, FlatStyle = FlatStyle.Standard, Location = new Point(10, 10), Width = 380 };
            var cbEula = new CheckBox { Text = "I accept the license agreement", Checked = true, FlatStyle = FlatStyle.Standard, Location = new Point(10, 40), Width = 380 };
            form.Controls.AddRange([cbOffer, cbEula]);
            form.Show();
            Application.DoEvents();

            var hwnd = form.Handle;
            var scanTask = Task.Run(() => scanner.ScanSingleWindow(hwnd, dryRun: false));
            PumpUntilDone(scanTask);
            AssertTrue(scanTask.IsCompleted, "UIA background scan completed without deadlock");
            var events = scanTask.Result;
            Application.DoEvents();
            var uiaInfo = "";
            try
            {
                var el = System.Windows.Automation.AutomationElement.FromHandle(cbOffer.Handle);
                var hasToggle = el.TryGetCurrentPattern(System.Windows.Automation.TogglePattern.Pattern, out var tp);
                var state = tp is System.Windows.Automation.TogglePattern t ? t.Current.ToggleState.ToString() : "none";
                uiaInfo = $"events={events.Count} [{string.Join("; ", events.Select(e => $"{e.Action}:applied={e.Applied}:{e.ControlText}"))}] ct={el.Current.ControlType.ProgrammaticName} name='{el.Current.Name}' offscreen={el.Current.IsOffscreen} enabled={el.Current.IsEnabled} hasToggle={hasToggle} state={state} cbChecked={cbOffer.Checked}";
            }
            catch (Exception ex) { uiaInfo = $"uiaErr={ex.Message}"; }
            AssertTrue(events.Any(e => e.Action == ControlAction.Uncheck && e.Applied && e.ControlText.Contains("Search Toolbar")), $"UIA unchecked owner-drawn offer checkbox ({uiaInfo} diag={scanner.LastScanDiagnostic})");
            AssertFalse(cbOffer.Checked, "Owner-drawn offer checkbox is now unchecked");
            AssertTrue(cbEula.Checked, "Owner-drawn EULA checkbox stayed checked");

            // Re-checking UIA offer checkbox emits a single WarnRechecked warning without forcibly reverting
            cbOffer.Checked = true;
            Application.DoEvents();
            var uiaWarnTask = Task.Run(() => scanner.ScanSingleWindow(hwnd, dryRun: false));
            PumpUntilDone(uiaWarnTask);
            var uiaWarn = uiaWarnTask.Result;
            AssertEq(1, uiaWarn.Count(e => e.Action == ControlAction.WarnRechecked), "UIA emits WarnRechecked when unchecked offer is re-checked");
            AssertTrue(cbOffer.Checked, "UIA preserves user manual check");

            var uiaReUncheckTask = Task.Run(() => scanner.TryUncheckTrackedControl(uiaWarn[0].ControlKey));
            PumpUntilDone(uiaReUncheckTask);
            Application.DoEvents();
            AssertTrue(uiaReUncheckTask.Result && !cbOffer.Checked, "UIA TryUncheckTrackedControl unchecks offer again");

            form.Close();
        });

        Test("Live custom Delphi-style TACLCheckBox (no BM_GETCHECK, no UIA TogglePattern)", () =>
        {
            var testRules = DefaultRules.Create();
            testRules.ExcludedProcesses.Remove("UncheckyNG.Tests");
            var scanner = new WindowScanner(new InstallerClassifier(testRules));

            using var form = new Form
            {
                Text = "Установка AIMP",
                StartPosition = FormStartPosition.Manual,
                Location = new Point(40, 40),
                Size = new Size(560, 220),
                ShowInTaskbar = false,
                BackColor = Color.White
            };
            form.Show();
            Application.DoEvents();

            using var cb1 = new FakeAclCheckBox(form.Handle, "Загрузить и установить Яндекс.Браузер", 16, 16, 510, 26, initialChecked: true);
            using var cb2 = new FakeAclCheckBox(form.Handle, "Загрузить и установить расширения Яндекса для браузеров", 16, 48, 510, 26, initialChecked: true);
            using var cb3 = new FakeAclCheckBox(form.Handle, "Загрузить и установить настройки быстрого доступа к поиску и сервисам Яндекса", 16, 80, 510, 26, initialChecked: true);
            using var cb4Unchecked = new FakeAclCheckBox(form.Handle, "Установить Яндекс.Элементы", 16, 112, 510, 26, initialChecked: false);
            using var cb5Safe = new FakeAclCheckBox(form.Handle, "Создать ярлык на рабочем столе", 16, 144, 510, 26, initialChecked: true);
            Application.DoEvents();

            // Dry-run detects the 3 checked Yandex offers without changing state
            var hwnd = form.Handle;
            var dryTask = Task.Run(() => scanner.ScanSingleWindow(hwnd, dryRun: true));
            PumpUntilDone(dryTask);
            var dryEvents = dryTask.Result;
            AssertEq(3, dryEvents.Count(e => e.Action == ControlAction.Uncheck), $"Dry-run detected 3 checked TACLCheckBox offers (got {dryEvents.Count})");
            AssertTrue(cb1.Checked && cb2.Checked && cb3.Checked, "Dry-run left all 3 checked");
            AssertFalse(cb4Unchecked.Checked, "Dry-run ignored already-unchecked offer");
            AssertTrue(cb5Safe.Checked, "Dry-run ignored safe shortcut checkbox");

            // Live scan unchecks all 3 checked offers, never touches unchecked offer or safe checkbox
            var liveTask = Task.Run(() => scanner.ScanSingleWindow(hwnd, dryRun: false));
            PumpUntilDone(liveTask);
            var liveEvents = liveTask.Result;
            Application.DoEvents();
            AssertEq(3, liveEvents.Count(e => e.Action == ControlAction.Uncheck && e.Applied), $"Live scan applied uncheck to all 3 TACLCheckBox offers (got {string.Join(", ", liveEvents.Select(e => $"{e.ControlText}:{e.Applied}"))})");
            AssertFalse(cb1.Checked, "CB1 unchecked");
            AssertFalse(cb2.Checked, "CB2 unchecked");
            AssertFalse(cb3.Checked, "CB3 unchecked");
            AssertFalse(cb4Unchecked.Checked, "Already-unchecked CB4 stayed unchecked (never inverted!)");
            AssertTrue(cb5Safe.Checked, "Safe shortcut CB5 stayed checked");

            // Second pass warns once when CB1 is re-checked while preserving user override
            cb1.Checked = true;
            Application.DoEvents();
            var secondTask = Task.Run(() => scanner.ScanSingleWindow(hwnd, dryRun: false));
            PumpUntilDone(secondTask);
            AssertEq(1, secondTask.Result.Count(e => e.Action == ControlAction.WarnRechecked), "Second pass warns once on TACLCheckBox re-check");
            AssertTrue(cb1.Checked, "User manual override on CB1 preserved");

            // Third pass while CB1 remains checked does not spam
            var thirdTask = Task.Run(() => scanner.ScanSingleWindow(hwnd, dryRun: false));
            PumpUntilDone(thirdTask);
            AssertEq(0, thirdTask.Result.Count, "Third pass does not spam duplicate TACLCheckBox warnings");

            // One-click re-uncheck works on custom TACLCheckBox too
            var reUncheckTask = Task.Run(() => scanner.TryUncheckTrackedControl(secondTask.Result[0].ControlKey));
            PumpUntilDone(reUncheckTask);
            Application.DoEvents();
            AssertTrue(reUncheckTask.Result && !cb1.Checked, "TryUncheckTrackedControl re-unchecked TACLCheckBox CB1");

            form.Close();
        });

        Test("Live Zona-style empty-text Win32 CheckBox + adjacent Static label", () =>
        {
            var testRules = DefaultRules.Create();
            testRules.ExcludedProcesses.Remove("UncheckyNG.Tests");
            var scanner = new WindowScanner(new InstallerClassifier(testRules));

            using var form = new Form
            {
                Text = "Installing Zona",
                StartPosition = FormStartPosition.Manual,
                Location = new Point(60, 60),
                Size = new Size(520, 220),
                ShowInTaskbar = false
            };

            // Full-width top header/banner (must NOT be mis-associated with the checkbox)
            var header = new Label { Text = "Installing Zona", Location = new Point(16, 10), Size = new Size(460, 24) };

            // Exact Zona PartnerPageWithImage layout: tiny 17x25 empty-text BS_AUTOCHECKBOX Button next to a multi-line Static label
            var cbOfferEmpty = new CheckBox
            {
                Text = string.Empty,
                Checked = true,
                FlatStyle = FlatStyle.System,
                Location = new Point(24, 90),
                Size = new Size(18, 25)
            };
            var lblOffer = new Label
            {
                Text = "Install 360 Total Security - reliable protection. Antivirus + cleaning and acceleration of your PC!",
                Location = new Point(48, 88),
                Size = new Size(420, 42)
            };

            // Safe empty-text checkbox next to a desktop shortcut label (must stay checked!)
            var cbSafeEmpty = new CheckBox
            {
                Text = string.Empty,
                Checked = true,
                FlatStyle = FlatStyle.System,
                Location = new Point(24, 142),
                Size = new Size(18, 25)
            };
            var lblSafe = new Label
            {
                Text = "Create a shortcut on the desktop",
                Location = new Point(48, 144),
                Size = new Size(300, 22)
            };

            form.Controls.AddRange([header, cbOfferEmpty, lblOffer, cbSafeEmpty, lblSafe]);
            form.Show();
            Application.DoEvents();

            var dryEvents = scanner.ScanSingleWindow(form.Handle, dryRun: true);
            AssertTrue(dryEvents.Any(e => e.Action == ControlAction.Uncheck && e.ControlText.Contains("360 Total Security")), "Dry-run resolved adjacent Static label for empty-text CheckBox");
            AssertTrue(cbOfferEmpty.Checked, "Dry-run left checkbox checked");

            var liveEvents = scanner.ScanSingleWindow(form.Handle, dryRun: false);
            Application.DoEvents();
            AssertTrue(liveEvents.Any(e => e.Action == ControlAction.Uncheck && e.Applied && e.ControlText.Contains("360 Total Security")), "Live scan unchecked Zona-style empty-text CheckBox");
            AssertFalse(cbOfferEmpty.Checked, "360 Total Security offer checkbox unchecked");
            AssertTrue(cbSafeEmpty.Checked, "Safe empty-text shortcut checkbox stayed checked");

            form.Close();
        });

        Test("StartupManager Task Scheduler XML allows battery, disables 72h limit, and repairs legacy tasks", () =>
        {
            const string exePath = @"C:\Program Files\Unchecky & Тест\UncheckyNG.exe";
            const string sid = "S-1-5-21-111111111-222222222-333333333-1001";
            var xml = StartupManager.BuildElevatedTaskXml(exePath, sid);
            AssertTrue(xml.Contains("encoding=\"utf-16\"", StringComparison.OrdinalIgnoreCase), "UTF-16 XML declaration present");

            var doc = XDocument.Parse(xml);
            XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
            var root = doc.Root!;
            AssertEq("1.2", (string?)root.Attribute("version") ?? "", "Task schema version 1.2");
            AssertEq(ns, root.Name.Namespace, "Task schema namespace");

            var trigger = root.Descendants(ns + "LogonTrigger").Single();
            AssertEq("true", trigger.Element(ns + "Enabled")?.Value ?? "", "LogonTrigger enabled");
            AssertEq("PT3S", trigger.Element(ns + "Delay")?.Value ?? "", "LogonTrigger 3s delay");
            AssertTrue(trigger.Element(ns + "UserId") is null, "LogonTrigger has no brittle UserId filter");

            var principal = root.Descendants(ns + "Principal").Single();
            AssertEq(sid, principal.Element(ns + "UserId")?.Value ?? "", "Principal UserId");
            AssertEq("InteractiveToken", principal.Element(ns + "LogonType")?.Value ?? "", "Principal InteractiveToken");
            AssertEq("HighestAvailable", principal.Element(ns + "RunLevel")?.Value ?? "", "Principal HighestAvailable");

            var settings = root.Element(ns + "Settings")!;
            AssertEq("false", settings.Element(ns + "DisallowStartIfOnBatteries")?.Value ?? "", "Runs on battery");
            AssertEq("false", settings.Element(ns + "StopIfGoingOnBatteries")?.Value ?? "", "Does not stop when unplugged");
            AssertEq("PT0S", settings.Element(ns + "ExecutionTimeLimit")?.Value ?? "", "No 72h execution limit");
            AssertEq("true", settings.Element(ns + "StartWhenAvailable")?.Value ?? "", "StartWhenAvailable enabled");
            AssertEq("false", settings.Element(ns + "IdleSettings")?.Element(ns + "StopOnIdleEnd")?.Value ?? "", "Does not stop on idle end");

            var exec = root.Descendants(ns + "Exec").Single();
            AssertEq($"\"{exePath}\"", exec.Element(ns + "Command")?.Value ?? "", "Command quoted and XML-escaped cleanly");
            AssertEq("--minimized", exec.Element(ns + "Arguments")?.Value ?? "", "Minimized argument");
            AssertEq(@"C:\Program Files\Unchecky & Тест", exec.Element(ns + "WorkingDirectory")?.Value ?? "", "WorkingDirectory unquoted");

            // Healthy XML must not trigger repair
            AssertFalse(StartupManager.NeedsTaskRepair(xml, exePath), "Healthy XML needs no repair");

            // Legacy schtasks /Create /SC ONLOGON XML must be detected for repair ONLY for the matching exe path
            const string legacyXml = """
                <?xml version="1.0" encoding="UTF-16"?>
                <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
                  <Principals>
                    <Principal id="Author">
                      <UserId>S-1-5-21-111111111-222222222-333333333-1001</UserId>
                      <LogonType>InteractiveToken</LogonType>
                      <RunLevel>HighestAvailable</RunLevel>
                    </Principal>
                  </Principals>
                  <Settings>
                    <DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries>
                    <StopIfGoingOnBatteries>true</StopIfGoingOnBatteries>
                  </Settings>
                  <Triggers>
                    <LogonTrigger>
                      <StartBoundary>2026-12-23T21:10:00</StartBoundary>
                    </LogonTrigger>
                  </Triggers>
                  <Actions Context="Author">
                    <Exec>
                      <Command>"C:\Program Files\UncheckyNG\UncheckyNG.exe"</Command>
                      <Arguments>--minimized</Arguments>
                    </Exec>
                  </Actions>
                </Task>
                """;
            AssertTrue(StartupManager.NeedsTaskRepair(legacyXml, @"C:\Program Files\UncheckyNG\UncheckyNG.exe"), "Legacy broken task detected for matching exe");
            AssertFalse(StartupManager.NeedsTaskRepair(legacyXml, @"C:\Dev\unchecky-ng\bin\UncheckyNG.exe"), "Dev build does not touch installed task");
        });

        Test("Minimized tray-only SetVisibleCore stays alive in Application.Run and restores cleanly", () =>
        {
            var handleWasCreatedWhileHidden = false;
            var stayedHiddenInitially = false;
            var invokeSucceededWhileHidden = false;
            var becameVisibleAfterShow = false;

            using var form = new HiddenStartupTestForm();
            var timer = new System.Windows.Forms.Timer { Interval = 50 };
            var step = 0;
            timer.Tick += (_, _) =>
            {
                step++;
                if (step == 1)
                {
                    handleWasCreatedWhileHidden = form.IsHandleCreated;
                    stayedHiddenInitially = !form.Visible;
                    form.BeginInvoke(() => invokeSucceededWhileHidden = true);
                }
                else if (step == 2)
                {
                    form.RestoreWindow();
                }
                else if (step == 3)
                {
                    becameVisibleAfterShow = form.Visible && form.ShowInTaskbar && form.WindowState == FormWindowState.Normal;
                    timer.Stop();
                    form.Close();
                }
            };
            timer.Start();
            Application.Run(form);
            timer.Dispose();

            AssertTrue(handleWasCreatedWhileHidden, "Handle created while suppressed hidden");
            AssertTrue(stayedHiddenInitially, "Initial show stayed hidden without flashing");
            AssertTrue(invokeSucceededWhileHidden, "BeginInvoke worked while hidden");
            AssertTrue(becameVisibleAfterShow, "RestoreWindow made form visible cleanly without ending Application.Run");
        });

        Test("English localization has zero Cyrillic across UiStrings, built-in rules, MainForm live switch, and SetupEngine", () =>
        {
            var cyrillicRx = new Regex(@"[\u0400-\u04FF]");

            // 1. Every property on UiStrings.English must be non-empty and contain zero Cyrillic
            foreach (var prop in typeof(UiStrings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.PropertyType != typeof(string))
                    continue;
                var enVal = (string?)prop.GetValue(UiStrings.English);
                var ruVal = (string?)prop.GetValue(UiStrings.Russian);
                AssertTrue(!string.IsNullOrWhiteSpace(enVal), $"UiStrings.English.{prop.Name} is non-empty");
                AssertTrue(!string.IsNullOrWhiteSpace(ruVal), $"UiStrings.Russian.{prop.Name} is non-empty");
                AssertFalse(cyrillicRx.IsMatch(enVal!), $"UiStrings.English.{prop.Name} has no Cyrillic ('{enVal}')");
            }

            // 2. Built-in blocked rule names and logged BlockProcess event texts localize cleanly in EN/RU while preserving custom names
            foreach (var r in DefaultRules.Create().BlockedApps)
            {
                var enName = UiStrings.English.FormatBlockedRuleName(r);
                AssertFalse(cyrillicRx.IsMatch(enName), $"Built-in block rule '{r.Id}' localized to EN ('{enName}')");

                var ev = new ScanEvent(DateTimeOffset.Now, "360se", 42, "", $"{r.Name} (360se11.1.1068.0.exe)", ControlAction.BlockProcess, true, false, "test");
                var enControl = UiStrings.English.FormatEventControlText(ev);
                AssertFalse(cyrillicRx.IsMatch(enControl), $"BlockProcess log control text '{r.Id}' localized to EN ('{enControl}')");
                AssertTrue(enControl.EndsWith("(360se11.1.1068.0.exe)", StringComparison.Ordinal), "Process suffix preserved in localized log text");

                var ruRoundTrip = UiStrings.Russian.FormatEventControlText(ev with { ControlText = enControl });
                AssertTrue(ruRoundTrip.StartsWith(UiStrings.Russian.FormatBlockedRuleName(r), StringComparison.Ordinal), "EN -> RU log text round-trip works");
            }
            var customRule = new BlockedAppRule { Id = "custom-1", Name = "My Custom App" };
            AssertEq("My Custom App", UiStrings.English.FormatBlockedRuleName(customRule), "Custom block rule name preserved");

            // 3. Live MainForm switching ru -> en updates every tab, column, button, label, checkbox, tray item, and built-in block row
            using (var mainForm = new MainForm(forceMinimized: true))
            {
                mainForm.SetLanguage("ru");
                AssertTrue(cyrillicRx.IsMatch(mainForm.Text), "MainForm switched to RU");

                mainForm.SetLanguage("en");
                AssertFalse(cyrillicRx.IsMatch(mainForm.Text), $"MainForm.Text in EN has no Cyrillic ('{mainForm.Text}')");

                var leaked = new List<string>();
                void Walk(Control parent)
                {
                    foreach (Control c in parent.Controls)
                    {
                        if (c is TextBox tb && tb.Multiline && tb.ReadOnly)
                        {
                            // Skip raw rules.json JSON preview (contains Russian installer detection regexes by design)
                            if (tb.Text.Contains("\"schemaVersion\"", StringComparison.Ordinal))
                                continue;
                        }
                        if (!string.IsNullOrWhiteSpace(c.Text) && cyrillicRx.IsMatch(c.Text))
                            leaked.Add($"{c.GetType().Name}: '{c.Text}'");

                        if (c is ListView lv)
                        {
                            foreach (ColumnHeader col in lv.Columns)
                            {
                                if (cyrillicRx.IsMatch(col.Text))
                                    leaked.Add($"ColumnHeader: '{col.Text}'");
                            }
                            if (lv.CheckBoxes)
                            {
                                foreach (ListViewItem item in lv.Items)
                                {
                                    foreach (ListViewItem.ListViewSubItem sub in item.SubItems)
                                    {
                                        if (cyrillicRx.IsMatch(sub.Text))
                                            leaked.Add($"BlockRuleSubItem: '{sub.Text}'");
                                    }
                                }
                            }
                        }

                        if (c.HasChildren)
                            Walk(c);
                    }
                }
                Walk(mainForm);
                AssertEq(0, leaked.Count, $"Zero Cyrillic controls in MainForm EN mode (leaked: {string.Join("; ", leaked)})");
            }

            // 3b. OfferWarningForm in EN mode has zero Cyrillic (both re-check and custom-revert variants)
            foreach (var sampleWarn in new[]
            {
                new ScanEvent(DateTimeOffset.Now, "demo_setup", 10, "Demo Setup", "Install optional toolbar", ControlAction.WarnRechecked, false, false, "test", ControlKey: "k1"),
                new ScanEvent(DateTimeOffset.Now, "msiexec", 11, "OpenOffice 4.1.17 - Installation Wizard", "Typical", ControlAction.WarnCustomReverted, false, false, "test", ControlKey: "k2")
            })
            {
                using var warnForm = new OfferWarningForm(sampleWarn, UiStrings.English, () => true);
                var leakedWarn = new List<string>();
                if (cyrillicRx.IsMatch(warnForm.Text)) leakedWarn.Add(warnForm.Text);
                void WalkWarn(Control parent)
                {
                    foreach (Control c in parent.Controls)
                    {
                        if (!string.IsNullOrWhiteSpace(c.Text) && cyrillicRx.IsMatch(c.Text))
                            leakedWarn.Add(c.Text);
                        if (c.HasChildren) WalkWarn(c);
                    }
                }
                WalkWarn(warnForm);
                AssertEq(0, leakedWarn.Count, $"Zero Cyrillic in OfferWarningForm ({sampleWarn.Action}) EN mode (leaked: {string.Join("; ", leakedWarn)})");
            }

            // 4. SetupEngine Install & Uninstall progress messages in English contain zero Cyrillic
            var tmpRoot = Path.Combine(Path.GetTempPath(), $"UncheckyNGLocSetup_{Guid.NewGuid():N}");
            var payloadSrc = Path.Combine(tmpRoot, "src");
            var payloadZip = Path.Combine(tmpRoot, "payload.zip");
            var installDir = Path.Combine(tmpRoot, "installed");
            Directory.CreateDirectory(payloadSrc);
            try
            {
                File.WriteAllBytes(Path.Combine(payloadSrc, "UncheckyNG.exe"), [0x4D, 0x5A, 0x90, 0x00]);
                ZipFile.CreateFromDirectory(payloadSrc, payloadZip);

                var progressMsgs = new List<string>();
                var syncProgress = new SyncProgress<(int Percent, string Message)>(p => progressMsgs.Add(p.Message));

                SetupEngine.Install(new InstallOptions
                {
                    InstallDir = installDir,
                    ExternalPayloadZip = payloadZip,
                    Language = "en",
                    CreateStartMenuShortcut = false,
                    CreateDesktopShortcut = false,
                    EnableAutostart = false,
                    ApplyHostsBlock = false,
                    CleanLegacySystemBlocks = false,
                    LaunchAfterInstall = false,
                    RegisterInWindows = false,
                    StopRunningInstances = false
                }, syncProgress);

                SetupEngine.Uninstall(new UninstallOptions
                {
                    InstallDir = installDir,
                    Language = "en",
                    RemoveHostsBlock = false,
                    RemoveUserData = false,
                    UnregisterFromWindows = false,
                    RemoveShortcuts = false,
                    RemoveAutostart = false,
                    StopRunningInstances = false,
                    ScheduleSelfDelete = false
                }, syncProgress);

                AssertTrue(progressMsgs.Count >= 4, "Captured SetupEngine progress messages");
                var leakedSetup = progressMsgs.Where(m => cyrillicRx.IsMatch(m)).ToList();
                AssertEq(0, leakedSetup.Count, $"SetupEngine EN progress has zero Cyrillic (leaked: {string.Join("; ", leakedSetup)})");
            }
            finally
            {
                try { Directory.Delete(tmpRoot, recursive: true); } catch { }
            }
        });

        Test("DotNetRuntimeHelper detects installed .NET 10 Desktop Runtime and validates Microsoft download URLs", () =>
        {
            var status = DotNetRuntimeHelper.DetectDesktopRuntimeX64(10);
            AssertTrue(status.IsInstalled && !string.IsNullOrWhiteSpace(status.InstalledVersion),
                $"Local .NET 10 Desktop Runtime detected ('{status.InstalledVersion}')");
            AssertTrue(DotNetRuntimeHelper.IsOfficialMicrosoftDownloadHost(new Uri(status.DownloadUrl)),
                "Official download URL passes Microsoft host validation");

            AssertEq("10.0.16", DotNetRuntimeHelper.FindHighestMatchingVersion(["8.0.14", "10.0.2", "10.0.16", "10.0.16-preview.1", "11.0.0"], 10) ?? "",
                "Selects highest stable .NET 10 version over prerelease and other majors");
            AssertEq("10.0.0-rc.2", DotNetRuntimeHelper.FindHighestMatchingVersion(["8.0.14", "10.0.0-rc.2"], 10) ?? "",
                "Falls back to prerelease when no stable .NET 10 exists");
            AssertTrue(DotNetRuntimeHelper.FindHighestMatchingVersion(["8.0.14", "9.0.5"], 10) is null,
                "Returns null when .NET 10 is absent");

            AssertTrue(DotNetRuntimeHelper.IsOfficialMicrosoftDownloadHost(new Uri("https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/10.0.16/windowsdesktop-runtime-10.0.16-win-x64.exe")),
                "builds.dotnet.microsoft.com allowed");
            AssertFalse(DotNetRuntimeHelper.IsOfficialMicrosoftDownloadHost(new Uri("http://builds.dotnet.microsoft.com/test.exe")),
                "Plain HTTP rejected");
            AssertFalse(DotNetRuntimeHelper.IsOfficialMicrosoftDownloadHost(new Uri("https://evil-microsoft.com.attacker.net/test.exe")),
                "Spoofed host rejected");
        });

        Test("All 32 original Unchecky languages load cleanly with valid placeholders, filters, live switching, and Hebrew RTL", () =>
        {
            AssertEq(32, LanguageCatalog.Supported.Count, "Exactly 32 supported languages matching original Unchecky");

            // Normalization & aliases
            AssertEq("zh-CN", LanguageCatalog.Normalize("zh-Hans"), "zh-Hans -> zh-CN");
            AssertEq("zh-CN", LanguageCatalog.Normalize("zh-SG"), "zh-SG -> zh-CN");
            AssertEq("zh-TW", LanguageCatalog.Normalize("zh-Hant-TW"), "zh-Hant-TW -> zh-TW");
            AssertEq("zh-TW", LanguageCatalog.Normalize("zh-HK"), "zh-HK -> zh-TW");
            AssertEq("pt-BR", LanguageCatalog.Normalize("pt_br"), "pt_br -> pt-BR");
            AssertEq("pt-BR", LanguageCatalog.Normalize("brazilianportuguese"), "Inno brazilianportuguese -> pt-BR");
            AssertEq("pt-PT", LanguageCatalog.Normalize("pt"), "pt -> pt-PT");
            AssertEq("nb", LanguageCatalog.Normalize("no-NO"), "no-NO -> nb");
            AssertEq("nb", LanguageCatalog.Normalize("nn-NO"), "nn-NO -> nb");
            AssertEq("he", LanguageCatalog.Normalize("iw-IL"), "Legacy iw-IL -> he");
            AssertEq("id", LanguageCatalog.Normalize("in-ID"), "Legacy in-ID -> id");
            AssertEq("uk", LanguageCatalog.Normalize("ua"), "ua -> uk");
            AssertEq("es", LanguageCatalog.Normalize("es-MX"), "es-MX -> es");
            AssertEq("en", LanguageCatalog.Normalize("xx-Unknown"), "Unknown -> en fallback");

            // Installer language resolution (23 Inno languages + 9 auto-detected OS languages)
            AssertEq("zh-CN", LanguageCatalog.ResolveInstallerLanguage("english-fallback", new System.Globalization.CultureInfo("zh-CN")),
                "english-fallback auto-detects zh-CN");
            AssertEq("vi", LanguageCatalog.ResolveInstallerLanguage("english-fallback", new System.Globalization.CultureInfo("vi-VN")),
                "english-fallback auto-detects vi");
            AssertEq("en", LanguageCatalog.ResolveInstallerLanguage("english-fallback", new System.Globalization.CultureInfo("ru-RU")),
                "english-fallback preserves explicit EN when Inno had RU");
            AssertEq("uk", LanguageCatalog.ResolveInstallerLanguage("uk", new System.Globalization.CultureInfo("en-US")),
                "Explicit uk honored");
            AssertEq("ja", LanguageCatalog.ResolveInstallerLanguage("auto", new System.Globalization.CultureInfo("ja-JP")),
                "auto detects ja-JP");

            var cyrillicRx = new Regex(@"[\u0400-\u04FF]");
            var cyrillicLocales = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ru", "uk", "bg" };
            var appAsm = typeof(UiStrings).Assembly;
            var stringProps = typeof(UiStrings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.PropertyType == typeof(string))
                .ToList();
            var builtInRules = DefaultRules.Create().BlockedApps;

            foreach (var info in LanguageCatalog.Supported)
            {
                var resName = $"UncheckyNG.App.Locales.{info.Code}.json";
                using var stream = appAsm.GetManifestResourceStream(resName);
                AssertTrue(stream is not null, $"Embedded locale JSON exists: {resName}");

                var rawMap = JsonSerializer.Deserialize<Dictionary<string, string>>(stream!);
                AssertTrue(rawMap is not null, $"Locale JSON parses cleanly: {info.Code}");
                AssertEq(stringProps.Count, rawMap!.Count, $"Locale '{info.Code}' defines all {stringProps.Count} UI keys");

                var t = UiStrings.For(info.Code);
                foreach (var prop in stringProps)
                {
                    var val = (string?)prop.GetValue(t);
                    AssertTrue(!string.IsNullOrWhiteSpace(val), $"{info.Code}.{prop.Name} is non-empty");
                    if (!cyrillicLocales.Contains(info.Code))
                        AssertFalse(cyrillicRx.IsMatch(val!), $"{info.Code}.{prop.Name} has zero leaked Cyrillic ('{val}')");
                }

                // Validate all string.Format templates execute cleanly
                _ = string.Format(t.HostsStatusFormat, "hosts", t.HostsStateUpToDate, 37, 37, t.HostsWriteYes, "");
                _ = string.Format(t.RecheckWarnBodyFormat, "setup.exe", "Offer");
                _ = string.Format(t.CustomRevertWarnBodyFormat, "setup.exe", "Express");
                _ = string.Format(t.ScanDoneFormat, 3);
                _ = string.Format(t.BlocksSysFoundHeader, 2);
                _ = string.Format(t.BlocksSysDoneFormat, 2, 0);
                _ = string.Format(t.BlocksRemoveDoneFormat, 1, 3, 2, 0);
                _ = string.Format(t.BlocksRemoveDryRunFormat, 1, 3, 2);
                _ = string.Format(t.LblVersionFormat, "1.0.3");
                _ = string.Format(t.UpdateUpToDateFormat, "1.0.3");
                _ = string.Format(t.UpdateCheckFailedFormat, "HTTP 503");
                _ = string.Format(t.UpdateBalloonFormat, "1.0.4", "1.0.3");
                _ = string.Format(t.UpdateAvailableHeaderFormat, "1.0.4", "1.0.3");
                _ = string.Format(t.UpdateAvailableBodyFormat, "UncheckyNG_Setup.exe", "2.8 MB");
                _ = string.Format(t.UpdateStatusDownloadingInstallerFormat, "50% (1.4 / 2.8 MB)");
                _ = string.Format(t.UpdateChecksumMismatchFormat, "AAA", "BBB");
                _ = string.Format(t.UpdateDownloadFailedFormat, "Timeout");

                var updateToast = t.FormatUpdateBalloonText(new UpdateReleaseInfo(
                    "v1.0.4", new Version(1, 0, 4, 0), new Version(1, 0, 3, 0), true,
                    UpdateChecker.ReleasesPageUrl, UpdateChecker.DefaultInstallerAssetName, null, 0, null, ""));
                AssertTrue(updateToast.Length <= 255, $"{info.Code} update toast fits <=255 chars ({updateToast.Length})");

                // Validate WinForms OpenFileDialog filter syntax
                using (var dlg = new OpenFileDialog())
                    dlg.Filter = t.BlocksFileDialogFilter;

                // Validate native Windows warning toast formatting stays within Win32 255-char szInfo limit and preserves click hint
                var longOfferText = new string('X', 150) + " Super Long Bundled Toolbar Offer";
                var recheckToast = t.FormatWarningBalloonText(new ScanEvent(DateTimeOffset.Now, "setup", 1, "Setup", longOfferText, ControlAction.WarnRechecked, false, false, "test", ControlKey: "k1"));
                var revertToast = t.FormatWarningBalloonText(new ScanEvent(DateTimeOffset.Now, "msiexec", 2, "Setup", longOfferText, ControlAction.WarnCustomReverted, false, false, "test", ControlKey: "k2"));
                AssertTrue(recheckToast.Length <= 255 && recheckToast.EndsWith(t.BalloonClickToUncheck, StringComparison.Ordinal),
                    $"{info.Code} re-check warning toast fits <=255 chars ({recheckToast.Length}) with click hint intact");
                AssertTrue(revertToast.Length <= 255 && revertToast.EndsWith(t.BalloonClickToRestoreCustom, StringComparison.Ordinal),
                    $"{info.Code} custom-revert warning toast fits <=255 chars ({revertToast.Length}) with click hint intact");

                // Validate built-in rule name localization & log event prefix replacement
                foreach (var r in builtInRules)
                {
                    var locName = t.FormatBlockedRuleName(r);
                    AssertTrue(!string.IsNullOrWhiteSpace(locName), $"{info.Code} formats built-in rule '{r.Id}'");
                    if (!cyrillicLocales.Contains(info.Code))
                        AssertFalse(cyrillicRx.IsMatch(locName), $"{info.Code} built-in rule '{r.Id}' has zero Cyrillic ('{locName}')");

                    var ev = new ScanEvent(DateTimeOffset.Now, "Yandex", 1, "", $"{r.Name} (Yandex.exe)", ControlAction.BlockProcess, true, false, "test");
                    var locEvent = t.FormatEventControlText(ev);
                    AssertTrue(locEvent.StartsWith(locName, StringComparison.Ordinal) && locEvent.EndsWith("(Yandex.exe)", StringComparison.Ordinal),
                        $"{info.Code} localizes BlockProcess event text for '{r.Id}'");
                }
            }

            // Live switching across multiple scripts + Hebrew RTL toggle
            using (var mainForm = new MainForm(forceMinimized: true))
            {
                mainForm.SetLanguage("de");
                AssertEq(UiStrings.For("de").AppTitle, mainForm.Text, "MainForm live switched to DE");
                AssertEq(RightToLeft.No, mainForm.RightToLeft, "DE is LTR");

                mainForm.SetLanguage("ja");
                AssertEq(UiStrings.For("ja").AppTitle, mainForm.Text, "MainForm live switched to JA");

                mainForm.SetLanguage("zh-CN");
                AssertEq(UiStrings.For("zh-CN").AppTitle, mainForm.Text, "MainForm live switched to zh-CN");

                mainForm.SetLanguage("he");
                AssertEq(UiStrings.For("he").AppTitle, mainForm.Text, "MainForm live switched to HE");
                AssertEq(RightToLeft.Yes, mainForm.RightToLeft, "HE enables RTL");
                AssertTrue(mainForm.RightToLeftLayout, "HE enables RightToLeftLayout");

                mainForm.SetLanguage("en");
                AssertEq(RightToLeft.No, mainForm.RightToLeft, "Switching back to EN restores LTR");
                AssertFalse(mainForm.RightToLeftLayout, "Switching back to EN disables RightToLeftLayout");
            }
        });

        Test("Multilingual installer detection rules (DE, FR, ES, PL, UK, ZH, JA, KO, HE)", () =>
        {
            AssertTrue(classifier.IsInstallerWindow(new(1, 10, "app", "#32770", "App Installationsassistent")), "DE title");
            AssertTrue(classifier.IsInstallerWindow(new(2, 11, "app", "#32770", "Assistant d'installation")), "FR title");
            AssertTrue(classifier.IsInstallerWindow(new(3, 12, "app", "#32770", "Встановлення MyApp")), "UK title");
            AssertTrue(classifier.IsInstallerWindow(new(4, 13, "app", "#32770", "MyApp 安装向导")), "ZH title");
            AssertTrue(classifier.IsInstallerWindow(new(5, 14, "app", "#32770", "MyApp インストール")), "JA title");
            AssertTrue(classifier.IsInstallerWindow(new(6, 15, "app", "#32770", "MyApp 설치")), "KO title");

            var win = new WindowCandidate(20, 300, "demo_setup", "TWizardForm", "Demo Setup");

            // Guards protect localized EULAs, desktop shortcuts, and opt-outs
            AssertAction(classifier, win, CheckBox("Ich akzeptiere die Lizenzvereinbarung"), ControlAction.None, "DE EULA safe");
            AssertAction(classifier, win, CheckBox("J'accepte le contrat de licence"), ControlAction.None, "FR EULA safe");
            AssertAction(classifier, win, CheckBox("Akceptuję umowę licencyjną"), ControlAction.None, "PL EULA safe");
            AssertAction(classifier, win, CheckBox("我同意许可协议"), ControlAction.None, "ZH EULA safe");
            AssertAction(classifier, win, CheckBox("使用許諾契約に同意する"), ControlAction.None, "JA EULA safe");
            AssertAction(classifier, win, CheckBox("Desktopverknüpfung erstellen"), ControlAction.None, "DE desktop shortcut safe");
            AssertAction(classifier, win, CheckBox("Créer un raccourci sur le bureau"), ControlAction.None, "FR desktop shortcut safe");
            AssertAction(classifier, win, CheckBox("创建桌面快捷方式"), ControlAction.None, "ZH desktop shortcut safe");
            AssertAction(classifier, win, CheckBox("Nein, danke — Symbolleiste nicht installieren"), ControlAction.None, "DE opt-out safe");
            AssertAction(classifier, win, CheckBox("Ne pas installer la barre d'outils"), ControlAction.None, "FR opt-out safe");
            AssertAction(classifier, win, CheckBox("不安装工具栏"), ControlAction.None, "ZH opt-out safe");

            // Localized offers are unchecked
            AssertAction(classifier, win, CheckBox("Kostenlose Symbolleiste installieren"), ControlAction.Uncheck, "DE toolbar offer");
            AssertAction(classifier, win, CheckBox("Installer la barre d'outils gratuite"), ControlAction.Uncheck, "FR toolbar offer");
            AssertAction(classifier, win, CheckBox("Zainstaluj pasek narzędzi i ustaw stronę startową"), ControlAction.Uncheck, "PL toolbar offer");
            AssertAction(classifier, win, CheckBox("Встановити панель інструментів"), ControlAction.Uncheck, "UK toolbar offer");
            AssertAction(classifier, win, CheckBox("安装工具栏并设为首页"), ControlAction.Uncheck, "ZH toolbar/homepage offer");
            AssertAction(classifier, win, CheckBox("ツールバーをインストールしてホームページに設定"), ControlAction.Uncheck, "JA toolbar/homepage offer");
            AssertAction(classifier, win, CheckBox("툴바 설치 및 시작 페이지 설정"), ControlAction.Uncheck, "KO toolbar/homepage offer");

            // Localized Express -> Custom radio selection
            var customDe = new ControlCandidate("rde", ControlKind.RadioButton, "Benutzerdefinierte Installation", false, true, true, 1, "Button", ["Schnellinstallation (empfohlen)", "Benutzerdefinierte Installation"], true);
            var customFr = new ControlCandidate("rfr", ControlKind.RadioButton, "Installation personnalisée", false, true, true, 2, "Button", ["Installation rapide", "Installation personnalisée"], true);
            var customZh = new ControlCandidate("rzh", ControlKind.RadioButton, "自定义安装", false, true, true, 3, "Button", ["快速安装", "自定义安装"], true);
            AssertEq(ControlAction.SelectCustomOption, classifier.ClassifyControl(win, customDe).Action, "DE Express -> Custom");
            AssertEq(ControlAction.SelectCustomOption, classifier.ClassifyControl(win, customFr).Action, "FR Express -> Custom");
            AssertEq(ControlAction.SelectCustomOption, classifier.ClassifyControl(win, customZh).Action, "ZH Express -> Custom");
        });

        Test("OfferWarningForm placement anchors beside installer and avoids Windows bottom-right toast zone", () =>
        {
            var wa = new Rectangle(0, 0, 1920, 1040);
            var toastZone = new Rectangle(wa.Right - 420, wa.Bottom - 260, 420, 260);
            var popupSize = new Size(526, 299);

            // 1. Centered installer (e.g. OpenOffice): popup appears cleanly to the right, clear of both installer and Windows toast zone
            var centeredInstaller = new Rectangle(700, 320, 520, 400);
            var p1 = OfferWarningForm.ComputeSafeLocation(centeredInstaller, popupSize, wa, wa, 0);
            var r1 = new Rectangle(p1, popupSize);
            AssertFalse(r1.IntersectsWith(centeredInstaller), "Popup does not cover centered installer");
            AssertFalse(r1.IntersectsWith(toastZone), "Popup beside centered installer stays clear of Windows toast zone");

            // 2. Installer sitting right in bottom-right corner: popup moves left/up and never overlaps Windows toast zone
            var bottomRightInstaller = new Rectangle(1380, 620, 520, 400);
            var p2 = OfferWarningForm.ComputeSafeLocation(bottomRightInstaller, popupSize, wa, wa, 0);
            var r2 = new Rectangle(p2, popupSize);
            AssertFalse(r2.IntersectsWith(toastZone), "Popup for bottom-right installer avoids Windows toast zone");

            // 3. No installer rect: falls back to top-right corner, completely clear of bottom-right Windows toasts
            var p3 = OfferWarningForm.ComputeSafeLocation(null, popupSize, wa, wa, 0);
            var r3 = new Rectangle(p3, popupSize);
            AssertTrue(r3.Top == 16 && r3.Right == wa.Right - 16, "Fallback places popup at top-right");
            AssertFalse(r3.IntersectsWith(toastZone), "Top-right fallback avoids Windows toast zone");
        });

        Test("WinEventTrigger reacts to new installer page and re-check far faster than 5000ms polling interval", () =>
        {
            var testRules = DefaultRules.Create();
            testRules.ExcludedProcesses.Remove("UncheckyNG.Tests");
            var testScanner = new WindowScanner(new InstallerClassifier(testRules));
            var tmpLog = Path.Combine(Path.GetTempPath(), $"UncheckyNGWinEvt_{Guid.NewGuid():N}.jsonl");
            var settings = new AppSettings
            {
                ProtectionEnabled = true,
                DryRun = false,
                ScanIntervalMs = 5000 // Polling timer intentionally slow (5s) — only WinEventTrigger can react quickly
            };

            var observed = new List<ScanEvent>();
            var observedLock = new object();
            using var engine = new WatchEngine(
                testScanner,
                new ActivityLog(tmpLog),
                () => settings,
                blocker: null,
                enableWinEventTrigger: true,
                includeOwnProcessInWinEvents: true);
            engine.EventDetected += ev => { lock (observedLock) observed.Add(ev); };

            try
            {
                engine.Start();
                // Wait briefly so the initial startup ScanOnce completes before opening the test installer.
                Thread.Sleep(150);

                using var form = new Form
                {
                    Text = "FastTest Setup Wizard",
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(120, 120),
                    Size = new Size(420, 180),
                    ShowInTaskbar = false,
                    Opacity = 0.01
                };
                var cbOffer = new CheckBox { Text = "Install optional Search Toolbar", Checked = true, FlatStyle = FlatStyle.System, Location = new Point(12, 12), Width = 360 };
                var rbExpress = new RadioButton { Text = "Express install (recommended)", Checked = true, FlatStyle = FlatStyle.System, Location = new Point(12, 46), Width = 360 };
                var rbCustom = new RadioButton { Text = "Custom install", Checked = false, FlatStyle = FlatStyle.System, Location = new Point(12, 74), Width = 360 };
                form.Controls.AddRange([cbOffer, rbExpress, rbCustom]);

                var swOpen = System.Diagnostics.Stopwatch.StartNew();
                form.Show();
                var openDeadline = DateTime.UtcNow.AddSeconds(2.5);
                while ((cbOffer.Checked || !rbCustom.Checked) && DateTime.UtcNow < openDeadline)
                {
                    Application.DoEvents();
                    MsgWaitForMultipleObjects(0, 0, false, 10, QS_ALLINPUT);
                }
                swOpen.Stop();
                AssertFalse(cbOffer.Checked, $"WinEventTrigger unchecked offer rapidly ({swOpen.ElapsedMilliseconds}ms)");
                AssertTrue(rbCustom.Checked, $"WinEventTrigger switched to Custom rapidly ({swOpen.ElapsedMilliseconds}ms)");
                AssertTrue(swOpen.ElapsedMilliseconds < 2500, $"Initial reaction ({swOpen.ElapsedMilliseconds}ms) beat 5000ms poll timer");

                // Now simulate user re-checking the offer — EVENT_OBJECT_STATECHANGE should emit WarnRechecked rapidly
                var swRecheck = System.Diagnostics.Stopwatch.StartNew();
                cbOffer.Checked = true;
                var recheckDeadline = DateTime.UtcNow.AddSeconds(2.5);
                bool gotRecheckWarn = false;
                while (!gotRecheckWarn && DateTime.UtcNow < recheckDeadline)
                {
                    Application.DoEvents();
                    lock (observedLock)
                        gotRecheckWarn = observed.Any(e => e.Action == ControlAction.WarnRechecked);
                    if (!gotRecheckWarn)
                        MsgWaitForMultipleObjects(0, 0, false, 10, QS_ALLINPUT);
                }
                swRecheck.Stop();
                AssertTrue(gotRecheckWarn, $"WinEventTrigger detected re-check rapidly ({swRecheck.ElapsedMilliseconds}ms)");
                Console.WriteLine($"    [INFO] Measured WinEventTrigger latency: open+uncheck={swOpen.ElapsedMilliseconds}ms, recheck-warn={swRecheck.ElapsedMilliseconds}ms");
                form.Close();
            }
            finally
            {
                engine.StopAsync().GetAwaiter().GetResult();
                try { if (File.Exists(tmpLog)) File.Delete(tmpLog); } catch { }
            }
        });

        Test("UAC elevation defaults to Administrator, respects in-app toggle, and WiX MSI installer stays pure", () =>
        {
            var repoRoot = FindRepoRoot();
            AssertTrue(!string.IsNullOrEmpty(repoRoot), "Located repository root");

            // Admin UAC mode must be ON by default, while manifest stays asInvoker so the user can toggle UAC off
            // and shortcut clicks can wake an already-running tray instance without triggering UAC.
            var defaultSettings = new AppSettings();
            AssertTrue(defaultSettings.RunAsAdministrator, "AppSettings.RunAsAdministrator defaults to true");
            AssertTrue(UncheckyNG.App.Program.ShouldAutoElevate(defaultSettings, isElevated: false, []), "Auto-elevates on normal non-admin launch by default");
            AssertTrue(UncheckyNG.App.Program.ShouldAutoElevate(defaultSettings, isElevated: false, ["--minimized"]), "Auto-elevates minimized launch when RunAsAdministrator is enabled");
            AssertFalse(UncheckyNG.App.Program.ShouldAutoElevate(defaultSettings, isElevated: true, []), "Does not re-elevate when already Administrator");
            AssertFalse(UncheckyNG.App.Program.ShouldAutoElevate(defaultSettings, isElevated: false, ["--elevated-restart"]), "Does not loop when --elevated-restart is set");
            AssertFalse(UncheckyNG.App.Program.ShouldAutoElevate(defaultSettings, isElevated: false, ["--no-uac"]), "Respects --no-uac override");
            AssertFalse(UncheckyNG.App.Program.ShouldAutoElevate(defaultSettings, isElevated: false, ["--help"]), "Does not elevate CLI --help");
            AssertFalse(UncheckyNG.App.Program.ShouldAutoElevate(new AppSettings { RunAsAdministrator = false }, isElevated: false, []), "Does not request UAC when toggle is disabled");

            var manifestPath = Path.Combine(repoRoot!, "src", "UncheckyNG.App", "app.manifest");
            AssertTrue(File.Exists(manifestPath), "src/UncheckyNG.App/app.manifest exists");
            var manifestXml = File.ReadAllText(manifestPath);
            AssertTrue(manifestXml.Contains("level=\"asInvoker\"", StringComparison.Ordinal), "app.manifest uses asInvoker so UAC toggle and zero-UAC shortcut wake-up work");

            var builtAppExe = Path.Combine(AppContext.BaseDirectory, "UncheckyNG.exe");
            if (!File.Exists(builtAppExe))
            {
                var configDir = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))?.Parent?.Name ?? "Release";
                builtAppExe = Path.Combine(repoRoot!, "src", "UncheckyNG.App", "bin", configDir, "net10.0-windows", "UncheckyNG.exe");
            }
            AssertTrue(File.Exists(builtAppExe), $"Built UncheckyNG.exe exists ({builtAppExe})");
            var exeText = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(builtAppExe));
            AssertTrue(exeText.Contains("level=\"asInvoker\"", StringComparison.Ordinal), "Built UncheckyNG.exe embeds asInvoker manifest");

            var wxsPath = Path.Combine(repoRoot!, "installer", "UncheckyNG.wxs");
            AssertTrue(File.Exists(wxsPath), "installer/UncheckyNG.wxs exists");
            var wxsText = File.ReadAllText(wxsPath);
            AssertTrue(wxsText.Contains("Scope=\"perMachine\"", StringComparison.Ordinal), "MSI installer uses perMachine scope");
            AssertTrue(wxsText.Contains("AllowSameVersionUpgrades=\"yes\"", StringComparison.Ordinal), "MSI installer supports clean upgrades");
            AssertTrue(wxsText.Contains("WixUI_FeatureTree", StringComparison.Ordinal), "MSI installer uses standard WixUI_FeatureTree");
            AssertTrue(wxsText.Contains("Id=\"LaunchAppCA\"", StringComparison.Ordinal), "MSI installer provides Finish-screen launch action");
            AssertFalse(wxsText.Contains("WixToolset.Util", StringComparison.OrdinalIgnoreCase), "MSI stays pure without native C++ custom-action DLLs");
        });

        Test("UpdateChecker parses GitHub Releases JSON (MSI preferred + legacy EXE fallback), validates URLs, verifies SHA-256, and rejects tampering", () =>
        {
            AssertTrue(UpdateChecker.TryParseVersion("v1.0.3", out var v103), "Parse v1.0.3");
            AssertTrue(UpdateChecker.TryParseVersion("1.0.2+abc123", out var v102), "Parse 1.0.2+abc123");
            AssertTrue(UpdateChecker.TryParseVersion("1.0.2.0", out var v102Full), "Parse 1.0.2.0");
            AssertTrue(UpdateChecker.IsNewerVersion(v102, v103), "1.0.3 > 1.0.2");
            AssertFalse(UpdateChecker.IsNewerVersion(v102, v102Full), "1.0.2 == 1.0.2.0");
            AssertFalse(UpdateChecker.IsNewerVersion(v103, v102), "1.0.2 is not newer than 1.0.3");

            AssertTrue(UpdateChecker.IsTrustedAssetUrl("https://github.com/mrtag-oss/unchecky-ng/releases/download/v1.0.10/UncheckyNG_Setup.msi"), "Official GitHub MSI asset HTTPS URL allowed");
            AssertTrue(UpdateChecker.IsTrustedAssetUrl("https://github.com/mrtag-oss/unchecky-ng/releases/download/v1.0.3/UncheckyNG_Setup.exe"), "Official GitHub EXE asset HTTPS URL allowed");
            AssertFalse(UpdateChecker.IsTrustedAssetUrl("http://github.com/mrtag-oss/unchecky-ng/releases/download/v1.0.10/UncheckyNG_Setup.msi"), "Plain HTTP asset URL rejected");
            AssertFalse(UpdateChecker.IsTrustedAssetUrl("https://github.com/attacker/unchecky-ng/releases/download/v1.0.10/UncheckyNG_Setup.msi"), "Foreign repo URL rejected");
            AssertFalse(UpdateChecker.IsTrustedAssetUrl("https://evil.example/UncheckyNG_Setup.msi"), "Untrusted host rejected");

            var samplePayload = System.Text.Encoding.UTF8.GetBytes("D0CF11E0_FAKE_MSI_INSTALLER_PAYLOAD_1234567890");
            var sampleSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(samplePayload));
            var sampleShaLower = sampleSha.ToLowerInvariant();

            AssertTrue(UpdateChecker.TryParseExpectedSha256($"\uFEFF{sampleShaLower}  UncheckyNG_Setup.msi\r\n", "UncheckyNG_Setup.msi", out var parsedSha), "Parse standard two-space SHA256SUMS.txt with BOM");
            AssertEq(sampleSha, parsedSha, "Parsed SHA-256 normalized to uppercase");
            AssertTrue(UpdateChecker.TryParseExpectedSha256($"{sampleSha} *release/UncheckyNG_Setup.msi", "UncheckyNG_Setup.msi", out var parsedBinarySha), "Parse binary-mode *path SHA256SUMS.txt");
            AssertEq(sampleSha, parsedBinarySha, "Binary-mode SHA-256 matches");
            AssertFalse(UpdateChecker.TryParseExpectedSha256("deadbeef  UncheckyNG_Setup.msi", "UncheckyNG_Setup.msi", out _), "Short invalid hash rejected");

            var msiUrl = "https://github.com/mrtag-oss/unchecky-ng/releases/download/v1.0.10/UncheckyNG_Setup.msi";
            var legacyExeUrl = "https://github.com/mrtag-oss/unchecky-ng/releases/download/v1.0.10/UncheckyNG_Setup.exe";
            var checksumsUrl = "https://github.com/mrtag-oss/unchecky-ng/releases/download/v1.0.10/SHA256SUMS.txt";
            var releaseJson = $$"""
            {
              "tag_name": "v1.0.10",
              "draft": false,
              "prerelease": false,
              "html_url": "https://github.com/mrtag-oss/unchecky-ng/releases/tag/v1.0.10",
              "body": "Native MSI installer",
              "assets": [
                { "name": "UncheckyNG_Setup.exe", "size": 999999, "browser_download_url": "{{legacyExeUrl}}" },
                { "name": "UncheckyNG_Setup.msi", "size": {{samplePayload.Length}}, "browser_download_url": "{{msiUrl}}" },
                { "name": "SHA256SUMS.txt", "size": 90, "browser_download_url": "{{checksumsUrl}}" }
              ]
            }
            """;

            var parsed = UpdateChecker.ParseLatestReleaseJson(releaseJson, new Version(1, 0, 9, 0));
            AssertTrue(parsed.Success && parsed.Release is not null, "Valid release JSON parsed");
            AssertTrue(parsed.Release!.IsUpdateAvailable, "v1.0.10 is newer than 1.0.9");
            AssertEq("UncheckyNG_Setup.msi", parsed.Release.InstallerFileName, "Prefers UncheckyNG_Setup.msi over legacy .exe");
            AssertEq(msiUrl, parsed.Release.InstallerDownloadUrl ?? "", "MSI URL extracted");
            AssertEq(checksumsUrl, parsed.Release.ChecksumsDownloadUrl ?? "", "SHA256SUMS.txt URL extracted");

            // Legacy EXE-only release still parses cleanly for backward compatibility
            var legacyOnlyJson = $$"""
            {
              "tag_name": "v1.0.9",
              "draft": false,
              "prerelease": false,
              "html_url": "https://github.com/mrtag-oss/unchecky-ng/releases/tag/v1.0.9",
              "assets": [
                { "name": "UncheckyNG_Setup.exe", "size": 12345, "browser_download_url": "{{legacyExeUrl}}" },
                { "name": "SHA256SUMS.txt", "size": 90, "browser_download_url": "{{checksumsUrl}}" }
              ]
            }
            """;
            var parsedLegacy = UpdateChecker.ParseLatestReleaseJson(legacyOnlyJson, new Version(1, 0, 8, 0));
            AssertTrue(parsedLegacy.Success && parsedLegacy.Release is not null, "Legacy EXE-only release parsed");
            AssertEq("UncheckyNG_Setup.exe", parsedLegacy.Release!.InstallerFileName, "Legacy fallback selects UncheckyNG_Setup.exe");

            var sameVer = UpdateChecker.ParseLatestReleaseJson(releaseJson, new Version(1, 0, 10, 0));
            AssertTrue(sameVer.Success && !sameVer.Release!.IsUpdateAvailable, "v1.0.10 is up to date when running 1.0.10");

            var draftRes = UpdateChecker.ParseLatestReleaseJson("""{"tag_name":"v1.0.11","draft":true,"prerelease":false}""", new Version(1, 0, 9, 0));
            AssertFalse(draftRes.Success, "Draft releases rejected");

            var tmpDir = Path.Combine(Path.GetTempPath(), $"UncheckyNGUpdateTest_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpDir);
            try
            {
                // 1. Valid MSI download + exact SHA-256 match
                var stages = new List<UpdateDownloadStage>();
                using (var okClient = new HttpClient(new MockUpdateHttpHandler(
                    $"{sampleSha}  UncheckyNG_Setup.msi\r\n",
                    samplePayload,
                    new Uri("https://objects.githubusercontent.com/github-production-release-asset/test"))))
                {
                    var res = UpdateChecker.DownloadAndVerifyUpdateAsync(
                        parsed.Release,
                        progress: new SyncProgress<UpdateDownloadProgress>(p => stages.Add(p.Stage)),
                        destinationDir: tmpDir,
                        httpClient: okClient).GetAwaiter().GetResult();

                    AssertTrue(res.Success, $"Verified MSI download succeeded ({res.ErrorMessage})");
                    AssertFalse(res.ChecksumMismatch, "No checksum mismatch on valid file");
                    AssertEq(sampleSha, res.ActualSha256 ?? "", "Actual SHA-256 matches expected");
                    AssertTrue(!string.IsNullOrEmpty(res.InstallerPath) && res.InstallerPath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) && File.Exists(res.InstallerPath), "Verified .msi installer saved to disk");
                    AssertTrue(stages.Contains(UpdateDownloadStage.DownloadingChecksums), "Reported checksum download stage");
                    AssertTrue(stages.Contains(UpdateDownloadStage.DownloadingInstaller), "Reported installer download stage");
                    AssertTrue(stages.Contains(UpdateDownloadStage.VerifyingSha256), "Reported SHA-256 verification stage");
                    AssertTrue(stages.Contains(UpdateDownloadStage.Completed), "Reported completion stage");
                    File.Delete(res.InstallerPath!);
                }

                // 2. Tampered download -> SHA-256 mismatch -> file immediately deleted
                var tamperedPayload = System.Text.Encoding.UTF8.GetBytes("TAMPERED_MSI_PAYLOAD_DO_NOT_RUN");
                using (var badClient = new HttpClient(new MockUpdateHttpHandler(
                    $"{sampleSha}  UncheckyNG_Setup.msi\r\n",
                    tamperedPayload,
                    new Uri("https://objects.githubusercontent.com/github-production-release-asset/test"))))
                {
                    var badRes = UpdateChecker.DownloadAndVerifyUpdateAsync(
                        parsed.Release,
                        destinationDir: tmpDir,
                        httpClient: badClient).GetAwaiter().GetResult();

                    AssertFalse(badRes.Success, "Tampered download rejected");
                    AssertTrue(badRes.ChecksumMismatch, "ChecksumMismatch flag set on tampered file");
                    AssertEq(0, Directory.GetFiles(tmpDir).Length, "No unverified or .part files left on disk after SHA-256 mismatch");
                }

                // 3. Missing SHA256SUMS.txt asset -> refused
                var noChecksumRelease = parsed.Release with { ChecksumsDownloadUrl = null };
                var noChecksumRes = UpdateChecker.DownloadAndVerifyUpdateAsync(noChecksumRelease, destinationDir: tmpDir).GetAwaiter().GetResult();
                AssertFalse(noChecksumRes.Success, "Refuses to download installer when SHA256SUMS.txt is absent");

                // 4. Untrusted redirect target -> refused
                using (var evilRedirectClient = new HttpClient(new MockUpdateHttpHandler(
                    $"{sampleSha}  UncheckyNG_Setup.msi\r\n",
                    samplePayload,
                    new Uri("https://evil.example/UncheckyNG_Setup.msi"))))
                {
                    var evilRes = UpdateChecker.DownloadAndVerifyUpdateAsync(
                        parsed.Release,
                        destinationDir: tmpDir,
                        httpClient: evilRedirectClient).GetAwaiter().GetResult();
                    AssertFalse(evilRes.Success, "Untrusted redirect host rejected");
                    AssertEq(0, Directory.GetFiles(tmpDir).Length, "No file written on untrusted redirect");
                }
            }
            finally
            {
                try { Directory.Delete(tmpDir, recursive: true); } catch { }
            }
        });

        Test("SingleInstanceActivator and WmShowExistingWindow restore hidden MainForm from tray cleanly", () =>
        {
            var uniqueEvent = $@"Local\UncheckyNG.TestActivate.{Guid.NewGuid():N}";
            var stayedHiddenInitially = false;
            var signaled = false;
            var restoredByShortcutEvent = false;
            var restoredByTrayClick = false;
            var restoredByWmFallback = false;
            Exception? threadEx = null;

            // Run Application.Run(MainForm) on a dedicated STA thread so its Application.ExitThread()
            // and ApplicationContext WM_QUIT never leak into subsequent WinForms tests on the main thread.
            var staThread = new Thread(() =>
            {
                try
                {
                    using var form = new MainForm(forceMinimized: true);
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-2400, -2400);

                    using var activator = new SingleInstanceActivator(() =>
                    {
                        try
                        {
                            if (!form.IsDisposed && form.IsHandleCreated)
                                form.BeginInvoke(form.ShowAndActivate);
                        }
                        catch { }
                    }, uniqueEvent);

                    var stage = 0;
                    var timer = new System.Windows.Forms.Timer { Interval = 90 };
                    timer.Tick += (_, _) =>
                    {
                        stage++;
                        if (stage == 1)
                        {
                            stayedHiddenInitially = !form.Visible;
                            signaled = SingleInstanceActivator.SignalExistingInstance(uniqueEvent, allowBroadcastFallback: false);
                        }
                        else if (stage == 4)
                        {
                            restoredByShortcutEvent = form.Visible && form.ShowInTaskbar && form.WindowState != FormWindowState.Minimized;
                            // Hide back to tray and restore via tray click path (ShowAndActivate)
                            form.Hide();
                            form.ShowInTaskbar = false;
                            form.ShowAndActivate();
                        }
                        else if (stage == 6)
                        {
                            restoredByTrayClick = form.Visible && form.ShowInTaskbar && form.WindowState != FormWindowState.Minimized;
                            // Hide back to tray and test cross-UIPI WM fallback path
                            form.Hide();
                            form.ShowInTaskbar = false;
                            PostMessageW(form.Handle, (uint)SingleInstanceActivator.WmShowExistingWindow, 0, 0);
                        }
                        else if (stage >= 9)
                        {
                            restoredByWmFallback = form.Visible && form.ShowInTaskbar && form.WindowState != FormWindowState.Minimized;
                            timer.Stop();
                            Application.ExitThread();
                        }
                    };
                    timer.Start();
                    Application.Run(form);
                    timer.Dispose();
                }
                catch (Exception ex)
                {
                    threadEx = ex;
                }
            })
            { IsBackground = true };
            staThread.SetApartmentState(ApartmentState.STA);
            staThread.Start();
            AssertTrue(staThread.Join(TimeSpan.FromSeconds(15)), "SingleInstanceActivator STA UI test completed within 15s");
            if (threadEx is not null)
                throw threadEx;

            AssertTrue(stayedHiddenInitially, "MainForm started hidden in tray");
            AssertTrue(signaled, "SignalExistingInstance reached running activator event");
            AssertTrue(restoredByShortcutEvent, "Shortcut launch (SingleInstanceActivator) opened hidden MainForm");
            AssertTrue(restoredByTrayClick, "Tray click (ShowAndActivate) restored MainForm after closing to tray");
            AssertTrue(restoredByWmFallback, "WmShowExistingWindow fallback restored hidden MainForm");
        });

        Test("BlockedAppRemover protects system paths, builds silent uninstall commands, and removes blocked apps/installers cleanly", () =>
        {
            // 1. Strict system & root folder protection
            AssertTrue(BlockedAppRemover.IsProtectedDirectory(@"C:\"), "Drive root protected");
            AssertTrue(BlockedAppRemover.IsProtectedDirectory(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), "Windows dir protected");
            AssertTrue(BlockedAppRemover.IsProtectedDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32")), "System32 protected");
            AssertTrue(BlockedAppRemover.IsProtectedDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)), "Program Files root protected");
            AssertTrue(BlockedAppRemover.IsProtectedDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "UserProfile root protected");
            AssertTrue(BlockedAppRemover.IsProtectedDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")), "Downloads root protected");
            AssertTrue(BlockedAppRemover.IsProtectedDirectory(SettingsStore.GetAppDataDir()), "UncheckyNG data dir protected");

            AssertFalse(BlockedAppRemover.IsSafeToDeleteFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "msiexec.exe")), "msiexec.exe never deletable");
            AssertFalse(BlockedAppRemover.IsSafeToDeleteFile(Path.Combine(AppContext.BaseDirectory, "UncheckyNG.exe")), "UncheckyNG.exe never deletable");
            AssertFalse(BlockedAppRemover.IsSafeToDeleteFile(@"C:\Users\Public\Documents\notes.txt"), "Non-executable .txt rejected");

            // 2. MSI path extraction & silent uninstaller conversion
            AssertEq(@"C:\Temp\My Downloads\MAX.msi",
                BlockedAppRemover.ExtractMsiPathFromCommandLine("""msiexec.exe /i "C:\Temp\My Downloads\MAX.msi" /qn""") ?? "",
                "Extract quoted MSI path");
            AssertEq(@"C:\Downloads\MAX.msi",
                BlockedAppRemover.ExtractMsiPathFromCommandLine(@"msiexec /i C:\Downloads\MAX.msi") ?? "",
                "Extract unquoted MSI path");

            var msiCmd = BlockedAppRemover.BuildSilentUninstallCommand(null, "MsiExec.exe /I{12345678-1234-1234-1234-1234567890AB}");
            AssertTrue(msiCmd.HasValue && msiCmd.Value.FileName == "msiexec.exe" &&
                       msiCmd.Value.Arguments == "/X{12345678-1234-1234-1234-1234567890AB} /qn /norestart",
                "MSI /I converted to silent /X");

            var innoCmd = BlockedAppRemover.BuildSilentUninstallCommand(null, """"C:\Program Files\Demo\unins000.exe"""");
            AssertTrue(innoCmd.HasValue && innoCmd.Value.Arguments.Contains("/VERYSILENT", StringComparison.OrdinalIgnoreCase),
                "Inno uninstaller gets /VERYSILENT");

            // 2b. Windows Service / Scheduled Task matching safely catches Yandex service_update.exe and rejects system services
            var yandexRule = DefaultRules.Create().BlockedApps.First(r => r.Id == "yandex-browser");
            AssertTrue(
                BlockedAppRemover.ServiceOrTaskCommandMatchesBlockedRule(
                    yandexRule,
                    @"""C:\Program Files (x86)\Yandex\YandexBrowser\24.10.0\service_update.exe"" --run-as-service",
                    null,
                    null),
                "Matches YandexBrowser service_update.exe service ImagePath");
            AssertTrue(
                BlockedAppRemover.ServiceOrTaskCommandMatchesBlockedRule(
                    yandexRule,
                    @"""C:\ProgramData\Yandex\Updater\service_update.exe"" /service",
                    null,
                    null),
                "Matches ProgramData Yandex service_update.exe");
            AssertFalse(
                BlockedAppRemover.ServiceOrTaskCommandMatchesBlockedRule(
                    yandexRule,
                    @"C:\Windows\System32\svchost.exe -k netsvcs",
                    null,
                    null),
                "Never matches Windows svchost.exe service");
            AssertFalse(
                BlockedAppRemover.ServiceOrTaskCommandMatchesBlockedRule(
                    yandexRule,
                    @"\SystemRoot\System32\drivers\afd.sys",
                    null,
                    null),
                "Never matches kernel drivers");
            AssertFalse(
                BlockedAppRemover.ServiceOrTaskCommandMatchesBlockedRule(
                    yandexRule,
                    @"""C:\Program Files\UncheckyNG\UncheckyNG.exe"" --minimized",
                    null,
                    null),
                "Never matches UncheckyNG own task");

            // 3. Isolated sandbox dry-run vs permanent live removal
            var sandbox = Path.Combine(Path.GetTempPath(), $"UncheckyNGRemoveTest_{Guid.NewGuid():N}");
            var fakeLocalAppData = Path.Combine(sandbox, "Local");
            var fakeDownloads = Path.Combine(sandbox, "Downloads");
            var fakeYandexDir = Path.Combine(fakeLocalAppData, "Yandex", "YandexBrowser");
            var fakeNestedFile = Path.Combine(fakeYandexDir, "Application", "browser.dll");
            var fakeYandexSetup = Path.Combine(fakeDownloads, "Yandex.exe");
            var fakeMaxMsi = Path.Combine(fakeDownloads, "MAX.msi");
            var safeUserNotes = Path.Combine(fakeDownloads, "MyNotes.txt");
            var safeGenericSetup = Path.Combine(fakeDownloads, "setup.exe");

            Directory.CreateDirectory(Path.GetDirectoryName(fakeNestedFile)!);
            Directory.CreateDirectory(fakeDownloads);
            File.WriteAllText(fakeNestedFile, "fake binary");
            File.SetAttributes(fakeNestedFile, FileAttributes.ReadOnly);
            File.WriteAllText(fakeYandexSetup, "fake yandex setup");
            File.WriteAllText(fakeMaxMsi, "fake max msi");
            File.WriteAllText(safeUserNotes, "important user file");
            File.WriteAllText(safeGenericSetup, "unrelated app setup");

            try
            {
                var rules = DefaultRules.Create().BlockedApps;
                var env = new BlockedAppRemover.RemovalScanEnvironment
                {
                    InstallRoots = [fakeLocalAppData],
                    InstallerSearchDirs = [fakeDownloads],
                    ShortcutDirs = [],
                    SkipRegistryUninstallAndRun = true,
                    SkipProcessTermination = true
                };

                // Dry-run must find targets and delete NOTHING
                var dry = BlockedAppRemover.RemoveAllEnabled(rules, dryRun: true, env: env);
                AssertTrue(dry.DryRun && dry.DeletedFilesAndDirsCount >= 3, $"Dry-run detected blocked folder and installers ({dry.DeletedFilesAndDirsCount})");
                AssertTrue(Directory.Exists(fakeYandexDir), "Dry-run preserved folder");
                AssertTrue(File.Exists(fakeYandexSetup), "Dry-run preserved Yandex.exe");
                AssertTrue(File.Exists(fakeMaxMsi), "Dry-run preserved MAX.msi");

                // Live removal deletes blocked folder (even with read-only nested files) & blocked installers, leaving safe files untouched
                var live = BlockedAppRemover.RemoveAllEnabled(rules, dryRun: false, env: env);
                AssertFalse(live.DryRun, "Live report marked non-dry-run");
                AssertTrue(live.DeletedFilesAndDirsCount >= 3, $"Live deleted blocked folder and installers ({live.DeletedFilesAndDirsCount})");
                AssertFalse(Directory.Exists(Path.Combine(fakeLocalAppData, "Yandex")), "Blocked Yandex install folder permanently deleted");
                AssertFalse(File.Exists(fakeYandexSetup), "Blocked Yandex.exe permanently deleted");
                AssertFalse(File.Exists(fakeMaxMsi), "Blocked MAX.msi permanently deleted");
                AssertTrue(File.Exists(safeUserNotes), "Unrelated user .txt file untouched");
                AssertTrue(File.Exists(safeGenericSetup), "Unrelated generic setup.exe untouched");
            }
            finally
            {
                try
                {
                    if (File.Exists(fakeNestedFile))
                        File.SetAttributes(fakeNestedFile, FileAttributes.Normal);
                    Directory.Delete(sandbox, recursive: true);
                }
                catch { }
            }
        });

        Test("Standalone optional-offer pages (uTorrent/DotSetup: McAfee, Avast, CCleaner) auto-click Skip All / Decline while protecting main EULA", () =>
        {
            var utorrentWin = new WindowCandidate(9001, 4242, "utorrent_installer", "WindowsForms10.Window.8.app.0.1", "uTorrentClassic Installer");

            // 1. Unit tests: McAfee WebAdvisor with Skip All + Decline + Accept -> clicks Skip All
            var mcafeePage = """
                McAfee WebAdvisor OPTIONAL OFFER
                When you click "Accept", you agree to the installation of "McAfee® WebAdvisor" and that you have read the Privacy Policy and agree to the terms of its End User License Agreement.
                """;
            var dMcafee = classifier.ClassifyOfferPageButtons(utorrentWin, ["Decline", "Skip All", "Accept"], mcafeePage);
            AssertTrue(dMcafee is not null, "McAfee offer page detected");
            AssertEq("Skip All", dMcafee!.TargetButtonText, "McAfee prefers Skip All over Decline");
            AssertTrue(dMcafee.IsSkipAll, "McAfee decision flagged IsSkipAll");
            AssertEq("brand:mcafee", dMcafee.OfferFingerprint, "McAfee offer fingerprint");

            // 2. Unit tests: Avast Free Antivirus with Skip All + Decline + Accept -> clicks Skip All
            var avastPage = """
                OPTIONAL OFFER Avast Free Antivirus
                When you click "Accept", you agree to the installation of "Avast Free Antivirus" and that you have read the Privacy Policy.
                """;
            var dAvast = classifier.ClassifyOfferPageButtons(utorrentWin, ["Decline", "Skip All", "Accept"], avastPage);
            AssertTrue(dAvast is not null && dAvast.TargetButtonText == "Skip All" && dAvast.OfferFingerprint == "brand:avast",
                "Avast offer page clicks Skip All");

            // 3. Unit tests: CCleaner last offer page with ONLY Decline + Accept (no Skip All) -> clicks Decline
            var ccleanerPage = """
                CCleaner OPTIONAL OFFER
                Clean, optimize and tune up your PC for FREE!
                When you click "Accept", you agree to the installation of "CCleaner" and that you have read the Privacy Policy and agree to the terms of its End User License Agreement.
                """;
            var dCcleaner = classifier.ClassifyOfferPageButtons(utorrentWin, ["Decline", "Accept"], ccleanerPage);
            AssertTrue(dCcleaner is not null, "CCleaner offer page detected without Skip All");
            AssertEq("Decline", dCcleaner!.TargetButtonText, "CCleaner clicks Decline");
            AssertFalse(dCcleaner.IsSkipAll, "CCleaner decision is single-offer Decline");
            AssertEq("brand:ccleaner", dCcleaner.OfferFingerprint, "CCleaner offer fingerprint");

            // 4. Unit tests: Main app EULA is NEVER declined
            var mainEula = """
                uTorrentClassic End User License Agreement
                Please read this license agreement carefully before installing uTorrentClassic.
                """;
            AssertTrue(classifier.ClassifyOfferPageButtons(utorrentWin, ["Decline", "Accept"], mainEula) is null,
                "Main app EULA with Decline+Accept is never declined");

            var selfProductEula = """
                When you click "Accept", you agree to the installation of "uTorrentClassic" and its End User License Agreement.
                """;
            AssertTrue(classifier.ClassifyOfferPageButtons(utorrentWin, ["Decline", "Accept"], selfProductEula) is null,
                "EULA naming the installer's own product is never declined");

            var electronChromiumEula = new WindowCandidate(9002, 4243, "myapp_setup", "#32770", "MyApp Setup");
            var longLegalEula = new string('A', 460) + " GRANT OF LICENSE WARRANTY DISCLAIMER This software incorporates Chromium under the MIT License and Apache License third-party notices.";
            AssertTrue(classifier.ClassifyOfferPageButtons(electronChromiumEula, ["Decline", "Accept"], longLegalEula) is null,
                "Long legal EULA mentioning Chromium is never declined");

            AssertTrue(classifier.ClassifyOfferPageButtons(utorrentWin, ["Decline", "Back"], ccleanerPage) is null,
                "Non-accept dialog (Decline + Back) is ignored");
            AssertTrue(classifier.ClassifyOfferPageButtons(utorrentWin, ["Accept"], ccleanerPage) is null,
                "Single Accept button without Decline/Skip All is ignored");

            // 5. Rules migration populates new offer button patterns for older user rules.json
            var tmpRulesPath = Path.Combine(Path.GetTempPath(), $"UncheckyNGRulesMig_{Guid.NewGuid():N}.json");
            try
            {
                RulesStore.Save(new RulesConfig { SchemaVersion = 10 }, tmpRulesPath);
                var migrated = RulesStore.LoadOrCreate(tmpRulesPath);
                AssertEq(DefaultRules.CurrentSchemaVersion, migrated.SchemaVersion, "Migrated rules to schema v12");
                AssertTrue(migrated.OfferSkipAllButtonPatterns.Count > 0 &&
                           migrated.OfferDeclineButtonPatterns.Count > 0 &&
                           migrated.OfferAcceptButtonPatterns.Count > 0 &&
                           migrated.OfferBackButtonPatterns.Count > 0 &&
                           migrated.OfferPageContextPatterns.Count > 0,
                    "Migration populated all 5 optional-offer pattern lists");
            }
            finally
            {
                try { if (File.Exists(tmpRulesPath)) File.Delete(tmpRulesPath); } catch { }
            }

            // 6. Live WinForms + UIA multi-page wizard test (flat blue buttons like uTorrent/DotSetup, reusing HWNDs)
            var testRules = DefaultRules.Create();
            testRules.ExcludedProcesses.Remove("UncheckyNG.Tests");
            var liveScanner = new WindowScanner(new InstallerClassifier(testRules));

            using var form = new Form
            {
                Text = "uTorrentClassic Installer",
                StartPosition = FormStartPosition.Manual,
                Location = new Point(140, 140),
                Size = new Size(560, 260),
                ShowInTaskbar = false,
                Opacity = 0.01
            };

            var lblBody = new Label
            {
                Location = new Point(16, 16),
                Size = new Size(510, 140),
                Text = mcafeePage
            };
            var btnDecline = new Button { Text = "Decline", FlatStyle = FlatStyle.Flat, Location = new Point(16, 175), Size = new Size(100, 32) };
            var btnSkipAll = new Button { Text = "Skip All", FlatStyle = FlatStyle.Flat, Location = new Point(126, 175), Size = new Size(100, 32) };
            var btnAccept = new Button { Text = "Accept", FlatStyle = FlatStyle.Flat, Location = new Point(426, 175), Size = new Size(100, 32) };

            var declineClicks = 0;
            var skipAllClicks = 0;
            var acceptClicks = 0;
            btnDecline.Click += (_, _) => declineClicks++;
            btnSkipAll.Click += (_, _) => skipAllClicks++;
            btnAccept.Click += (_, _) => acceptClicks++;

            form.Controls.AddRange([lblBody, btnDecline, btnSkipAll, btnAccept]);
            form.Show();
            Application.DoEvents();
            var hwnd = form.Handle;

            try
            {
                // Page 1: McAfee WebAdvisor -> clicks Skip All
                var t1 = Task.Run(() => liveScanner.ScanSingleWindow(hwnd, dryRun: false));
                PumpUntilDone(t1);
                var ev1 = t1.Result;
                AssertEq(1, skipAllClicks, "Live Page 1 (McAfee) clicked Skip All once");
                AssertEq(0, declineClicks, "Live Page 1 did not click Decline");
                AssertEq(0, acceptClicks, "Live Page 1 did not click Accept");
                AssertTrue(ev1.Any(e => e.Action == ControlAction.DeclineOffer && e.Applied), "Live Page 1 logged Applied DeclineOffer");

                // Page 2: CCleaner (Skip All hidden, SAME Decline/Accept HWNDs!)
                btnSkipAll.Visible = false;
                lblBody.Text = ccleanerPage;
                Application.DoEvents();

                // Verify transition cooldown blocks immediate double-click
                var tCooldown = Task.Run(() => liveScanner.ScanSingleWindow(hwnd, dryRun: false));
                PumpUntilDone(tCooldown);
                AssertEq(0, declineClicks, "Transition cooldown deferred immediate click on Page 2");

                // After cooldown elapses -> CCleaner Decline clicked cleanly
                liveScanner.OfferClickCooldownMs = 0;
                var t2 = Task.Run(() => liveScanner.ScanSingleWindow(hwnd, dryRun: false));
                PumpUntilDone(t2);
                var ev2 = t2.Result;
                AssertEq(1, declineClicks, "Live Page 2 (CCleaner) clicked Decline once on reused HWND");
                AssertEq(0, acceptClicks, "Live Page 2 did not click Accept");
                AssertTrue(ev2.Any(e => e.Action == ControlAction.DeclineOffer && e.Applied), "Live Page 2 logged Applied DeclineOffer");

                // Page 3: Main app EULA (SAME Decline/Accept HWNDs!) -> MUST NOT click Decline
                lblBody.Text = mainEula;
                Application.DoEvents();
                var t3 = Task.Run(() => liveScanner.ScanSingleWindow(hwnd, dryRun: false));
                PumpUntilDone(t3);
                AssertEq(1, declineClicks, "Live Page 3 (Main app EULA) was NOT declined");
                AssertEq(0, t3.Result.Count, "Live Page 3 emitted zero events");
            }
            finally
            {
                form.Close();
            }
        });

        Test("Optional-offer screens are also skipped when navigating Back to a previous wizard page or revisiting an offer", () =>
        {
            var win = new WindowCandidate(9101, 5151, "wizard_setup", "WindowsForms10.Window.8.app.0.1", "DemoApp Installer");
            var mcafeeText = """
                McAfee WebAdvisor OPTIONAL OFFER
                When you click "Accept", you agree to the installation of "McAfee® WebAdvisor".
                """;
            var ccleanerText = """
                CCleaner OPTIONAL OFFER
                When you click "Accept", you agree to the installation of "CCleaner".
                """;
            var eulaText = """
                DemoApp End User License Agreement
                Please read this license agreement carefully before installing DemoApp.
                """;
            var optionsText = "Choose installation options for DemoApp.";

            // 1. Unit tests for preferBackNavigation
            var backDecision = classifier.ClassifyOfferPageButtons(win, ["< Back", "Decline", "Skip All", "Accept"], mcafeeText, preferBackNavigation: true);
            AssertTrue(backDecision is not null && backDecision.IsBackNavigation && backDecision.TargetButtonText == "< Back",
                "preferBackNavigation picks '< Back' on confirmed offer screen");

            var backRuDecision = classifier.ClassifyOfferPageButtons(win, ["< Назад", "Отклонить", "Принять"], ccleanerText, preferBackNavigation: true);
            AssertTrue(backRuDecision is not null && backRuDecision.IsBackNavigation && backRuDecision.TargetButtonText == "< Назад",
                "preferBackNavigation picks '< Назад' on Russian offer screen");

            var noBackFallback = classifier.ClassifyOfferPageButtons(win, ["Decline", "Skip All", "Accept"], mcafeeText, preferBackNavigation: true);
            AssertTrue(noBackFallback is not null && !noBackFallback.IsBackNavigation && noBackFallback.TargetButtonText == "Skip All",
                "Falls back to Skip All when offer screen has no Back button");

            AssertTrue(classifier.ClassifyOfferPageButtons(win, ["< Back", "Decline", "Accept"], eulaText, preferBackNavigation: true) is null,
                "EULA is NEVER touched even when preferBackNavigation=true");

            // 2. Live multi-page wizard with Back button on offer chain:
            //    EULA -> McAfee (Decline) -> CCleaner (Decline) -> Options -> [user clicks Back] -> CCleaner (Back!) -> McAfee (Back!) -> EULA -> [user clicks Next] -> McAfee (Decline!)
            var testRules = DefaultRules.Create();
            testRules.ExcludedProcesses.Remove("UncheckyNG.Tests");
            var liveScanner = new WindowScanner(new InstallerClassifier(testRules)) { OfferClickCooldownMs = 0 };

            using var form = new Form
            {
                Text = "DemoApp Installer",
                StartPosition = FormStartPosition.Manual,
                Location = new Point(160, 160),
                Size = new Size(560, 260),
                ShowInTaskbar = false,
                Opacity = 0.01
            };

            var lblBody = new Label { Location = new Point(16, 16), Size = new Size(510, 130) };
            var btnBack = new Button { Text = "< Back", FlatStyle = FlatStyle.Flat, Location = new Point(16, 175), Size = new Size(90, 32) };
            var btnDecline = new Button { Text = "Decline", FlatStyle = FlatStyle.Flat, Location = new Point(116, 175), Size = new Size(90, 32) };
            var btnSkipAll = new Button { Text = "Skip All", FlatStyle = FlatStyle.Flat, Location = new Point(216, 175), Size = new Size(90, 32) };
            var btnAccept = new Button { Text = "Accept", FlatStyle = FlatStyle.Flat, Location = new Point(436, 175), Size = new Size(90, 32) };

            var backClicks = 0;
            var declineClicks = 0;
            var skipAllClicks = 0;
            btnBack.Click += (_, _) => backClicks++;
            btnDecline.Click += (_, _) => declineClicks++;
            btnSkipAll.Click += (_, _) => skipAllClicks++;

            form.Controls.AddRange([lblBody, btnBack, btnDecline, btnSkipAll, btnAccept]);
            form.Show();
            Application.DoEvents();
            var hwnd = form.Handle;

            void ShowEula()
            {
                lblBody.Text = eulaText;
                btnBack.Visible = true;
                btnDecline.Visible = true;
                btnSkipAll.Visible = false;
                btnAccept.Text = "Accept";
                btnAccept.Visible = true;
                Application.DoEvents();
            }

            void ShowOffer(string body, bool showBack, bool showSkipAll)
            {
                lblBody.Text = body;
                btnBack.Visible = showBack;
                btnDecline.Visible = true;
                btnSkipAll.Visible = showSkipAll;
                btnAccept.Text = "Accept";
                btnAccept.Visible = true;
                Application.DoEvents();
            }

            void ShowOptions()
            {
                lblBody.Text = optionsText;
                btnBack.Visible = true;
                btnDecline.Visible = false;
                btnSkipAll.Visible = false;
                btnAccept.Text = "Next";
                btnAccept.Visible = true;
                Application.DoEvents();
            }

            IReadOnlyList<ScanEvent> ScanNow()
            {
                var t = Task.Run(() => liveScanner.ScanSingleWindow(hwnd, dryRun: false));
                PumpUntilDone(t);
                Application.DoEvents();
                return t.Result;
            }

            try
            {
                // Step 1: EULA (pre-offer page) -> untouched
                ShowEula();
                AssertEq(0, ScanNow().Count, "Step 1 (EULA): untouched");

                // Step 2: Forward to McAfee (with Back + Decline + Accept) -> clicks Decline
                ShowOffer(mcafeeText, showBack: true, showSkipAll: false);
                var evFwd1 = ScanNow();
                AssertEq(1, declineClicks, "Step 2 (McAfee forward): clicked Decline");
                AssertEq(0, backClicks, "Step 2 (McAfee forward): did not click Back");
                AssertTrue(evFwd1.Any(e => e.Action == ControlAction.DeclineOffer && e.Applied), "Step 2 logged DeclineOffer");

                // Staying on McAfee without page transition must NOT spam clicks
                AssertEq(0, ScanNow().Count, "Staying on same McAfee page does not re-click");
                AssertEq(1, declineClicks, "Decline click count unchanged while page stays on McAfee");

                // Step 3: Forward to CCleaner -> clicks Decline
                ShowOffer(ccleanerText, showBack: true, showSkipAll: false);
                var evFwd2 = ScanNow();
                AssertEq(2, declineClicks, "Step 3 (CCleaner forward): clicked Decline");
                AssertTrue(evFwd2.Any(e => e.Action == ControlAction.DeclineOffer && e.Applied), "Step 3 logged DeclineOffer");

                // Step 4: Land on Options (post-offer page) -> untouched
                ShowOptions();
                AssertEq(0, ScanNow().Count, "Step 4 (Options post-offer): untouched");

                // Step 5: User clicks Back on Options -> lands back on CCleaner -> UncheckyNG clicks '< Back'!
                ShowOffer(ccleanerText, showBack: true, showSkipAll: false);
                var evBack1 = ScanNow();
                AssertEq(1, backClicks, "Step 5 (Back from Options -> CCleaner): clicked '< Back' to return to previous window");
                AssertEq(2, declineClicks, "Step 5 did not bounce forward with Decline");
                AssertTrue(evBack1.Any(e => e.Action == ControlAction.DeclineOffer && e.Applied && e.ControlText.StartsWith("< Back")),
                    "Step 5 logged Back skip event");

                // Step 6: Chained back navigation -> lands on McAfee -> UncheckyNG clicks '< Back' again!
                ShowOffer(mcafeeText, showBack: true, showSkipAll: false);
                var evBack2 = ScanNow();
                AssertEq(2, backClicks, "Step 6 (Chained Back -> McAfee): clicked '< Back' again");
                AssertEq(2, declineClicks, "Step 6 did not click Decline");
                AssertTrue(evBack2.Any(e => e.Action == ControlAction.DeclineOffer && e.Applied && e.ControlText.StartsWith("< Back")),
                    "Step 6 logged chained Back skip event");

                // Step 7: Back on EULA -> untouched, resets back-skipping state
                ShowEula();
                AssertEq(0, ScanNow().Count, "Step 7 (Returned to EULA): untouched");

                // Step 8: User advances forward from EULA again -> McAfee (with Skip All, no Back, like uTorrent) -> re-skips forward!
                ShowOffer(mcafeeText, showBack: false, showSkipAll: true);
                var evReFwd = ScanNow();
                AssertEq(1, skipAllClicks, "Step 8 (Forward again from EULA -> McAfee): re-clicked Skip All cleanly");
                AssertEq(2, backClicks, "Step 8 did not click Back");
                AssertTrue(evReFwd.Any(e => e.Action == ControlAction.DeclineOffer && e.Applied && e.ControlText.StartsWith("Skip All")),
                    "Step 8 logged re-skipped Skip All event");

                // Step 9: Back from Options onto SkipAll-skipped offer with NO Back button (uTorrent style) -> still skips via Skip All!
                ShowOptions();
                AssertEq(0, ScanNow().Count, "Step 9a (Options after Skip All): untouched");
                ShowOffer(mcafeeText, showBack: false, showSkipAll: true);
                var evNoBackRevisit = ScanNow();
                AssertEq(2, skipAllClicks, "Step 9b (Revisited offer with no Back button): re-clicked Skip All");
                AssertTrue(evNoBackRevisit.Any(e => e.Action == ControlAction.DeclineOffer && e.Applied), "Step 9b logged DeclineOffer");
            }
            finally
            {
                form.Close();
            }
        });

        Test("Resource safety & leak regressions: ActivityLog rotation, nested junction guard, rapid Dispose, chunked checksum limit, GDI disposal", () =>
        {
            var tmpRoot = Path.Combine(Path.GetTempPath(), $"UncheckyNGAudit_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpRoot);
            try
            {
                // 1. ActivityLog bounded disk rotation & streaming load (with corrupted line resilience)
                var logPath = Path.Combine(tmpRoot, "activity.jsonl");
                using (var sw = new StreamWriter(logPath, append: false))
                {
                    var pad = new string('Z', 420);
                    for (var i = 0; i < 1400; i++)
                    {
                        var ev = new ScanEvent(DateTimeOffset.UtcNow, "setup", i, "Setup", $"Offer {i} {pad}", ControlAction.Uncheck, true, false, "test");
                        sw.WriteLine(JsonSerializer.Serialize(ev));
                    }
                    sw.WriteLine("{not valid json");
                }
                var sizeBefore = new FileInfo(logPath).Length;
                AssertTrue(sizeBefore > 512 * 1024, $"Seeded oversized log ({sizeBefore} bytes)");

                var rotatedLog = new ActivityLog(logPath);
                var loadedEvents = rotatedLog.GetEvents();
                AssertTrue(loadedEvents.Count is >= 499 and <= 500, $"Loaded bounded tail despite corrupted line (count={loadedEvents.Count})");
                AssertTrue(loadedEvents[0].ProcessId == 1399, $"Newest event preserved first (got PID={loadedEvents[0].ProcessId})");
                var sizeAfter = new FileInfo(logPath).Length;
                AssertTrue(sizeAfter < sizeBefore && sizeAfter <= 512 * 1024, $"Oversized log trimmed on disk ({sizeBefore} -> {sizeAfter} bytes)");

                // 2. BlockedAppRemover MUST NOT traverse nested NTFS junctions inside a blocked app directory
                var fakeLocal = Path.Combine(tmpRoot, "Local");
                var blockedDir = Path.Combine(fakeLocal, "Yandex", "YandexBrowser");
                var importantDir = Path.Combine(tmpRoot, "ImportantUserFiles");
                var importantFile = Path.Combine(importantDir, "keep_me.txt");
                Directory.CreateDirectory(blockedDir);
                Directory.CreateDirectory(importantDir);
                File.WriteAllText(Path.Combine(blockedDir, "browser.exe"), "fake");
                File.WriteAllText(importantFile, "critical user data");

                var junctionPath = Path.Combine(blockedDir, "LinkedUserData");
                using (var mk = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/S /C \"mklink /J \"{junctionPath}\" \"{importantDir}\"\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }))
                {
                    mk?.WaitForExit(5000);
                }

                var junctionCreated = Directory.Exists(junctionPath) &&
                                      (File.GetAttributes(junctionPath) & FileAttributes.ReparsePoint) != 0;
                if (!junctionCreated)
                    Console.WriteLine("    [INFO] Nested NTFS junction creation denied by restricted token; verifying directory deletion + other audit checks.");

                var env = new BlockedAppRemover.RemovalScanEnvironment
                {
                    InstallRoots = [fakeLocal],
                    InstallerSearchDirs = [],
                    ShortcutDirs = [],
                    SkipRegistryUninstallAndRun = true,
                    SkipProcessTermination = true
                };
                var report = BlockedAppRemover.RemoveAllEnabled(DefaultRules.Create().BlockedApps, dryRun: false, env: env);
                AssertTrue(report.DeletedFilesAndDirsCount >= 1, "Removed blocked Yandex directory");
                AssertFalse(Directory.Exists(Path.Combine(fakeLocal, "Yandex")), "Blocked Yandex directory removed");
                AssertTrue(File.Exists(importantFile), "Target file behind nested NTFS junction remained completely untouched!");

                // 3. Rapid WatchEngine + WinEventTrigger Start/Dispose stress without ObjectDisposedException
                for (var i = 0; i < 6; i++)
                {
                    using var trig = new WinEventTrigger(_ => { });
                    trig.Start();
                }
                for (var i = 0; i < 4; i++)
                {
                    using var eng = new WatchEngine(
                        new WindowScanner(classifier),
                        new ActivityLog(Path.Combine(tmpRoot, $"eng_{i}.jsonl")),
                        () => new AppSettings { ProtectionEnabled = false, ScanIntervalMs = 500 },
                        enableWinEventTrigger: true);
                    eng.Start();
                }

                // 4. UpdateChecker enforces streaming MaxChecksumsFileBytes even without Content-Length header
                var hugeChecksums = new string('A', 80 * 1024);
                var dummyRelease = new UpdateReleaseInfo(
                    "v9.9.9", new Version(9, 9, 9, 0), new Version(1, 0, 7, 0), true,
                    UpdateChecker.ReleasesPageUrl,
                    UpdateChecker.DefaultInstallerAssetName,
                    "https://github.com/mrtag-oss/unchecky-ng/releases/download/v9.9.9/UncheckyNG_Setup.exe",
                    1024,
                    "https://github.com/mrtag-oss/unchecky-ng/releases/download/v9.9.9/SHA256SUMS.txt",
                    "");
                using (var chunkedClient = new HttpClient(new ChunkedNoLengthHttpHandler(hugeChecksums)))
                {
                    var dlRes = UpdateChecker.DownloadAndVerifyUpdateAsync(dummyRelease, destinationDir: Path.Combine(tmpRoot, "upd"), httpClient: chunkedClient)
                        .GetAwaiter().GetResult();
                    AssertFalse(dlRes.Success, "Oversized chunked SHA256SUMS.txt without Content-Length rejected");
                }

                // 5. OfferWarningForm and UpdateDialog dispose owned GDI resources cleanly
                var sampleEv = new ScanEvent(DateTimeOffset.Now, "setup", 1, "Setup", "Toolbar", ControlAction.WarnRechecked, false, false, "test", ControlKey: "k");
                for (var i = 0; i < 3; i++)
                {
                    using var warnDlg = new OfferWarningForm(sampleEv, UiStrings.English, () => true);
                    using var updDlg = new UpdateDialog(dummyRelease, UiStrings.English, "en");
                }
            }
            finally
            {
                try { Directory.Delete(tmpRoot, recursive: true); } catch { }
            }
        });

        Test("In-app embedded updater (Zona 'Зона рекомендует') CSS-hidden web checkboxes, visual strip detector, and false-positive guards", () =>
        {
            // 1. Schema v13 -> v14 migration adds EmbeddedUpdaterProcesses ("Zona")
            var tmpRulesPath = Path.Combine(Path.GetTempPath(), $"unchecky_v13_{Guid.NewGuid():N}.json");
            try
            {
                var v13 = DefaultRules.Create();
                v13.SchemaVersion = 13;
                v13.EmbeddedUpdaterProcesses.Clear();
                RulesStore.Save(v13, tmpRulesPath);
                var migrated = RulesStore.LoadOrCreate(tmpRulesPath);
                AssertEq(DefaultRules.CurrentSchemaVersion, migrated.SchemaVersion, "Migrated to current schema version");
                AssertTrue(migrated.EmbeddedUpdaterProcesses.Contains("Zona", StringComparer.OrdinalIgnoreCase),
                    "Schema migration added Zona to EmbeddedUpdaterProcesses");
            }
            finally
            {
                try { File.Delete(tmpRulesPath); } catch { }
            }

            // 2. Classifier distinguishes EmbeddedUpdater vs Installer and honors user exclusions
            var zonaWin = new WindowCandidate(42, 4242, "Zona", "SWT_Window0", "Zona");
            AssertFalse(classifier.IsInstallerWindow(zonaWin), "Zona main app is not classified as generic installer");
            AssertTrue(classifier.IsEmbeddedUpdaterWindow(zonaWin), "Zona main app is classified as EmbeddedUpdater");
            AssertEq(WindowScanKind.EmbeddedUpdater, classifier.ClassifyWindow(zonaWin), "ClassifyWindow -> EmbeddedUpdater");
            AssertEq(WindowScanKind.None, classifier.ClassifyWindow(zonaWin, ["Zona"]), "User exclusion disables EmbeddedUpdater scan");

            // 3. High-confidence hidden-offer label matcher accepts all 3 Zona Yandex offers and rejects movie/badge/EULA text
            AssertTrue(classifier.IsHighConfidenceHiddenOfferLabel(zonaWin, "Загрузить и установить Яндекс.Браузер", out var d1) && d1.Action == ControlAction.Uncheck,
                "Zona Yandex Browser hidden label matched");
            AssertTrue(classifier.IsHighConfidenceHiddenOfferLabel(zonaWin, "Загрузить и установить настройки быстрого доступа к поиску и сервисам Яндекса", out var d2) && d2.Action == ControlAction.Uncheck,
                "Zona Yandex Search quick-access hidden label matched");
            AssertTrue(classifier.IsHighConfidenceHiddenOfferLabel(zonaWin, "Загрузить и установить расширения Яндекса для браузеров", out var d3) && d3.Action == ControlAction.Uncheck,
                "Zona Yandex browser extensions hidden label matched");

            AssertFalse(classifier.IsHighConfidenceHiddenOfferLabel(zonaWin, "Opera", out _), "Bare movie title 'Opera' rejected");
            AssertFalse(classifier.IsHighConfidenceHiddenOfferLabel(zonaWin, "Norton", out _), "Bare name 'Norton' rejected");
            AssertFalse(classifier.IsHighConfidenceHiddenOfferLabel(zonaWin, "Яндекс", out _), "Corner logo badge 'Яндекс' rejected");
            AssertFalse(classifier.IsHighConfidenceHiddenOfferLabel(zonaWin, "Зона рекомендует", out _), "Modal heading rejected");
            AssertFalse(classifier.IsHighConfidenceHiddenOfferLabel(zonaWin, "Узнать подробности", out _), "Details link rejected");
            AssertFalse(classifier.IsHighConfidenceHiddenOfferLabel(zonaWin, "Не устанавливать Яндекс.Браузер", out _), "Opt-out text rejected");
            AssertFalse(classifier.IsHighConfidenceHiddenOfferLabel(
                zonaWin,
                "Устанавливая рекомендуемое Зоной программное обеспечение, Вы соглашаетесь с лицензионным соглашением настольного ПО Яндекса и Яндекс.Браузера.",
                out _), "Footer EULA text rejected");

            // 4. Visual strip detector handles Zona's translucent dark-blue box + white checkmark extending across top-right corner
            var zonaCheckedStrip = RenderZonaStyleStrip(checkedGlyph: true, withBox: true, withText: false);
            var zonaUncheckedStrip = RenderZonaStyleStrip(checkedGlyph: false, withBox: true, withText: false);
            var zonaEmptyStrip = RenderZonaStyleStrip(checkedGlyph: false, withBox: false, withText: false);
            var zonaPlainTextStrip = RenderZonaStyleStrip(checkedGlyph: false, withBox: false, withText: true);

            var rChecked = CustomCheckBoxInspector.AnalyzeAdjacentCheckboxStrip(zonaCheckedStrip, 42, 34);
            var rUnchecked = CustomCheckBoxInspector.AnalyzeAdjacentCheckboxStrip(zonaUncheckedStrip, 42, 34);
            var rEmpty = CustomCheckBoxInspector.AnalyzeAdjacentCheckboxStrip(zonaEmptyStrip, 42, 34);
            var rPlainText = CustomCheckBoxInspector.AnalyzeAdjacentCheckboxStrip(zonaPlainTextStrip, 42, 34);

            AssertEq(VisualCheckState.Checked, rChecked.State, $"Zona translucent checked strip detected (ratio={rChecked.StrongInteriorRatio:F3})");
            AssertEq(VisualCheckState.Unchecked, rUnchecked.State, $"Zona translucent unchecked strip detected (ratio={rUnchecked.StrongInteriorRatio:F3})");
            AssertEq(VisualCheckState.Unknown, rEmpty.State, "Empty blue background strip rejected");
            AssertEq(VisualCheckState.Unknown, rPlainText.State, "Plain white text on blue background without checkbox rejected");

            // 5. Live end-to-end simulation of Zona's "Зона рекомендует" modal:
            //    3 CSS-hidden visual checkboxes (painted onto the blue panel next to UIA Text labels, NO CheckBox controls!),
            //    plus Skip All / Decline / Accept / Back / Обновить buttons that MUST NOT be clicked on EmbeddedUpdater windows!
            var embeddedRules = DefaultRules.Create();
            embeddedRules.ExcludedProcesses.RemoveAll(p => string.Equals(p, "UncheckyNG.Tests", StringComparison.OrdinalIgnoreCase));
            embeddedRules.EmbeddedUpdaterProcesses.Add("UncheckyNG.Tests");
            var embeddedClassifier = new InstallerClassifier(embeddedRules);
            var embeddedScanner = new WindowScanner(embeddedClassifier) { EmbeddedUpdaterScanCooldownMs = 0 };

            bool[] offerChecked = [true, true, true];
            Rectangle[] boxRects =
            [
                new Rectangle(24, 62, 16, 16),
                new Rectangle(24, 88, 16, 16),
                new Rectangle(24, 114, 16, 16)
            ];
            string[] offerTexts =
            [
                "Загрузить и установить Яндекс.Браузер",
                "Загрузить и установить настройки быстрого доступа к поиску и сервисам Яндекса",
                "Загрузить и установить расширения Яндекса для браузеров"
            ];

            var buttonClickCount = 0;
            using var form = new Form
            {
                Text = "Zona", // Intentionally NOT matching InstallerTitlePatterns — only EmbeddedUpdaterProcesses matches!
                Width = 620,
                Height = 320,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(120, 120),
                BackColor = Color.FromArgb(39, 109, 169),
                FormBorderStyle = FormBorderStyle.FixedDialog
            };

            using var headingFont = new Font("Segoe UI", 14f, FontStyle.Bold);
            var heading = new Label
            {
                Text = "Зона рекомендует",
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Font = headingFont,
                Location = new Point(24, 16),
                AutoSize = true
            };
            form.Controls.Add(heading);

            var offerLabels = new Label[3];
            for (var i = 0; i < 3; i++)
            {
                var idx = i;
                var lbl = new Label
                {
                    Text = offerTexts[i],
                    ForeColor = Color.White,
                    BackColor = Color.Transparent,
                    Location = new Point(48, boxRects[i].Y + 1),
                    AutoSize = true
                };
                lbl.Click += (_, _) =>
                {
                    offerChecked[idx] = !offerChecked[idx];
                    form.Invalidate();
                    form.Update();
                };
                offerLabels[i] = lbl;
                form.Controls.Add(lbl);
            }

            var eulaLabel = new Label
            {
                Text = "Устанавливая рекомендуемое Зоной программное обеспечение, Вы соглашаетесь с лицензионным соглашением настольного ПО Яндекса и Яндекс.Браузера.",
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Location = new Point(24, 162),
                Size = new Size(340, 46)
            };
            form.Controls.Add(eulaLabel);

            // Include BOTH Zona's real buttons AND Decline/Accept to prove Tier 4 button clicking is disabled on EmbeddedUpdater windows!
            var btnBack = new Button { Text = "Назад", Location = new Point(380, 174), Width = 80 };
            var btnUpdate = new Button { Text = "Обновить", Location = new Point(470, 174), Width = 90 };
            var btnDecline = new Button { Text = "Skip All", Location = new Point(380, 215), Width = 80 };
            var btnAccept = new Button { Text = "Accept", Location = new Point(470, 215), Width = 90 };
            btnBack.Click += (_, _) => buttonClickCount++;
            btnUpdate.Click += (_, _) => buttonClickCount++;
            btnDecline.Click += (_, _) => buttonClickCount++;
            btnAccept.Click += (_, _) => buttonClickCount++;
            form.Controls.AddRange([btnBack, btnUpdate, btnDecline, btnAccept]);

            form.Paint += (_, e) =>
            {
                using var boxFill = new SolidBrush(Color.FromArgb(33, 84, 127));
                using var chkPen = new Pen(Color.White, 2f);
                for (var i = 0; i < 3; i++)
                {
                    var r = boxRects[i];
                    e.Graphics.FillRectangle(boxFill, r);
                    if (offerChecked[i])
                    {
                        e.Graphics.DrawLines(chkPen, [
                            new Point(r.X + 3, r.Y + 7),
                            new Point(r.X + 7, r.Y + 11),
                            new Point(r.X + 15, r.Y + 1)
                        ]);
                    }
                }
            };

            form.MouseUp += (_, e) =>
            {
                for (var i = 0; i < 3; i++)
                {
                    if (boxRects[i].Contains(e.Location))
                    {
                        offerChecked[i] = !offerChecked[i];
                        form.Invalidate();
                        form.Update();
                        break;
                    }
                }
            };

            form.Show();
            form.Activate();
            Application.DoEvents();
            Thread.Sleep(60);
            Application.DoEvents();

            try
            {
                var hwnd = form.Handle;
                IReadOnlyList<ScanEvent> ScanNow()
                {
                    var task = Task.Run(() => embeddedScanner.ScanSingleWindow(hwnd, dryRun: false));
                    PumpUntilDone(task);
                    return task.GetAwaiter().GetResult();
                }

                // Pass 1: all 3 Zona Yandex checkboxes are unchecked automatically; NO push buttons clicked!
                var ev1 = ScanNow();
                AssertFalse(offerChecked[0], "Zona offer #1 (Yandex Browser) unchecked automatically");
                AssertFalse(offerChecked[1], "Zona offer #2 (Yandex Search quick access) unchecked automatically");
                AssertFalse(offerChecked[2], "Zona offer #3 (Yandex browser extensions) unchecked automatically");
                AssertEq(0, buttonClickCount, "EmbeddedUpdater mode NEVER clicks push buttons (Back/Update/Skip All/Accept)");
                AssertEq(3, ev1.Count(e => e.Action == ControlAction.Uncheck && e.Applied), "Logged 3 applied Uncheck events");

                // Pass 2: re-scanning unchecked boxes must NOT toggle them back ON!
                var ev2 = ScanNow();
                AssertFalse(offerChecked[0] || offerChecked[1] || offerChecked[2], "All 3 offers stay unchecked on re-scan");
                AssertEq(0, ev2.Count, "Second scan produces zero duplicate events");

                // Pass 3: if user manually re-checks offer #1, WarnRechecked fires and TryRestoreTrackedControl unchecks it again!
                offerChecked[0] = true;
                form.Invalidate();
                form.Update();
                Application.DoEvents();

                var ev3 = ScanNow();
                var recheckEv = ev3.FirstOrDefault(e => e.Action == ControlAction.WarnRechecked);
                AssertTrue(recheckEv is not null, "Re-checked Zona visual offer triggered WarnRechecked notification");
                AssertTrue(offerChecked[0], "UncheckyNG did not fight the user's re-check silently");

                var restoreTask = Task.Run(() => embeddedScanner.TryRestoreTrackedControl(recheckEv!.ControlKey));
                PumpUntilDone(restoreTask);
                AssertTrue(restoreTask.GetAwaiter().GetResult(), "TryRestoreTrackedControl unchecked Zona visual checkbox on user confirmation");
                AssertFalse(offerChecked[0], "Zona offer #1 is unchecked again after confirmation");
            }
            finally
            {
                form.Close();
            }
        });

        Test("UAC confirmation for Pause/Resume: nonce validation, helper flags, fail-closed checks, elevated resume guard, shield icon, and live --uac-confirm", () =>
        {
            // 1. Helper arg classification & strict 128-bit hex nonce validation
            AssertTrue(UacConfirmationHelper.IsHelperArg("--uac-confirm"), "--uac-confirm recognized as helper arg");
            AssertTrue(UacConfirmationHelper.IsHelperArg("--UAC-PROMPT-BRIDGE"), "--uac-prompt-bridge recognized case-insensitively");
            AssertFalse(UacConfirmationHelper.IsHelperArg("--minimized"), "--minimized is not a UAC helper arg");
            AssertFalse(UacConfirmationHelper.IsHelperArg("--resume-protection"), "--resume-protection is not a UAC helper arg");

            const string validNonce = "0123456789abcdef0123456789ABCDEF";
            AssertTrue(UacConfirmationHelper.IsValidNonce(validNonce), "32-char hex nonce accepted");
            AssertFalse(UacConfirmationHelper.IsValidNonce("short"), "Short nonce rejected");
            AssertFalse(UacConfirmationHelper.IsValidNonce("0123456789abcdef0123456789abcdeZ"), "Non-hex nonce rejected");
            AssertFalse(UacConfirmationHelper.IsValidNonce(@"..\evil\path\0123456789abcdef01"), "Path traversal nonce rejected");

            AssertEq(validNonce.ToUpperInvariant(), UacConfirmationHelper.TryParseNonceArg(["--uac-prompt-bridge", $"--uac-id={validNonce}"]), "Valid --uac-id parsed & normalized");
            AssertEq((string?)null, UacConfirmationHelper.TryParseNonceArg(["--uac-prompt-bridge", "--uac-id=bad"]), "Invalid --uac-id rejected");
            AssertEq((string?)null, UacConfirmationHelper.TryParseNonceArg(["--uac-prompt-bridge"]), "Missing --uac-id returns null");
            AssertTrue(UacConfirmationHelper.BuildOkEventName(validNonce).StartsWith(@"Local\UncheckyNG.UacOk.", StringComparison.Ordinal), "Named EventWaitHandle uses Local namespace");

            // 2. Program.ShouldAutoElevate never interferes with UAC helper flags
            var adminSettings = new AppSettings { RunAsAdministrator = true };
            AssertFalse(UncheckyNG.App.Program.ShouldAutoElevate(adminSettings, isElevated: false, [UacConfirmationHelper.ConfirmArg]),
                "--uac-confirm skips ShouldAutoElevate");
            AssertFalse(UncheckyNG.App.Program.ShouldAutoElevate(adminSettings, isElevated: false, [UacConfirmationHelper.BridgeArg, $"--uac-id={validNonce}"]),
                "--uac-prompt-bridge skips ShouldAutoElevate");

            // 3. --resume-protection applies ONLY when actually elevated (cannot bypass UAC un-elevated)
            AssertTrue(UncheckyNG.App.Program.ShouldApplyResumeProtection(["--elevated-restart", "--resume-protection"], isElevated: true),
                "Elevated --resume-protection applies");
            AssertFalse(UncheckyNG.App.Program.ShouldApplyResumeProtection(["--elevated-restart", "--resume-protection"], isElevated: false),
                "Un-elevated --resume-protection rejected");
            AssertFalse(UncheckyNG.App.Program.ShouldApplyResumeProtection(["--elevated-restart"], isElevated: true),
                "Normal elevated restart without --resume-protection does not force resume");

            // 4. Fail-closed on invalid executable path
            var missingRes = UacConfirmationHelper.RequestUacConfirmation(@"C:\NonExistent_UncheckyNG_Path\missing.exe");
            AssertEq(UacConfirmationStatus.Failed, missingRes.Status, "Missing executable fails closed (never silently confirms)");

            // 5. Native Windows UAC shield stock icon loads and disposes cleanly
            using var shieldBmp = TrayIconFactory.TryCreateUacShieldBitmap();
            AssertTrue(shieldBmp is not null && shieldBmp.Width >= 16 && shieldBmp.Height >= 16,
                "Native Windows SIID_SHIELD bitmap loaded cleanly");

            // 6. Live --uac-confirm --uac-id=<nonce> signals the named EventWaitHandle and exits 0
            //    immediately even while the single-instance mutex is held
            var repoRoot = FindRepoRoot();
            if (repoRoot is not null)
            {
                var helperSource = File.ReadAllText(Path.Combine(repoRoot, "src", "UncheckyNG.Core", "UacConfirmationHelper.cs"));
                AssertFalse(helperSource.Contains("CreateProcessWithTokenW", StringComparison.Ordinal), "UacConfirmationHelper avoids CreateProcessWithTokenW");
                AssertFalse(helperSource.Contains("DuplicateTokenEx", StringComparison.Ordinal), "UacConfirmationHelper avoids DuplicateTokenEx");
                AssertFalse(helperSource.Contains("SeImpersonatePrivilege", StringComparison.Ordinal), "UacConfirmationHelper avoids SeImpersonatePrivilege");

                var appExe = Path.Combine(repoRoot, "src", "UncheckyNG.App", "bin", "Release", "net10.0-windows", "UncheckyNG.exe");
                if (File.Exists(appExe))
                {
                    var liveNonce = Guid.NewGuid().ToString("N").ToUpperInvariant();
                    using var okEvent = new EventWaitHandle(false, EventResetMode.ManualReset, UacConfirmationHelper.BuildOkEventName(liveNonce));
                    using var heldMutex = new Mutex(true, @"Local\UncheckyNG.SingleInstance", out var owned);
                    try
                    {
                        using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                            appExe,
                            $"{UacConfirmationHelper.ConfirmArg} {UacConfirmationHelper.IdArgPrefix}{liveNonce}")
                        {
                            UseShellExecute = false,
                            CreateNoWindow = true
                        });
                        AssertTrue(proc is not null && proc.WaitForExit(5000), "--uac-confirm helper exited within 5s");
                        AssertEq(0, proc!.ExitCode, "--uac-confirm exited with code 0 even with single-instance mutex held");
                        AssertTrue(okEvent.WaitOne(1000), "--uac-confirm signaled the named EventWaitHandle cleanly");
                    }
                    finally
                    {
                        if (owned)
                        {
                            try { heldMutex.ReleaseMutex(); } catch { }
                        }
                    }
                }
            }
        });

        Console.WriteLine($"Result: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "UncheckyNG.slnx")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }

    private sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }

    private sealed class MockUpdateHttpHandler(string checksumsBody, byte[] installerBytes, Uri finalInstallerUri) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.AbsoluteUri ?? string.Empty;
            if (url.EndsWith("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                var resp = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(checksumsBody, System.Text.Encoding.UTF8, "text/plain"),
                    RequestMessage = new HttpRequestMessage(HttpMethod.Get, request.RequestUri)
                };
                return Task.FromResult(resp);
            }

            var binResp = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(installerBytes),
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, finalInstallerUri)
            };
            binResp.Content.Headers.ContentLength = installerBytes.Length;
            return Task.FromResult(binResp);
        }
    }

    private sealed class ChunkedNoLengthHttpHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(body);
            var stream = new MemoryStream(bytes);
            var resp = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StreamContent(stream),
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, request.RequestUri)
            };
            // Explicitly leave ContentLength null to simulate chunked transfer encoding.
            return Task.FromResult(resp);
        }
    }

    private sealed class HiddenStartupTestForm : Form
    {
        private bool _suppressInitialShow = true;

        public HiddenStartupTestForm()
        {
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-2000, -2000);
            Size = new Size(200, 120);
            _ = Handle;
        }

        public void RestoreWindow()
        {
            _suppressInitialShow = false;
            ShowInTaskbar = true;
            if (!Visible)
                Show();
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Activate();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (_suppressInitialShow && value)
            {
                _suppressInitialShow = false;
                if (!IsHandleCreated)
                    CreateHandle();
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }
    }

    private static void PumpUntilDone(Task task, int timeoutSeconds = 20)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        {
            Application.DoEvents();
            if (!task.IsCompleted)
                MsgWaitForMultipleObjects(0, 0, false, 10, QS_ALLINPUT);
        }
        Application.DoEvents();
        if (!task.IsCompleted)
            throw new TimeoutException($"Background scan task timed out after {timeoutSeconds}s");
    }

    private const uint QS_ALLINPUT = 0x04FF;

    [DllImport("user32.dll")]
    private static extern uint MsgWaitForMultipleObjects(uint nCount, nint pHandles, bool bWaitAll, uint dwMilliseconds, uint dwWakeMask);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessageW(nint hWnd, uint msg, nint wParam, nint lParam);

    private static byte[] RenderZonaStyleStrip(bool checkedGlyph, bool withBox, bool withText)
    {
        const int width = 42, height = 34;
        using var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(39, 109, 169));
            if (withBox)
            {
                const int bx = 14, by = 9, s = 16;
                using var fillBrush = new SolidBrush(Color.FromArgb(33, 84, 127));
                g.FillRectangle(fillBrush, bx, by, s, s);
                if (checkedGlyph)
                {
                    using var chkPen = new Pen(Color.White, 2f);
                    g.DrawLines(chkPen, [new Point(bx + 3, by + 7), new Point(bx + 7, by + 11), new Point(bx + 15, by + 1)]);
                }
            }
            if (withText)
            {
                using var font = new Font("Segoe UI", 9.5f);
                TextRenderer.DrawText(g, "Загр", font, new Point(2, 8), Color.White);
            }
        }

        var rect = new Rectangle(0, 0, width, height);
        var data = bmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var buf = new byte[width * height * 4];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            return buf;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    private static byte[] RenderSyntheticCheckBox(
        int width, int height, Color bg, Color tlBorder, Color brBorder, Color boxFill, Color checkColor, bool checkedGlyph)
    {
        using var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(bg);
            const int bx = 4, by = 4, s = 16;
            using (var fillBrush = new SolidBrush(boxFill))
                g.FillRectangle(fillBrush, bx + 1, by + 1, s - 2, s - 2);
            using (var tlPen = new Pen(tlBorder, 1))
            {
                g.DrawLine(tlPen, bx, by, bx + s - 1, by);
                g.DrawLine(tlPen, bx, by, bx, by + s - 1);
            }
            using (var brPen = new Pen(brBorder, 1))
            {
                g.DrawLine(brPen, bx, by + s - 1, bx + s - 1, by + s - 1);
                g.DrawLine(brPen, bx + s - 1, by, bx + s - 1, by + s - 1);
            }
            if (checkedGlyph)
            {
                using var chkPen = new Pen(checkColor, 2f);
                g.DrawLines(chkPen, [new Point(bx + 3, by + 8), new Point(bx + 7, by + 12), new Point(bx + 13, by + 4)]);
            }
        }

        var rect = new Rectangle(0, 0, width, height);
        var data = bmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var buf = new byte[width * height * 4];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            return buf;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    /// <summary>
    /// Native Win32 child window registered under exact class name "TACLCheckBox" with WS_CHILD|WS_VISIBLE|WS_TABSTOP
    /// (GWL_STYLE & 0xF == 0), zero BM_GETCHECK/BM_CLICK support, zero UIA TogglePattern — faithfully replicating
    /// Delphi ACL TACLCheckBox in AIMP 5.40.
    /// </summary>
    private sealed class FakeAclCheckBox : IDisposable
    {
        private const string WindowClassName = "TACLCheckBox";
        private static readonly WndProcDelegate SharedWndProc = StaticWndProc;
        private static readonly Dictionary<nint, FakeAclCheckBox> Instances = [];
        private static bool _classRegistered;

        private bool _checked;
        private bool _pressed;
        private readonly string _caption;
        public nint Handle { get; }

        public bool Checked
        {
            get => _checked;
            set
            {
                _checked = value;
                InvalidateRect(Handle, 0, true);
                UpdateWindow(Handle);
            }
        }

        public FakeAclCheckBox(nint parentHwnd, string caption, int x, int y, int w, int h, bool initialChecked)
        {
            EnsureRegistered();
            _caption = caption;
            _checked = initialChecked;
            // Exact style flags of Delphi TACLCheckBox: WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS | WS_TABSTOP (0x54010000)
            Handle = CreateWindowExW(0, WindowClassName, caption, 0x54010000, x, y, w, h, parentHwnd, 0, GetModuleHandleW(null), 0);
            if (Handle == 0)
                throw new InvalidOperationException($"Failed to create FakeAclCheckBox: {Marshal.GetLastWin32Error()}");
            Instances[Handle] = this;
            InvalidateRect(Handle, 0, true);
            UpdateWindow(Handle);
        }

        private static void EnsureRegistered()
        {
            if (_classRegistered) return;
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                style = 0x0003,
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(SharedWndProc),
                hInstance = GetModuleHandleW(null),
                lpszClassName = WindowClassName
            };
            RegisterClassExW(ref wc);
            _classRegistered = true;
        }

        private static nint StaticWndProc(nint hwnd, uint msg, nint wParam, nint lParam)
        {
            if (Instances.TryGetValue(hwnd, out var self))
            {
                switch (msg)
                {
                    case 0x000F: // WM_PAINT
                        self.OnPaint();
                        return 0;
                    case 0x0201: // WM_LBUTTONDOWN
                        self._pressed = true;
                        return 0;
                    case 0x0202: // WM_LBUTTONUP
                        if (self._pressed)
                        {
                            self._pressed = false;
                            self.Checked = !self.Checked;
                        }
                        return 0;
                }
            }
            return DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        private void OnPaint()
        {
            var hdc = BeginPaint(Handle, out var ps);
            try
            {
                GetClientRect(Handle, out var rc);
                using var g = Graphics.FromHdc(hdc);
                g.Clear(Color.White);
                const int bx = 4, s = 16;
                var by = Math.Max(2, (rc.Bottom - s) / 2);
                using (var pen = new Pen(Color.FromArgb(64, 64, 64), 1))
                    g.DrawRectangle(pen, bx, by, s - 1, s - 1);
                if (_checked)
                {
                    using var chkPen = new Pen(Color.FromArgb(40, 40, 40), 2f);
                    g.DrawLines(chkPen, [new Point(bx + 3, by + 8), new Point(bx + 7, by + 12), new Point(bx + 13, by + 4)]);
                }
                using var font = new Font("Segoe UI", 9f);
                TextRenderer.DrawText(g, _caption, font, new Point(bx + s + 6, Math.Max(2, by - 1)), Color.Black);
            }
            finally
            {
                EndPaint(Handle, ref ps);
            }
        }

        public void Dispose()
        {
            if (Handle != 0)
            {
                Instances.Remove(Handle);
                DestroyWindow(Handle);
            }
        }

        private delegate nint WndProcDelegate(nint hwnd, uint msg, nint wParam, nint lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEXW
        {
            public uint cbSize, style;
            public nint lpfnWndProc;
            public int cbClsExtra, cbWndExtra;
            public nint hInstance, hIcon, hCursor, hbrBackground;
            public string? lpszMenuName;
            public string lpszClassName;
            public nint hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct PAINTSTRUCT
        {
            public nint hdc;
            public bool fErase;
            public RECT rcPaint;
            public bool fRestore, fIncUpdate;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] rgbReserved;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern nint GetModuleHandleW(string? lpModuleName);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern nint CreateWindowExW(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);
        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(nint hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern nint DefWindowProcW(nint hwnd, uint msg, nint wParam, nint lParam);
        [DllImport("user32.dll")]
        private static extern nint BeginPaint(nint hwnd, out PAINTSTRUCT lpPaint);
        [DllImport("user32.dll")]
        private static extern bool EndPaint(nint hwnd, ref PAINTSTRUCT lpPaint);
        [DllImport("user32.dll")]
        private static extern bool GetClientRect(nint hwnd, out RECT lpRect);
        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(nint hwnd, nint lpRect, bool bErase);
        [DllImport("user32.dll")]
        private static extern bool UpdateWindow(nint hwnd);
    }

    private static ControlCandidate CheckBox(string text, bool isChecked = true) =>
        new("cb", ControlKind.CheckBox, text, isChecked, true, true, 1, "Button", [], false);

    private static ControlCandidate Button(string text) =>
        new("btn", ControlKind.Button, text, false, true, true, 1, "Button", [], false);

    private static void AssertAction(InstallerClassifier classifier, WindowCandidate win, ControlCandidate ctrl, ControlAction expected, string label)
    {
        var res = classifier.ClassifyControl(win, ctrl);
        if (res.Action != expected)
            throw new Exception($"{label}: expected {expected}, got {res.Action} ({res.Reason})");
    }

    private static void AssertTrue(bool cond, string label)
    {
        if (!cond) throw new Exception($"Expected true: {label}");
    }

    private static void AssertFalse(bool cond, string label)
    {
        if (cond) throw new Exception($"Expected false: {label}");
    }

    private static void AssertEq<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{label}: expected '{expected}', got '{actual}'");
    }

    private static void Test(string name, Action body)
    {
        try
        {
            body();
            _passed++;
            Console.WriteLine($"  [PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"  [FAIL] {name} -> {ex.Message}");
            if (ex is not Exception || ex.GetType() != typeof(Exception))
                Console.WriteLine($"         {ex}");
        }
    }
}
