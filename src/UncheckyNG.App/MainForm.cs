using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using UncheckyNG.Core;

namespace UncheckyNG.App;

public sealed class MainForm : Form
{
    private const uint MSGFLT_ALLOW = 1;
    private static readonly int WmTaskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private static readonly JsonSerializerOptions PrettyJsonOptions = new() { WriteIndented = true };

    private readonly string _rulesPath;
    private readonly Lock _rulesLock = new();
    private RulesConfig _rules;
    private AppSettings _settings;
    private InstallerClassifier _classifier;
    private WindowScanner _scanner;
    private ProcessBlocker _blocker;
    private readonly ActivityLog _log;
    private WatchEngine _engine;
    private readonly SemaphoreSlim _engineReloadLock = new(1, 1);
    private readonly List<IDisposable> _ownedGdiResources = [];
    private UiStrings _t;
    private bool _allowExit;
    private bool _suppressBlockCheckEvent;
    private bool _suppressInitialShow;
    private bool _manualScanRunning;
    private bool _togglingProtection;
    private readonly Bitmap? _uacShieldIcon;
    private System.Windows.Forms.Timer? _trayReadyTimer;
    private int _trayReadyAttempts;
    private bool _trayShellSeen;

    private readonly ContextMenuStrip _trayMenu;
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _trayOpenItem;
    private readonly ToolStripMenuItem _trayToggleItem;
    private readonly ToolStripMenuItem _trayCheckUpdatesItem;
    private readonly ToolStripMenuItem _trayRestartAdminItem;
    private readonly ToolStripMenuItem _trayExitItem;
    private bool _lastBalloonNeedsAdmin;
    private string? _lastBalloonRestoreControlKey;
    private UpdateReleaseInfo? _lastBalloonUpdateRelease;
    private readonly CancellationTokenSource _updateCts = new();
    private bool _checkingUpdates;

    private TabControl _tabs = null!;
    private TabPage _tabOverview = null!;
    private TabPage _tabBlocks = null!;
    private TabPage _tabHosts = null!;
    private TabPage _tabRules = null!;
    private TabPage _tabSettings = null!;

    private Label _statusBanner = null!;
    private Label _statsLabel = null!;
    private Button _btnToggle = null!;
    private Button _btnScanNow = null!;
    private Button _btnClearLog = null!;
    private Button _btnRestartAdmin = null!;
    private ListView _logView = null!;
    private ColumnHeader _colLogTime = null!;
    private ColumnHeader _colLogProcess = null!;
    private ColumnHeader _colLogAction = null!;
    private ColumnHeader _colLogControl = null!;
    private ColumnHeader _colLogResult = null!;

    private Label _lblBlocksDesc = null!;
    private CheckBox _chkBlocksAutoRemove = null!;
    private ListView _blocksView = null!;
    private ColumnHeader _colBlockName = null!;
    private ColumnHeader _colBlockProcesses = null!;
    private ColumnHeader _colBlockPaths = null!;
    private TextBox _sysBlocksBox = null!;
    private Button _btnBlockAddFile = null!;
    private Button _btnBlockRemove = null!;
    private Button _btnRemoveBlockedNow = null!;
    private Button _btnCleanSysBlocks = null!;
    private Button _btnRefreshSysBlocks = null!;
    private bool _removingBlockedNow;
    private bool _syncingAutoRemoveCheck;

    private Label _lblHostsDesc = null!;
    private Label _hostsStatusLabel = null!;
    private Label _lblHostsPreview = null!;
    private TextBox _hostsPreviewBox = null!;
    private Button _btnHostsApply = null!;
    private Button _btnHostsRemove = null!;
    private Button _btnHostsRefresh = null!;

    private Label _lblRulesHint = null!;
    private TextBox _rulesBox = null!;
    private Button _btnRulesOpen = null!;
    private Button _btnRulesReload = null!;
    private Button _btnRulesReset = null!;

    private CheckBox _chkDryRun = null!;
    private CheckBox _chkNotifications = null!;
    private CheckBox _chkWarnOnRecheck = null!;
    private CheckBox _chkStartMinimized = null!;
    private CheckBox _chkStartWithWindows = null!;
    private CheckBox _chkRunAsAdmin = null!;
    private CheckBox _chkAutoRemoveBlocked = null!;
    private CheckBox _chkAutoCheckUpdates = null!;
    private Label _lblInterval = null!;
    private Label _lblLanguage = null!;
    private Label _lblVersionInfo = null!;
    private Button _btnCheckUpdates = null!;
    private Label _lblExclusions = null!;
    private NumericUpDown _numInterval = null!;
    private ComboBox _cmbLang = null!;
    private TextBox _txtExclusions = null!;
    private Button _btnSaveSettings = null!;

    public MainForm(bool forceMinimized, bool enableStartupBackgroundTasks = false)
    {
        _rulesPath = RulesStore.GetDefaultRulesPath();
        _rules = RulesStore.LoadOrCreate(_rulesPath);
        _settings = SettingsStore.Load();
        _t = UiStrings.For(_settings.Language);
        _classifier = new InstallerClassifier(_rules);
        _scanner = new WindowScanner(_classifier);
        _blocker = new ProcessBlocker(_rules.BlockedApps);
        _log = new ActivityLog();
        _engine = new WatchEngine(_scanner, _log, () => _settings, _blocker);
        _engine.EventDetected += OnScanEventDetected;

        _uacShieldIcon = TrayIconFactory.TryCreateUacShieldBitmap();
        if (_uacShieldIcon is not null)
            TrackGdi(_uacShieldIcon);

        _trayMenu = new ContextMenuStrip();
        _trayOpenItem = new ToolStripMenuItem(_t.TrayOpen, null, (_, _) => ShowAndActivate());
        _trayToggleItem = new ToolStripMenuItem(_settings.ProtectionEnabled ? _t.BtnPause : _t.BtnResume, _uacShieldIcon, async (_, _) => await ToggleProtectionAsync());
        _trayCheckUpdatesItem = new ToolStripMenuItem(_t.TrayCheckUpdates, null, async (_, _) => await CheckForUpdatesManualAsync());
        _trayRestartAdminItem = new ToolStripMenuItem(_t.TrayRestartAdmin, _uacShieldIcon, (_, _) => RestartAsAdministrator())
        {
            Visible = !ProcessPrivilegeHelper.IsCurrentProcessElevated
        };
        _trayExitItem = new ToolStripMenuItem(_t.TrayExit, null, (_, _) => ExitApp());
        _trayMenu.Items.AddRange([_trayOpenItem, _trayToggleItem, _trayCheckUpdatesItem, _trayRestartAdminItem, new ToolStripSeparator(), _trayExitItem]);

        _trayIcon = new NotifyIcon
        {
            Text = "UncheckyNG",
            Icon = TrayIconFactory.CreateShieldIcon(_settings.ProtectionEnabled, _settings.DryRun),
            ContextMenuStrip = _trayMenu,
            Visible = true
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowAndActivate();
        };
        _trayIcon.DoubleClick += (_, _) => ShowAndActivate();
        _trayIcon.BalloonTipClicked += (_, _) => OnBalloonTipClicked();
        _trayIcon.BalloonTipClosed += (_, _) =>
        {
            _lastBalloonNeedsAdmin = false;
            _lastBalloonRestoreControlKey = null;
            _lastBalloonUpdateRelease = null;
        };

        _suppressInitialShow = forceMinimized || _settings.StartMinimized;
        if (_suppressInitialShow)
            ShowInTaskbar = false;

        BuildUi();
        RefreshRulesPreview();
        ApplyLocalization();

        // Ensure window handle exists before WatchEngine starts so BeginInvoke and
        // TaskbarCreated notifications work immediately even when starting hidden to tray.
        _ = Handle;

        _engine.Start();

        // If started at logon or before Explorer's taskbar is ready, ensure tray icon re-registers.
        if (forceMinimized || FindWindow("Shell_TrayWnd", null) == 0)
            StartTrayReadinessWatch();

        // Auto-repair legacy elevated scheduled task if it has broken battery/72h defaults.
        var currentExe = Environment.ProcessPath ?? Application.ExecutablePath;
        if (_settings.RunAsAdministrator)
            _ = Task.Run(() => StartupManager.EnsureElevatedTaskHealthy(currentExe));

        if (enableStartupBackgroundTasks)
        {
            if (_settings.AutoCheckUpdates)
                _ = RunStartupUpdateCheckAsync();

            if (_settings.ProtectionEnabled && !_settings.DryRun && _settings.AutoRemoveBlockedApps)
                _ = RunStartupBlockedAppRemovalAsync();
        }
    }

    private T TrackGdi<T>(T resource) where T : IDisposable
    {
        _ownedGdiResources.Add(resource);
        return resource;
    }

    private void BuildUi()
    {
        Text = _t.AppTitle;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 520);
        Size = new Size(880, 580);
        Icon = TrackGdi(TrayIconFactory.CreateShieldIcon(true, false));

        _tabs = new TabControl { Dock = DockStyle.Fill };
        _tabOverview = BuildOverviewTab();
        _tabBlocks = BuildBlocksTab();
        _tabHosts = BuildHostsTab();
        _tabRules = BuildRulesTab();
        _tabSettings = BuildSettingsTab();
        _tabs.TabPages.AddRange([_tabOverview, _tabBlocks, _tabHosts, _tabRules, _tabSettings]);
        Controls.Add(_tabs);
    }

    private TabPage BuildOverviewTab()
    {
        var page = new TabPage(_t.TabOverview) { Padding = new Padding(10) };

        _statusBanner = new Label
        {
            Dock = DockStyle.Top,
            Height = 40,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 12, 0),
            Font = TrackGdi(new Font(Font.FontFamily, 10f, FontStyle.Bold)),
            ForeColor = Color.White,
            BackColor = Color.FromArgb(24, 150, 96)
        };

        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(0, 8, 0, 4),
            WrapContents = true
        };

        _btnToggle = CreateAutoButton(_t.BtnPause);
        ApplyUacShieldImage(_btnToggle);
        _btnToggle.Click += async (_, _) => await ToggleProtectionAsync();

        _btnScanNow = CreateAutoButton(_t.BtnScanNow);
        _btnScanNow.Click += async (_, _) => await RunManualScanAsync();

        _btnClearLog = CreateAutoButton(_t.BtnClearLog);
        _btnClearLog.Click += (_, _) =>
        {
            _log.Clear();
            LoadEventsToList();
        };

        _btnRestartAdmin = CreateAutoButton(_t.BtnRestartAdmin);
        ApplyUacShieldImage(_btnRestartAdmin);
        _btnRestartAdmin.Visible = !ProcessPrivilegeHelper.IsCurrentProcessElevated;
        _btnRestartAdmin.Click += (_, _) => RestartAsAdministrator();

        _statsLabel = new Label
        {
            AutoSize = true,
            Padding = new Padding(12, 7, 0, 0)
        };

        actionBar.Controls.AddRange([_btnToggle, _btnScanNow, _btnClearLog, _btnRestartAdmin, _statsLabel]);

        _logView = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true
        };
        _colLogTime = _logView.Columns.Add(_t.ColTime, 90);
        _colLogProcess = _logView.Columns.Add(_t.ColProcess, 130);
        _colLogAction = _logView.Columns.Add(_t.ColAction, 145);
        _colLogControl = _logView.Columns.Add(_t.ColControl, 330);
        _colLogResult = _logView.Columns.Add(_t.ColResult, 110);

        page.Controls.Add(_logView);
        page.Controls.Add(actionBar);
        page.Controls.Add(_statusBanner);
        return page;
    }

    private TabPage BuildBlocksTab()
    {
        var page = new TabPage(_t.TabBlocks) { Padding = new Padding(12) };

        _lblBlocksDesc = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            MaximumSize = new Size(820, 0),
            Padding = new Padding(0, 0, 0, 4),
            Text = _t.BlocksDescription
        };

        _chkBlocksAutoRemove = new CheckBox
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(0, 2, 0, 4),
            Text = _t.ChkAutoRemoveBlocked,
            Checked = _settings.AutoRemoveBlockedApps
        };
        _chkBlocksAutoRemove.CheckedChanged += (_, _) =>
        {
            if (_syncingAutoRemoveCheck)
                return;
            _syncingAutoRemoveCheck = true;
            try
            {
                _settings.AutoRemoveBlockedApps = _chkBlocksAutoRemove.Checked;
                if (_chkAutoRemoveBlocked is not null)
                    _chkAutoRemoveBlocked.Checked = _settings.AutoRemoveBlockedApps;
                SettingsStore.Save(_settings);
            }
            finally
            {
                _syncingAutoRemoveCheck = false;
            }
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 4, 0, 6)
        };

        _btnBlockAddFile = CreateAutoButton(_t.BlocksAddFile);
        _btnBlockAddFile.Click += (_, _) => AddBlockedFileDialog();

        _btnBlockRemove = CreateAutoButton(_t.BlocksRemoveRule);
        _btnBlockRemove.Click += (_, _) => RemoveSelectedBlockRule();

        _btnRemoveBlockedNow = CreateAutoButton(_t.BlocksRemoveNow);
        _btnRemoveBlockedNow.Click += async (_, _) => await RemoveBlockedAppsNowAsync();

        _btnCleanSysBlocks = CreateAutoButton(_t.BlocksCleanSystem);
        _btnCleanSysBlocks.Click += (_, _) => CleanSystemBlocks();

        _btnRefreshSysBlocks = CreateAutoButton(_t.BlocksRefreshSystem);
        _btnRefreshSysBlocks.Click += (_, _) => RefreshSystemBlocksBox();

        buttons.Controls.AddRange([_btnBlockAddFile, _btnBlockRemove, _btnRemoveBlockedNow, _btnCleanSysBlocks, _btnRefreshSysBlocks]);

        _blocksView = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            CheckBoxes = true,
            FullRowSelect = true,
            GridLines = true
        };
        _colBlockName = _blocksView.Columns.Add(_t.BlocksColName, 230);
        _colBlockProcesses = _blocksView.Columns.Add(_t.BlocksColProcesses, 260);
        _colBlockPaths = _blocksView.Columns.Add(_t.BlocksColPaths, 320);
        _blocksView.ItemChecked += OnBlockRuleItemChecked;

        _sysBlocksBox = new TextBox
        {
            Dock = DockStyle.Bottom,
            Height = 120,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = TrackGdi(new Font("Consolas", 9f))
        };

        page.Controls.Add(_blocksView);
        page.Controls.Add(_sysBlocksBox);
        page.Controls.Add(buttons);
        page.Controls.Add(_chkBlocksAutoRemove);
        page.Controls.Add(_lblBlocksDesc);
        return page;
    }

    private TabPage BuildHostsTab()
    {
        var page = new TabPage(_t.TabHosts) { Padding = new Padding(12) };

        _lblHostsDesc = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            MaximumSize = new Size(820, 0),
            Padding = new Padding(0, 0, 0, 6),
            Text = _t.HostsDescription
        };

        _hostsStatusLabel = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Font = TrackGdi(new Font(Font.FontFamily, 9.5f)),
            Padding = new Padding(0, 4, 0, 8)
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 2, 0, 6)
        };
        _btnHostsApply = CreateAutoButton(_t.HostsApply);
        _btnHostsApply.Click += (_, _) => ApplyHostsBlock();
        _btnHostsRemove = CreateAutoButton(_t.HostsRemove);
        _btnHostsRemove.Click += (_, _) => RemoveHostsBlock();
        _btnHostsRefresh = CreateAutoButton(_t.HostsRefresh);
        _btnHostsRefresh.Click += (_, _) => RefreshHostsTab();
        buttons.Controls.AddRange([_btnHostsApply, _btnHostsRemove, _btnHostsRefresh]);

        _lblHostsPreview = new Label
        {
            Dock = DockStyle.Top,
            Height = 22,
            Text = _t.HostsPreview + ":"
        };

        _hostsPreviewBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = TrackGdi(new Font("Consolas", 9.5f))
        };

        page.Controls.Add(_hostsPreviewBox);
        page.Controls.Add(_lblHostsPreview);
        page.Controls.Add(buttons);
        page.Controls.Add(_hostsStatusLabel);
        page.Controls.Add(_lblHostsDesc);
        return page;
    }

    private TabPage BuildRulesTab()
    {
        var page = new TabPage(_t.TabRules) { Padding = new Padding(12) };

        _lblRulesHint = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            MaximumSize = new Size(820, 0),
            Padding = new Padding(0, 0, 0, 6),
            Text = $"{_t.RulesHint} ({_rulesPath})"
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 2, 0, 6)
        };
        _btnRulesOpen = CreateAutoButton(_t.RulesOpenFile);
        _btnRulesOpen.Click += (_, _) =>
        {
            try
            {
                lock (_rulesLock)
                    RulesStore.Save(_rules, _rulesPath);
                using var _ = Process.Start(new ProcessStartInfo(_rulesPath) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };

        _btnRulesReload = CreateAutoButton(_t.RulesReload);
        _btnRulesReload.Click += (_, _) => ReloadRules();

        _btnRulesReset = CreateAutoButton(_t.RulesExportDefault);
        _btnRulesReset.Click += (_, _) =>
        {
            var fresh = DefaultRules.Create();
            RulesStore.Save(fresh, _rulesPath);
            ReloadRules();
        };

        buttons.Controls.AddRange([_btnRulesOpen, _btnRulesReload, _btnRulesReset]);

        _rulesBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = TrackGdi(new Font("Consolas", 9f))
        };

        page.Controls.Add(_rulesBox);
        page.Controls.Add(buttons);
        page.Controls.Add(_lblRulesHint);
        return page;
    }

    private TabPage BuildSettingsTab()
    {
        var page = new TabPage(_t.TabSettings) { Padding = new Padding(16), AutoScroll = true };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            AutoSize = true
        };

        _chkDryRun = new CheckBox { Text = _t.ChkDryRun, AutoSize = true, Checked = _settings.DryRun };
        _chkNotifications = new CheckBox { Text = _t.ChkNotifications, AutoSize = true, Checked = _settings.ShowNotifications };
        _chkWarnOnRecheck = new CheckBox { Text = _t.ChkWarnOnRecheck, AutoSize = true, Checked = _settings.WarnOnRecheck };
        _chkStartMinimized = new CheckBox { Text = _t.ChkStartMinimized, AutoSize = true, Checked = _settings.StartMinimized };
        _chkStartWithWindows = new CheckBox { Text = _t.ChkStartWithWindows, AutoSize = true, Checked = StartupManager.IsEnabled() };
        _chkRunAsAdmin = new CheckBox { Text = _t.ChkRunAsAdmin, AutoSize = true, Checked = _settings.RunAsAdministrator };
        _chkAutoRemoveBlocked = new CheckBox { Text = _t.ChkAutoRemoveBlocked, AutoSize = true, Checked = _settings.AutoRemoveBlockedApps };
        _chkAutoCheckUpdates = new CheckBox { Text = _t.ChkAutoCheckUpdates, AutoSize = true, Checked = _settings.AutoCheckUpdates };

        var intervalPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Padding = new Padding(0, 8, 0, 4) };
        _lblInterval = new Label { Text = _t.LblInterval, AutoSize = true, Padding = new Padding(0, 4, 8, 0) };
        intervalPanel.Controls.Add(_lblInterval);
        _numInterval = new NumericUpDown
        {
            Minimum = 100,
            Maximum = 5000,
            Increment = 50,
            Value = Math.Clamp(_settings.ScanIntervalMs, 100, 5000),
            Width = 90
        };
        intervalPanel.Controls.Add(_numInterval);

        var langPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Padding = new Padding(0, 4, 0, 4) };
        _lblLanguage = new Label { Text = _t.LblLanguage, AutoSize = true, Padding = new Padding(0, 4, 8, 0) };
        langPanel.Controls.Add(_lblLanguage);
        _cmbLang = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 260,
            MaxDropDownItems = 14
        };
        foreach (var langInfo in LanguageCatalog.Supported)
            _cmbLang.Items.Add(langInfo);
        SelectLanguageInCombo(_settings.Language);
        langPanel.Controls.Add(_cmbLang);

        var updatePanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Padding = new Padding(0, 4, 0, 6) };
        _lblVersionInfo = new Label
        {
            Text = FormatCurrentVersionLabel(),
            AutoSize = true,
            Padding = new Padding(0, 7, 10, 0)
        };
        _btnCheckUpdates = CreateAutoButton(_t.BtnCheckUpdates);
        _btnCheckUpdates.Click += async (_, _) => await CheckForUpdatesManualAsync();
        updatePanel.Controls.Add(_lblVersionInfo);
        updatePanel.Controls.Add(_btnCheckUpdates);

        _lblExclusions = new Label { Text = _t.LblExclusions, AutoSize = true, Padding = new Padding(0, 4, 0, 4) };
        _txtExclusions = new TextBox
        {
            Multiline = true,
            Width = 420,
            Height = 110,
            ScrollBars = ScrollBars.Vertical,
            Text = string.Join(Environment.NewLine, _settings.UserExcludedProcesses)
        };

        _btnSaveSettings = CreateAutoButton(_t.BtnSaveSettings);
        _btnSaveSettings.Margin = new Padding(0, 10, 0, 0);
        _btnSaveSettings.Click += (_, _) => SaveSettings();

        layout.Controls.AddRange([
            _chkDryRun,
            _chkNotifications,
            _chkWarnOnRecheck,
            _chkStartMinimized,
            _chkStartWithWindows,
            _chkRunAsAdmin,
            _chkAutoRemoveBlocked,
            _chkAutoCheckUpdates,
            intervalPanel,
            langPanel,
            updatePanel,
            _lblExclusions,
            _txtExclusions,
            _btnSaveSettings
        ]);

        page.Controls.Add(layout);
        return page;
    }

    private void ApplyUacShieldImage(Button btn)
    {
        if (_uacShieldIcon is null)
            return;
        btn.Image = _uacShieldIcon;
        btn.ImageAlign = ContentAlignment.MiddleLeft;
        btn.TextImageRelation = TextImageRelation.ImageBeforeText;
        btn.Padding = new Padding(6, 2, 8, 2);
    }

    private async Task ToggleProtectionAsync()
    {
        if (_togglingProtection || _allowExit || IsDisposed)
            return;

        _togglingProtection = true;
        _btnToggle.Enabled = false;
        _trayToggleItem.Enabled = false;
        try
        {
            var resuming = !_settings.ProtectionEnabled;
            var exePath = Environment.ProcessPath ?? Application.ExecutablePath;

            // When resuming from pause while currently non-elevated and Admin mode is enabled,
            // confirm via UAC and relaunch directly as Administrator with protection active in a single prompt.
            if (resuming && !ProcessPrivilegeHelper.IsCurrentProcessElevated && _settings.RunAsAdministrator)
            {
                var args = Visible
                    ? $"--elevated-restart {UacConfirmationHelper.ResumeProtectionArg}"
                    : $"--elevated-restart {UacConfirmationHelper.ResumeProtectionArg} --minimized";

                var elevateRes = await Task.Run(() =>
                    UacConfirmationHelper.TryLaunchElevatedProcess(exePath, args));

                if (IsDisposed || _allowExit)
                    return;

                if (elevateRes.Status == UacConfirmationStatus.Confirmed)
                {
                    ExitApp();
                    return;
                }

                if (elevateRes.Status == UacConfirmationStatus.Failed && !string.IsNullOrWhiteSpace(elevateRes.ErrorMessage))
                    MessageBox.Show(this, elevateRes.ErrorMessage, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Require explicit Windows UAC confirmation both when pausing AND when resuming protection
            // (delegates through Windows Desktop Shell COM when already elevated so Windows shows a real UAC dialog).
            var uacRes = await Task.Run(() =>
                UacConfirmationHelper.RequestUacConfirmation(exePath));

            if (IsDisposed || _allowExit)
                return;

            if (uacRes.Status == UacConfirmationStatus.Confirmed)
            {
                _settings.ProtectionEnabled = resuming;
                SettingsStore.Save(_settings);
                UpdateStatusUi();
            }
            else if (uacRes.Status == UacConfirmationStatus.Failed && !string.IsNullOrWhiteSpace(uacRes.ErrorMessage))
            {
                MessageBox.Show(this, uacRes.ErrorMessage, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !_allowExit)
                MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _togglingProtection = false;
            if (!IsDisposed && !_allowExit)
            {
                _btnToggle.Enabled = true;
                _trayToggleItem.Enabled = true;
            }
        }
    }

    private async Task RunManualScanAsync()
    {
        if (_manualScanRunning || _allowExit || IsDisposed)
            return;

        _manualScanRunning = true;
        _btnScanNow.Enabled = false;
        try
        {
            var blocker = _blocker;
            var scanner = _scanner;
            var dryRun = _settings.DryRun;
            var excluded = _settings.UserExcludedProcesses.ToList();

            var events = await Task.Run(() =>
            {
                var found = new List<ScanEvent>();
                found.AddRange(blocker.ScanAndBlockOnce(dryRun));
                found.AddRange(scanner.ScanOnce(dryRun, excluded));
                return found;
            });

            if (IsDisposed || _allowExit)
                return;

            foreach (var ev in events)
            {
                _log.Add(ev);
                OnScanEventDetected(ev);
            }

            if (events.Count == 0)
                MessageBox.Show(this, _t.ScanNoMatches, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            else
                MessageBox.Show(this, string.Format(_t.ScanDoneFormat, events.Count), _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !_allowExit)
                MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _manualScanRunning = false;
            if (!IsDisposed)
                _btnScanNow.Enabled = true;
        }
    }

    private void OnScanEventDetected(ScanEvent ev)
    {
        if (_allowExit || IsDisposed || !IsHandleCreated)
            return;

        try
        {
            BeginInvoke(() =>
            {
                if (_allowExit || IsDisposed)
                    return;

                LoadEventsToList();

                var isRevertWarning = ev.Action is ControlAction.WarnRechecked or ControlAction.WarnCustomReverted;
                if (isRevertWarning)
                {
                    if (_settings.WarnOnRecheck && !_allowExit)
                    {
                        _lastBalloonNeedsAdmin = false;
                        _lastBalloonRestoreControlKey = ev.ControlKey;
                        _lastBalloonUpdateRelease = null;
                        var title = _t.RecheckWarnTitle.Length <= 63 ? _t.RecheckWarnTitle : _t.BalloonTitle;
                        _trayIcon.ShowBalloonTip(7000, title, _t.FormatWarningBalloonText(ev), ToolTipIcon.Warning);
                    }
                    return;
                }

                if (_settings.ShowNotifications && !_allowExit)
                {
                    _lastBalloonNeedsAdmin = ev.RequiresElevation;
                    _lastBalloonRestoreControlKey = null;
                    _lastBalloonUpdateRelease = null;
                    var controlText = _t.FormatEventControlText(ev);
                    var text = ev.RequiresElevation
                        ? $"{_t.BalloonNeedAdmin}{ev.ProcessName}"
                        : $"{(ev.Action switch
                        {
                            ControlAction.Uncheck => _t.BalloonUnchecked,
                            ControlAction.SelectCustomOption => _t.BalloonCustom,
                            ControlAction.DeclineOffer => _t.BalloonDeclinedOffer,
                            ControlAction.BlockProcess => _t.BalloonBlocked,
                            ControlAction.RemoveBlockedApp => _t.BalloonRemoved,
                            _ => _t.BalloonWarn
                        })}{controlText}";
                    _trayIcon.ShowBalloonTip(
                        ev.RequiresElevation ? 5000 : 3500,
                        _t.BalloonTitle,
                        text,
                        ev.Action == ControlAction.Warn || ev.RequiresElevation
                            ? ToolTipIcon.Warning
                            : ToolTipIcon.Info);
                }
            });
        }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
    }

    private void OnBalloonTipClicked()
    {
        if (_lastBalloonUpdateRelease is not null)
        {
            var release = _lastBalloonUpdateRelease;
            _lastBalloonUpdateRelease = null;
            _lastBalloonNeedsAdmin = false;
            _lastBalloonRestoreControlKey = null;
            ShowAndActivate();
            ShowUpdateDialogAndInstall(release);
            return;
        }

        if (_lastBalloonNeedsAdmin && !ProcessPrivilegeHelper.IsCurrentProcessElevated)
        {
            _lastBalloonNeedsAdmin = false;
            _lastBalloonRestoreControlKey = null;
            RestartAsAdministrator();
            return;
        }

        if (!string.IsNullOrEmpty(_lastBalloonRestoreControlKey))
        {
            var restoreKey = _lastBalloonRestoreControlKey;
            _lastBalloonRestoreControlKey = null;
            var scanner = _scanner;
            _ = Task.Run(() => scanner.TryRestoreTrackedControl(restoreKey));
            return;
        }

        ShowAndActivate();
    }

    private void LoadEventsToList()
    {
        var events = _log.GetEvents();
        _logView.BeginUpdate();
        _logView.Items.Clear();
        foreach (var ev in events)
        {
            var actionText = ev.Action switch
            {
                ControlAction.Uncheck => _t.ActionUncheck,
                ControlAction.SelectCustomOption => _t.ActionCustom,
                ControlAction.DeclineOffer => _t.ActionDeclineOffer,
                ControlAction.BlockProcess => _t.ActionBlock,
                ControlAction.RemoveBlockedApp => _t.ActionRemoveApp,
                ControlAction.WarnRechecked => _t.ActionWarnRechecked,
                ControlAction.WarnCustomReverted => _t.ActionWarnCustomReverted,
                _ => _t.ActionWarn
            };
            var resultText = ev.RequiresElevation
                ? _t.ResultNeedAdmin
                : ev.DryRun
                    ? _t.ResultDryRun
                    : ev.Action is ControlAction.Warn or ControlAction.WarnRechecked or ControlAction.WarnCustomReverted
                        ? _t.ResultWarnOnly
                        : ev.Applied
                            ? _t.ResultApplied
                            : _t.ResultSkipped;

            var item = new ListViewItem([
                ev.Timestamp.LocalDateTime.ToString("HH:mm:ss"),
                ev.ProcessName,
                actionText,
                _t.FormatEventControlText(ev),
                resultText
            ]);
            item.ToolTipText = $"{ev.WindowTitle}\n{ev.Reason}";
            _logView.Items.Add(item);
        }
        _logView.EndUpdate();
        _statsLabel.Text = $"{_t.StatHandledPrefix}{events.Count}";
    }

    private void UpdateStatusUi()
    {
        if (_allowExit || IsDisposed)
            return;

        if (!_settings.ProtectionEnabled)
        {
            _statusBanner.Text = _t.StatusPaused;
            _statusBanner.BackColor = Color.FromArgb(110, 118, 129);
            _btnToggle.Text = _t.BtnResume;
            _trayToggleItem.Text = _t.BtnResume;
        }
        else if (_settings.DryRun)
        {
            _statusBanner.Text = _t.StatusDryRun;
            _statusBanner.BackColor = Color.FromArgb(201, 118, 22);
            _btnToggle.Text = _t.BtnPause;
            _trayToggleItem.Text = _t.BtnPause;
        }
        else if (!ProcessPrivilegeHelper.IsCurrentProcessElevated)
        {
            _statusBanner.Text = _t.StatusLimitedNoAdmin;
            _statusBanner.BackColor = Color.FromArgb(186, 114, 18);
            _btnToggle.Text = _t.BtnPause;
            _trayToggleItem.Text = _t.BtnPause;
        }
        else
        {
            _statusBanner.Text = _t.StatusActiveAdmin;
            _statusBanner.BackColor = Color.FromArgb(24, 150, 96);
            _btnToggle.Text = _t.BtnPause;
            _trayToggleItem.Text = _t.BtnPause;
        }

        var oldIcon = _trayIcon.Icon;
        _trayIcon.Icon = TrayIconFactory.CreateShieldIcon(_settings.ProtectionEnabled, _settings.DryRun);
        oldIcon?.Dispose();
    }

    private void RefreshHostsTab()
    {
        var st = HostsManager.GetStatus(_rules.HostsBlockDomains);
        var errLine = string.IsNullOrEmpty(st.Error) ? string.Empty : $"\r\n{_t.HostsErrorPrefix}{st.Error}";
        _hostsStatusLabel.Text = string.Format(
            _t.HostsStatusFormat,
            st.HostsPath,
            st.BlockPresent ? (st.UpToDate ? _t.HostsStateUpToDate : _t.HostsStateOutdated) : _t.HostsStateNotInstalled,
            st.ManagedDomainCount,
            st.ExpectedDomainCount,
            st.CanWrite ? _t.HostsWriteYes : _t.HostsWriteNoAdmin,
            errLine);

        _hostsPreviewBox.Text = HostsManager.BuildUpdatedContent(string.Empty, _rules.HostsBlockDomains);
    }

    private void ApplyHostsBlock()
    {
        try
        {
            HostsManager.Apply(_rules.HostsBlockDomains);
            RefreshHostsTab();
            MessageBox.Show(this, _t.HostsUpdated, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (UnauthorizedAccessException ex)
        {
            var msg = ProcessPrivilegeHelper.IsCurrentProcessElevated
                ? _t.HostsWriteBlockedAdmin + ex.Message
                : _t.HostsAdminNeeded;
            MessageBox.Show(this, msg, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RemoveHostsBlock()
    {
        try
        {
            HostsManager.Remove();
            RefreshHostsTab();
            MessageBox.Show(this, _t.HostsRemoved, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (UnauthorizedAccessException ex)
        {
            var msg = ProcessPrivilegeHelper.IsCurrentProcessElevated
                ? _t.HostsWriteBlockedAdmin + ex.Message
                : _t.HostsAdminNeeded;
            MessageBox.Show(this, msg, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RefreshBlocksTab()
    {
        _suppressBlockCheckEvent = true;
        try
        {
            _blocksView.BeginUpdate();
            _blocksView.Items.Clear();
            foreach (var rule in _rules.BlockedApps)
            {
                var detailParts = new List<string>();
                if (rule.PathPatterns.Count > 0)
                    detailParts.Add(string.Join("; ", rule.PathPatterns));
                var peParts = (rule.PublisherPatterns ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Take(1)
                    .Concat((rule.ProductPatterns ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Take(1))
                    .Concat((rule.OriginalFileNames ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Take(1))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (peParts.Count > 0)
                    detailParts.Add("PE: " + string.Join(", ", peParts));

                var item = new ListViewItem([
                    _t.FormatBlockedRuleName(rule),
                    string.Join(", ", rule.ProcessNames),
                    string.Join(" | ", detailParts)
                ])
                {
                    Checked = rule.Enabled,
                    Tag = rule
                };
                _blocksView.Items.Add(item);
            }
            _blocksView.EndUpdate();
        }
        finally
        {
            _suppressBlockCheckEvent = false;
        }

        RefreshSystemBlocksBox();
    }

    private void RefreshSystemBlocksBox()
    {
        var st = SystemBlockCleaner.GetStatus(_rules.BlockedApps);
        if (st.TotalCount == 0)
        {
            _sysBlocksBox.Text = _t.BlocksSysCleanNone;
            return;
        }

        var lines = new List<string> { string.Format(_t.BlocksSysFoundHeader, st.TotalCount) };
        foreach (var e in st.DisallowRunEntries) lines.Add($"  [DisallowRun] {e}");
        foreach (var e in st.AppLockerPublisherRules) lines.Add($"  [AppLocker]   {e}");
        foreach (var e in st.DisallowedCertificates) lines.Add($"  [Cert]        {e}");
        foreach (var e in st.ZoneBlockedFiles) lines.Add($"  [Zone.Id]     {e}");
        _sysBlocksBox.Text = string.Join(Environment.NewLine, lines);
    }

    private async void OnBlockRuleItemChecked(object? sender, ItemCheckedEventArgs e)
    {
        try
        {
            if (_suppressBlockCheckEvent || _allowExit || IsDisposed || !_blocksView.IsHandleCreated || e.Item.Tag is not BlockedAppRule rule)
                return;

            // WinForms fires ItemChecked for every pre-checked item when the tab's ListView handle is first created.
            // Ignore no-op notifications where the checkbox state already matches rule.Enabled.
            if (rule.Enabled == e.Item.Checked)
                return;

            lock (_rulesLock)
                rule.Enabled = e.Item.Checked;
            await SaveAndRestartBlockRulesAsync();
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !_allowExit)
                MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void AddBlockedFileDialog()
    {
        try
        {
            using var dlg = new OpenFileDialog
            {
                Title = _t.BlocksAddFileTitle,
                Filter = _t.BlocksFileDialogFilter,
                CheckFileExists = true
            };
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            var fullPath = dlg.FileName;
            var fileName = Path.GetFileName(fullPath);
            var isMsi = fullPath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);

            var origNames = new List<string>();
            var productPatterns = new List<string>();
            if (!isMsi && BinaryMetadataInspector.Inspect(fullPath, includeAuthenticode: false) is { } meta)
            {
                if (BinaryMetadataInspector.IsSpecificOriginalFileName(meta.OriginalFileName))
                    origNames.Add(meta.OriginalFileName);
                if (BinaryMetadataInspector.IsSpecificProductName(meta.ProductName))
                    productPatterns.Add(meta.ProductName);
            }

            var newRule = new BlockedAppRule
            {
                Id = $"custom-{Guid.NewGuid():N}",
                Name = fileName,
                Enabled = true,
                ProcessNames = isMsi ? [] : [fileName],
                PathPatterns = [fullPath],
                CommandLinePatterns = isMsi ? [$@"(?:^|[\s""'\\]){System.Text.RegularExpressions.Regex.Escape(fileName)}(?=$|[\s""'])"] : [],
                WindowTitlePatterns = [],
                PublisherPatterns = [],
                ProductPatterns = productPatterns,
                OriginalFileNames = origNames
            };

            lock (_rulesLock)
                _rules.BlockedApps.Add(newRule);
            await SaveAndRestartBlockRulesAsync();
            if (!IsDisposed && !_allowExit)
                RefreshBlocksTab();
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !_allowExit)
                MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void RemoveSelectedBlockRule()
    {
        try
        {
            if (_blocksView.SelectedItems.Count == 0)
                return;

            var selected = _blocksView.SelectedItems.Cast<ListViewItem>()
                .Select(i => i.Tag as BlockedAppRule)
                .Where(r => r is not null)
                .ToList();

            lock (_rulesLock)
            {
                foreach (var r in selected)
                    _rules.BlockedApps.Remove(r!);
            }

            await SaveAndRestartBlockRulesAsync();
            if (!IsDisposed && !_allowExit)
                RefreshBlocksTab();
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !_allowExit)
                MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void CleanSystemBlocks()
    {
        var res = SystemBlockCleaner.RemoveAll(_rules.BlockedApps);
        RefreshSystemBlocksBox();

        if (res.AccessDeniedCount > 0 && !ProcessPrivilegeHelper.IsCurrentProcessElevated)
        {
            MessageBox.Show(this, _t.BlocksSysAdminNeeded, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var summary = string.Format(_t.BlocksSysDoneFormat, res.RemovedCount, res.AccessDeniedCount);
        var detail = res.Details.Count > 0 ? "\r\n\r\n" + string.Join("\r\n", res.Details) : string.Empty;
        MessageBox.Show(this, summary + detail, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private async Task SaveAndRestartBlockRulesAsync()
    {
        if (_allowExit || IsDisposed)
            return;

        var lockAcquired = false;
        try
        {
            await _engineReloadLock.WaitAsync();
            lockAcquired = true;
            if (_allowExit || IsDisposed)
                return;

            List<BlockedAppRule> blockedSnapshot;
            lock (_rulesLock)
            {
                RulesStore.Save(_rules, _rulesPath);
                blockedSnapshot = _rules.BlockedApps.ToList();
            }

            var oldEngine = _engine;
            oldEngine.EventDetected -= OnScanEventDetected;
            await oldEngine.StopAsync();
            oldEngine.Dispose();

            if (_allowExit || IsDisposed)
                return;

            _blocker = new ProcessBlocker(blockedSnapshot);
            _engine = new WatchEngine(_scanner, _log, () => _settings, _blocker);
            _engine.EventDetected += OnScanEventDetected;
            _engine.Start();
            RefreshRulesPreview();
        }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            if (!IsDisposed && !_allowExit)
                MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (lockAcquired)
            {
                try { _engineReloadLock.Release(); } catch (ObjectDisposedException) { }
            }
        }
    }

    private static Button CreateAutoButton(string text) => new()
    {
        Text = text,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MinimumSize = new Size(0, 30),
        Padding = new Padding(8, 2, 8, 2),
        Margin = new Padding(0, 0, 6, 4)
    };

    private void RefreshRulesPreview()
    {
        lock (_rulesLock)
            _rulesBox.Text = JsonSerializer.Serialize(_rules, PrettyJsonOptions);
    }

    private async void ReloadRules()
    {
        if (_allowExit || IsDisposed)
            return;

        var lockAcquired = false;
        try
        {
            await _engineReloadLock.WaitAsync();
            lockAcquired = true;
            if (_allowExit || IsDisposed)
                return;

            var oldEngine = _engine;
            oldEngine.EventDetected -= OnScanEventDetected;
            await oldEngine.StopAsync();
            oldEngine.Dispose();

            if (_allowExit || IsDisposed)
                return;

            var loadedRules = RulesStore.LoadOrCreate(_rulesPath);
            List<BlockedAppRule> blockedSnapshot;
            lock (_rulesLock)
            {
                _rules = loadedRules;
                blockedSnapshot = _rules.BlockedApps.ToList();
            }

            _classifier = new InstallerClassifier(_rules);
            _scanner = new WindowScanner(_classifier);
            _blocker = new ProcessBlocker(blockedSnapshot);
            _engine = new WatchEngine(_scanner, _log, () => _settings, _blocker);
            _engine.EventDetected += OnScanEventDetected;
            _engine.Start();
            RefreshBlocksTab();
            RefreshRulesPreview();
            RefreshHostsTab();
            MessageBox.Show(this, _t.RulesReloaded, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            if (!IsDisposed && !_allowExit)
                MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (lockAcquired)
            {
                try { _engineReloadLock.Release(); } catch (ObjectDisposedException) { }
            }
        }
    }

    private void SaveSettings()
    {
        var newLang = (_cmbLang.SelectedItem as LanguageInfo)?.Code ?? LanguageCatalog.DefaultCode;
        var shouldElevateNow = _chkRunAsAdmin.Checked && !ProcessPrivilegeHelper.IsCurrentProcessElevated;

        _settings.DryRun = _chkDryRun.Checked;
        _settings.ShowNotifications = _chkNotifications.Checked;
        _settings.WarnOnRecheck = _chkWarnOnRecheck.Checked;
        _settings.StartMinimized = _chkStartMinimized.Checked;
        _settings.StartWithWindows = _chkStartWithWindows.Checked;
        _settings.RunAsAdministrator = _chkRunAsAdmin.Checked;
        _settings.AutoRemoveBlockedApps = _chkAutoRemoveBlocked.Checked;
        _settings.AutoCheckUpdates = _chkAutoCheckUpdates.Checked;

        _syncingAutoRemoveCheck = true;
        try
        {
            if (_chkBlocksAutoRemove is not null)
                _chkBlocksAutoRemove.Checked = _settings.AutoRemoveBlockedApps;
        }
        finally
        {
            _syncingAutoRemoveCheck = false;
        }
        _settings.ScanIntervalMs = (int)_numInterval.Value;
        _settings.Language = newLang;
        _settings.UserExcludedProcesses = _txtExclusions.Lines
            .Select(l => InstallerClassifier.NormalizeProcessName(l))
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        SettingsStore.Save(_settings);

        try
        {
            var exePath = Environment.ProcessPath ?? Application.ExecutablePath;
            StartupManager.SetEnabled(_chkStartWithWindows.Checked, exePath, runElevated: _settings.RunAsAdministrator);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        SetLanguage(newLang);
        if (shouldElevateNow)
        {
            RestartAsAdministrator();
            return;
        }

        MessageBox.Show(this, _t.SettingsSaved, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    public void SetLanguage(string language)
    {
        _settings.Language = LanguageCatalog.Normalize(language, AppSettings.GetDefaultLanguage());
        _t = UiStrings.For(_settings.Language);
        SelectLanguageInCombo(_settings.Language);
        ApplyLocalization();
    }

    private void SelectLanguageInCombo(string language)
    {
        if (_cmbLang is null)
            return;
        var code = LanguageCatalog.Normalize(language);
        foreach (var item in _cmbLang.Items)
        {
            if (item is LanguageInfo info && string.Equals(info.Code, code, StringComparison.OrdinalIgnoreCase))
            {
                _cmbLang.SelectedItem = info;
                return;
            }
        }
    }

    private void ApplyLocalization()
    {
        var isRtl = LanguageCatalog.IsRightToLeft(_settings.Language);
        RightToLeft = isRtl ? RightToLeft.Yes : RightToLeft.No;
        RightToLeftLayout = isRtl;

        Text = _t.AppTitle;

        _trayOpenItem.Text = _t.TrayOpen;
        _trayCheckUpdatesItem.Text = _t.TrayCheckUpdates;
        _trayRestartAdminItem.Text = _t.TrayRestartAdmin;
        _trayExitItem.Text = _t.TrayExit;

        _tabOverview.Text = _t.TabOverview;
        _tabBlocks.Text = _t.TabBlocks;
        _tabHosts.Text = _t.TabHosts;
        _tabRules.Text = _t.TabRules;
        _tabSettings.Text = _t.TabSettings;

        _btnScanNow.Text = _t.BtnScanNow;
        _btnClearLog.Text = _t.BtnClearLog;
        _btnRestartAdmin.Text = _t.BtnRestartAdmin;
        _colLogTime.Text = _t.ColTime;
        _colLogProcess.Text = _t.ColProcess;
        _colLogAction.Text = _t.ColAction;
        _colLogControl.Text = _t.ColControl;
        _colLogResult.Text = _t.ColResult;

        _lblBlocksDesc.Text = _t.BlocksDescription;
        _chkBlocksAutoRemove.Text = _t.ChkAutoRemoveBlocked;
        _btnBlockAddFile.Text = _t.BlocksAddFile;
        _btnBlockRemove.Text = _t.BlocksRemoveRule;
        _btnRemoveBlockedNow.Text = _removingBlockedNow ? _t.BlocksRemovingNow : _t.BlocksRemoveNow;
        _btnCleanSysBlocks.Text = _t.BlocksCleanSystem;
        _btnRefreshSysBlocks.Text = _t.BlocksRefreshSystem;
        _colBlockName.Text = _t.BlocksColName;
        _colBlockProcesses.Text = _t.BlocksColProcesses;
        _colBlockPaths.Text = _t.BlocksColPaths;

        _lblHostsDesc.Text = _t.HostsDescription;
        _btnHostsApply.Text = _t.HostsApply;
        _btnHostsRemove.Text = _t.HostsRemove;
        _btnHostsRefresh.Text = _t.HostsRefresh;
        _lblHostsPreview.Text = _t.HostsPreview + ":";

        _lblRulesHint.Text = $"{_t.RulesHint} ({_rulesPath})";
        _btnRulesOpen.Text = _t.RulesOpenFile;
        _btnRulesReload.Text = _t.RulesReload;
        _btnRulesReset.Text = _t.RulesExportDefault;

        _chkDryRun.Text = _t.ChkDryRun;
        _chkNotifications.Text = _t.ChkNotifications;
        _chkWarnOnRecheck.Text = _t.ChkWarnOnRecheck;
        _chkStartMinimized.Text = _t.ChkStartMinimized;
        _chkStartWithWindows.Text = _t.ChkStartWithWindows;
        _chkRunAsAdmin.Text = _t.ChkRunAsAdmin;
        _chkAutoRemoveBlocked.Text = _t.ChkAutoRemoveBlocked;
        _chkAutoCheckUpdates.Text = _t.ChkAutoCheckUpdates;
        _lblInterval.Text = _t.LblInterval;
        _lblLanguage.Text = _t.LblLanguage;
        _lblVersionInfo.Text = FormatCurrentVersionLabel();
        _btnCheckUpdates.Text = _checkingUpdates ? _t.UpdateChecking : _t.BtnCheckUpdates;
        _lblExclusions.Text = _t.LblExclusions;
        _btnSaveSettings.Text = _t.BtnSaveSettings;

        LoadEventsToList();
        RefreshBlocksTab();
        RefreshHostsTab();
        UpdateStatusUi();
    }

    public void ShowAndActivate()
    {
        if (IsDisposed)
            return;

        _suppressInitialShow = false;
        if (!ShowInTaskbar)
            ShowInTaskbar = true;
        if (!Visible)
            Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;

        if (IsHandleCreated)
        {
            ShowWindow(Handle, IsIconic(Handle) ? SW_RESTORE : SW_SHOW);
            var wasTopMost = TopMost;
            if (!wasTopMost)
            {
                TopMost = true;
                TopMost = false;
            }
            BringToFront();
            Activate();
            SetForegroundWindow(Handle);
        }
        else
        {
            BringToFront();
            Activate();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Allow Medium-integrity explorer.exe / shortcut launchers to notify elevated UncheckyNG.
        if (WmTaskbarCreated != 0)
        {
            try { ChangeWindowMessageFilterEx(Handle, (uint)WmTaskbarCreated, MSGFLT_ALLOW, 0); }
            catch { }
        }
        if (SingleInstanceActivator.WmShowExistingWindow != 0)
        {
            try { ChangeWindowMessageFilterEx(Handle, (uint)SingleInstanceActivator.WmShowExistingWindow, MSGFLT_ALLOW, 0); }
            catch { }
        }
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

    protected override void WndProc(ref Message m)
    {
        if (WmTaskbarCreated != 0 && m.Msg == WmTaskbarCreated && !_allowExit && !IsDisposed)
            RefreshTrayIcon();
        else if (SingleInstanceActivator.WmShowExistingWindow != 0 &&
                 m.Msg == SingleInstanceActivator.WmShowExistingWindow &&
                 !_allowExit && !IsDisposed)
            ShowAndActivate();

        base.WndProc(ref m);
    }

    private void StartTrayReadinessWatch()
    {
        _trayReadyTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        _trayReadyTimer.Tick += (_, _) =>
        {
            _trayReadyAttempts++;
            if (_allowExit || IsDisposed || _trayReadyAttempts > 30)
            {
                StopTrayReadinessWatch();
                return;
            }

            if (FindWindow("Shell_TrayWnd", null) != 0)
            {
                RefreshTrayIcon();
                if (_trayShellSeen)
                    StopTrayReadinessWatch();
                else
                    _trayShellSeen = true;
            }
        };
        _trayReadyTimer.Start();
    }

    private void StopTrayReadinessWatch()
    {
        if (_trayReadyTimer is null)
            return;
        _trayReadyTimer.Stop();
        _trayReadyTimer.Dispose();
        _trayReadyTimer = null;
    }

    private void RefreshTrayIcon()
    {
        if (_allowExit || IsDisposed)
            return;
        try
        {
            _trayIcon.Visible = false;
            _trayIcon.Visible = true;
        }
        catch { }
    }

    private void RestartAsAdministrator()
    {
        try
        {
            var exePath = Environment.ProcessPath ?? Application.ExecutablePath;
            var args = Visible ? "--elevated-restart" : "--elevated-restart --minimized";
            using var _ = Process.Start(new ProcessStartInfo(exePath, args)
            {
                UseShellExecute = true,
                Verb = "runas"
            });
            ExitApp();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // User cancelled UAC prompt.
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private string FormatCurrentVersionLabel()
    {
        var current = UpdateChecker.FormatVersion(UpdateChecker.GetCurrentAppVersion(typeof(MainForm).Assembly));
        return string.Format(_t.LblVersionFormat, current);
    }

    private async Task RunStartupUpdateCheckAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), _updateCts.Token).ConfigureAwait(false);
            if (_allowExit || IsDisposed || !_settings.AutoCheckUpdates)
                return;

            var current = UpdateChecker.GetCurrentAppVersion(typeof(MainForm).Assembly);
            var result = await UpdateChecker.CheckForUpdatesAsync(current, ct: _updateCts.Token).ConfigureAwait(false);
            if (!result.Success || result.Release is not { IsUpdateAvailable: true } release)
                return;

            if (_allowExit || IsDisposed || !IsHandleCreated)
                return;

            try
            {
                BeginInvoke(() =>
                {
                    if (_allowExit || IsDisposed)
                        return;

                    _lastBalloonNeedsAdmin = false;
                    _lastBalloonRestoreControlKey = null;
                    _lastBalloonUpdateRelease = release;
                    _trayIcon.ShowBalloonTip(8000, _t.BalloonTitle, _t.FormatUpdateBalloonText(release), ToolTipIcon.Info);
                });
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    private async Task CheckForUpdatesManualAsync()
    {
        if (_checkingUpdates || _allowExit || IsDisposed)
            return;

        _checkingUpdates = true;
        _btnCheckUpdates.Enabled = false;
        _trayCheckUpdatesItem.Enabled = false;
        _btnCheckUpdates.Text = _t.UpdateChecking;

        try
        {
            var current = UpdateChecker.GetCurrentAppVersion(typeof(MainForm).Assembly);
            var result = await UpdateChecker.CheckForUpdatesAsync(current, ct: _updateCts.Token);
            if (IsDisposed || _allowExit)
                return;

            if (!result.Success || result.Release is null)
            {
                ShowAndActivate();
                MessageBox.Show(
                    this,
                    string.Format(_t.UpdateCheckFailedFormat, result.ErrorMessage ?? "Unknown error"),
                    _t.AppTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            if (!result.Release.IsUpdateAvailable)
            {
                ShowAndActivate();
                MessageBox.Show(
                    this,
                    string.Format(_t.UpdateUpToDateFormat, UpdateChecker.FormatVersion(current)),
                    _t.AppTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            ShowAndActivate();
            ShowUpdateDialogAndInstall(result.Release);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!IsDisposed && !_allowExit)
                MessageBox.Show(this, string.Format(_t.UpdateCheckFailedFormat, ex.Message), _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _checkingUpdates = false;
            if (!IsDisposed)
            {
                _btnCheckUpdates.Enabled = true;
                _trayCheckUpdatesItem.Enabled = true;
                _btnCheckUpdates.Text = _t.BtnCheckUpdates;
            }
        }
    }

    private void ShowUpdateDialogAndInstall(UpdateReleaseInfo release)
    {
        if (IsDisposed || _allowExit)
            return;

        using var dlg = new UpdateDialog(release, _t, _settings.Language);
        if (dlg.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(dlg.VerifiedInstallerPath))
            return;

        try
        {
            using var _ = Process.Start(new ProcessStartInfo(dlg.VerifiedInstallerPath)
            {
                UseShellExecute = true
            });
            ExitApp();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task RunStartupBlockedAppRemovalAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8), _updateCts.Token).ConfigureAwait(false);
            if (_allowExit || IsDisposed || !_settings.ProtectionEnabled || _settings.DryRun || !_settings.AutoRemoveBlockedApps)
                return;

            List<BlockedAppRule> rulesSnapshot;
            lock (_rulesLock)
                rulesSnapshot = _rules.BlockedApps.ToList();
            var report = BlockedAppRemover.RemoveAllEnabled(rulesSnapshot, dryRun: false);
            if (report.Events.Count == 0 || _allowExit || IsDisposed)
                return;

            foreach (var ev in report.Events)
            {
                _log.Add(ev);
                OnScanEventDetected(ev);
            }
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    private async Task RemoveBlockedAppsNowAsync()
    {
        if (_removingBlockedNow || _allowExit || IsDisposed)
            return;

        if (!_settings.DryRun)
        {
            var confirm = MessageBox.Show(
                this,
                _t.BlocksRemoveConfirm,
                _t.AppTitle,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes)
                return;
        }

        _removingBlockedNow = true;
        _btnRemoveBlockedNow.Enabled = false;
        _btnRemoveBlockedNow.Text = _t.BlocksRemovingNow;

        try
        {
            List<BlockedAppRule> rulesSnapshot;
            lock (_rulesLock)
                rulesSnapshot = _rules.BlockedApps.ToList();
            var dryRun = _settings.DryRun;
            var report = await Task.Run(() => BlockedAppRemover.RemoveAllEnabled(rulesSnapshot, dryRun));
            if (IsDisposed || _allowExit)
                return;

            foreach (var ev in report.Events)
                _log.Add(ev);

            LoadEventsToList();
            RefreshSystemBlocksBox();

            if (report.TotalActions == 0)
            {
                MessageBox.Show(this, _t.BlocksRemoveNoneFound, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var summary = report.DryRun
                ? string.Format(
                    _t.BlocksRemoveDryRunFormat,
                    report.UninstalledAppsCount,
                    report.DeletedFilesAndDirsCount,
                    report.CleanedAutostartAndShortcutsCount)
                : string.Format(
                    _t.BlocksRemoveDoneFormat,
                    report.UninstalledAppsCount,
                    report.DeletedFilesAndDirsCount,
                    report.CleanedAutostartAndShortcutsCount,
                    report.ScheduledForRebootCount);

            var detailText = report.Details.Count > 0
                ? "\r\n\r\n" + string.Join("\r\n", report.Details.Take(25))
                : string.Empty;

            MessageBox.Show(this, summary + detailText, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
                MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _removingBlockedNow = false;
            if (!IsDisposed)
            {
                _btnRemoveBlockedNow.Enabled = true;
                _btnRemoveBlockedNow.Text = _t.BlocksRemoveNow;
            }
        }
    }

    private void ExitApp()
    {
        _allowExit = true;
        _trayIcon.Visible = false;
        Close();
    }

    private bool _resourcesCleanedUp;

    private void CleanupRuntimeResources()
    {
        if (_resourcesCleanedUp)
            return;
        _resourcesCleanedUp = true;
        _allowExit = true;

        try { _updateCts.Cancel(); } catch { }
        StopTrayReadinessWatch();
        try
        {
            _engine.EventDetected -= OnScanEventDetected;
            _engine.Dispose();
        }
        catch { }
        try
        {
            _trayIcon.Visible = false;
            _trayIcon.ContextMenuStrip = null;
            var icon = _trayIcon.Icon;
            _trayIcon.Icon = null;
            icon?.Dispose();
            _trayIcon.Dispose();
        }
        catch { }
        try
        {
            _trayToggleItem.Image = null;
            _trayRestartAdminItem.Image = null;
            if (_btnToggle is not null && !_btnToggle.IsDisposed) _btnToggle.Image = null;
            if (_btnRestartAdmin is not null && !_btnRestartAdmin.IsDisposed) _btnRestartAdmin.Image = null;
        }
        catch { }
        try { _trayMenu.Dispose(); } catch { }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;
            return;
        }

        CleanupRuntimeResources();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            CleanupRuntimeResources();

        // Destroy form and child WinForms controls BEFORE disposing custom Font/Icon GDI objects.
        base.Dispose(disposing);

        if (disposing)
        {
            try { _updateCts.Dispose(); } catch { }
            try { _engineReloadLock.Dispose(); } catch { }
            foreach (var res in _ownedGdiResources)
            {
                try { res.Dispose(); } catch { }
            }
            _ownedGdiResources.Clear();
        }
    }

    private const int SW_SHOW = 5;
    private const int SW_RESTORE = 9;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ChangeWindowMessageFilterEx(nint hWnd, uint msg, uint action, nint pChangeFilterStruct);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);
}
