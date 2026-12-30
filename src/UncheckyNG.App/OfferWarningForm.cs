using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using UncheckyNG.Core;

namespace UncheckyNG.App;

/// <summary>
/// Non-blocking, topmost warning popup displayed when a previously unchecked
/// unwanted offer checkbox is re-checked by the user or by an installer.
/// </summary>
public sealed class OfferWarningForm : Form
{
    private readonly ScanEvent _scanEvent;
    private readonly Func<bool> _onUncheckAgain;

    private Label _lblHeader = null!;
    private Label _lblBody = null!;
    private Button _btnUncheck = null!;
    private Button _btnKeep = null!;
    private readonly List<IDisposable> _ownedGdiResources = [];
    private bool _busy;

    public OfferWarningForm(ScanEvent scanEvent, UiStrings strings, Func<bool> onUncheckAgain, int stackIndex = 0, bool isRightToLeft = false)
    {
        _scanEvent = scanEvent;
        _onUncheckAgain = onUncheckAgain;

        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(510, 260);
        Icon = TrackGdi(TrayIconFactory.CreateShieldIcon(active: true, dryRun: true));

        BuildUi();
        ApplyLocalization(strings, isRightToLeft);
        PositionSafely(stackIndex);
    }

    private T TrackGdi<T>(T resource) where T : IDisposable
    {
        _ownedGdiResources.Add(resource);
        return resource;
    }

    protected override bool ShowWithoutActivation => true;

    private void BuildUi()
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = Color.FromArgb(204, 122, 0),
            Padding = new Padding(12, 8, 12, 8)
        };

        var iconBox = new PictureBox
        {
            Size = new Size(28, 28),
            Location = new Point(12, 9),
            Image = TrackGdi(CreateWarningBitmap(28)),
            SizeMode = PictureBoxSizeMode.CenterImage,
            BackColor = Color.Transparent
        };

        _lblHeader = new Label
        {
            Location = new Point(48, 12),
            AutoSize = true,
            MaximumSize = new Size(446, 36),
            Font = TrackGdi(new Font(Font.FontFamily, 10f, FontStyle.Bold)),
            ForeColor = Color.White,
            BackColor = Color.Transparent
        };

        header.Controls.AddRange([iconBox, _lblHeader]);

        var bodyPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 12, 16, 8),
            BackColor = Color.White
        };

        _lblBody = new Label
        {
            Dock = DockStyle.Fill,
            Font = TrackGdi(new Font(Font.FontFamily, 9.5f)),
            ForeColor = Color.FromArgb(35, 42, 50)
        };
        bodyPanel.Controls.Add(_lblBody);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(12, 8, 12, 8),
            BackColor = Color.FromArgb(245, 247, 248)
        };

        _btnKeep = new Button
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(110, 30),
            Padding = new Padding(10, 2, 10, 2),
            Margin = new Padding(6, 0, 0, 0)
        };
        _btnKeep.Click += (_, _) => Close();

        _btnUncheck = new Button
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(140, 30),
            Padding = new Padding(10, 2, 10, 2),
            BackColor = Color.FromArgb(24, 150, 96),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = TrackGdi(new Font(Font.FontFamily, 9f, FontStyle.Bold))
        };
        _btnUncheck.FlatAppearance.BorderSize = 0;
        _btnUncheck.Click += async (_, _) => await UncheckAgainAsync();

        footer.Controls.AddRange([_btnKeep, _btnUncheck]);

        Controls.Add(bodyPanel);
        Controls.Add(footer);
        Controls.Add(header);
    }

    public void ApplyLocalization(UiStrings t, bool isRightToLeft = false)
    {
        RightToLeft = isRightToLeft ? RightToLeft.Yes : RightToLeft.No;
        RightToLeftLayout = isRightToLeft;
        Text = t.RecheckWarnTitle;
        if (_scanEvent.Action == ControlAction.WarnCustomReverted)
        {
            _lblHeader.Text = t.CustomRevertWarnHeader;
            _lblBody.Text = string.Format(t.CustomRevertWarnBodyFormat, _scanEvent.ProcessName, _scanEvent.ControlText);
            _btnUncheck.Text = t.CustomRevertBtnRestore;
            _btnKeep.Text = t.CustomRevertBtnKeep;
        }
        else
        {
            _lblHeader.Text = t.RecheckWarnHeader;
            _lblBody.Text = string.Format(t.RecheckWarnBodyFormat, _scanEvent.ProcessName, _scanEvent.ControlText);
            _btnUncheck.Text = t.RecheckBtnUncheck;
            _btnKeep.Text = t.RecheckBtnKeep;
        }
    }

    private async Task UncheckAgainAsync()
    {
        if (_busy)
            return;

        _busy = true;
        _btnUncheck.Enabled = false;
        _btnKeep.Enabled = false;
        try
        {
            await Task.Run(_onUncheckAgain);
        }
        catch { }
        finally
        {
            if (!IsDisposed)
                Close();
        }
    }

    private void PositionSafely(int stackIndex)
    {
        var primaryWa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        Rectangle? installerBounds = TryGetVisibleWindowRect((nint)_scanEvent.WindowHandle);
        var targetWa = installerBounds.HasValue
            ? Screen.FromRectangle(installerBounds.Value).WorkingArea
            : primaryWa;

        Location = ComputeSafeLocation(installerBounds, Size, targetWa, primaryWa, stackIndex);
    }

    /// <summary>
    /// Positions the warning popup beside/above the installer window (or top-right when no window rect
    /// is available), strictly avoiding the Windows 10/11 bottom-right notification toast area.
    /// </summary>
    public static Point ComputeSafeLocation(
        Rectangle? installerBounds,
        Size popupSize,
        Rectangle targetWorkingArea,
        Rectangle primaryWorkingArea,
        int stackIndex = 0)
    {
        const int margin = 16;
        const int gap = 12;
        const int toastReserveWidth = 420;
        const int toastReserveHeight = 260;

        var toastZone = new Rectangle(
            primaryWorkingArea.Right - toastReserveWidth,
            primaryWorkingArea.Bottom - toastReserveHeight,
            toastReserveWidth,
            toastReserveHeight);

        int x;
        int y;

        if (installerBounds is { Width: > 40, Height: > 40 } inst)
        {
            var cascade = (stackIndex % 3) * 28;
            if (inst.Right + gap + popupSize.Width <= targetWorkingArea.Right - margin)
            {
                // Place cleanly to the right of the installer window.
                x = inst.Right + gap;
                y = inst.Top + cascade;
            }
            else if (inst.Left - gap - popupSize.Width >= targetWorkingArea.Left + margin)
            {
                // Place cleanly to the left of the installer window.
                x = inst.Left - gap - popupSize.Width;
                y = inst.Top + cascade;
            }
            else if (inst.Top - gap - popupSize.Height >= targetWorkingArea.Top + margin)
            {
                // Place cleanly above the installer window.
                x = inst.Left + (inst.Width - popupSize.Width) / 2;
                y = inst.Top - gap - popupSize.Height - cascade;
            }
            else
            {
                // Fallback for maximized/large installers: top-right of that monitor.
                x = targetWorkingArea.Right - popupSize.Width - margin;
                y = targetWorkingArea.Top + margin + (stackIndex % 3) * (popupSize.Height + 10);
            }
        }
        else
        {
            // No installer rect: top-right of primary screen (immune to bottom-right Windows toasts).
            x = primaryWorkingArea.Right - popupSize.Width - margin;
            y = primaryWorkingArea.Top + margin + (stackIndex % 3) * (popupSize.Height + 10);
        }

        // Clamp within target monitor working area.
        var maxX = Math.Max(targetWorkingArea.Left + margin, targetWorkingArea.Right - popupSize.Width - margin);
        var maxY = Math.Max(targetWorkingArea.Top + margin, targetWorkingArea.Bottom - popupSize.Height - margin);
        x = Math.Clamp(x, targetWorkingArea.Left + margin, maxX);
        y = Math.Clamp(y, targetWorkingArea.Top + margin, maxY);

        // Final guarantee: never intersect the Windows bottom-right notification toast zone.
        var popupRect = new Rectangle(x, y, popupSize.Width, popupSize.Height);
        if (popupRect.IntersectsWith(toastZone))
        {
            var liftedY = toastZone.Top - popupSize.Height - margin - (stackIndex % 3) * 28;
            y = Math.Clamp(liftedY, targetWorkingArea.Top + margin, maxY);
        }

        return new Point(x, y);
    }

    private static Rectangle? TryGetVisibleWindowRect(nint hwnd)
    {
        if (hwnd == 0 || !IsWindowVisible(hwnd) || IsIconic(hwnd))
            return null;
        if (!GetWindowRect(hwnd, out var r))
            return null;
        var rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        return rect.Width > 40 && rect.Height > 40 ? rect : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hWnd);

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

    private static Bitmap CreateWarningBitmap(int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        var s = size / 28f;
        using var tri = new GraphicsPath();
        tri.AddPolygon([
            new PointF(14 * s, 2.5f * s),
            new PointF(26 * s, 24.5f * s),
            new PointF(2 * s, 24.5f * s)
        ]);
        using (var brush = new SolidBrush(Color.White))
            g.FillPath(brush, tri);
        using (var exPen = new Pen(Color.FromArgb(204, 122, 0), 2.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(exPen, 14 * s, 10 * s, 14 * s, 17.5f * s);
        using (var dotBrush = new SolidBrush(Color.FromArgb(204, 122, 0)))
            g.FillEllipse(dotBrush, 12.4f * s, 20 * s, 3.2f * s, 3.2f * s);
        return bmp;
    }
}
