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

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint handle);
}
