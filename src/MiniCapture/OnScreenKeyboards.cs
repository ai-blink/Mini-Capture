using System.Drawing;
using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace MiniCapture;

/// <summary>Finds on-screen keyboards, so capture overlays leave them usable and the quick button stays out of their way.</summary>
internal static class OnScreenKeyboards
{
    private const int MinWidth = 120;
    private const int MinHeight = 60;

    // A window counts as an on-screen keyboard when it is a visible, topmost, non-activating window of another process
    // and looks like a keyboard: the Windows one (class OSKMainClass), or any whose process/title/class mentions
    // osk / keyboard / 키보드 / tabtip (e.g. the third-party FlowType.OSK "FlowKey OSK").
    public static IReadOnlyList<Rectangle> FindRectangles()
    {
        var found = new List<Rectangle>();
        foreach (var hwnd in NativeWindowApi.EnumerateTopLevelWindows())
        {
            if (!NativeWindowApi.IsVisible(hwnd) ||
                !NativeWindowApi.IsTopmostWithoutActivation(hwnd) ||
                NativeWindowApi.IsCloaked(hwnd) ||
                NativeWindowApi.GetProcessId(hwnd) == Environment.ProcessId ||
                !NativeWindowApi.TryGetWindowRectangle(hwnd, out var bounds) ||
                bounds.Width < MinWidth ||
                bounds.Height < MinHeight)
            {
                continue;
            }

            if (LooksLikeKeyboard(NativeWindowApi.GetProcessInfo(hwnd).Name, NativeWindowApi.GetTitle(hwnd), NativeWindowApi.GetClassName(hwnd)))
            {
                found.Add(bounds);
            }
        }

        return found;
    }

    internal static bool LooksLikeKeyboard(string? processName, string title, string className)
    {
        var text = $"{processName}|{title}|{className}";
        return text.Contains("osk", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("keyboard", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("키보드", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("tabtip", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The clip that leaves holes for the keyboards in a full-screen overlay. Clipped-out pixels are fully transparent;
    /// Windows lets mouse input fall through such pixels of a layered window, so the live keyboard underneath is both
    /// visible and clickable. Null = no keyboard, no clip.
    /// </summary>
    public static Geometry? CreateOverlayClip(Rectangle overlay, IReadOnlyList<Rectangle> keyboards, Matrix fromDevice)
    {
        if (keyboards.Count == 0)
        {
            return null;
        }

        var holes = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var keyboard in keyboards)
        {
            holes.Children.Add(new RectangleGeometry(new Rect(
                fromDevice.Transform(new Point(keyboard.Left - overlay.Left, keyboard.Top - overlay.Top)),
                fromDevice.Transform(new Point(keyboard.Right - overlay.Left, keyboard.Bottom - overlay.Top)))));
        }

        var clip = new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(new Point(0, 0), fromDevice.Transform(new Point(overlay.Width, overlay.Height)))),
            holes);
        clip.Freeze();
        return clip;
    }
}
