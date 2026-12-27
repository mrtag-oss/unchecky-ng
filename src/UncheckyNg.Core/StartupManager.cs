using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;

namespace UncheckyNg.Core;

public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "UncheckyNg";
    private const string TaskName = "UncheckyNg";
    private const string TaskSchemaNs = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    public static bool IsEnabled()
    {
        if (IsRegistryRunEnabled())
            return true;

        return IsScheduledTaskPresent();
    }

    public static void SetEnabled(bool enabled, string exePath, bool runElevated = true) =>
        TrySetEnabled(enabled, exePath, out _, runElevated);

    public static bool TrySetEnabled(bool enabled, string exePath, out string? warning, bool runElevated = true)
    {
        warning = null;

        if (!enabled)
        {
            DeleteRegistryRun();
            TryDeleteScheduledTask();
            return true;
        }

        var fullExePath = Path.GetFullPath(exePath);

        // When running as Administrator and Administrator mode is enabled (default),
        // register an elevated logon task via XML with battery/time-limit restrictions
        // explicitly disabled so UncheckyNg starts reliably on laptops (AC or battery)
        // with no UAC prompt and never gets killed after 72h.
        if (runElevated && ProcessPrivilegeHelper.IsCurrentProcessElevated)
        {
            if (TryCreateElevatedScheduledTask(fullExePath, out var taskError))
            {
                DeleteRegistryRun();
                return true;
            }

            warning = $"Elevated Task Scheduler registration failed ({taskError}); fell back to HKCU Run.";
        }
        else if (!runElevated)
        {
            TryDeleteScheduledTask();
        }

        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        key.SetValue(ValueName, $"\"{fullExePath}\" --minimized");
        return warning is null;
    }

    /// <summary>
    /// Builds a Windows Task Scheduler 1.2 XML definition for an elevated logon task
    /// that runs on AC and battery power, has no execution time limit, delays slightly
    /// for Explorer startup, and sets WorkingDirectory to the executable folder.
    /// </summary>
    public static string BuildElevatedTaskXml(string exePath, string? userId = null)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            throw new ArgumentException("Executable path cannot be empty.", nameof(exePath));

        var fullExePath = Path.GetFullPath(exePath.Trim().Trim('"'));
        var workingDir = Path.GetDirectoryName(fullExePath);
        var resolvedUserId = !string.IsNullOrWhiteSpace(userId)
            ? userId.Trim()
            : GetCurrentUserId();

        XNamespace ns = TaskSchemaNs;

        var execElement = new XElement(ns + "Exec",
            new XElement(ns + "Command", $"\"{fullExePath}\""),
            new XElement(ns + "Arguments", "--minimized"));

        if (!string.IsNullOrWhiteSpace(workingDir))
            execElement.Add(new XElement(ns + "WorkingDirectory", workingDir));

        var task = new XElement(ns + "Task",
            new XAttribute("version", "1.2"),
            new XElement(ns + "RegistrationInfo",
                new XElement(ns + "Author", "UncheckyNg"),
                new XElement(ns + "Description", "UncheckyNg elevated installer protection")),
            new XElement(ns + "Triggers",
                new XElement(ns + "LogonTrigger",
                    new XElement(ns + "Enabled", "true"),
                    new XElement(ns + "Delay", "PT3S"))),
            new XElement(ns + "Principals",
                new XElement(ns + "Principal",
                    new XAttribute("id", "Author"),
                    new XElement(ns + "UserId", resolvedUserId),
                    new XElement(ns + "LogonType", "InteractiveToken"),
                    new XElement(ns + "RunLevel", "HighestAvailable"))),
            new XElement(ns + "Settings",
                new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                new XElement(ns + "DisallowStartIfOnBatteries", "false"),
                new XElement(ns + "StopIfGoingOnBatteries", "false"),
                new XElement(ns + "AllowHardTerminate", "true"),
                new XElement(ns + "StartWhenAvailable", "true"),
                new XElement(ns + "RunOnlyIfNetworkAvailable", "false"),
                new XElement(ns + "IdleSettings",
                    new XElement(ns + "StopOnIdleEnd", "false"),
                    new XElement(ns + "RestartOnIdle", "false")),
                new XElement(ns + "AllowStartOnDemand", "true"),
                new XElement(ns + "Enabled", "true"),
                new XElement(ns + "Hidden", "false"),
                new XElement(ns + "RunOnlyIfIdle", "false"),
                new XElement(ns + "WakeToRun", "false"),
                new XElement(ns + "ExecutionTimeLimit", "PT0S"),
                new XElement(ns + "Priority", "7")),
            new XElement(ns + "Actions",
                new XAttribute("Context", "Author"),
                execElement));

        var doc = new XDocument(new XDeclaration("1.0", "UTF-16", null), task);
        using var sw = new Utf16StringWriter();
        using (var xw = XmlWriter.Create(sw, new XmlWriterSettings
        {
            Indent = true,
            Encoding = Encoding.Unicode,
            NewLineChars = "\r\n",
            OmitXmlDeclaration = false
        }))
        {
            doc.Save(xw);
        }

        return sw.ToString();
    }

    /// <summary>
    /// Checks whether an existing Task Scheduler XML definition for the same executable
    /// has legacy restrictive defaults (battery blocks, 72h limit, missing delay/working dir).
    /// </summary>
    public static bool NeedsTaskRepair(string taskXml, string expectedExePath)
    {
        if (string.IsNullOrWhiteSpace(taskXml) || string.IsNullOrWhiteSpace(expectedExePath))
            return false;

        try
        {
            var doc = XDocument.Parse(taskXml);
            var root = doc.Root;
            if (root is null)
                return false;

            var ns = root.Name.Namespace;
            var exec = root.Descendants(ns + "Exec").FirstOrDefault();
            var cmdRaw = exec?.Element(ns + "Command")?.Value?.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(cmdRaw))
                return false;

            var expectedFull = Path.GetFullPath(expectedExePath.Trim().Trim('"'));
            string actualFull;
            try { actualFull = Path.GetFullPath(cmdRaw); }
            catch { return false; }

            if (!string.Equals(actualFull, expectedFull, StringComparison.OrdinalIgnoreCase))
                return false;

            var settings = root.Element(ns + "Settings");
            if (settings is null)
                return true;

            var disallowBattery = settings.Element(ns + "DisallowStartIfOnBatteries")?.Value?.Trim();
            var stopBattery = settings.Element(ns + "StopIfGoingOnBatteries")?.Value?.Trim();
            var timeLimit = settings.Element(ns + "ExecutionTimeLimit")?.Value?.Trim();
            var workDir = exec?.Element(ns + "WorkingDirectory")?.Value?.Trim();
            var logonDelay = root.Descendants(ns + "LogonTrigger").FirstOrDefault()?.Element(ns + "Delay")?.Value?.Trim();

            if (!string.Equals(disallowBattery, "false", StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.Equals(stopBattery, "false", StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.Equals(timeLimit, "PT0S", StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.IsNullOrWhiteSpace(workDir))
                return true;
            if (string.IsNullOrWhiteSpace(logonDelay))
                return true;

            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// If running elevated and the existing \UncheckyNg task points to this executable
    /// with broken legacy defaults (e.g. DisallowStartIfOnBatteries=true), re-registers
    /// it using the hardened XML definition.
    /// </summary>
    public static bool EnsureElevatedTaskHealthy(string exePath)
    {
        if (!ProcessPrivilegeHelper.IsCurrentProcessElevated || string.IsNullOrWhiteSpace(exePath))
            return false;

        // If autostart was previously configured via HKCU Run (e.g. while non-admin) and
        // Administrator mode is now active, transparently upgrade it to an elevated logon task.
        if (IsRegistryRunEnabled() && !IsScheduledTaskPresent())
            return TrySetEnabled(true, exePath, out _, runElevated: true);

        var query = RunSchtasks($"/Query /TN \"{TaskName}\" /XML");
        if (query.ExitCode != 0 || string.IsNullOrWhiteSpace(query.StdOut))
            return false;

        if (!NeedsTaskRepair(query.StdOut, exePath))
            return false;

        return TryCreateElevatedScheduledTask(Path.GetFullPath(exePath), out _);
    }

    private static string GetCurrentUserId()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (identity.User?.Value is { Length: > 0 } sid)
                return sid;
            if (!string.IsNullOrWhiteSpace(identity.Name))
                return identity.Name;
        }
        catch { }

        return string.IsNullOrWhiteSpace(Environment.UserDomainName)
            ? Environment.UserName
            : $"{Environment.UserDomainName}\\{Environment.UserName}";
    }

    private static bool IsRegistryRunEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch
        {
            return false;
        }
    }

    private static void DeleteRegistryRun()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch { }
    }

    private static bool IsScheduledTaskPresent() =>
        RunSchtasks($"/Query /TN \"{TaskName}\"").ExitCode == 0;

    private static bool TryCreateElevatedScheduledTask(string exePath, out string? error)
    {
        error = null;
        string? tempXmlPath = null;
        try
        {
            var xml = BuildElevatedTaskXml(exePath);
            tempXmlPath = Path.Combine(Path.GetTempPath(), $"UncheckyNg_task_{Guid.NewGuid():N}.xml");
            File.WriteAllText(tempXmlPath, xml, new UnicodeEncoding(bigEndian: false, byteOrderMark: true));

            var res = RunSchtasks($"/Create /TN \"{TaskName}\" /XML \"{tempXmlPath}\" /F");
            if (res.ExitCode == 0)
                return true;

            error = string.IsNullOrWhiteSpace(res.StdErr)
                ? (string.IsNullOrWhiteSpace(res.StdOut) ? $"exit code {res.ExitCode}" : res.StdOut.Trim())
                : res.StdErr.Trim();
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (!string.IsNullOrEmpty(tempXmlPath))
            {
                try { File.Delete(tempXmlPath); } catch { }
            }
        }
    }

    private static void TryDeleteScheduledTask() =>
        RunSchtasks($"/Delete /TN \"{TaskName}\" /F");

    private static (int ExitCode, string StdOut, string StdErr) RunSchtasks(string arguments)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (proc is null)
                return (-1, string.Empty, "Could not start schtasks.exe");

            var stdOutTask = proc.StandardOutput.ReadToEndAsync();
            var stdErrTask = proc.StandardError.ReadToEndAsync();

            if (!proc.WaitForExit(6000))
            {
                try { proc.Kill(); } catch { }
                return (-1, string.Empty, "schtasks.exe timed out");
            }

            var stdOut = stdOutTask.GetAwaiter().GetResult();
            var stdErr = stdErrTask.GetAwaiter().GetResult();
            return (proc.ExitCode, stdOut, stdErr);
        }
        catch (Exception ex)
        {
            return (-1, string.Empty, ex.Message);
        }
    }

    private sealed class Utf16StringWriter : StringWriter
    {
        public override Encoding Encoding => Encoding.Unicode;
    }
}
