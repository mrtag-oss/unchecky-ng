using System.Drawing.Drawing2D;
using UncheckyNG.Core;

namespace UncheckyNG.Setup;

public sealed class SetupForm : Form
{
    private bool _isRu;
    private readonly bool _isUpgrade;
    private readonly int _systemBlocksCount;
    private readonly DotNetRuntimeStatus _runtimeStatus;

    private Label _lblTitle = null!;
    private Label _lblSubtitle = null!;
    private Button _btnLang = null!;
    private Label _lblRuntime = null!;
    private Label _lblPath = null!;
    private TextBox _txtPath = null!;
    private Button _btnBrowse = null!;
    private CheckBox _chkStartMenu = null!;
    private CheckBox _chkDesktop = null!;
    private CheckBox _chkAutostart = null!;
    private CheckBox _chkHosts = null!;
    private CheckBox _chkCleanSysBlocks = null!;
    private CheckBox _chkLaunch = null!;
    private ProgressBar _progress = null!;
    private Label _lblStatus = null!;
    private Button _btnInstall = null!;
    private Button _btnCancel = null!;
    private readonly List<IDisposable> _ownedGdiResources = [];

    private bool _installing;
    private bool _installed;
    private string? _installedExePath;
    private string? _installedDir;
    private IReadOnlyList<string> _installWarnings = [];

    public SetupForm()
    {
        _isRu = !string.Equals(SetupEngine.DetectDefaultLanguage(), "en", StringComparison.OrdinalIgnoreCase);

        var existingDir = SetupEngine.GetExistingInstallDir();
        _isUpgrade = !string.IsNullOrEmpty(existingDir);

        var defaultRules = DefaultRules.Create();
        _systemBlocksCount = SystemBlockCleaner.GetStatus(defaultRules.BlockedApps).TotalCount;
        _runtimeStatus = DotNetRuntimeHelper.DetectDesktopRuntimeX64();

        Text = "UncheckyNG Setup";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = true;
        ClientSize = new Size(620, _systemBlocksCount > 0 ? 508 : 474);
        Icon = TrackGdi(CreateShieldIcon());

        BuildUi(existingDir ?? SetupEngine.GetDefaultInstallDir());
        ApplyLanguage();
    }

    private T TrackGdi<T>(T resource) where T : IDisposable
    {
        _ownedGdiResources.Add(resource);
        return resource;
    }

    private void BuildUi(string initialDir)
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 76,
            BackColor = Color.FromArgb(20, 128, 82),
            Padding = new Padding(16, 12, 16, 12)
        };

        var emblem = new PictureBox
        {
            Size = new Size(44, 44),
            Location = new Point(16, 16),
            Image = TrackGdi(CreateShieldBitmap(44)),
            SizeMode = PictureBoxSizeMode.CenterImage,
            BackColor = Color.Transparent
        };

        _lblTitle = new Label
        {
            Location = new Point(72, 14),
            AutoSize = true,
            Font = TrackGdi(new Font(Font.FontFamily, 13f, FontStyle.Bold)),
            ForeColor = Color.White,
            BackColor = Color.Transparent
        };

        _lblSubtitle = new Label
        {
            Location = new Point(72, 40),
            AutoSize = true,
            Font = TrackGdi(new Font(Font.FontFamily, 9f)),
            ForeColor = Color.FromArgb(225, 248, 236),
            BackColor = Color.Transparent
        };

        _btnLang = new Button
        {
            Size = new Size(52, 26),
            Location = new Point(ClientSize.Width - 68, 24),
            FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White,
            BackColor = Color.FromArgb(14, 96, 61),
            Cursor = Cursors.Hand
        };
        _btnLang.FlatAppearance.BorderColor = Color.FromArgb(160, 225, 195);
        _btnLang.Click += (_, _) =>
        {
            _isRu = !_isRu;
            ApplyLanguage();
        };

        header.Controls.AddRange([emblem, _lblTitle, _lblSubtitle, _btnLang]);

        var body = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18, 14, 18, 10)
        };

        var y = 10;
        _lblRuntime = new Label
        {
            Location = new Point(18, y),
            AutoSize = true,
            Font = TrackGdi(new Font(Font.FontFamily, 8.8f)),
            ForeColor = _runtimeStatus.IsInstalled ? Color.FromArgb(20, 128, 82) : Color.FromArgb(186, 114, 18)
        };
        y += 24;

        _lblPath = new Label { Location = new Point(18, y), AutoSize = true, Font = TrackGdi(new Font(Font.FontFamily, 9.5f, FontStyle.Bold)) };
        y += 24;

        _txtPath = new TextBox
        {
            Location = new Point(18, y),
            Width = 472,
            Text = initialDir
        };

        _btnBrowse = new Button
        {
            Location = new Point(498, y - 1),
            Width = 104,
            Height = 27
        };
        _btnBrowse.Click += (_, _) => BrowseFolder();
        y += 38;

        _chkStartMenu = new CheckBox { Location = new Point(18, y), AutoSize = true, Checked = true };
        y += 28;
        _chkDesktop = new CheckBox { Location = new Point(18, y), AutoSize = true, Checked = true };
        y += 28;
        _chkAutostart = new CheckBox { Location = new Point(18, y), AutoSize = true, Checked = true };
        y += 28;
        _chkHosts = new CheckBox { Location = new Point(18, y), AutoSize = true, Checked = false };
        y += 28;

        _chkCleanSysBlocks = new CheckBox
        {
            Location = new Point(18, y),
            AutoSize = true,
            Checked = _systemBlocksCount > 0,
            Visible = _systemBlocksCount > 0
        };
        if (_systemBlocksCount > 0)
            y += 28;

        _chkLaunch = new CheckBox { Location = new Point(18, y), AutoSize = true, Checked = true };
        y += 38;

        _progress = new ProgressBar
        {
            Location = new Point(18, y),
            Size = new Size(584, 20),
            Minimum = 0,
            Maximum = 100
        };
        y += 28;

        _lblStatus = new Label
        {
            Location = new Point(18, y),
            Size = new Size(584, 42),
            ForeColor = Color.FromArgb(65, 75, 85)
        };

        body.Controls.AddRange([
            _lblRuntime, _lblPath, _txtPath, _btnBrowse,
            _chkStartMenu, _chkDesktop, _chkAutostart,
            _chkHosts, _chkCleanSysBlocks, _chkLaunch,
            _progress, _lblStatus
        ]);

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 56,
            BackColor = Color.FromArgb(245, 247, 248),
            Padding = new Padding(16, 12, 16, 12)
        };

        _btnCancel = new Button
        {
            Size = new Size(112, 32),
            Location = new Point(ClientSize.Width - 128, 12)
        };
        _btnCancel.Click += (_, _) => Close();

        _btnInstall = new Button
        {
            Size = new Size(146, 32),
            Location = new Point(ClientSize.Width - 284, 12),
            BackColor = Color.FromArgb(24, 150, 96),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = TrackGdi(new Font(Font.FontFamily, 9.5f, FontStyle.Bold))
        };
        _btnInstall.FlatAppearance.BorderSize = 0;
        _btnInstall.Click += async (_, _) => await RunInstallAsync();

        footer.Controls.AddRange([_btnInstall, _btnCancel]);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private void ApplyLanguage()
    {
        if (_isRu)
        {
            Text = $"Установка UncheckyNG {SetupEngine.AppVersion}";
            _lblTitle.Text = $"UncheckyNG {SetupEngine.AppVersion}";
            _lblSubtitle.Text = "Защита установщиков без DLL-инъекций и телеметрии";
            _btnLang.Text = "EN";
            _lblRuntime.Text = _runtimeStatus.IsInstalled
                ? $"✓ Microsoft .NET 10 Desktop Runtime (x64): установлен (v{_runtimeStatus.InstalledVersion})"
                : "! Microsoft .NET 10 Desktop Runtime (x64): не найден";
            _lblPath.Text = "Папка установки:";
            _btnBrowse.Text = "Обзор…";
            _chkStartMenu.Text = "Создать ярлыки в меню «Пуск»";
            _chkDesktop.Text = "Создать ярлык на рабочем столе";
            _chkAutostart.Text = "Запускать вместе с Windows (с правами администратора, без UAC)";
            _chkHosts.Text = "Применить блок рекламных CDN в файле hosts (37 доменов)";
            _chkCleanSysBlocks.Text = $"Убрать старые системные блокировки Windows Yandex / MAX (найдено: {_systemBlocksCount})";
            _chkLaunch.Text = "Запустить UncheckyNG после установки";
            _btnInstall.Text = _installed ? "Готово" : (_isUpgrade ? "Обновить" : "Установить");
            _btnCancel.Text = _installed ? "Закрыть" : "Отмена";
            if (!_installing && !_installed)
                _lblStatus.Text = _isUpgrade
                    ? "Обнаружена установленная версия UncheckyNG. Пользовательские правила будут сохранены."
                    : "Готово к установке. Никаких рекламных программ и сторонних предложений.";
            else if (_installed && !string.IsNullOrEmpty(_installedDir))
                _lblStatus.Text = FormatInstalledStatus(_installedDir, _installWarnings);
        }
        else
        {
            Text = $"UncheckyNG {SetupEngine.AppVersion} Setup";
            _lblTitle.Text = $"UncheckyNG {SetupEngine.AppVersion}";
            _lblSubtitle.Text = "Clean-room installer offer guard — no DLL injection, no telemetry";
            _btnLang.Text = "RU";
            _lblRuntime.Text = _runtimeStatus.IsInstalled
                ? $"✓ Microsoft .NET 10 Desktop Runtime (x64): installed (v{_runtimeStatus.InstalledVersion})"
                : "! Microsoft .NET 10 Desktop Runtime (x64): not detected";
            _lblPath.Text = "Installation folder:";
            _btnBrowse.Text = "Browse...";
            _chkStartMenu.Text = "Create Start Menu shortcuts";
            _chkDesktop.Text = "Create Desktop shortcut";
            _chkAutostart.Text = "Start with Windows (elevated logon task, no UAC prompt)";
            _chkHosts.Text = "Apply adware CDN block in hosts file (37 domains)";
            _chkCleanSysBlocks.Text = $"Remove legacy Windows Yandex / MAX system blocks (found: {_systemBlocksCount})";
            _chkLaunch.Text = "Launch UncheckyNG after installation";
            _btnInstall.Text = _installed ? "Finish" : (_isUpgrade ? "Upgrade" : "Install");
            _btnCancel.Text = _installed ? "Close" : "Cancel";
            if (!_installing && !_installed)
                _lblStatus.Text = _isUpgrade
                    ? "Existing UncheckyNG installation detected. Your custom rules will be preserved."
                    : "Ready to install. Zero bundled offers, zero telemetry.";
            else if (_installed && !string.IsNullOrEmpty(_installedDir))
                _lblStatus.Text = FormatInstalledStatus(_installedDir, _installWarnings);
        }
    }

    private string FormatInstalledStatus(string installDir, IReadOnlyList<string> warnings)
    {
        var doneMsg = _isRu
            ? $"UncheckyNG успешно установлен в {installDir}."
            : $"UncheckyNG successfully installed to {installDir}.";
        if (warnings.Count > 0)
            doneMsg += " (" + string.Join("; ", warnings) + ")";
        return doneMsg;
    }

    private void BrowseFolder()
    {
        using var dlg = new FolderBrowserDialog
        {
            SelectedPath = _txtPath.Text,
            UseDescriptionForTitle = true,
            Description = _isRu ? "Выберите папку установки UncheckyNG" : "Select UncheckyNG installation folder"
        };
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            var chosen = dlg.SelectedPath;
            if (!chosen.EndsWith(SetupEngine.ProductName, StringComparison.OrdinalIgnoreCase))
                chosen = Path.Combine(chosen, SetupEngine.ProductName);
            _txtPath.Text = chosen;
        }
    }

    private async Task RunInstallAsync()
    {
        if (_installed)
        {
            if (_chkLaunch.Checked && !string.IsNullOrEmpty(_installedExePath))
                SetupEngine.LaunchInstalledApp(_installedExePath);
            Close();
            return;
        }

        if (_installing)
            return;

        _installing = true;
        SetInputsEnabled(false);
        _progress.Value = 5;

        var options = new InstallOptions
        {
            InstallDir = _txtPath.Text.Trim(),
            CreateStartMenuShortcut = _chkStartMenu.Checked,
            CreateDesktopShortcut = _chkDesktop.Checked,
            EnableAutostart = _chkAutostart.Checked,
            ApplyHostsBlock = _chkHosts.Checked,
            CleanLegacySystemBlocks = _chkCleanSysBlocks.Visible && _chkCleanSysBlocks.Checked,
            LaunchAfterInstall = _chkLaunch.Checked,
            Language = _isRu ? "ru" : "en"
        };

        var reporter = new Progress<(int Percent, string Message)>(p =>
        {
            if (IsDisposed)
                return;
            _progress.Value = Math.Clamp(p.Percent, 0, 100);
            _lblStatus.Text = p.Message;
        });

        try
        {
            var result = await Task.Run(() => SetupEngine.Install(options, reporter));
            if (IsDisposed)
                return;
            _installed = true;
            _installedExePath = result.InstalledExePath;
            _installedDir = result.InstallDir;
            _installWarnings = result.Warnings;

            _lblStatus.Text = FormatInstalledStatus(result.InstallDir, result.Warnings);
            _lblStatus.ForeColor = Color.FromArgb(20, 128, 82);
            _btnInstall.Enabled = true;
            _btnCancel.Enabled = true;
            ApplyLanguage();
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _lblStatus.Text = ex.Message;
                _lblStatus.ForeColor = Color.Firebrick;
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                SetInputsEnabled(true);
            }
        }
        finally
        {
            _installing = false;
        }
    }

    private void SetInputsEnabled(bool enabled)
    {
        _txtPath.Enabled = enabled;
        _btnBrowse.Enabled = enabled;
        _chkStartMenu.Enabled = enabled;
        _chkDesktop.Enabled = enabled;
        _chkAutostart.Enabled = enabled;
        _chkHosts.Enabled = enabled;
        _chkCleanSysBlocks.Enabled = enabled;
        _btnInstall.Enabled = enabled;
        _btnCancel.Enabled = enabled;
    }

    internal static Bitmap CreateShieldBitmap(int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        var s = size / 32f;

        using var shield = new GraphicsPath();
        shield.AddPolygon([
            new PointF(16 * s, 2 * s),
            new PointF(28 * s, 7 * s),
            new PointF(26 * s, 20 * s),
            new PointF(16 * s, 30 * s),
            new PointF(6 * s, 20 * s),
            new PointF(4 * s, 7 * s)
        ]);
        using (var brush = new SolidBrush(Color.FromArgb(30, 175, 114)))
            g.FillPath(brush, shield);
        using (var pen = new Pen(Color.White, Math.Max(1.5f, 2f * s)))
            g.DrawPath(pen, shield);
        using var checkPen = new Pen(Color.White, Math.Max(2f, 3.2f * s))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        g.DrawLines(checkPen, [
            new PointF(10.5f * s, 16f * s),
            new PointF(14.5f * s, 20.5f * s),
            new PointF(22f * s, 11.5f * s)
        ]);
        return bmp;
    }

    internal static Icon CreateShieldIcon()
    {
        using var bmp = CreateShieldBitmap(32);
        var hIcon = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(hIcon);
            return (Icon)tmp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            foreach (var res in _ownedGdiResources)
            {
                try { res.Dispose(); } catch { }
            }
            _ownedGdiResources.Clear();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint handle);
}
