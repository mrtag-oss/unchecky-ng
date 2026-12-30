namespace UncheckyNG.Setup;

public sealed class UninstallForm : Form
{
    private bool _isRu;
    private readonly string _installDir;
    private Label _lblTitle = null!;
    private Button _btnLang = null!;
    private Label _lblPath = null!;
    private CheckBox _chkRemoveHosts = null!;
    private CheckBox _chkRemoveData = null!;
    private ProgressBar _progress = null!;
    private Label _lblStatus = null!;
    private Button _btnUninstall = null!;
    private Button _btnClose = null!;
    private readonly List<IDisposable> _ownedGdiResources = [];
    private bool _running;
    private bool _done;

    public UninstallForm(string installDir)
    {
        _installDir = installDir;
        _isRu = !string.Equals(SetupEngine.DetectDefaultLanguage(), "en", StringComparison.OrdinalIgnoreCase);

        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(560, 305);
        Icon = TrackGdi(SetupForm.CreateShieldIcon());

        BuildUi();
        ApplyLanguage();
    }

    private T TrackGdi<T>(T resource) where T : IDisposable
    {
        _ownedGdiResources.Add(resource);
        return resource;
    }

    private void BuildUi()
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = Color.FromArgb(62, 74, 86),
            Padding = new Padding(16, 12, 16, 12)
        };
        _lblTitle = new Label
        {
            Location = new Point(16, 18),
            AutoSize = true,
            Font = TrackGdi(new Font(Font.FontFamily, 12f, FontStyle.Bold)),
            ForeColor = Color.White
        };
        _btnLang = new Button
        {
            Size = new Size(52, 26),
            Location = new Point(ClientSize.Width - 68, 18),
            FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White,
            BackColor = Color.FromArgb(46, 56, 66),
            Cursor = Cursors.Hand
        };
        _btnLang.FlatAppearance.BorderColor = Color.FromArgb(165, 180, 195);
        _btnLang.Click += (_, _) =>
        {
            _isRu = !_isRu;
            ApplyLanguage();
        };
        header.Controls.AddRange([_lblTitle, _btnLang]);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 10) };

        _lblPath = new Label
        {
            Location = new Point(18, 14),
            Size = new Size(524, 38)
        };

        _chkRemoveHosts = new CheckBox
        {
            Location = new Point(18, 60),
            AutoSize = true,
            Checked = true
        };

        _chkRemoveData = new CheckBox
        {
            Location = new Point(18, 90),
            AutoSize = true,
            Checked = false
        };

        _progress = new ProgressBar
        {
            Location = new Point(18, 128),
            Size = new Size(524, 18),
            Minimum = 0,
            Maximum = 100
        };

        _lblStatus = new Label
        {
            Location = new Point(18, 152),
            Size = new Size(524, 28),
            ForeColor = Color.FromArgb(65, 75, 85)
        };

        body.Controls.AddRange([_lblPath, _chkRemoveHosts, _chkRemoveData, _progress, _lblStatus]);

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 54,
            BackColor = Color.FromArgb(245, 247, 248)
        };

        _btnClose = new Button
        {
            Size = new Size(106, 30),
            Location = new Point(ClientSize.Width - 122, 12)
        };
        _btnClose.Click += (_, _) => Close();

        _btnUninstall = new Button
        {
            Size = new Size(124, 30),
            Location = new Point(ClientSize.Width - 256, 12),
            BackColor = Color.FromArgb(196, 52, 52),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = TrackGdi(new Font(Font.FontFamily, 9.5f, FontStyle.Bold))
        };
        _btnUninstall.FlatAppearance.BorderSize = 0;
        _btnUninstall.Click += async (_, _) => await RunUninstallAsync();

        footer.Controls.AddRange([_btnUninstall, _btnClose]);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private void ApplyLanguage()
    {
        if (_isRu)
        {
            Text = "Удаление UncheckyNG";
            _lblTitle.Text = "Удаление UncheckyNG";
            _btnLang.Text = "EN";
            _lblPath.Text = $"Будет удалена программа из папки:\r\n{_installDir}";
            _chkRemoveHosts.Text = "Удалить блок UncheckyNG из файла hosts";
            _chkRemoveData.Text = "Удалить настройки, журнал и rules.json (%LocalAppData%\\UncheckyNG)";
            _btnClose.Text = "Отмена";
            _btnUninstall.Text = _done ? "Готово" : "Удалить";
            if (!_running)
                _lblStatus.Text = _done ? "UncheckyNG полностью удалён." : "Нажмите «Удалить» для подтверждения.";
        }
        else
        {
            Text = "Uninstall UncheckyNG";
            _lblTitle.Text = "Uninstall UncheckyNG";
            _btnLang.Text = "RU";
            _lblPath.Text = $"UncheckyNG will be removed from:\r\n{_installDir}";
            _chkRemoveHosts.Text = "Remove UncheckyNG block from hosts file";
            _chkRemoveData.Text = "Remove user settings, log, and rules.json (%LocalAppData%\\UncheckyNG)";
            _btnClose.Text = "Cancel";
            _btnUninstall.Text = _done ? "Done" : "Uninstall";
            if (!_running)
                _lblStatus.Text = _done ? "UncheckyNG has been uninstalled." : "Click Uninstall to confirm.";
        }
    }

    private async Task RunUninstallAsync()
    {
        if (_done)
        {
            Close();
            return;
        }
        if (_running)
            return;

        _running = true;
        _btnUninstall.Enabled = false;
        _btnClose.Enabled = false;
        _chkRemoveHosts.Enabled = false;
        _chkRemoveData.Enabled = false;

        var opts = new UninstallOptions
        {
            InstallDir = _installDir,
            RemoveHostsBlock = _chkRemoveHosts.Checked,
            RemoveUserData = _chkRemoveData.Checked,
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
            await Task.Run(() => SetupEngine.Uninstall(opts, reporter));
            if (IsDisposed)
                return;
            _done = true;
            _lblStatus.ForeColor = Color.FromArgb(20, 128, 82);
            _btnUninstall.BackColor = Color.FromArgb(24, 150, 96);
            _btnUninstall.Enabled = true;
            _btnClose.Visible = false;
            ApplyLanguage();
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _lblStatus.ForeColor = Color.Firebrick;
                _lblStatus.Text = ex.Message;
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                _btnUninstall.Enabled = true;
                _btnClose.Enabled = true;
            }
        }
        finally
        {
            _running = false;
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
}
