using System.Windows;
using System.Windows.Interop;
using DrawingRectangle = System.Drawing.Rectangle;
using DrawingSize = System.Drawing.Size;

namespace MiniCapture;

/// <summary>The cancel button shown while a window is being picked (Esc alone is out of reach without a keyboard).</summary>
public partial class WindowPickerCancelWindow : Window
{
    private DrawingRectangle _workArea;
    private IReadOnlyList<DrawingRectangle> _avoid = [];

    public WindowPickerCancelWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Reposition();
        SizeChanged += (_, _) => Reposition();
    }

    public event EventHandler? CancelRequested;

    /// <summary>The button on screen in device pixels; empty while it is not shown.</summary>
    public DrawingRectangle ScreenBounds =>
        NativeWindowApi.TryGetWindowRectangle(new WindowInteropHelper(this).Handle, out var bounds) ? bounds : DrawingRectangle.Empty;

    public void Place(DrawingRectangle workArea, IReadOnlyList<DrawingRectangle> avoid)
    {
        _workArea = workArea;
        _avoid = avoid;
        Reposition();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeWindowApi.TrySetCaptureExclusion(
            new WindowInteropHelper(this).Handle,
            MiniCaptureSettingsStore.Load().CaptureUiExcludedFromCapture);
    }

    // Moving to a monitor with another scale resizes the window, which raises SizeChanged or DpiChanged and places it again.
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(Reposition);
    }

    private void Reposition()
    {
        var bounds = ScreenBounds;
        if (bounds.IsEmpty || _workArea.IsEmpty)
        {
            return;
        }

        var spot = WindowPickerClick.PlaceCancelButton(_workArea, new DrawingSize(bounds.Width, bounds.Height), _avoid);
        if (spot != bounds.Location)
        {
            _ = NativeWindowApi.TryMoveWindow(new WindowInteropHelper(this).Handle, spot.X, spot.Y);
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => CancelRequested?.Invoke(this, EventArgs.Empty);
}
