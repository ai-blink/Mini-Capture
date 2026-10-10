using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace MiniCapture;

/// <summary>The adjust panel is fixed at the bottom centre of the screen (user decision: it may overlap the selection rather than jump around).</summary>
internal static class RegionPanelPlacement
{
    private const double BottomInset = 48;

    public static Point Choose(Size panel, Size canvas) =>
        new(Math.Max(0, (canvas.Width - panel.Width) / 2), Math.Max(0, canvas.Height - panel.Height - BottomInset));
}
