using System.Drawing;

namespace MiniCapture;

/// <summary>Pure rectangle maths for the region-adjust stage (UX rework S3b). Everything is in device pixels relative to the virtual screen origin.</summary>
internal static class RegionAdjustMath
{
    public static Rectangle Clamp(int x, int y, int width, int height, Rectangle bounds)
    {
        var w = Math.Clamp(width, 1, Math.Max(1, bounds.Width));
        var h = Math.Clamp(height, 1, Math.Max(1, bounds.Height));
        var left = Math.Clamp(x, bounds.Left, Math.Max(bounds.Left, bounds.Right - w));
        var top = Math.Clamp(y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - h));
        return new Rectangle(left, top, w, h);
    }

    /// <summary>Moves the whole rectangle; the size is kept and the result stays inside <paramref name="bounds"/>.</summary>
    public static Rectangle Move(Rectangle rect, int dx, int dy, Rectangle bounds) =>
        Clamp(rect.X + dx, rect.Y + dy, rect.Width, rect.Height, bounds);

    /// <summary>Moves the right/bottom edges (the top-left corner stays); the size never drops below 1 or leaves <paramref name="bounds"/>.</summary>
    public static Rectangle Resize(Rectangle rect, int dw, int dh, Rectangle bounds)
    {
        var width = Math.Clamp(rect.Width + dw, 1, Math.Max(1, bounds.Right - rect.X));
        var height = Math.Clamp(rect.Height + dh, 1, Math.Max(1, bounds.Bottom - rect.Y));
        return new Rectangle(rect.X, rect.Y, width, height);
    }
}
