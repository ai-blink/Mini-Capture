using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace MiniCapture;

internal static class NativeWindowApi
{
    private const int DwmwaExtendedFrameBounds = 9;
    private const int DwmwaCloaked = 14;
    private const uint WdaNone = 0x00000000;
    private const uint WdaExcludeFromCapture = 0x00000011;
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const int MaximumProcessImagePathLength = 32768;
    private const uint PwRenderFullContent = 0x00000002;
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExLayered = 0x00080000;
    private const int WsExTopmost = 0x00000008;
    private const int WsExNoActivate = 0x08000000;

    public static IReadOnlyList<IntPtr> EnumerateTopLevelWindows()
    {
        var windows = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            windows.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    public static bool IsVisible(IntPtr hwnd)
    {
        return hwnd != IntPtr.Zero && IsWindowVisible(hwnd);
    }

    public static int GetProcessId(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var processId);
        return unchecked((int)processId);
    }

    public static bool TryGetProcessExecutablePath(int processId, out string executablePath)
    {
        executablePath = string.Empty;
        if (processId <= 0)
        {
            return false;
        }

        var processHandle = OpenProcess(
            ProcessQueryLimitedInformation,
            inheritHandle: false,
            unchecked((uint)processId));
        if (processHandle == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var pathBuffer = new StringBuilder(MaximumProcessImagePathLength);
            var pathLength = (uint)pathBuffer.Capacity;
            if (!QueryFullProcessImageName(processHandle, flags: 0, pathBuffer, ref pathLength) || pathLength == 0)
            {
                return false;
            }

            executablePath = pathBuffer.ToString(0, unchecked((int)pathLength));
            return true;
        }
        finally
        {
            _ = CloseHandle(processHandle);
        }
    }

    public static WindowProcessInfo GetProcessInfo(IntPtr hwnd)
    {
        var processId = GetProcessId(hwnd);
        if (processId <= 0)
        {
            return default;
        }

        try
        {
            using var process = Process.GetProcessById(processId);
            var processName = process.ProcessName;
            return new WindowProcessInfo(
                processName,
                TryGetProcessExecutablePath(processId, out var executablePath) ? executablePath : string.Empty);
        }
        catch (ArgumentException)
        {
            return default;
        }
        catch (InvalidOperationException)
        {
            return default;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return default;
        }
    }

    public static bool IsMinimized(IntPtr hwnd)
    {
        return hwnd != IntPtr.Zero && IsIconic(hwnd);
    }

    public static bool IsCloaked(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        return DwmGetWindowAttributeInt(hwnd, DwmwaCloaked, out var cloaked, Marshal.SizeOf<int>()) == 0 &&
            cloaked != 0;
    }

    /// <summary>
    /// True for layered + transparent windows (WS_EX_LAYERED | WS_EX_TRANSPARENT). Mouse hit-testing passes
    /// straight through them, so they are overlays (eye-tracking, cursor or switcher layers), not windows a
    /// user means to pick; a full-screen one would otherwise win every point as the topmost window.
    /// </summary>
    public static bool IsClickThrough(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var exStyle = GetWindowLong(hwnd, GwlExStyle);
        return (exStyle & WsExLayered) != 0 && (exStyle & WsExTransparent) != 0;
    }

    public static string GetTitle(IntPtr hwnd)
    {
        var length = GetWindowTextLength(hwnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(length + 1);
        _ = GetWindowText(hwnd, builder, builder.Capacity);
        return builder.ToString();
    }

    public static string GetClassName(IntPtr hwnd)
    {
        var builder = new StringBuilder(256);
        _ = GetClassName(hwnd, builder, builder.Capacity);
        return builder.ToString();
    }

    public static bool TryGetVisibleBounds(IntPtr hwnd, out Rectangle bounds)
    {
        bounds = Rectangle.Empty;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        if (DwmGetWindowAttributeRect(hwnd, DwmwaExtendedFrameBounds, out var dwmRect, Marshal.SizeOf<NativeRect>()) == 0 &&
            TryToRectangle(dwmRect, out bounds))
        {
            return true;
        }

        return GetWindowRect(hwnd, out var windowRect) && TryToRectangle(windowRect, out bounds);
    }

    /// <summary>The full window rectangle in device pixels (unlike <see cref="TryGetVisibleBounds"/> without DWM frame trimming).</summary>
    public static bool TryGetWindowRectangle(IntPtr hwnd, out Rectangle bounds)
    {
        bounds = Rectangle.Empty;
        return hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var rect) && TryToRectangle(rect, out bounds);
    }

    /// <summary>True for always-on-top windows that never take the focus (WS_EX_TOPMOST | WS_EX_NOACTIVATE), such as keyboards.</summary>
    public static bool IsTopmostWithoutActivation(IntPtr hwnd)
    {
        var exStyle = GetWindowLong(hwnd, GwlExStyle);
        return (exStyle & WsExTopmost) != 0 && (exStyle & WsExNoActivate) != 0;
    }

    public static bool TryGetWindowOrigin(IntPtr hwnd, out Point origin)
    {
        origin = Point.Empty;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect))
        {
            return false;
        }

        origin = new Point(rect.Left, rect.Top);
        return true;
    }

    /// <summary>Moves a window without resizing, re-stacking or activating it (SWP_NOSIZE | NOZORDER | NOACTIVATE).</summary>
    public static bool TryMoveWindow(IntPtr hwnd, int x, int y)
    {
        return hwnd != IntPtr.Zero && IsWindow(hwnd) && SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
    }

    /// <summary>Re-raises a window to the top of the topmost band without moving, resizing or activating it
    /// (HWND_TOPMOST with SWP_NOMOVE | NOSIZE | NOACTIVATE).</summary>
    public static bool TryRaiseTopmost(IntPtr hwnd)
    {
        return hwnd != IntPtr.Zero && IsWindow(hwnd) && SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

    /// <summary>
    /// Bounds of the windows of other apps stacked above <paramref name="hwnd"/> that the user can see. Hidden, cloaked,
    /// minimized and click-through windows (gaze pointers, dimmers) cover nothing and are left out.
    /// </summary>
    public static IReadOnlyList<Rectangle> GetVisibleWindowsAbove(IntPtr hwnd)
    {
        var above = new List<Rectangle>();
        foreach (var other in EnumerateTopLevelWindows()) // front to back
        {
            if (other == hwnd)
            {
                return above;
            }

            if (IsVisible(other) && !IsMinimized(other) && !IsCloaked(other) && !IsClickThrough(other) &&
                GetProcessId(other) != Environment.ProcessId && TryGetVisibleBounds(other, out var bounds))
            {
                above.Add(bounds);
            }
        }

        return []; // the window itself was not found
    }

    /// <summary>
    /// Renders only the target window (windows stacked on top of it are not included) and crops it to
    /// <paramref name="visibleBounds"/>. Returns null when the window cannot render itself this way
    /// (PrintWindow fails or yields a single flat color, e.g. some GPU-accelerated apps), so the caller
    /// can fall back to copying the screen.
    /// </summary>
    public static Bitmap? TryRenderWindow(IntPtr hwnd, Rectangle visibleBounds)
    {
        if (hwnd == IntPtr.Zero ||
            !GetWindowRect(hwnd, out var windowRect) ||
            !TryToRectangle(windowRect, out var windowBounds))
        {
            return null;
        }

        var crop = Rectangle.Intersect(visibleBounds, windowBounds);
        if (crop.Width <= 0 || crop.Height <= 0)
        {
            return null;
        }

        using var full = new Bitmap(windowBounds.Width, windowBounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(full))
        {
            var hdc = graphics.GetHdc();
            try
            {
                if (!PrintWindow(hwnd, hdc, PwRenderFullContent))
                {
                    return null;
                }
            }
            finally
            {
                graphics.ReleaseHdc(hdc);
            }
        }

        var result = full.Clone(
            new Rectangle(crop.Left - windowBounds.Left, crop.Top - windowBounds.Top, crop.Width, crop.Height),
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        if (IsSingleColor(result))
        {
            result.Dispose();
            return null;
        }

        return result;
    }

    internal static bool IsSingleColor(Bitmap bitmap)
    {
        // Full scan (stops at the first differing pixel): sampling missed windows whose only content is small.
        var area = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(area, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var row = new int[bitmap.Width];
            Marshal.Copy(data.Scan0, row, 0, row.Length);
            var first = row[0];
            for (var y = 0; y < bitmap.Height; y++)
            {
                if (y > 0)
                {
                    Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
                }

                foreach (var pixel in row)
                {
                    if (pixel != first)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    public static bool TryExcludeFromCapture(IntPtr hwnd)
    {
        return TrySetCaptureExclusion(hwnd, exclude: true);
    }

    public static bool TrySetCaptureExclusion(IntPtr hwnd, bool exclude)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            return SetWindowDisplayAffinity(hwnd, exclude ? WdaExcludeFromCapture : WdaNone);
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
    }

    private static bool TryToRectangle(NativeRect rect, out Rectangle bounds)
    {
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
        {
            bounds = Rectangle.Empty;
            return false;
        }

        bounds = new Rectangle(rect.Left, rect.Top, width, height);
        return true;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder className, int maxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(
        IntPtr processHandle,
        uint flags,
        StringBuilder executablePath,
        ref uint executablePathLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int DwmGetWindowAttributeRect(IntPtr hwnd, int attribute, out NativeRect rect, int attributeSize);

    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int DwmGetWindowAttributeInt(IntPtr hwnd, int attribute, out int value, int attributeSize);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativeRect
    {
        public readonly int Left;
        public readonly int Top;
        public readonly int Right;
        public readonly int Bottom;
    }
}

internal readonly record struct WindowProcessInfo(string Name, string ExecutablePath);
