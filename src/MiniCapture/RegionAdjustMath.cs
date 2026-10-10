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

    /// <summary>
    /// Moves the edges named by <paramref name="horizontal"/> / <paramref name="vertical"/> (-1 = left/top, 1 = right/bottom, 0 = fixed)
    /// to the pointer position; the opposite edge stays and at least 1 pixel is kept.
    /// </summary>
    public static Rectangle SetEdges(Rectangle rect, int horizontal, int vertical, int pointerX, int pointerY, Rectangle bounds)
    {
        var left = rect.Left;
        var right = rect.Right;
        var top = rect.Top;
        var bottom = rect.Bottom;
        if (horizontal < 0)
        {
            left = Math.Clamp(pointerX, bounds.Left, right - 1);
        }
        else if (horizontal > 0)
        {
            right = Math.Clamp(pointerX, left + 1, bounds.Right);
        }

        if (vertical < 0)
        {
            top = Math.Clamp(pointerY, bounds.Top, bottom - 1);
        }
        else if (vertical > 0)
        {
            bottom = Math.Clamp(pointerY, top + 1, bounds.Bottom);
        }

        return new Rectangle(left, top, right - left, bottom - top);
    }

    /// <summary>Nudges the selected handle: only the edges it owns move by (dx, dy); an edge-middle handle ignores the other axis.</summary>
    public static Rectangle MoveEdges(Rectangle rect, int horizontal, int vertical, int dx, int dy, Rectangle bounds) =>
        SetEdges(
            rect,
            horizontal,
            vertical,
            (horizontal < 0 ? rect.Left : rect.Right) + dx,
            (vertical < 0 ? rect.Top : rect.Bottom) + dy,
            bounds);
}
