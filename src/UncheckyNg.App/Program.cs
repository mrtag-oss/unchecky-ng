using System.Runtime.InteropServices;
using UncheckyNg.Core;

namespace UncheckyNg.App;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\UncheckyNg.SingleInstance";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Any(IsCliFlag))
            return RunCli(args);

        var startMinimized = args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        var waitPrevious = args.Any(a => string.Equals(a, "--elevated-restart", StringComparison.OrdinalIgnoreCase));

        using var mutex = new Mutex(false, SingleInstanceMutexName);
        var acquired = false;
        try
        {
            var timeout = waitPrevious ? TimeSpan.FromSeconds(4) : TimeSpan.Zero;
            acquired = mutex.WaitOne(timeout, false);
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }

        if (!acquired)
        {
            if (!startMinimized)
            {
                var settings = SettingsStore.Load();
                var t = UiStrings.For(settings.Language);
                MessageBox.Show(t.AlreadyRunning, "UncheckyNg", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return 0;
        }

        try
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm(startMinimized));
        }
        finally
        {
            try { mutex.ReleaseMutex(); } catch { }
        }
        return 0;
    }

    private static bool IsCliFlag(string arg) =>
        arg.ToLowerInvariant() is
            "--help" or "-h" or
            "--scan-once" or
            "--watch" or
            "--dry-run" or
            "--hosts-status" or
            "--hosts-apply" or
            "--hosts-remove" or
            "--blocks-status" or
            "--remove-system-blocks" or
            "--autostart-enable" or
            "--autostart-disable" or
            "--export-rules" ||
        arg.StartsWith("--init-language=", StringComparison.OrdinalIgnoreCase);

    private static int RunCli(string[] args)
    {
        var lower = args.Select(a => a.ToLowerInvariant()).ToHashSet();
        var quiet = lower.Contains("--quiet") || lower.Contains("/s") || lower.Contains("--silent");
        if (!quiet)
            AttachParentConsoleIfNeeded();

        var initLangArg = args.FirstOrDefault(a => a.StartsWith("--init-language=", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(initLangArg))
        {
            var langVal = initLangArg["--init-language=".Length..].Trim();
            var normalizedLang = LanguageCatalog.ResolveInstallerLanguage(langVal);
            var settingsPath = SettingsStore.GetDefaultSettingsPath();
            if (!File.Exists(settingsPath))
                SettingsStore.Save(new AppSettings { Language = normalizedLang }, settingsPath);
            // Ensure rules.json in %LocalAppData%\UncheckyNg is created/migrated on install.
            RulesStore.LoadOrCreate(Path.Combine(SettingsStore.GetAppDataDir(), "rules.json"));
            return 0;
        }

        if (lower.Contains("--autostart-enable"))
        {
            var exePath = Environment.ProcessPath ?? Application.ExecutablePath;
            var ok = StartupManager.TrySetEnabled(true, exePath, out var warn);
            if (!quiet && !string.IsNullOrWhiteSpace(warn))
                Console.WriteLine(warn);
            return ok ? 0 : 0; // Registry fallback already applied if Task Scheduler warned
        }

        if (lower.Contains("--autostart-disable"))
        {
            var exePath = Environment.ProcessPath ?? Application.ExecutablePath;
            StartupManager.SetEnabled(false, exePath);
            return 0;
        }

        var dryRun = lower.Contains("--dry-run");
        var rules = RulesStore.LoadOrCreate();
        var settings = SettingsStore.Load();

        if (lower.Contains("--help") || lower.Contains("-h"))
        {
            Console.WriteLine("UncheckyNg — clean-room, injection-free installer offer guard");
            Console.WriteLine("Usage:");
            Console.WriteLine("  UncheckyNg.exe                  Launch GUI + tray icon");
            Console.WriteLine("  UncheckyNg.exe --minimized      Launch minimized to tray");
            Console.WriteLine("  UncheckyNg.exe --scan-once [--dry-run]");
            Console.WriteLine("  UncheckyNg.exe --watch [--dry-run]");
            Console.WriteLine("  UncheckyNg.exe --hosts-status");
            Console.WriteLine("  UncheckyNg.exe --hosts-apply    (requires Administrator)");
            Console.WriteLine("  UncheckyNg.exe --hosts-remove   (requires Administrator)");
            Console.WriteLine("  UncheckyNg.exe --blocks-status  Show UncheckyNg app blocks & Windows system blocks");
            Console.WriteLine("  UncheckyNg.exe --remove-system-blocks (requires Administrator)");
            Console.WriteLine("  UncheckyNg.exe --autostart-enable / --autostart-disable");
            Console.WriteLine("  UncheckyNg.exe --export-rules   Save default rules.json beside exe");
            return 0;
        }

        if (lower.Contains("--blocks-status"))
        {
            Console.WriteLine($"UncheckyNg blocked app rules ({rules.BlockedApps.Count}):");
            foreach (var r in rules.BlockedApps)
                Console.WriteLine($"  [{(r.Enabled ? "ON" : "OFF")}] {r.Name} | procs=[{string.Join(", ", r.ProcessNames)}] | paths=[{string.Join(", ", r.PathPatterns)}]");

            var sys = SystemBlockCleaner.GetStatus(rules.BlockedApps);
            Console.WriteLine($"Windows system blocks detected: {sys.TotalCount}");
            foreach (var x in sys.DisallowRunEntries) Console.WriteLine($"  DisallowRun: {x}");
            foreach (var x in sys.AppLockerPublisherRules) Console.WriteLine($"  AppLocker:   {x}");
            foreach (var x in sys.DisallowedCertificates) Console.WriteLine($"  Certificate: {x}");
            foreach (var x in sys.ZoneBlockedFiles) Console.WriteLine($"  Zone.Id:     {x}");
            return 0;
        }

        if (lower.Contains("--remove-system-blocks"))
        {
            var res = SystemBlockCleaner.RemoveAll(rules.BlockedApps);
            Console.WriteLine($"Removed: {res.RemovedCount}, AccessDenied: {res.AccessDeniedCount}");
            foreach (var d in res.Details)
                Console.WriteLine($"  {d}");
            return res.AccessDeniedCount == 0 ? 0 : 1;
        }

        if (lower.Contains("--export-rules"))
        {
            var target = Path.Combine(AppContext.BaseDirectory, "rules.json");
            RulesStore.Save(DefaultRules.Create(), target);
            Console.WriteLine($"Exported default rules to: {target}");
            return 0;
        }

        if (lower.Contains("--hosts-status"))
        {
            var st = HostsManager.GetStatus(rules.HostsBlockDomains);
            Console.WriteLine($"Path:    {st.HostsPath}");
            Console.WriteLine($"Exists:  {st.Exists}");
            Console.WriteLine($"Block:   {st.BlockPresent} ({st.ManagedDomainCount}/{st.ExpectedDomainCount}, upToDate={st.UpToDate})");
            Console.WriteLine($"CanWrite:{st.CanWrite}");
            if (!string.IsNullOrEmpty(st.Error))
                Console.WriteLine($"Error:   {st.Error}");
            return 0;
        }

        if (lower.Contains("--hosts-apply"))
        {
            try
            {
                HostsManager.Apply(rules.HostsBlockDomains);
                Console.WriteLine("UncheckyNg hosts block applied.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Failed to apply hosts block: {ex.Message}");
                return 1;
            }
        }

        if (lower.Contains("--hosts-remove"))
        {
            try
            {
                HostsManager.Remove();
                Console.WriteLine("UncheckyNg hosts block removed.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Failed to remove hosts block: {ex.Message}");
                return 1;
            }
        }

        var scanner = new WindowScanner(new InstallerClassifier(rules));
        var blocker = new ProcessBlocker(rules.BlockedApps);
        if (lower.Contains("--scan-once"))
        {
            var events = new List<ScanEvent>();
            events.AddRange(blocker.ScanAndBlockOnce(dryRun));
            events.AddRange(scanner.ScanOnce(dryRun, settings.UserExcludedProcesses));
            Console.WriteLine($"Scan complete ({(dryRun ? "dry-run" : "live")}, admin={ProcessPrivilegeHelper.IsCurrentProcessElevated}), events: {events.Count}");
            foreach (var ev in events)
            {
                var elev = ev.RequiresElevation ? " [REQUIRES ADMIN]" : string.Empty;
                Console.WriteLine($"  [{ev.ProcessName}] {ev.Action} applied={ev.Applied}{elev}: {ev.ControlText} ({ev.Reason})");
            }
            return 0;
        }

        if (lower.Contains("--watch"))
        {
            Console.WriteLine($"Watching installer windows & blocked apps ({(dryRun ? "dry-run" : "live")}, admin={ProcessPrivilegeHelper.IsCurrentProcessElevated}). Press Ctrl+C to stop.");
            if (!ProcessPrivilegeHelper.IsCurrentProcessElevated && !dryRun)
                Console.WriteLine("Note: Running without Administrator privileges — UAC-elevated installers (e.g. AIMP, Inno, MSI) will be blocked by Windows UIPI.");
            settings.DryRun = dryRun;
            settings.ProtectionEnabled = true;
            var log = new ActivityLog();
            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };

            var lastWinScan = DateTimeOffset.MinValue;
            while (!cts.IsCancellationRequested)
            {
                foreach (var ev in blocker.ScanAndBlockOnce(dryRun, deduplicateDryRun: true))
                {
                    log.Add(ev);
                    Console.WriteLine($"[{ev.Timestamp:HH:mm:ss}] [{ev.ProcessName}] {ev.Action} applied={ev.Applied}: {ev.ControlText}");
                }

                var now = DateTimeOffset.UtcNow;
                if ((now - lastWinScan).TotalMilliseconds >= Math.Clamp(settings.ScanIntervalMs, 250, 5000))
                {
                    lastWinScan = now;
                    foreach (var ev in scanner.ScanOnce(dryRun, settings.UserExcludedProcesses))
                    {
                        log.Add(ev);
                        Console.WriteLine($"[{ev.Timestamp:HH:mm:ss}] [{ev.ProcessName}] {ev.Action} applied={ev.Applied}: {ev.ControlText}");
                    }
                }

                try { Task.Delay(200, cts.Token).GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { break; }
            }
            return 0;
        }

        return 0;
    }

    private static void AttachParentConsoleIfNeeded()
    {
        if (!AttachConsole(ATTACH_PARENT_PROCESS))
            AllocConsole();
    }

    private const int ATTACH_PARENT_PROCESS = -1;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll")]
    private static extern bool AllocConsole();
}
