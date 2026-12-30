using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;
using UncheckyNG.Core;

namespace UncheckyNG.Setup;

public sealed class InstallOptions
{
    public string InstallDir { get; set; } = SetupEngine.GetDefaultInstallDir();
    public bool CreateStartMenuShortcut { get; set; } = true;
    public bool CreateDesktopShortcut { get; set; } = true;
    public bool EnableAutostart { get; set; } = true;
    public bool ApplyHostsBlock { get; set; } = false;
    public bool CleanLegacySystemBlocks { get; set; } = false;
    public bool LaunchAfterInstall { get; set; } = true;
    public bool RegisterInWindows { get; set; } = true;
    public bool StopRunningInstances { get; set; } = true;
    public string Language { get; set; } = SetupEngine.DetectDefaultLanguage();
    public string? ExternalPayloadZip { get; set; }
}

public sealed class UninstallOptions
{
    public string InstallDir { get; set; } = SetupEngine.GetInstalledDirOrDefault();
    public bool RemoveHostsBlock { get; set; } = true;
    public bool RemoveUserData { get; set; } = false;
    public bool UnregisterFromWindows { get; set; } = true;
    public bool RemoveShortcuts { get; set; } = true;
    public bool RemoveAutostart { get; set; } = true;
    public bool StopRunningInstances { get; set; } = true;
    public bool ScheduleSelfDelete { get; set; } = true;
    public string Language { get; set; } = SetupEngine.DetectDefaultLanguage();
}

public sealed record InstallResult(string InstallDir, string InstalledExePath, int FilesExtracted, IReadOnlyList<string> Warnings);

public sealed record UninstallResult(string InstallDir, IReadOnlyList<string> Warnings);

public static class SetupEngine
{
    public const string AppVersion = "1.0.8";
    public const string ProductName = "UncheckyNG";
    public const string PayloadResourceName = "UncheckyNG.Payload.zip";
    private const string UninstallRegistrySubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\UncheckyNG";

    public static string GetDefaultInstallDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), ProductName);

    public static string DetectDefaultLanguage()
    {
        try
        {
            var settingsPath = SettingsStore.GetDefaultSettingsPath();
            if (File.Exists(settingsPath))
            {
                var saved = SettingsStore.Load(settingsPath);
                if (!string.IsNullOrWhiteSpace(saved.Language))
                    return LanguageCatalog.Normalize(saved.Language, AppSettings.GetDefaultLanguage());
            }
        }
        catch { }

        return AppSettings.GetDefaultLanguage();
    }

    public static string? GetExistingInstallDir()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(UninstallRegistrySubKey, writable: false);
            var loc = key?.GetValue("InstallLocation") as string;
            if (!string.IsNullOrWhiteSpace(loc))
                return loc.TrimEnd('\\');
        }
        catch { }

        var defaultDir = GetDefaultInstallDir();
        if (File.Exists(Path.Combine(defaultDir, "UncheckyNG.exe")))
            return defaultDir;

        return null;
    }

    public static string GetInstalledDirOrDefault()
    {
        var selfPath = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(selfPath) &&
            string.Equals(Path.GetFileName(selfPath), "Uninstall.exe", StringComparison.OrdinalIgnoreCase))
        {
            var dir = Path.GetDirectoryName(selfPath);
            if (!string.IsNullOrEmpty(dir))
                return dir;
        }

        return GetExistingInstallDir() ?? GetDefaultInstallDir();
    }

    public static bool HasEmbeddedPayload()
    {
        var asm = Assembly.GetExecutingAssembly();
        return asm.GetManifestResourceInfo(PayloadResourceName) is not null;
    }

    public static InstallResult Install(InstallOptions options, IProgress<(int Percent, string Message)>? progress = null)
    {
        var isRu = !string.Equals(options.Language, "en", StringComparison.OrdinalIgnoreCase);
        var warnings = new List<string>();
        var installDir = Path.GetFullPath(options.InstallDir.Trim());
        if (string.IsNullOrWhiteSpace(installDir))
            throw new ArgumentException("Install directory cannot be empty.");

        if (options.StopRunningInstances)
        {
            progress?.Report((10, isRu ? "Остановка запущенных копий UncheckyNG…" : "Stopping running UncheckyNG instances..."));
            StopRunningUncheckyNG(warnings);
        }

        progress?.Report((25, isRu ? $"Подготовка папки {installDir}…" : $"Preparing folder {installDir}..."));
        Directory.CreateDirectory(installDir);

        progress?.Report((45, isRu ? "Распаковка файлов UncheckyNG…" : "Extracting UncheckyNG files..."));
        var extractedCount = ExtractPayload(installDir, options.ExternalPayloadZip);

        var installedExe = Path.Combine(installDir, "UncheckyNG.exe");
        if (!File.Exists(installedExe))
            throw new InvalidOperationException($"Payload did not contain UncheckyNG.exe ({installDir}).");

        // Ensure user-writable rules.json in %LocalAppData%\UncheckyNG exists and is upgraded to current schema.
        var rulesPath = Path.Combine(SettingsStore.GetAppDataDir(), "rules.json");
        var rules = RulesStore.LoadOrCreate(rulesPath);

        // On fresh real install, seed settings.json with the installer's selected language.
        if (options.RegisterInWindows)
        {
            try
            {
                var settingsPath = SettingsStore.GetDefaultSettingsPath();
                if (!File.Exists(settingsPath))
                    SettingsStore.Save(new AppSettings { Language = isRu ? "ru" : "en" }, settingsPath);
            }
            catch { }
        }

        // Copy installer binary as Uninstall.exe inside InstallDir.
        var uninstallExe = Path.Combine(installDir, "Uninstall.exe");
        var selfExe = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(selfExe) &&
            File.Exists(selfExe) &&
            !string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(uninstallExe), StringComparison.OrdinalIgnoreCase))
        {
            progress?.Report((60, isRu ? "Установка деинсталлятора (Uninstall.exe)…" : "Installing uninstaller (Uninstall.exe)..."));
            File.Copy(selfExe, uninstallExe, overwrite: true);
        }

        if (options.CreateStartMenuShortcut)
        {
            progress?.Report((70, isRu ? "Создание ярлыков в меню «Пуск»…" : "Creating Start Menu shortcuts..."));
            TryCreateStartMenuShortcuts(installedExe, uninstallExe, isRu, warnings);
        }

        if (options.CreateDesktopShortcut)
        {
            progress?.Report((76, isRu ? "Создание ярлыка на рабочем столе…" : "Creating Desktop shortcut..."));
            TryCreateDesktopShortcut(installedExe, isRu, warnings);
        }

        if (options.RegisterInWindows)
        {
            progress?.Report((82, isRu ? "Регистрация в «Приложения и возможности» Windows…" : "Registering in Windows Apps & Features..."));
            RegisterUninstallEntry(installDir, installedExe, uninstallExe, warnings);
        }

        if (options.EnableAutostart)
        {
            progress?.Report((88, isRu ? "Настройка автозапуска с Windows…" : "Configuring Windows autostart..."));
            try
            {
                if (!StartupManager.TrySetEnabled(true, installedExe, out var startupWarn) &&
                    !string.IsNullOrWhiteSpace(startupWarn))
                {
                    warnings.Add(startupWarn);
                }
            }
            catch (Exception ex)
            {
                warnings.Add($"Autostart setup warning: {ex.Message}");
            }
        }

        if (options.ApplyHostsBlock)
        {
            progress?.Report((92, isRu ? "Применение блока рекламных CDN в файле hosts…" : "Applying adware CDN block to hosts file..."));
            try
            {
                HostsManager.Apply(rules.HostsBlockDomains);
            }
            catch (Exception ex)
            {
                warnings.Add($"Hosts block warning: {ex.Message}");
            }
        }

        if (options.CleanLegacySystemBlocks)
        {
            progress?.Report((96, isRu ? "Очистка системных блокировок Windows (Yandex / MAX)…" : "Cleaning legacy Windows system blocks (Yandex / MAX)..."));
            try
            {
                var res = SystemBlockCleaner.RemoveAll(rules.BlockedApps);
                if (res.AccessDeniedCount > 0)
                    warnings.Add($"System blocks cleanup partial: removed={res.RemovedCount}, denied={res.AccessDeniedCount}");
            }
            catch (Exception ex)
            {
                warnings.Add($"System blocks cleanup warning: {ex.Message}");
            }
        }

        progress?.Report((100, isRu ? "Установка завершена!" : "Installation complete!"));
        return new InstallResult(installDir, installedExe, extractedCount, warnings);
    }

    public static UninstallResult Uninstall(UninstallOptions options, IProgress<(int Percent, string Message)>? progress = null)
    {
        var isRu = !string.Equals(options.Language, "en", StringComparison.OrdinalIgnoreCase);
        var warnings = new List<string>();
        var installDir = Path.GetFullPath(options.InstallDir.Trim());

        if (options.StopRunningInstances)
        {
            progress?.Report((15, isRu ? "Остановка UncheckyNG…" : "Stopping UncheckyNG..."));
            StopRunningUncheckyNG(warnings);
        }

        if (options.RemoveAutostart)
        {
            progress?.Report((30, isRu ? "Отключение автозапуска…" : "Removing autostart..."));
            try
            {
                StartupManager.SetEnabled(false, Path.Combine(installDir, "UncheckyNG.exe"));
            }
            catch (Exception ex)
            {
                warnings.Add($"Autostart removal warning: {ex.Message}");
            }
        }

        if (options.RemoveHostsBlock)
        {
            progress?.Report((45, isRu ? "Удаление блока UncheckyNG из файла hosts…" : "Removing UncheckyNG block from hosts file..."));
            try
            {
                HostsManager.Remove();
            }
            catch (Exception ex)
            {
                warnings.Add($"Hosts removal warning: {ex.Message}");
            }
        }

        if (options.RemoveShortcuts)
        {
            progress?.Report((60, isRu ? "Удаление ярлыков…" : "Removing shortcuts..."));
            RemoveShortcuts(warnings);
        }

        if (options.UnregisterFromWindows)
        {
            progress?.Report((72, isRu ? "Удаление записи из реестра Windows…" : "Removing Windows registry entry..."));
            try
            {
                Registry.LocalMachine.DeleteSubKeyTree(UninstallRegistrySubKey, throwOnMissingSubKey: false);
            }
            catch (Exception ex)
            {
                warnings.Add($"Uninstall registry cleanup warning: {ex.Message}");
            }
        }

        progress?.Report((84, isRu ? "Удаление файлов программы…" : "Removing installed files..."));
        DeleteInstalledFiles(installDir, warnings);

        if (options.RemoveUserData)
        {
            progress?.Report((92, isRu ? "Удаление настроек и журнала пользователя…" : "Removing user settings and logs..."));
            var appDataDir = SettingsStore.GetAppDataDir();
            if (Directory.Exists(appDataDir))
            {
                try
                {
                    Directory.Delete(appDataDir, recursive: true);
                }
                catch (Exception ex)
                {
                    warnings.Add($"User data removal warning: {ex.Message}");
                }
            }
        }

        if (options.ScheduleSelfDelete && Directory.Exists(installDir))
        {
            var selfPath = Environment.ProcessPath;
            var selfInsideInstallDir = !string.IsNullOrEmpty(selfPath) &&
                Path.GetFullPath(selfPath).StartsWith(installDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

            if (selfInsideInstallDir)
            {
                ScheduleDirectorySelfDelete(installDir);
            }
            else
            {
                try { Directory.Delete(installDir, recursive: true); }
                catch { ScheduleDirectorySelfDelete(installDir); }
            }
        }

        progress?.Report((100, isRu ? "Удаление завершено!" : "Uninstall complete!"));
        return new UninstallResult(installDir, warnings);
    }

    public static void LaunchInstalledApp(string exePath)
    {
        if (!File.Exists(exePath))
            return;

        using var _ = Process.Start(new ProcessStartInfo(exePath)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty
        });
    }

    private static int ExtractPayload(string installDir, string? externalPayloadZip)
    {
        using var stream = OpenPayloadStream(externalPayloadZip);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

        var fullRoot = Path.GetFullPath(installDir);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
            fullRoot += Path.DirectorySeparatorChar;

        var count = 0;
        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                var subDir = Path.GetFullPath(Path.Combine(installDir, entry.FullName));
                if (subDir.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                    Directory.CreateDirectory(subDir);
                continue;
            }

            var destPath = Path.GetFullPath(Path.Combine(installDir, entry.FullName));
            if (!destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Unsafe path in payload archive: {entry.FullName}");

            var parentDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir))
                Directory.CreateDirectory(parentDir);

            entry.ExtractToFile(destPath, overwrite: true);
            count++;
        }

        return count;
    }

    private static Stream OpenPayloadStream(string? externalPayloadZip)
    {
        if (!string.IsNullOrWhiteSpace(externalPayloadZip) && File.Exists(externalPayloadZip))
            return File.OpenRead(externalPayloadZip);

        var asm = Assembly.GetExecutingAssembly();
        var embedded = asm.GetManifestResourceStream(PayloadResourceName);
        if (embedded is not null)
            return embedded;

        var beside = Path.Combine(AppContext.BaseDirectory, "payload.zip");
        if (File.Exists(beside))
            return File.OpenRead(beside);

        throw new FileNotFoundException("Embedded payload archive was not found. Rebuild the installer via build-installer.ps1.");
    }

    private static void StopRunningUncheckyNG(List<string> warnings)
    {
        var selfPid = Environment.ProcessId;
        foreach (var procName in new[] { "UncheckyNG", "UncheckyNG.App" })
        {
            Process[] procs;
            try { procs = Process.GetProcessesByName(procName); }
            catch { continue; }

            foreach (var proc in procs)
            {
                var pid = -1;
                try
                {
                    pid = proc.Id;
                    if (pid == selfPid)
                        continue;

                    try
                    {
                        proc.CloseMainWindow();
                        if (proc.WaitForExit(1200))
                            continue;
                    }
                    catch { }

                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(2500);
                }
                catch (Exception ex)
                {
                    warnings.Add($"Could not stop running process {procName} (PID {pid}): {ex.Message}");
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
    }

    private static void TryCreateStartMenuShortcuts(string installedExe, string uninstallExe, bool isRu, List<string> warnings)
    {
        try
        {
            var programsRoot = ProcessPrivilegeHelper.IsCurrentProcessElevated
                ? Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
                : Environment.GetFolderPath(Environment.SpecialFolder.Programs);

            var folder = Path.Combine(programsRoot, ProductName);
            Directory.CreateDirectory(folder);

            CreateShortcut(
                Path.Combine(folder, "UncheckyNG.lnk"),
                installedExe,
                string.Empty,
                Path.GetDirectoryName(installedExe) ?? string.Empty,
                isRu ? "UncheckyNG — защита установщиков" : "UncheckyNG — Installer Guard",
                installedExe);

            if (File.Exists(uninstallExe))
            {
                CreateShortcut(
                    Path.Combine(folder, "Uninstall UncheckyNG.lnk"),
                    uninstallExe,
                    "--uninstall",
                    Path.GetDirectoryName(uninstallExe) ?? string.Empty,
                    isRu ? "Удалить UncheckyNG" : "Uninstall UncheckyNG",
                    uninstallExe);
            }
        }
        catch (Exception ex)
        {
            warnings.Add($"Start Menu shortcut warning: {ex.Message}");
        }
    }

    private static void TryCreateDesktopShortcut(string installedExe, bool isRu, List<string> warnings)
    {
        try
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            CreateShortcut(
                Path.Combine(desktop, "UncheckyNG.lnk"),
                installedExe,
                string.Empty,
                Path.GetDirectoryName(installedExe) ?? string.Empty,
                isRu ? "UncheckyNG — защита установщиков" : "UncheckyNG — Installer Guard",
                installedExe);
        }
        catch (Exception ex)
        {
            warnings.Add($"Desktop shortcut warning: {ex.Message}");
        }
    }

    private static void CreateShortcut(string shortcutPath, string targetPath, string arguments, string workingDir, string description, string iconPath)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
                        ?? throw new InvalidOperationException("WScript.Shell COM object is unavailable.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        object? shortcutObj = null;
        try
        {
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            shortcutObj = shortcut;
            shortcut.TargetPath = targetPath;
            shortcut.Arguments = arguments;
            shortcut.WorkingDirectory = workingDir;
            shortcut.Description = description;
            shortcut.IconLocation = $"{iconPath},0";
            shortcut.Save();
        }
        finally
        {
            if (shortcutObj is not null)
            {
                try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcutObj); } catch { }
            }
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    private static void RemoveShortcuts(List<string> warnings)
    {
        var desktopCandidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "UncheckyNG.lnk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "UncheckyNG.lnk")
        };

        foreach (var lnk in desktopCandidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(lnk))
                continue;
            try { File.Delete(lnk); }
            catch (Exception ex) { warnings.Add($"Shortcut delete warning ({lnk}): {ex.Message}"); }
        }

        var startMenuFolders = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), ProductName),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ProductName)
        };

        foreach (var dir in startMenuFolders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(dir))
                continue;
            try { Directory.Delete(dir, recursive: true); }
            catch (Exception ex) { warnings.Add($"Start Menu folder delete warning ({dir}): {ex.Message}"); }
        }
    }

    private static void RegisterUninstallEntry(string installDir, string installedExe, string uninstallExe, List<string> warnings)
    {
        try
        {
            long totalBytes = 0;
            var enumOpts = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            };
            foreach (var f in Directory.EnumerateFiles(installDir, "*", enumOpts))
            {
                try { totalBytes += new FileInfo(f).Length; } catch { }
            }
            var estimatedKb = (int)Math.Max(1, totalBytes / 1024);

            using var key = Registry.LocalMachine.CreateSubKey(UninstallRegistrySubKey, writable: true);
            key.SetValue("DisplayName", ProductName, RegistryValueKind.String);
            key.SetValue("DisplayVersion", AppVersion, RegistryValueKind.String);
            key.SetValue("Publisher", "UncheckyNG", RegistryValueKind.String);
            key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
            key.SetValue("DisplayIcon", $"{installedExe},0", RegistryValueKind.String);
            key.SetValue("UninstallString", $"\"{uninstallExe}\" --uninstall", RegistryValueKind.String);
            key.SetValue("QuietUninstallString", $"\"{uninstallExe}\" --uninstall --silent", RegistryValueKind.String);
            key.SetValue("EstimatedSize", estimatedKb, RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
        }
        catch (Exception ex)
        {
            warnings.Add($"Uninstall registry warning: {ex.Message}");
        }
    }

    private static void DeleteInstalledFiles(string installDir, List<string> warnings)
    {
        if (!Directory.Exists(installDir))
            return;

        var selfPath = Environment.ProcessPath is { Length: > 0 } p ? Path.GetFullPath(p) : string.Empty;
        var enumOpts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };
        foreach (var file in Directory.EnumerateFiles(installDir, "*", enumOpts))
        {
            var full = Path.GetFullPath(file);
            if (!string.IsNullOrEmpty(selfPath) && string.Equals(full, selfPath, StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                var attrs = File.GetAttributes(full);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(full, attrs & ~FileAttributes.ReadOnly);
                File.Delete(full);
            }
            catch (Exception ex)
            {
                warnings.Add($"File delete warning ({Path.GetFileName(full)}): {ex.Message}");
            }
        }
    }

    private static void ScheduleDirectorySelfDelete(string installDir)
    {
        try
        {
            var escaped = installDir.Replace("\"", "\"\"");
            var args = $"/C timeout /t 2 /nobreak > NUL & rd /s /q \"{escaped}\"";
            using var _ = Process.Start(new ProcessStartInfo("cmd.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch { }
    }
}
