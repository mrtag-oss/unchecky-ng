using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("UncheckyNg Setup")]
[assembly: AssemblyProduct("UncheckyNg")]
[assembly: AssemblyDescription("UncheckyNg Setup Bootstrapper (.NET 10 Desktop Runtime check & installer)")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace UncheckyNg.Bootstrapper
{
    internal static class Program
    {
        internal const int RequiredMajor = 10;
        internal const string RuntimeDownloadUrl = "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe";
        internal const string InnerSetupResourceName = "UncheckyNg.Setup.Inner.exe.gz";

        [STAThread]
        private static int Main(string[] args)
        {
            // Enable TLS 1.2 and TLS 1.3 on .NET Framework 4.8
            try
            {
                ServicePointManager.SecurityProtocol =
                    SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }

            bool isSilent = HasFlag(args, "/S") || HasFlag(args, "--silent") || HasFlag(args, "/quiet");
            bool checkOnly = HasFlag(args, "--check-runtime-only");
            bool skipCheck = HasFlag(args, "--skip-runtime-check");
            bool forceRuntimeUi = HasFlag(args, "--force-runtime-ui");

            string detectedVersion = RuntimeDetector.FindInstalledDesktopRuntimeX64(RequiredMajor);

            if (checkOnly)
            {
                return string.IsNullOrEmpty(detectedVersion) ? 2 : 0;
            }

            bool needRuntime = !skipCheck && (string.IsNullOrEmpty(detectedVersion) || forceRuntimeUi);

            if (needRuntime)
            {
                if (isSilent)
                {
                    string err;
                    if (!RuntimeInstaller.DownloadVerifyAndInstall(null, null, out err))
                    {
                        return 1603;
                    }
                }
                else
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (var form = new RuntimeBootstrapForm(detectedVersion))
                    {
                        DialogResult dr = form.ShowDialog();
                        if (dr != DialogResult.OK)
                        {
                            return 1602; // User cancelled
                        }
                    }
                }
            }

            return ExtractAndRunInnerSetup(args);
        }

        private static bool HasFlag(string[] args, string flag)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static int ExtractAndRunInnerSetup(string[] args)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "UncheckyNg_Setup_" + Guid.NewGuid().ToString("N"));
            string innerExe = Path.Combine(tempDir, "UncheckyNg_Setup.exe");
            try
            {
                Directory.CreateDirectory(tempDir);
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream resStream = asm.GetManifestResourceStream(InnerSetupResourceName))
                {
                    if (resStream == null)
                    {
                        MessageBox.Show(
                            "Embedded installer payload was not found. Please rebuild via build-installer.ps1.",
                            "UncheckyNg Setup",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                        return 1;
                    }

                    using (var gz = new GZipStream(resStream, CompressionMode.Decompress))
                    using (var fs = File.Create(innerExe))
                    {
                        gz.CopyTo(fs);
                    }
                }

                var forwarded = new List<string>();
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--skip-runtime-check", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(args[i], "--force-runtime-ui", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(args[i], "--check-runtime-only", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    forwarded.Add(QuoteArg(args[i]));
                }

                var psi = new ProcessStartInfo
                {
                    FileName = innerExe,
                    Arguments = string.Join(" ", forwarded.ToArray()),
                    UseShellExecute = false,
                    WorkingDirectory = tempDir
                };

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                        return 1;
                    proc.WaitForExit();
                    return proc.ExitCode;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "UncheckyNg Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                        Directory.Delete(tempDir, true);
                }
                catch { }
            }
        }

        private static string QuoteArg(string arg)
        {
            if (string.IsNullOrEmpty(arg))
                return "\"\"";
            if (arg.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0)
                return arg;
            return "\"" + arg.Replace("\"", "\\\"") + "\"";
        }
    }

    internal static class RuntimeDetector
    {
        public static string FindInstalledDesktopRuntimeX64(int requiredMajor)
        {
            var roots = new List<string>();
            string envRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            if (!string.IsNullOrWhiteSpace(envRoot))
                roots.Add(envRoot.Trim());

            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrWhiteSpace(pf))
                roots.Add(Path.Combine(pf, "dotnet"));

            string best = null;
            for (int r = 0; r < roots.Count; r++)
            {
                string desktopDir = Path.Combine(roots[r], "shared", "Microsoft.WindowsDesktop.App");
                string coreDir = Path.Combine(roots[r], "shared", "Microsoft.NETCore.App");
                if (!Directory.Exists(desktopDir) || !Directory.Exists(coreDir))
                    continue;

                var desktopVers = new List<string>();
                try
                {
                    foreach (string dir in Directory.GetDirectories(desktopDir))
                    {
                        string name = Path.GetFileName(dir);
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        if (File.Exists(Path.Combine(dir, "Microsoft.WindowsDesktop.App.deps.json")) ||
                            File.Exists(Path.Combine(dir, "WindowsBase.dll")) ||
                            File.Exists(Path.Combine(dir, "System.Windows.Forms.dll")))
                        {
                            desktopVers.Add(name);
                        }
                    }
                }
                catch { }

                var coreVers = new List<string>();
                try
                {
                    foreach (string dir in Directory.GetDirectories(coreDir))
                    {
                        string name = Path.GetFileName(dir);
                        if (!string.IsNullOrWhiteSpace(name))
                            coreVers.Add(name);
                    }
                }
                catch { }

                string dHit = FindHighestMatchingVersion(desktopVers, requiredMajor);
                string cHit = FindHighestMatchingVersion(coreVers, requiredMajor);
                if (!string.IsNullOrEmpty(dHit) && !string.IsNullOrEmpty(cHit))
                {
                    if (best == null || CompareVersions(dHit, best) > 0)
                        best = dHit;
                }
            }

            if (!string.IsNullOrEmpty(best))
                return best;

            var regVers = new List<string>();
            RegistryView[] views = new RegistryView[] { RegistryView.Registry32, RegistryView.Registry64 };
            for (int i = 0; i < views.Length; i++)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, views[i]))
                    using (RegistryKey sub = baseKey.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App", false))
                    {
                        if (sub == null) continue;
                        foreach (string name in sub.GetValueNames())
                        {
                            if (!string.IsNullOrWhiteSpace(name))
                                regVers.Add(name.Trim());
                        }
                    }
                }
                catch { }
            }

            return FindHighestMatchingVersion(regVers, requiredMajor);
        }

        public static bool DetectDefaultRussian()
        {
            try
            {
                string settingsPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "UncheckyNg",
                    "settings.json");
                if (File.Exists(settingsPath))
                {
                    string json = File.ReadAllText(settingsPath, Encoding.UTF8);
                    Match m = Regex.Match(json, "\"Language\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (m.Success)
                        return !string.Equals(m.Groups[1].Value, "en", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { }

            return string.Equals(
                CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
                "ru",
                StringComparison.OrdinalIgnoreCase);
        }

        private static string FindHighestMatchingVersion(List<string> versions, int requiredMajor)
        {
            string bestStable = null;
            string bestPre = null;
            for (int i = 0; i < versions.Count; i++)
            {
                int maj, min, pat;
                bool pre;
                if (!TryParseSemVer(versions[i], out maj, out min, out pat, out pre))
                    continue;
                if (maj != requiredMajor)
                    continue;

                if (!pre)
                {
                    if (bestStable == null || CompareVersions(versions[i], bestStable) > 0)
                        bestStable = versions[i];
                }
                else
                {
                    if (bestPre == null || CompareVersions(versions[i], bestPre) > 0)
                        bestPre = versions[i];
                }
            }
            return bestStable ?? bestPre;
        }

        private static bool TryParseSemVer(string text, out int major, out int minor, out int patch, out bool pre)
        {
            major = minor = patch = 0;
            pre = false;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim();
            int dash = s.IndexOf('-');
            if (dash >= 0) { pre = true; s = s.Substring(0, dash); }
            string[] parts = s.Split('.');
            if (parts.Length < 2) return false;
            if (!int.TryParse(parts[0], out major) || !int.TryParse(parts[1], out minor)) return false;
            if (parts.Length >= 3 && !int.TryParse(parts[2], out patch)) return false;
            return major >= 0 && minor >= 0 && patch >= 0;
        }

        private static int CompareVersions(string a, string b)
        {
            int aMaj, aMin, aPat, bMaj, bMin, bPat;
            bool aPre, bPre;
            TryParseSemVer(a, out aMaj, out aMin, out aPat, out aPre);
            TryParseSemVer(b, out bMaj, out bMin, out bPat, out bPre);
            int c = aMaj.CompareTo(bMaj);
            if (c != 0) return c;
            c = aMin.CompareTo(bMin);
            if (c != 0) return c;
            c = aPat.CompareTo(bPat);
            if (c != 0) return c;
            if (aPre != bPre) return aPre ? -1 : 1;
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal delegate void ProgressCallback(int percent, string statusStage, long downloadedBytes, long totalBytes);

    internal static class RuntimeInstaller
    {
        public static bool DownloadVerifyAndInstall(
            ProgressCallback progress,
            Func<bool> isCancelled,
            out string errorMessage)
        {
            errorMessage = null;
            string tempFile = Path.Combine(
                Path.GetTempPath(),
                "windowsdesktop-runtime-10-win-x64-" + Guid.NewGuid().ToString("N") + ".exe");

            try
            {
                if (progress != null) progress(2, "connecting", 0, 0);

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(Program.RuntimeDownloadUrl);
                req.Method = "GET";
                req.AllowAutoRedirect = true;
                req.MaximumAutomaticRedirections = 10;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;
                req.UserAgent = "UncheckyNg-Setup/1.0";

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if (!IsOfficialMicrosoftHost(resp.ResponseUri))
                    {
                        errorMessage = "Unexpected non-Microsoft download host: " + resp.ResponseUri.Host;
                        return false;
                    }

                    long total = resp.ContentLength;
                    long received = 0;
                    byte[] buffer = new byte[65536];
                    int lastPercent = -1;

                    using (Stream netStream = resp.GetResponseStream())
                    using (FileStream fs = File.Create(tempFile))
                    {
                        int read;
                        while ((read = netStream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            if (isCancelled != null && isCancelled())
                            {
                                errorMessage = "Cancelled";
                                return false;
                            }
                            fs.Write(buffer, 0, read);
                            received += read;

                            int pct = total > 0 ? (int)Math.Min(75, (received * 75L) / total) : 35;
                            if (pct != lastPercent)
                            {
                                lastPercent = pct;
                                if (progress != null) progress(pct, "downloading", received, total);
                            }
                        }
                    }
                }

                if (isCancelled != null && isCancelled())
                {
                    errorMessage = "Cancelled";
                    return false;
                }

                if (progress != null) progress(78, "verifying", 0, 0);

                string sigError;
                if (!VerifyMicrosoftSignature(tempFile, out sigError))
                {
                    errorMessage = sigError;
                    return false;
                }

                if (progress != null) progress(85, "installing", 0, 0);

                var psi = new ProcessStartInfo
                {
                    FileName = tempFile,
                    Arguments = "/install /quiet /norestart",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                int exitCode;
                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        errorMessage = "Failed to launch Microsoft .NET Desktop Runtime installer.";
                        return false;
                    }
                    proc.WaitForExit();
                    exitCode = proc.ExitCode;
                }

                // 0 = success, 3010 = success (reboot required), 1638 = newer version already installed
                if (exitCode != 0 && exitCode != 3010 && exitCode != 1638)
                {
                    errorMessage = string.Format("Microsoft .NET 10 Desktop Runtime installer exited with code {0} (0x{0:X}).", exitCode);
                    return false;
                }

                string installed = RuntimeDetector.FindInstalledDesktopRuntimeX64(Program.RequiredMajor);
                if (string.IsNullOrEmpty(installed))
                {
                    errorMessage = "Installation completed, but .NET 10 Desktop Runtime (x64) was not detected. A reboot may be required.";
                    return false;
                }

                if (progress != null) progress(100, "done", 0, 0);
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
            finally
            {
                try
                {
                    if (File.Exists(tempFile))
                        File.Delete(tempFile);
                }
                catch { }
            }
        }

        private static bool IsOfficialMicrosoftHost(Uri uri)
        {
            if (uri == null || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                return false;
            string host = uri.Host;
            return string.Equals(host, "aka.ms", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(host, "microsoft.com", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".msecnd.net", StringComparison.OrdinalIgnoreCase);
        }

        private static bool VerifyMicrosoftSignature(string filePath, out string error)
        {
            error = null;
            int trustResult = WinVerifyTrustFile(filePath);
            if (trustResult != 0)
            {
                error = string.Format("Authenticode signature verification failed (0x{0:X8}).", trustResult);
                return false;
            }

            try
            {
                X509Certificate cert = X509Certificate.CreateFromSignedFile(filePath);
                string subject = cert != null ? (cert.Subject ?? string.Empty) : string.Empty;
                if (subject.IndexOf("Microsoft Corporation", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    error = "Downloaded file is not signed by Microsoft Corporation (" + subject + ").";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "Could not inspect Authenticode certificate: " + ex.Message;
                return false;
            }
        }

        private static readonly Guid WINTRUST_ACTION_GENERIC_VERIFY_V2 =
            new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        private const uint WTD_UI_NONE = 2;
        private const uint WTD_REVOKE_NONE = 0;
        private const uint WTD_CHOICE_FILE = 1;
        private const uint WTD_STATEACTION_VERIFY = 1;
        private const uint WTD_STATEACTION_CLOSE = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public string pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
        }

        [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
        private static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, ref WINTRUST_DATA pWVTData);

        private static int WinVerifyTrustFile(string filePath)
        {
            var fileInfo = new WINTRUST_FILE_INFO
            {
                cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)),
                pcwszFilePath = filePath,
                hFile = IntPtr.Zero,
                pgKnownSubject = IntPtr.Zero
            };

            IntPtr pFileInfo = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
            try
            {
                Marshal.StructureToPtr(fileInfo, pFileInfo, false);
                var data = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)),
                    dwUIChoice = WTD_UI_NONE,
                    fdwRevocationChecks = WTD_REVOKE_NONE,
                    dwUnionChoice = WTD_CHOICE_FILE,
                    pFile = pFileInfo,
                    dwStateAction = WTD_STATEACTION_VERIFY
                };

                int result = WinVerifyTrust(IntPtr.Zero, WINTRUST_ACTION_GENERIC_VERIFY_V2, ref data);
                data.dwStateAction = WTD_STATEACTION_CLOSE;
                WinVerifyTrust(IntPtr.Zero, WINTRUST_ACTION_GENERIC_VERIFY_V2, ref data);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(pFileInfo);
            }
        }
    }

    internal sealed class RuntimeBootstrapForm : Form
    {
        private bool _isRu;
        private readonly string _alreadyInstalledVersion;
        private volatile bool _running;
        private volatile bool _cancelled;

        private Label _lblTitle;
        private Label _lblSubtitle;
        private Button _btnLang;
        private Label _lblDesc;
        private ProgressBar _progress;
        private Label _lblStatus;
        private Button _btnDownload;
        private Button _btnCancel;

        public RuntimeBootstrapForm(string alreadyInstalledVersion)
        {
            _alreadyInstalledVersion = alreadyInstalledVersion;
            _isRu = RuntimeDetector.DetectDefaultRussian();

            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            ClientSize = new Size(560, 290);
            Icon = CreateShieldIcon();

            BuildUi();
            ApplyLanguage();
        }

        private void BuildUi()
        {
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 72,
                BackColor = Color.FromArgb(20, 128, 82)
            };

            var emblem = new PictureBox
            {
                Size = new Size(40, 40),
                Location = new Point(16, 16),
                Image = CreateShieldBitmap(40),
                SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = Color.Transparent
            };

            _lblTitle = new Label
            {
                Location = new Point(66, 13),
                AutoSize = true,
                Font = new Font(Font.FontFamily, 12f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = Color.Transparent
            };

            _lblSubtitle = new Label
            {
                Location = new Point(66, 38),
                AutoSize = true,
                Font = new Font(Font.FontFamily, 8.8f),
                ForeColor = Color.FromArgb(225, 248, 236),
                BackColor = Color.Transparent
            };

            _btnLang = new Button
            {
                Size = new Size(50, 26),
                Location = new Point(ClientSize.Width - 66, 22),
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = Color.FromArgb(14, 96, 61),
                Cursor = Cursors.Hand
            };
            _btnLang.FlatAppearance.BorderColor = Color.FromArgb(160, 225, 195);
            _btnLang.Click += delegate
            {
                _isRu = !_isRu;
                ApplyLanguage();
            };

            header.Controls.Add(emblem);
            header.Controls.Add(_lblTitle);
            header.Controls.Add(_lblSubtitle);
            header.Controls.Add(_btnLang);

            var body = new Panel { Dock = DockStyle.Fill };

            _lblDesc = new Label
            {
                Location = new Point(18, 16),
                Size = new Size(524, 72),
                Font = new Font(Font.FontFamily, 9.5f),
                ForeColor = Color.FromArgb(35, 42, 50)
            };

            _progress = new ProgressBar
            {
                Location = new Point(18, 96),
                Size = new Size(524, 20),
                Minimum = 0,
                Maximum = 100
            };

            _lblStatus = new Label
            {
                Location = new Point(18, 124),
                Size = new Size(524, 34),
                ForeColor = Color.FromArgb(65, 75, 85)
            };

            body.Controls.Add(_lblDesc);
            body.Controls.Add(_progress);
            body.Controls.Add(_lblStatus);

            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 54,
                BackColor = Color.FromArgb(245, 247, 248)
            };

            _btnCancel = new Button
            {
                Size = new Size(106, 30),
                Location = new Point(ClientSize.Width - 122, 12)
            };
            _btnCancel.Click += delegate
            {
                _cancelled = true;
                if (!_running)
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };

            _btnDownload = new Button
            {
                Size = new Size(188, 30),
                Location = new Point(ClientSize.Width - 320, 12),
                BackColor = Color.FromArgb(24, 150, 96),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font(Font.FontFamily, 9.2f, FontStyle.Bold)
            };
            _btnDownload.FlatAppearance.BorderSize = 0;
            _btnDownload.Click += delegate { StartDownloadAndInstall(); };

            footer.Controls.Add(_btnDownload);
            footer.Controls.Add(_btnCancel);

            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(header);
        }

        private void ApplyLanguage()
        {
            if (_isRu)
            {
                Text = "UncheckyNg — установка .NET 10 Runtime";
                _lblTitle.Text = "Требуется .NET 10 Desktop Runtime";
                _lblSubtitle.Text = "Официальный компонент Microsoft (x64)";
                _btnLang.Text = "EN";
                _lblDesc.Text = string.IsNullOrEmpty(_alreadyInstalledVersion)
                    ? "Для работы UncheckyNg требуется Microsoft .NET 10 Desktop Runtime (x64).\r\n\r\nУстановщик автоматически скачает его с официального сервера Microsoft (~57 МБ), проверит цифровую подпись и установит в тихом режиме."
                    : string.Format("Обнаружен .NET 10 Desktop Runtime ({0}). Нажмите кнопку ниже, чтобы скачать и переустановить/обновить официальный компонент Microsoft (~57 МБ).", _alreadyInstalledVersion);
                _btnDownload.Text = "Скачать и установить";
                _btnCancel.Text = "Отмена";
                if (!_running)
                    _lblStatus.Text = "Источник: https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe";
            }
            else
            {
                Text = "UncheckyNg — .NET 10 Runtime Setup";
                _lblTitle.Text = ".NET 10 Desktop Runtime Required";
                _lblSubtitle.Text = "Official Microsoft runtime component (x64)";
                _btnLang.Text = "RU";
                _lblDesc.Text = string.IsNullOrEmpty(_alreadyInstalledVersion)
                    ? "UncheckyNg requires Microsoft .NET 10 Desktop Runtime (x64).\r\n\r\nSetup will automatically download it from Microsoft's official server (~57 MB), verify its Authenticode signature, and install it silently."
                    : string.Format(".NET 10 Desktop Runtime ({0}) is already installed. Click below to download and reinstall/update from Microsoft (~57 MB).", _alreadyInstalledVersion);
                _btnDownload.Text = "Download && Install";
                _btnCancel.Text = "Cancel";
                if (!_running)
                    _lblStatus.Text = "Source: https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe";
            }
        }

        private void StartDownloadAndInstall()
        {
            if (_running) return;
            _running = true;
            _cancelled = false;
            _btnDownload.Enabled = false;
            _lblStatus.ForeColor = Color.FromArgb(65, 75, 85);

            var worker = new Thread(delegate()
            {
                string err;
                bool ok = RuntimeInstaller.DownloadVerifyAndInstall(
                    delegate(int pct, string stage, long dl, long total)
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                _progress.Value = Math.Max(0, Math.Min(100, pct));
                                _lblStatus.Text = FormatStage(stage, dl, total);
                            });
                        }
                    },
                    delegate { return _cancelled; },
                    out err);

                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _running = false;
                        if (ok)
                        {
                            _progress.Value = 100;
                            DialogResult = DialogResult.OK;
                            Close();
                        }
                        else if (_cancelled)
                        {
                            DialogResult = DialogResult.Cancel;
                            Close();
                        }
                        else
                        {
                            _lblStatus.ForeColor = Color.Firebrick;
                            _lblStatus.Text = err ?? "Failed to install .NET 10 Desktop Runtime.";
                            _btnDownload.Enabled = true;
                            MessageBox.Show(this, _lblStatus.Text, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    });
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private string FormatStage(string stage, long dl, long total)
        {
            if (stage == "connecting")
                return _isRu ? "Подключение к серверу Microsoft…" : "Connecting to Microsoft server...";
            if (stage == "downloading")
            {
                double mb = dl / (1024.0 * 1024.0);
                if (total > 0)
                {
                    double totMb = total / (1024.0 * 1024.0);
                    return _isRu
                        ? string.Format("Загрузка .NET 10 Desktop Runtime: {0:0.1} / {1:0.1} МБ…", mb, totMb)
                        : string.Format("Downloading .NET 10 Desktop Runtime: {0:0.1} / {1:0.1} MB...", mb, totMb);
                }
                return _isRu
                    ? string.Format("Загрузка .NET 10 Desktop Runtime: {0:0.1} МБ…", mb)
                    : string.Format("Downloading .NET 10 Desktop Runtime: {0:0.1} MB...", mb);
            }
            if (stage == "verifying")
                return _isRu ? "Проверка цифровой подписи Microsoft…" : "Verifying Microsoft Authenticode signature...";
            if (stage == "installing")
                return _isRu ? "Установка .NET 10 Desktop Runtime (подождите 15–30 сек.)…" : "Installing .NET 10 Desktop Runtime (please wait 15–30s)...";
            return _isRu ? "Готово! Запуск установщика UncheckyNg…" : "Done! Launching UncheckyNg Setup...";
        }

        private static Bitmap CreateShieldBitmap(int size)
        {
            var bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size / 32f;
                using (var shield = new GraphicsPath())
                {
                    shield.AddPolygon(new PointF[]
                    {
                        new PointF(16 * s, 2 * s),
                        new PointF(28 * s, 7 * s),
                        new PointF(26 * s, 20 * s),
                        new PointF(16 * s, 30 * s),
                        new PointF(6 * s, 20 * s),
                        new PointF(4 * s, 7 * s)
                    });
                    using (var brush = new SolidBrush(Color.FromArgb(30, 175, 114)))
                        g.FillPath(brush, shield);
                    using (var pen = new Pen(Color.White, Math.Max(1.5f, 2f * s)))
                        g.DrawPath(pen, shield);
                    using (var chk = new Pen(Color.White, Math.Max(2f, 3.2f * s))
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round,
                        LineJoin = LineJoin.Round
                    })
                    {
                        g.DrawLines(chk, new PointF[]
                        {
                            new PointF(10.5f * s, 16f * s),
                            new PointF(14.5f * s, 20.5f * s),
                            new PointF(22f * s, 11.5f * s)
                        });
                    }
                }
            }
            return bmp;
        }

        private static Icon CreateShieldIcon()
        {
            using (Bitmap bmp = CreateShieldBitmap(32))
            {
                IntPtr hIcon = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(hIcon).Clone(); }
                finally { DestroyIcon(hIcon); }
            }
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);
    }
}
