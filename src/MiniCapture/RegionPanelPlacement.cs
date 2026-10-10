using System.Windows;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace MiniCapture;

/// <summary>The adjust panel lives in a fixed bottom corner (right by default) and only hops to the other bottom corner when the selection would be covered.</summary>
internal static class RegionPanelPlacement
{
    private const double Gap = 16;
    private const double HandleMargin = 6;

    /// <param name="onLeft">Corner the panel is in now; it stays there while it does not cover the selection.</param>
    public static (Point At, bool OnLeft) Choose(Rect selection, Size panel, Size canvas, bool onLeft)
    {
        var keepOut = new Rect(selection.X - HandleMargin, selection.Y - HandleMargin, selection.Width + (2 * HandleMargin), selection.Height + (2 * HandleMargin));
        var y = Math.Max(0, canvas.Height - panel.Height - Gap);
        var right = new Point(Math.Max(0, canvas.Width - panel.Width - Gap), y);
        var left = new Point(Gap, y);

        double Overlap(Point at)
        {
            var area = Rect.Intersect(new Rect(at, panel), keepOut);
            return area.IsEmpty ? 0 : area.Width * area.Height;
        }

        var current = onLeft ? left : right;
        var other = onLeft ? right : left;
        return Overlap(current) == 0 || Overlap(current) <= Overlap(other) ? (current, onLeft) : (other, !onLeft);
    }
}
