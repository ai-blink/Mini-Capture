using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniCapture;

/// <summary>Real scroll source: copies a screen area and scrolls the window under the pointer with the mouse wheel.</summary>
internal sealed class ScreenScrollSource : IScrollSource, IDisposable
{
    private const uint MouseEventWheel = 0x0800;
    private const int WheelDelta = 120;
    private const int VkEscape = 0x1B;
    private const int SmCxVScroll = 2;
    private const uint GaRoot = 2;
    private const uint WmMouseWheel = 0x020A;
    private const uint CwpSkipInvisible = 0x0001;
    private const uint CwpSkipDisabled = 0x0002;
    private const uint CwpSkipTransparent = 0x0004;

    private readonly Rectangle _area;
    private readonly IntPtr _window;
    private readonly NativePoint _originalCursor;
    private readonly bool _hasCursor;
    private RenderMode _renderMode = RenderMode.Undecided;
    private static readonly TimeSpan RenderTimeout = TimeSpan.FromMilliseconds(1500);
    private Task<Bitmap?>? _pendingRender;
    private ScrollMode _scrollMode = ScrollMode.Message;
    private bool _cursorMoved;

    private enum ScrollMode
    {
        Message,
        Cursor
    }

    private enum RenderMode
    {
        Undecided,
        WindowRender,
        ScreenCopy
    }

    public ScreenScrollSource(Rectangle area, IntPtr window)
    {
        _area = area;
        _window = window;
        _hasCursor = GetCursorPos(out _originalCursor);
    }

    public int SettleDelayMilliseconds => 220;

    /// <summary>The window's own scrollbar width at its DPI (+ margin): that strip changes on every step and must not be compared.</summary>
    public int IgnoreRightPixels
    {
        get
        {
            try
            {
                var dpi = GetDpiForWindow(_window);
                return dpi == 0 ? ScrollMatch.IgnoreRightPixels : GetSystemMetricsForDpi(SmCxVScroll, dpi) + 10;
            }
            catch (EntryPointNotFoundException)
            {
                return ScrollMatch.IgnoreRightPixels;
            }
        }
    }

    /// <summary>The window frame at the left edge (a few device pixels, shaded per row on some themes) must not be compared.</summary>
    public int IgnoreLeftPixels
    {
        get
        {
            try
            {
                var dpi = GetDpiForWindow(_window);
                return Math.Max(8, (int)Math.Round(8 * (dpi == 0 ? 96 : dpi) / 96.0));
            }
            catch (EntryPointNotFoundException)
            {
                return 8;
            }
        }
    }

    /// <summary>True while Esc is held; polled so the abort works wherever the keyboard focus is.</summary>
    public static bool IsEscapeDown() => (GetAsyncKeyState(VkEscape) & 0x8000) != 0;

    /// <summary>Brings the target to the front. The pointer is not touched: wheel messages are posted straight to the target.</summary>
    public async Task PrepareAsync()
    {
        SetForegroundWindow(_window);
        await Task.Delay(250);
    }

    /// <summary>
    /// First way: post WM_MOUSEWHEEL to the control under the middle of the area, so the pointer can be anywhere. If the
    /// target ignores that, <see cref="UseFallbackScroll"/> switches to the real wheel, which needs the pointer over the target.
    /// </summary>
    public async Task<bool> ScrollDownAsync(int notches)
    {
        if (_scrollMode == ScrollMode.Message)
        {
            var center = new NativePoint { X = _area.Left + (_area.Width / 2), Y = _area.Top + (_area.Height / 2) };
            var receiver = FindReceiver(center);
            var wParam = new IntPtr(unchecked((int)((uint)(ushort)(short)-WheelDelta << 16)));
            var lParam = new IntPtr((center.Y << 16) | (center.X & 0xFFFF));
            for (var i = 0; i < notches; i++)
            {
                PostMessage(receiver, WmMouseWheel, wParam, lParam);
                await Task.Delay(12);
            }

            return true;
        }

        // Real wheel: only while the pointer is over the target. When the user moves it away (e.g. to the control card to
        // press a button) nothing is sent and the pointer is left alone, so their click never lands on the page.
        if (!PointerOverTarget())
        {
            await Task.Delay(120);
            return false;
        }

        for (var i = 0; i < notches; i++)
        {
            mouse_event(MouseEventWheel, 0, 0, unchecked((uint)-WheelDelta), UIntPtr.Zero);
            await Task.Delay(12);
        }

        return true;
    }

    public bool UseFallbackScroll()
    {
        if (_scrollMode == ScrollMode.Cursor)
        {
            return false;
        }

        _scrollMode = ScrollMode.Cursor;
        _cursorMoved = SetCursorPos(_area.Left + (_area.Width / 2), _area.Top + (_area.Height / 2));
        return true;
    }

    /// <summary>The deepest visible child of the target at the point (a browser's render widget, an editor's text control).</summary>
    private IntPtr FindReceiver(NativePoint screenPoint)
    {
        var current = _window;
        for (var depth = 0; depth < 8; depth++)
        {
            var client = screenPoint;
            if (!ScreenToClient(current, ref client))
            {
                break;
            }

            var child = ChildWindowFromPointEx(current, client, CwpSkipInvisible | CwpSkipDisabled | CwpSkipTransparent);
            if (child == IntPtr.Zero || child == current)
            {
                break;
            }

            current = child;
        }

        return current;
    }

    /// <summary>
    /// Prefers rendering only the target window (PrintWindow): windows stacked over it, dimming overlays and our own
    /// popups cannot leak into the frame and break the row matching. The mode is fixed on the first frame so frames never
    /// mix two sources: apps that cannot render themselves on that first frame fall back to a screen copy for good, and once
    /// window rendering is chosen a failed or late render yields null (the runner looks again) instead of a screen copy.
    /// </summary>
    public async Task<Bitmap?> CaptureFrameAsync()
    {
        if (_renderMode != RenderMode.ScreenCopy)
        {
            var rendered = await RenderWindowAsync();
            if (rendered is not null && rendered.Width == _area.Width && rendered.Height == _area.Height)
            {
                _renderMode = RenderMode.WindowRender;
                return rendered;
            }

            rendered?.Dispose();
            if (_renderMode == RenderMode.WindowRender)
            {
                return null;
            }

            _renderMode = RenderMode.ScreenCopy;
        }

        var bitmap = new Bitmap(_area.Width, _area.Height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(_area.Left, _area.Top, 0, 0, _area.Size, CopyPixelOperation.SourceCopy);
        return bitmap;
    }

    /// <summary>
    /// PrintWindow waits for the target to paint, so it runs off the UI thread with a timeout (a hung target must not freeze the
    /// cancel/save buttons). While an earlier render is still stuck no second one is started, so threads do not pile up.
    /// </summary>
    private async Task<Bitmap?> RenderWindowAsync()
    {
        if (_pendingRender is { IsCompleted: false })
        {
            return null;
        }

        var render = Task.Run(() => NativeWindowApi.TryRenderWindow(_window, _area));
        _pendingRender = render;
        if (await Task.WhenAny(render, Task.Delay(RenderTimeout)) == render)
        {
            return await render;
        }

        _ = render.ContinueWith(late => late.Result?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        return null;
    }

    public void Dispose()
    {
        if (_hasCursor && _cursorMoved)
        {
            SetCursorPos(_originalCursor.X, _originalCursor.Y);
        }
    }

    private bool PointerOverTarget()
    {
        if (!GetCursorPos(out var point))
        {
            return true;
        }

        var under = WindowFromPoint(point);
        return under != IntPtr.Zero && GetAncestor(under, GaRoot) == GetAncestor(_window, GaRoot);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(IntPtr hwnd, ref NativePoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr ChildWindowFromPointEx(IntPtr parent, NativePoint point, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}
