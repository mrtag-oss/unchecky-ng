using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace UncheckyNG.App;

public static class TrayIconFactory
{
    public static Icon CreateShieldIcon(bool active, bool dryRun)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            var fill = !active
                ? Color.FromArgb(120, 130, 140)
                : dryRun
                    ? Color.FromArgb(217, 130, 24)
                    : Color.FromArgb(24, 150, 96);

            var border = !active
                ? Color.FromArgb(75, 82, 90)
                : dryRun
                    ? Color.FromArgb(148, 86, 12)
                    : Color.FromArgb(14, 102, 64);

            using var shield = new GraphicsPath();
            shield.AddPolygon([
                new PointF(16, 2),
                new PointF(28, 7),
                new PointF(26, 20),
                new PointF(16, 30),
                new PointF(6, 20),
                new PointF(4, 7)
            ]);

            using (var brush = new SolidBrush(fill))
                g.FillPath(brush, shield);
            using (var pen = new Pen(border, 2f))
                g.DrawPath(pen, shield);

            if (active)
            {
                using var checkPen = new Pen(Color.White, 3.2f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawLines(checkPen, [
                    new PointF(10.5f, 16f),
                    new PointF(14.5f, 20.5f),
                    new PointF(22f, 11.5f)
                ]);
            }
            else
            {
                using var barBrush = new SolidBrush(Color.White);
                g.FillRectangle(barBrush, 11f, 10.5f, 3.5f, 10.5f);
                g.FillRectangle(barBrush, 17.5f, 10.5f, 3.5f, 10.5f);
            }
        }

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

    /// <summary>
    /// Returns a 16x16 Bitmap of the native Windows UAC shield stock icon (SIID_SHIELD),
    /// or null if unavailable. Caller owns and must dispose the returned Bitmap.
    /// </summary>
    public static Bitmap? TryCreateUacShieldBitmap()
    {
        try
        {
            var sii = new SHSTOCKICONINFO { cbSize = (uint)Marshal.SizeOf<SHSTOCKICONINFO>() };
            if (SHGetStockIconInfo(SIID_SHIELD, SHGSI_ICON | SHGSI_SMALLICON, ref sii) != 0 || sii.hIcon == 0)
                return null;

            try
            {
                using var ico = Icon.FromHandle(sii.hIcon);
                return ico.ToBitmap();
            }
            finally
            {
                DestroyIcon(sii.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    private const uint SIID_SHIELD = 77;
    private const uint SHGSI_ICON = 0x000000100;
    private const uint SHGSI_SMALLICON = 0x000000001;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHSTOCKICONINFO
    {
        public uint cbSize;
        public nint hIcon;
        public int iSysImageIndex;
        public int iIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szPath;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetStockIconInfo(uint siid, uint uFlags, ref SHSTOCKICONINFO psii);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint handle);
}
