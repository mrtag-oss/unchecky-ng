using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace UncheckyNg.Core;

public static class ProcessPrivilegeHelper
{
    public const int IntegrityLow = 0x1000;
    public const int IntegrityMedium = 0x2000;
    public const int IntegrityHigh = 0x3000;
    public const int IntegritySystem = 0x4000;

    private static readonly Lazy<bool> CachedIsElevated = new(ComputeIsCurrentProcessElevated);
    private static readonly Lazy<int> CachedSelfIntegrity = new(() => GetProcessIntegrityLevel(Environment.ProcessId));

    public static bool IsCurrentProcessElevated => CachedIsElevated.Value;

    public static int SelfIntegrityLevel => CachedSelfIntegrity.Value;

    /// <summary>
    /// Returns true when the target process runs at a strictly higher Windows integrity level
    /// than the current process, meaning UIPI will silently block input/control messages to it.
    /// </summary>
    public static bool IsUipiBlocked(int targetPid)
    {
        if (targetPid <= 0 || targetPid == Environment.ProcessId)
            return false;

        var selfLevel = SelfIntegrityLevel;
        if (selfLevel >= IntegritySystem)
            return false;

        var targetLevel = GetProcessIntegrityLevel(targetPid);
        if (targetLevel < 0)
        {
            // If we cannot even query a process's limited info while non-elevated,
            // it is likely protected/elevated (e.g. SYSTEM or PPL).
            return !IsCurrentProcessElevated && selfLevel >= 0 && selfLevel < IntegrityHigh;
        }

        return selfLevel >= 0 && targetLevel > selfLevel;
    }

    public static int GetProcessIntegrityLevel(int pid)
    {
        var proc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proc == 0)
            return -1;

        try
        {
            if (!OpenProcessToken(proc, TOKEN_QUERY, out var token))
                return -1;

            try
            {
                GetTokenInformation(token, TokenIntegrityLevel, 0, 0, out var len);
                if (len <= 0)
                    return -1;

                var buf = Marshal.AllocHGlobal(len);
                try
                {
                    if (!GetTokenInformation(token, TokenIntegrityLevel, buf, len, out _))
                        return -1;

                    // TOKEN_MANDATORY_LABEL starts with SID_AND_ATTRIBUTES { PSID Sid; DWORD Attributes; }
                    var sid = Marshal.ReadIntPtr(buf);
                    if (sid == 0)
                        return -1;

                    var countPtr = GetSidSubAuthorityCount(sid);
                    if (countPtr == 0)
                        return -1;

                    var subAuthCount = Marshal.ReadByte(countPtr);
                    if (subAuthCount == 0)
                        return -1;

                    var ridPtr = GetSidSubAuthority(sid, (uint)(subAuthCount - 1));
                    return ridPtr == 0 ? -1 : Marshal.ReadInt32(ridPtr);
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            finally
            {
                CloseHandle(token);
            }
        }
        finally
        {
            CloseHandle(proc);
        }
    }

    public static string TryGetProcessImageName(int pid)
    {
        var fullPath = TryGetProcessFullImagePath(pid);
        return string.IsNullOrEmpty(fullPath) ? string.Empty : Path.GetFileNameWithoutExtension(fullPath);
    }

    public static string TryGetProcessFullImagePath(int pid)
    {
        var proc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proc == 0)
            return string.Empty;

        try
        {
            var sb = new StringBuilder(1024);
            var size = sb.Capacity;
            if (!QueryFullProcessImageNameW(proc, 0, sb, ref size) || size <= 0)
                return string.Empty;

            return sb.ToString(0, size);
        }
        finally
        {
            CloseHandle(proc);
        }
    }

    /// <summary>
    /// Fast, WMI-free command-line retrieval via NtQueryInformationProcess(ProcessCommandLineInformation = 60).
    /// Requires only PROCESS_QUERY_LIMITED_INFORMATION on Windows 8.1+.
    /// </summary>
    public static string TryGetProcessCommandLine(int pid)
    {
        var proc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proc == 0)
            return string.Empty;

        try
        {
            NtQueryInformationProcess(proc, ProcessCommandLineInformation, 0, 0, out var needed);
            if (needed <= 0 || needed > 65536)
                return string.Empty;

            var buf = Marshal.AllocHGlobal(needed);
            try
            {
                var status = NtQueryInformationProcess(proc, ProcessCommandLineInformation, buf, needed, out _);
                if (status != 0)
                    return string.Empty;

                var us = Marshal.PtrToStructure<UNICODE_STRING>(buf);
                if (us.Buffer == 0 || us.Length == 0)
                    return string.Empty;

                return Marshal.PtrToStringUni(us.Buffer, us.Length / 2) ?? string.Empty;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        catch
        {
            return string.Empty;
        }
        finally
        {
            CloseHandle(proc);
        }
    }

    private static bool ComputeIsCurrentProcessElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return GetProcessIntegrityLevel(Environment.ProcessId) >= IntegrityHigh;
        }
    }

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint TOKEN_QUERY = 0x0008;
    private const int TokenIntegrityLevel = 25;
    private const int ProcessCommandLineInformation = 60;

    [StructLayout(LayoutKind.Sequential)]
    private struct UNICODE_STRING
    {
        public ushort Length;
        public ushort MaximumLength;
        public nint Buffer;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        nint processHandle, int processInformationClass, nint processInformation, int processInformationLength, out int returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint hObject);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(nint hProcess, uint dwFlags, StringBuilder lpExeName, ref int lpdwSize);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(nint ProcessHandle, uint DesiredAccess, out nint TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(nint TokenHandle, int TokenInformationClass, nint TokenInformation, int TokenInformationLength, out int ReturnLength);

    [DllImport("advapi32.dll")]
    private static extern nint GetSidSubAuthorityCount(nint pSid);

    [DllImport("advapi32.dll")]
    private static extern nint GetSidSubAuthority(nint pSid, uint nSubAuthority);
}
