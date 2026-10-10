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

    private readonly Rectangle _area;
    private readonly IntPtr _window;
    private readonly NativePoint _originalCursor;
    private readonly bool _hasCursor;

    public ScreenScrollSource(Rectangle area, IntPtr window)
    {
        _area = area;
        _window = window;
        _hasCursor = GetCursorPos(out _originalCursor);
    }

    public int SettleDelayMilliseconds => 220;

    /// <summary>True while Esc is held; polled so the abort works wherever the keyboard focus is.</summary>
    public static bool IsEscapeDown() => (GetAsyncKeyState(VkEscape) & 0x8000) != 0;

    /// <summary>Brings the target to the front and puts the pointer over its middle, so wheel events reach it.</summary>
    public async Task PrepareAsync()
    {
        SetForegroundWindow(_window);
        await Task.Delay(250);
        SetCursorPos(_area.Left + (_area.Width / 2), _area.Top + (_area.Height / 2));
        await Task.Delay(60);
    }

    public async Task ScrollDownAsync(int notches)
    {
        SetCursorPos(_area.Left + (_area.Width / 2), _area.Top + (_area.Height / 2));
        for (var i = 0; i < notches; i++)
        {
            mouse_event(MouseEventWheel, 0, 0, unchecked((uint)-WheelDelta), UIntPtr.Zero);
            await Task.Delay(12);
        }
    }

    public Bitmap CaptureFrame()
    {
        var bitmap = new Bitmap(_area.Width, _area.Height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(_area.Left, _area.Top, 0, 0, _area.Size, CopyPixelOperation.SourceCopy);
        return bitmap;
    }

    public void Dispose()
    {
        if (_hasCursor)
        {
            SetCursorPos(_originalCursor.X, _originalCursor.Y);
        }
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
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}
