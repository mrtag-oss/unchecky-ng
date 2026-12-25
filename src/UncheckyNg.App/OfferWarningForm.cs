using System.Drawing.Drawing2D;
using UncheckyNg.Core;

namespace UncheckyNg.App;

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
        Icon = TrayIconFactory.CreateShieldIcon(active: true, dryRun: true);

        BuildUi();
        ApplyLocalization(strings, isRightToLeft);
        PositionBottomRight(stackIndex);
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
            Image = CreateWarningBitmap(28),
            SizeMode = PictureBoxSizeMode.CenterImage,
            BackColor = Color.Transparent
        };

        _lblHeader = new Label
        {
            Location = new Point(48, 12),
            AutoSize = true,
            MaximumSize = new Size(446, 36),
            Font = new Font(Font.FontFamily, 10f, FontStyle.Bold),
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
            Font = new Font(Font.FontFamily, 9.5f),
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
            Font = new Font(Font.FontFamily, 9f, FontStyle.Bold)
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

    private void PositionBottomRight(int stackIndex)
    {
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        const int margin = 16;
        var yOffset = (stackIndex % 3) * (Height + 10);
        var x = Math.Max(wa.Left + margin, wa.Right - Width - margin);
        var y = Math.Max(wa.Top + margin, wa.Bottom - Height - margin - yOffset);
        Location = new Point(x, y);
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
