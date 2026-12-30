using System.Diagnostics;
using UncheckyNG.Core;

namespace UncheckyNG.App;

/// <summary>
/// Modal dialog for confirming, downloading, and SHA-256-verifying a newer
/// UncheckyNG installer from official GitHub Releases.
/// </summary>
public sealed class UpdateDialog : Form
{
    private readonly UpdateReleaseInfo _release;
    private readonly UiStrings _t;
    private readonly ProgressBar _progressBar;
    private readonly Label _lblStatus;
    private readonly Button _btnDownload;
    private readonly Button _btnGitHub;
    private readonly Button _btnCancel;
    private readonly Icon _formIcon;
    private readonly Font _headerFont;
    private CancellationTokenSource? _downloadCts;
    private bool _downloading;

    public string? VerifiedInstallerPath { get; private set; }

    public UpdateDialog(UpdateReleaseInfo release, UiStrings t, string languageCode)
    {
        _release = release;
        _t = t;

        var isRtl = LanguageCatalog.IsRightToLeft(languageCode);
        RightToLeft = isRtl ? RightToLeft.Yes : RightToLeft.No;
        RightToLeftLayout = isRtl;

        Text = t.UpdateDialogTitle;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(520, 225);
        _formIcon = TrayIconFactory.CreateShieldIcon(true, false);
        Icon = _formIcon;

        var latestStr = UpdateChecker.FormatVersion(release.LatestVersion);
        var currentStr = UpdateChecker.FormatVersion(release.CurrentVersion);
        var sizeStr = UpdateChecker.FormatBytes(release.InstallerSizeBytes);

        _headerFont = new Font(Font.FontFamily, 10.5f, FontStyle.Bold);
        var header = new Label
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = Color.FromArgb(24, 150, 96),
            ForeColor = Color.White,
            Font = _headerFont,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(14, 0, 14, 0),
            Text = string.Format(t.UpdateAvailableHeaderFormat, latestStr, currentStr)
        };

        var body = new Label
        {
            Location = new Point(16, 56),
            Size = new Size(488, 56),
            Text = string.Format(t.UpdateAvailableBodyFormat, release.InstallerFileName, sizeStr)
        };

        _progressBar = new ProgressBar
        {
            Location = new Point(16, 120),
            Size = new Size(488, 22),
            Minimum = 0,
            Maximum = 100,
            Style = ProgressBarStyle.Blocks,
            Visible = false
        };

        _lblStatus = new Label
        {
            Location = new Point(16, 146),
            Size = new Size(488, 22),
            AutoEllipsis = true,
            Text = string.Empty
        };

        var buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(12, 8, 12, 8)
        };

        _btnCancel = new Button
        {
            Text = t.UpdateBtnCancel,
            AutoSize = true,
            MinimumSize = new Size(88, 30)
        };
        _btnCancel.Click += (_, _) =>
        {
            if (_downloading)
            {
                _btnCancel.Enabled = false;
                _downloadCts?.Cancel();
            }
            else
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        };

        _btnGitHub = new Button
        {
            Text = t.UpdateBtnOpenGitHub,
            AutoSize = true,
            MinimumSize = new Size(105, 30)
        };
        _btnGitHub.Click += (_, _) =>
        {
            try
            {
                if (UpdateChecker.IsTrustedReleasePageUrl(_release.ReleasePageUrl))
                {
                    using var _ = Process.Start(new ProcessStartInfo(_release.ReleasePageUrl) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, _t.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };

        var canAutoDownload =
            UpdateChecker.IsTrustedAssetUrl(_release.InstallerDownloadUrl) &&
            UpdateChecker.IsTrustedAssetUrl(_release.ChecksumsDownloadUrl);

        _btnDownload = new Button
        {
            Text = t.UpdateBtnDownloadInstall,
            AutoSize = true,
            MinimumSize = new Size(145, 30),
            Enabled = canAutoDownload
        };
        _btnDownload.Click += async (_, _) => await StartDownloadAndVerifyAsync();

        buttonPanel.Controls.AddRange([_btnCancel, _btnGitHub, _btnDownload]);

        Controls.Add(body);
        Controls.Add(_progressBar);
        Controls.Add(_lblStatus);
        Controls.Add(buttonPanel);
        Controls.Add(header);

        AcceptButton = canAutoDownload ? _btnDownload : _btnGitHub;
        CancelButton = _btnCancel;
    }

    private async Task StartDownloadAndVerifyAsync()
    {
        if (_downloading)
            return;

        _downloading = true;
        _btnDownload.Enabled = false;
        _btnGitHub.Enabled = false;
        _progressBar.Visible = true;
        _progressBar.Style = ProgressBarStyle.Marquee;
        _lblStatus.Text = _t.UpdateStatusDownloadingChecksums;

        _downloadCts = new CancellationTokenSource();
        var progress = new Progress<UpdateDownloadProgress>(OnProgress);

        try
        {
            var result = await UpdateChecker.DownloadAndVerifyUpdateAsync(
                _release,
                progress: progress,
                ct: _downloadCts.Token);

            if (IsDisposed)
                return;

            if (result.Success && !string.IsNullOrEmpty(result.InstallerPath))
            {
                _progressBar.Style = ProgressBarStyle.Blocks;
                _progressBar.Value = 100;
                _lblStatus.Text = _t.UpdateStatusVerifiedLaunching;
                VerifiedInstallerPath = result.InstallerPath;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            _progressBar.Visible = false;
            _lblStatus.Text = string.Empty;

            if (result.ChecksumMismatch)
            {
                MessageBox.Show(
                    this,
                    string.Format(_t.UpdateChecksumMismatchFormat, result.ExpectedSha256 ?? "?", result.ActualSha256 ?? "?"),
                    _t.UpdateDialogTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            else
            {
                MessageBox.Show(
                    this,
                    string.Format(_t.UpdateDownloadFailedFormat, result.ErrorMessage ?? "Unknown error"),
                    _t.UpdateDialogTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                _progressBar.Visible = false;
                _lblStatus.Text = string.Empty;
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _progressBar.Visible = false;
                _lblStatus.Text = string.Empty;
                MessageBox.Show(
                    this,
                    string.Format(_t.UpdateDownloadFailedFormat, ex.Message),
                    _t.UpdateDialogTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        finally
        {
            _downloading = false;
            _downloadCts?.Dispose();
            _downloadCts = null;
            if (!IsDisposed)
            {
                _btnDownload.Enabled = true;
                _btnGitHub.Enabled = true;
                _btnCancel.Enabled = true;
            }
        }
    }

    private void OnProgress(UpdateDownloadProgress p)
    {
        if (IsDisposed)
            return;

        switch (p.Stage)
        {
            case UpdateDownloadStage.DownloadingChecksums:
                _progressBar.Style = ProgressBarStyle.Marquee;
                _lblStatus.Text = _t.UpdateStatusDownloadingChecksums;
                break;

            case UpdateDownloadStage.DownloadingInstaller:
                if (p.TotalBytes is > 0)
                {
                    var pct = (int)Math.Clamp((p.BytesReceived * 100L) / p.TotalBytes.Value, 0, 100);
                    _progressBar.Style = ProgressBarStyle.Blocks;
                    _progressBar.Value = pct;
                    var detail = $"{pct}% ({UpdateChecker.FormatBytes(p.BytesReceived)} / {UpdateChecker.FormatBytes(p.TotalBytes.Value)})";
                    _lblStatus.Text = string.Format(_t.UpdateStatusDownloadingInstallerFormat, detail);
                }
                else
                {
                    _progressBar.Style = ProgressBarStyle.Marquee;
                    _lblStatus.Text = string.Format(_t.UpdateStatusDownloadingInstallerFormat, UpdateChecker.FormatBytes(p.BytesReceived));
                }
                break;

            case UpdateDownloadStage.VerifyingSha256:
                _progressBar.Style = ProgressBarStyle.Marquee;
                _lblStatus.Text = _t.UpdateStatusVerifyingSha256;
                break;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_downloading && _downloadCts is not null && !_downloadCts.IsCancellationRequested)
            _downloadCts.Cancel();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { _downloadCts?.Cancel(); } catch { }
        }
        base.Dispose(disposing);
        if (disposing)
        {
            try { _downloadCts?.Dispose(); } catch { }
            _downloadCts = null;
            try { _headerFont.Dispose(); } catch { }
            try { _formIcon.Dispose(); } catch { }
        }
    }
}
