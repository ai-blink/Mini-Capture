using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace MiniCapture;

/// <summary>Small always-on-top control card shown while a scrolling capture runs; it is excluded from screen capture.</summary>
public partial class ScrollCaptureWindow : Window
{
    private readonly ScrollCaptureControl _control;
    private readonly int _maxHeight;
    private readonly System.Drawing.Rectangle _target;

    internal ScrollCaptureWindow(ScrollCaptureControl control, int maxHeight, System.Drawing.Rectangle target)
    {
        InitializeComponent();
        _control = control;
        _maxHeight = maxHeight;
        _target = target;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        NativeWindowApi.TrySetCaptureExclusion(handle, exclude: true); // always: the card must never end up in the stitched image
        PlaceBesideTarget(handle);
    }

    // Right of the target, else left of it, else the top-right corner of the screen (the card is not captured anyway).
    private void PlaceBesideTarget(IntPtr handle)
    {
        if (!GetWindowRect(handle, out var rect))
        {
            return;
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        var area = System.Windows.Forms.Screen.FromRectangle(_target).WorkingArea;
        int x;
        int y = Math.Clamp(_target.Top, area.Top, Math.Max(area.Top, area.Bottom - height));
        if (_target.Right + width <= area.Right)
        {
            x = _target.Right;
        }
        else if (_target.Left - width >= area.Left)
        {
            x = _target.Left - width;
        }
        else
        {
            x = area.Right - width;
            y = area.Top;
        }

        SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); // NOSIZE | NOZORDER | NOACTIVATE
    }

    internal void Update(ScrollProgress progress)
    {
        PiecesText.Text = progress.Pieces.ToString();
        HeightText.Text = $"{progress.Height:N0} px";
        HeightBar.Value = Math.Clamp((double)progress.Height / _maxHeight, 0, 1);
        using var stream = new MemoryStream();
        progress.Frame.Save(stream, System.Drawing.Imaging.ImageFormat.Bmp);
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 520;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        Preview.Source = image;
    }

    private void OnAbortClick(object sender, RoutedEventArgs e) => _control.Abort = true;

    private void OnSaveNowClick(object sender, RoutedEventArgs e) => _control.Finish = true;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
