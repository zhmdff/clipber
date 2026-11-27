using System.Runtime.InteropServices;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace Clipber.Services;

/// <summary>Popup positioning in physical pixels, so per-monitor DPI cannot skew it.</summary>
public static class PopupPlacement
{
    public static Point Place(Point cursorPx, Rectangle workAreaPx, double scale, double widthDip, double heightDip)
    {
        int Px(double dip) => (int)Math.Round(dip * scale);

        var x = Math.Min(cursorPx.X, workAreaPx.Right - Px(widthDip) - Px(16));
        var y = Math.Min(cursorPx.Y, workAreaPx.Bottom - Px(heightDip) - Px(16));
        return new Point(Math.Max(x, workAreaPx.Left + Px(8)), Math.Max(y, workAreaPx.Top + Px(8)));
    }

    /// <summary>DPI scale of the monitor containing the point.</summary>
    public static double ScaleAt(Point px)
    {
        var monitor = MonitorFromPoint(new NativePoint { X = px.X, Y = px.Y }, 2 /* nearest */);
        return GetDpiForMonitor(monitor, 0 /* effective */, out var dpi, out _) == 0 ? dpi / 96.0 : 1.0;
    }

    public static void Move(IntPtr window, Point px)
        => SetWindowPos(window, IntPtr.Zero, px.X, px.Y, 0, 0, 0x0001 | 0x0004 | 0x0010); // no size, z-order, activate

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
