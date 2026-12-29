using System.Drawing;

namespace MiniCapture;

/// <summary>Decides when the quick button may be raised again: only when another window really covers it.</summary>
internal static class QuickButtonKeeper
{
    /// <param name="button">The visible button in device pixels.</param>
    /// <param name="windowsAbove">Visible windows of other apps that are stacked above the button.</param>
    /// <param name="keyboards">On-screen keyboards, above or below: the button must never cover their keys.</param>
    public static bool ShouldRaise(Rectangle button, IEnumerable<Rectangle> windowsAbove, IEnumerable<Rectangle> keyboards) =>
        !keyboards.Any(keyboard => keyboard.IntersectsWith(button)) &&
        windowsAbove.Any(window => window.IntersectsWith(button));
}
