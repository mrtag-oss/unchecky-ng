using System.Runtime.InteropServices;

namespace UncheckyNG.Core;

public enum VisualCheckState
{
    Unknown,
    Unchecked,
    Checked
}

public sealed record VisualCheckAnalysis(
    VisualCheckState State,
    int BoxX,
    int BoxY,
    int BoxSize,
    double StrongInteriorRatio,
    int StrongInteriorPixels
)
{
    public int ClickX => BoxSize > 0 ? BoxX + (BoxSize / 2) : 8;
    public int ClickY => BoxSize > 0 ? BoxY + (BoxSize / 2) : 8;
}

/// <summary>
/// Injection-free visual state inspector for custom owner-drawn checkbox controls
/// (e.g. Delphi TACLCheckBox in AIMP, TAxCheckBox, TRzCheckBox, TsCheckBox, etc.)
/// that do not implement BM_GETCHECK or UI Automation TogglePattern.
/// </summary>
public static class CustomCheckBoxInspector
{
    public static VisualCheckAnalysis CaptureAndAnalyze(nint controlHwnd, nint topLevelHwnd)
    {
        if (!GetClientRect(controlHwnd, out var clientRect))
            return Unknown();

        var width = clientRect.Right - clientRect.Left;
        var height = clientRect.Bottom - clientRect.Top;
        if (width < 12 || width > 4096 || height < 10 || height > 160)
            return Unknown();

        // We only need the left strip containing the checkbox square, plus margin.
        var captureWidth = Math.Min(width, Math.Max(48, height * 2));

        // Attempt 1: PrintWindow directly on the child checkbox control (fast, works for TACLCheckBox).
        var direct = CaptureWindowPixels(controlHwnd, width, height, PW_CLIENTONLY);
        if (direct is not null)
        {
            var result = AnalyzePixels(direct, width, height, captureWidth);
            if (result.State != VisualCheckState.Unknown)
                return result;
        }

        // Attempt 2: PrintWindow on the top-level window and crop the child control rect
        // (handles transparent owner-drawn controls that paint over parent background).
        if (topLevelHwnd != 0 &&
            GetWindowRect(topLevelHwnd, out var topRect) &&
            GetWindowRect(controlHwnd, out var ctrlScreenRect))
        {
            var topW = topRect.Right - topRect.Left;
            var topH = topRect.Bottom - topRect.Top;
            var relX = ctrlScreenRect.Left - topRect.Left;
            var relY = ctrlScreenRect.Top - topRect.Top;

            if (topW > 0 && topH > 0 && topW <= 4096 && topH <= 4096 &&
                relX >= 0 && relY >= 0 && relX + captureWidth <= topW && relY + height <= topH)
            {
                var topPixels = CaptureWindowPixels(topLevelHwnd, topW, topH, PW_RENDERFULLCONTENT);
                if (topPixels is not null)
                {
                    var cropped = CropPixels(topPixels, topW, relX, relY, captureWidth, height);
                    var result = AnalyzePixels(cropped, captureWidth, height, captureWidth);
                    if (result.State != VisualCheckState.Unknown)
                        return result;
                }
            }
        }

        return Unknown();
    }

    /// <summary>
    /// Pure pixel analysis on a 32-bpp BGRA top-down buffer. Exposed internally for unit tests.
    /// </summary>
    public static VisualCheckAnalysis AnalyzePixels(byte[] bgra, int width, int height, int? maxSearchWidth = null)
    {
        if (width < 12 || height < 10 || (long)bgra.Length < (long)width * height * 4)
            return Unknown();

        var searchW = Math.Min(width, maxSearchWidth ?? Math.Max(48, height * 2));
        var maxSide = Math.Min(36, Math.Min(height, searchW - 2));
        if (maxSide < 11)
            return Unknown();

        double bestScore = -1;
        int bestX = 0, bestY = 0, bestS = 0;

        for (var s = 11; s <= maxSide; s++)
        {
            var cornerSkip = s >= 20 ? 2 : 1;
            var maxY = height - s;
            var maxX = Math.Min(18, searchW - s - 2);
            if (maxX < 0)
                continue;

            for (var y0 = 0; y0 <= maxY; y0++)
            {
                for (var x0 = 0; x0 <= maxX; x0++)
                {
                    // Sample midpoints of top/left and bottom/right edges (supports both flat and 3D beveled borders).
                    var mid = s / 2;
                    GetRgb(bgra, width, x0 + mid, y0, out var tr, out var tg, out var tb);
                    GetRgb(bgra, width, x0, y0 + mid, out var lr, out var lg, out var lb);
                    var tlR = (tr + lr) / 2;
                    var tlG = (tg + lg) / 2;
                    var tlB = (tb + lb) / 2;

                    GetRgb(bgra, width, x0 + mid, y0 + s - 1, out var br1, out var bg1, out var bb1);
                    GetRgb(bgra, width, x0 + s - 1, y0 + mid, out var rr, out var rg, out var rb);
                    var brR = (br1 + rr) / 2;
                    var brG = (bg1 + rg) / 2;
                    var brB = (bb1 + rb) / 2;

                    var matchEdge = 0;
                    var totEdge = 0;
                    for (var i = cornerSkip; i < s - cornerSkip; i++)
                    {
                        if (RgbDist(bgra, width, x0 + i, y0, tlR, tlG, tlB) <= 48) matchEdge++;
                        if (RgbDist(bgra, width, x0, y0 + i, tlR, tlG, tlB) <= 48) matchEdge++;
                        if (RgbDist(bgra, width, x0 + i, y0 + s - 1, brR, brG, brB) <= 48) matchEdge++;
                        if (RgbDist(bgra, width, x0 + s - 1, y0 + i, brR, brG, brB) <= 48) matchEdge++;
                        totEdge += 4;
                    }

                    if (totEdge == 0)
                        continue;

                    var edgeRatio = (double)matchEdge / totEdge;
                    if (edgeRatio < 0.85)
                        continue;

                    // Verify clear contrast against the background gap immediately to the right of the square.
                    // Checking both x0+s and x0+s+1 ensures we match the outer border itself rather than the inner fill.
                    var out0 = MeasureOutsideContrast(bgra, width, x0 + s, y0, s, cornerSkip, tlR, tlG, tlB, brR, brG, brB);
                    var out1 = x0 + s + 1 < width
                        ? MeasureOutsideContrast(bgra, width, x0 + s + 1, y0, s, cornerSkip, tlR, tlG, tlB, brR, brG, brB)
                        : out0;
                    var outRatio = Math.Min(out0, out1);

                    if (outRatio < 0.75)
                        continue;

                    // Bonus if top/left and bottom/right share the same flat border color (typical modern/ACL style),
                    // and slight preference for the exact outer border size.
                    var flatBonus = Math.Abs(tlR - brR) + Math.Abs(tlG - brG) + Math.Abs(tlB - brB) <= 30 ? 0.15 : 0.0;
                    var score = (edgeRatio * 2.0) + outRatio + flatBonus + (s * 0.005);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestX = x0;
                        bestY = y0;
                        bestS = s;
                    }
                }
            }
        }

        if (bestScore <= 0 || bestS < 11)
            return Unknown();

        // Analyze the interior of the detected checkbox square, inset safely past borders & rounded corners.
        var margin = Math.Max(2, bestS / 7);
        var xStart = bestX + margin;
        var xEnd = bestX + bestS - 1 - margin;
        var yStart = bestY + margin;
        var yEnd = bestY + bestS - 1 - margin;
        if (xEnd <= xStart || yEnd <= yStart)
            return Unknown();

        var total = (xEnd - xStart + 1) * (yEnd - yStart + 1);
        var rVals = new int[total];
        var gVals = new int[total];
        var bVals = new int[total];
        var idx = 0;
        for (var y = yStart; y <= yEnd; y++)
        {
            for (var x = xStart; x <= xEnd; x++)
            {
                GetRgb(bgra, width, x, y, out rVals[idx], out gVals[idx], out bVals[idx]);
                idx++;
            }
        }

        Array.Sort(rVals);
        Array.Sort(gVals);
        Array.Sort(bVals);
        var medR = rVals[total / 2];
        var medG = gVals[total / 2];
        var medB = bVals[total / 2];

        var strongCount = 0;
        var medCount = 0;
        for (var y = yStart; y <= yEnd; y++)
        {
            for (var x = xStart; x <= xEnd; x++)
            {
                var dist = RgbDist(bgra, width, x, y, medR, medG, medB);
                if (dist >= 110) strongCount++;
                if (dist >= 70) medCount++;
            }
        }

        var strongRatio = (double)strongCount / total;
        var medRatio = (double)medCount / total;

        // Checked: clear high-contrast checkmark/glyph drawn inside the box (works for light, dark, and accent-filled boxes).
        if (strongCount >= 5 && strongRatio >= 0.055 && strongRatio <= 0.58)
            return new VisualCheckAnalysis(VisualCheckState.Checked, bestX, bestY, bestS, strongRatio, strongCount);

        // Unchecked: uniform interior with virtually zero contrasting pixels.
        if (strongRatio < 0.025 && medRatio < 0.045)
            return new VisualCheckAnalysis(VisualCheckState.Unchecked, bestX, bestY, bestS, strongRatio, strongCount);

        return new VisualCheckAnalysis(VisualCheckState.Unknown, bestX, bestY, bestS, strongRatio, strongCount);
    }

    private static double MeasureOutsideContrast(
        byte[] bgra, int width, int ox, int y0, int s, int cornerSkip,
        int tlR, int tlG, int tlB, int brR, int brG, int brB)
    {
        if (ox < 0 || ox >= width)
            return 0;

        var contrasted = 0;
        var total = 0;
        for (var i = cornerSkip; i < s - cornerSkip; i++)
        {
            var d1 = RgbDist(bgra, width, ox, y0 + i, tlR, tlG, tlB);
            var d2 = RgbDist(bgra, width, ox, y0 + i, brR, brG, brB);
            if (Math.Max(d1, d2) >= 75)
                contrasted++;
            total++;
        }

        return total > 0 ? (double)contrasted / total : 0;
    }

    private static void GetRgb(byte[] bgra, int width, int x, int y, out int r, out int g, out int b)
    {
        var i = ((y * width) + x) * 4;
        b = bgra[i];
        g = bgra[i + 1];
        r = bgra[i + 2];
    }

    private static int RgbDist(byte[] bgra, int width, int x, int y, int r, int g, int b)
    {
        var i = ((y * width) + x) * 4;
        return Math.Abs(bgra[i + 2] - r) + Math.Abs(bgra[i + 1] - g) + Math.Abs(bgra[i] - b);
    }

    private static byte[]? CaptureWindowPixels(nint hwnd, int width, int height, uint printFlags)
    {
        if (width <= 0 || height <= 0)
            return null;

        var screenDc = GetDC(0);
        if (screenDc == 0)
            return null;

        nint memDc = 0;
        nint dib = 0;
        nint oldBmp = 0;
        try
        {
            memDc = CreateCompatibleDC(screenDc);
            if (memDc == 0)
                return null;

            var bmi = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height, // top-down DIB
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = BI_RGB
                }
            };

            dib = CreateDIBSection(memDc, ref bmi, DIB_RGB_COLORS, out var bitsPtr, 0, 0);
            if (dib == 0 || bitsPtr == 0)
                return null;

            oldBmp = SelectObject(memDc, dib);

            // Seed with a sentinel magenta color so we can tell if PrintWindow painted nothing.
            var totalBytes = width * height * 4;
            var pixels = new byte[totalBytes];
            for (var i = 0; i < totalBytes; i += 4)
            {
                pixels[i] = 255;     // B
                pixels[i + 1] = 0;   // G
                pixels[i + 2] = 255; // R
                pixels[i + 3] = 255; // A
            }
            Marshal.Copy(pixels, 0, bitsPtr, totalBytes);

            if (!PrintWindow(hwnd, memDc, printFlags))
                return null;

            Marshal.Copy(bitsPtr, pixels, 0, totalBytes);

            // Verify at least part of the buffer was painted (not untouched sentinel magenta).
            var painted = 0;
            var step = Math.Max(1, (width * height) / 200);
            var sampled = 0;
            for (var p = 0; p < width * height; p += step)
            {
                var off = p * 4;
                if (pixels[off] != 255 || pixels[off + 1] != 0 || pixels[off + 2] != 255)
                    painted++;
                sampled++;
            }

            return painted > sampled / 4 ? pixels : null;
        }
        finally
        {
            if (oldBmp != 0 && memDc != 0) SelectObject(memDc, oldBmp);
            if (dib != 0) DeleteObject(dib);
            if (memDc != 0) DeleteDC(memDc);
            ReleaseDC(0, screenDc);
        }
    }

    private static byte[] CropPixels(byte[] src, int srcWidth, int cropX, int cropY, int cropW, int cropH)
    {
        var dst = new byte[cropW * cropH * 4];
        var rowBytes = cropW * 4;
        for (var y = 0; y < cropH; y++)
        {
            var srcOff = (((cropY + y) * srcWidth) + cropX) * 4;
            Buffer.BlockCopy(src, srcOff, dst, y * rowBytes, rowBytes);
        }
        return dst;
    }

    private static VisualCheckAnalysis Unknown() =>
        new(VisualCheckState.Unknown, 0, 0, 0, 0, 0);

    private const uint PW_CLIENTONLY = 0x00000001;
    private const uint PW_RENDERFULLCONTENT = 0x00000002;
    private const uint BI_RGB = 0;
    private const uint DIB_RGB_COLORS = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public uint bmiColors;
    }

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint hdcBlt, uint nFlags);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hWnd, nint hDC);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint hdc, nint h);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint ho);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint hdc, ref BITMAPINFO pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);
}
