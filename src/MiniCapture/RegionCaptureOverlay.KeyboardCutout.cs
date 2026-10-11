using MiniCapture.Resources;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DrawingRectangle = System.Drawing.Rectangle;
using System.Windows.Controls;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace MiniCapture;

public partial class RegionCaptureOverlay
{
    // ---- on-screen keyboard cut-out ------------------------------------------------------------
    // The overlay is a full-screen topmost window (an opaque snapshot in frozen/timer mode), so it covers osk.exe and the
    // keyboard cannot be clicked. Clip the keyboard's rectangle out of the overlay so the real, live keyboard shows
    // through and receives the clicks (osk.exe never takes focus, so the overlay keeps it).
    private System.Windows.Threading.DispatcherTimer? _keyboardTimer;
    private string _keyboardCutoutSignature = string.Empty;

    private void StartKeyboardCutout()
    {
        UpdateKeyboardCutout();
        _keyboardTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _keyboardTimer.Tick += (_, _) => UpdateKeyboardCutout();
        _keyboardTimer.Start();
        Closed += (_, _) => _keyboardTimer?.Stop();
    }

    // A window counts as an on-screen keyboard when it is a visible, topmost, non-activating window of another process
    // and looks like a keyboard: the Windows one (class OSKMainClass), or any whose process/title/class mentions
    // osk / keyboard / 키보드 / tabtip (e.g. the third-party FlowType.OSK "FlowKey OSK").
    private List<(int Left, int Top, int Right, int Bottom)> FindKeyboardRectangles(NativeRect window)
    {
        const int ExTopmost = 0x00000008;
        const int ExNoActivate = 0x08000000;
        var found = new List<(int, int, int, int)>();
        var ownProcess = (uint)Environment.ProcessId;
        var overlay = new WindowInteropHelper(this).Handle;
        _ = EnumWindows((handle, parameter) =>
        {
            if (handle == overlay || !IsWindowVisible(handle))
            {
                return true;
            }

            var style = GetWindowLong(handle, -20);
            if ((style & ExTopmost) == 0 || (style & ExNoActivate) == 0)
            {
                return true;
            }

            _ = GetWindowThreadProcessId(handle, out var processId);
            if (processId == ownProcess || !GetWindowRect(handle, out var rect) || rect.Right - rect.Left < 120 || rect.Bottom - rect.Top < 60)
            {
                return true;
            }

            var className = new System.Text.StringBuilder(128);
            var title = new System.Text.StringBuilder(128);
            _ = GetClassName(handle, className, 128);
            _ = GetWindowText(handle, title, 128);
            var processName = string.Empty;
            try
            {
                processName = System.Diagnostics.Process.GetProcessById((int)processId).ProcessName;
            }
            catch (Exception)
            {
                // The process may have exited meanwhile; fall back to class/title only.
            }

            var text = $"{processName}|{title}|{className}";
            if (className.ToString() == "OSKMainClass" ||
                text.Contains("osk", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("keyboard", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("키보드", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("tabtip", StringComparison.OrdinalIgnoreCase))
            {
                found.Add((rect.Left - window.Left, rect.Top - window.Top, rect.Right - window.Left, rect.Bottom - window.Top));
            }

            return true;
        }, IntPtr.Zero);
        return found;
    }

    private void UpdateKeyboardCutout()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var window))
            {
                return;
            }

            var keyboards = FindKeyboardRectangles(window);
            var signature = string.Join(";", keyboards);
            if (signature == _keyboardCutoutSignature)
            {
                return;
            }

            _keyboardCutoutSignature = signature;
            if (keyboards.Count == 0)
            {
                OverlayCanvas.Clip = null;
                return;
            }

            // Clipped-out pixels are fully transparent; Windows lets mouse input fall through such pixels of a layered
            // window, so the live keyboard underneath is both visible and clickable.
            var holes = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var (left, top, right, bottom) in keyboards)
            {
                holes.Children.Add(new RectangleGeometry(new WpfRect(
                    _fromDevice.Transform(new WpfPoint(left, top)),
                    _fromDevice.Transform(new WpfPoint(right, bottom)))));
            }

            var clip = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new RectangleGeometry(new WpfRect(new WpfPoint(0, 0), _fromDevice.Transform(new WpfPoint(window.Right - window.Left, window.Bottom - window.Top)))),
                holes);
            clip.Freeze();
            OverlayCanvas.Clip = clip;
        }
        catch (Exception)
        {
            // Best effort: without the cut-out the overlay simply behaves as before.
        }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder text, int maxCount);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int maxCount);
}
