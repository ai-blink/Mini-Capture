using System.Drawing;

namespace MiniCapture;

/// <summary>
/// Moves the windows of excluded apps off-screen for the instant of a region/full-screen copy and puts them back on
/// <see cref="Dispose"/>. A move (not hide/minimize) keeps app state, taskbar buttons and z-order untouched.
/// Any window still displaced at process exit is restored too, so a crash mid-capture cannot strand an app off-screen.
/// </summary>
internal sealed class ExcludedWindowHider : IDisposable
{
    // Far outside any monitor layout, but not the -32000 that Windows uses for minimized windows.
    private const int OffscreenCoordinate = -20000;
    public const int RepaintDelayMilliseconds = 150;

    private static readonly object Gate = new();
    private static readonly List<(IntPtr Hwnd, Point Origin)> Displaced = [];

    private readonly List<(IntPtr Hwnd, Point Origin)> _mine = [];

    static ExcludedWindowHider()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RestoreAll();
    }

    private ExcludedWindowHider()
    {
    }

    public int Count => _mine.Count;

    public static ExcludedWindowHider HideConfiguredWindows()
    {
        var hider = new ExcludedWindowHider();
        foreach (var hwnd in WindowPickerService.GetExcludedWindowHandles(Environment.ProcessId))
        {
            if (!NativeWindowApi.TryGetWindowOrigin(hwnd, out var origin) ||
                !NativeWindowApi.TryMoveWindow(hwnd, OffscreenCoordinate, OffscreenCoordinate))
            {
                continue;
            }

            var entry = (hwnd, origin);
            hider._mine.Add(entry);
            lock (Gate)
            {
                Displaced.Add(entry);
            }
        }

        return hider;
    }

    public void Dispose()
    {
        for (var i = _mine.Count - 1; i >= 0; i--)
        {
            var entry = _mine[i];
            _ = NativeWindowApi.TryMoveWindow(entry.Hwnd, entry.Origin.X, entry.Origin.Y);
            lock (Gate)
            {
                Displaced.Remove(entry);
            }
        }

        _mine.Clear();
    }

    private static void RestoreAll()
    {
        lock (Gate)
        {
            foreach (var (hwnd, origin) in Displaced)
            {
                _ = NativeWindowApi.TryMoveWindow(hwnd, origin.X, origin.Y);
            }

            Displaced.Clear();
        }
    }
}
