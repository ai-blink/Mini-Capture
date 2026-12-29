using System.Drawing;

namespace MiniCapture;

internal enum WindowPickerClickAction
{
    Cancel,
    PassThrough,
    Select,
    Swallow
}

/// <summary>What a click means while a window is being picked, and where the cancel button goes. All in device pixels.</summary>
internal static class WindowPickerClick
{
    private const int EdgeMargin = 16;

    public static WindowPickerClickAction Decide(
        Point point,
        Rectangle cancelButton,
        IReadOnlyList<Rectangle> keyboards,
        bool hasTarget,
        bool frozen)
    {
        if (cancelButton.Contains(point))
        {
            return WindowPickerClickAction.Cancel;
        }

        // The keyboard must get its own clicks: its Esc key is how many users cancel.
        if (keyboards.Any(keyboard => keyboard.Contains(point)))
        {
            return WindowPickerClickAction.PassThrough;
        }

        if (hasTarget)
        {
            return WindowPickerClickAction.Select;
        }

        return frozen ? WindowPickerClickAction.Swallow : WindowPickerClickAction.PassThrough;
    }

    /// <summary>The first edge spot of <paramref name="workArea"/> that covers nothing in <paramref name="avoid"/> (keyboards, the pointer).</summary>
    public static Point PlaceCancelButton(Rectangle workArea, Size size, IReadOnlyList<Rectangle> avoid)
    {
        var center = workArea.Left + ((workArea.Width - size.Width) / 2);
        var left = workArea.Left + EdgeMargin;
        var right = workArea.Right - size.Width - EdgeMargin;
        var top = workArea.Top + EdgeMargin;
        var bottom = workArea.Bottom - size.Height - EdgeMargin;
        Point[] spots =
        [
            new(center, top), new(right, top), new(left, top),
            new(center, bottom), new(right, bottom), new(left, bottom)
        ];
        foreach (var spot in spots)
        {
            if (!avoid.Any(area => area.IntersectsWith(new Rectangle(spot, size))))
            {
                return spot;
            }
        }

        return spots[0];
    }
}
