using System.IO;
using MiniCapture.Resources;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfPoint = System.Windows.Point;
using WpfToolTip = System.Windows.Controls.ToolTip;

namespace MiniCapture;

public partial class MainWindow
{
    private void ToggleModePopup()
    {
        UpdatePopupPlacement();
        UpdateFanOrientation();
        ModePopup.IsOpen = !ModePopup.IsOpen;
        if (ModePopup.IsOpen)
        {
            Dispatcher.BeginInvoke(new Action(() => ModeDragButton.Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    // Fan canvas height 208 and popup offset 102 are defined in MainWindow.xaml; the fan occupies [btnTop-106, btnTop+102].
    private const double FanCanvasHeight = 208;
    private const double FanCanvasWidth = 160;
    private const double FanButtonSize = 44;
    private const double FanTopClearance = 106;
    private const double FanPopupOffset = 102;
    private const double FanHorizontalOffset = -48;
    private const double BarButtonSize = 48;
    private const double BarGap = 8;
    private const double BarPadding = 4;
    private const double QuickButtonHalfWidth = 29;

    private Dictionary<System.Windows.Controls.Button, (double Left, double Top)>? _fanDefaults;

    /// <summary>
    /// Applies the chosen quick layout (UX rework S1b): which icons exist (separate viewer button, scroll buttons) and,
    /// for the bar, their positions. Fan positions are restored from the XAML values.
    /// </summary>
    private void ApplyQuickLayout()
    {
        var layout = _settings.QuickLayout;
        QuickViewerButton.Visibility = layout == QuickLayout.FanSeparateViewer ? Visibility.Visible : Visibility.Collapsed;
        ModeViewerButton.Visibility = layout == QuickLayout.FanSeparateViewer ? Visibility.Collapsed : Visibility.Visible;
        var barOnly = layout == QuickLayout.Bar ? Visibility.Visible : Visibility.Collapsed;
        ModeScrollButton.Visibility = barOnly;
        ModeBrowserButton.Visibility = barOnly;
        if (ModePopup.IsOpen)
        {
            ModePopup.IsOpen = false;
        }
    }

    /// <summary>
    /// Fan: when it would be cut off at the top of the work area, place it below the button and mirror the slots vertically
    /// about the button centre instead of letting WPF flip the popup (which shifts it ~34px). Bar: one row above (or below) the button.
    /// </summary>
    private void UpdateFanOrientation()
    {
        var buttonTop = Top + ((Height - CaptureButton.Height) / 2);
        _fanDefaults ??= new[] { ModeTimerButton, ModeDragButton, ModeWindowButton, ModeFullScreenButton, ModeViewerButton, ModeRegionSetButton }
            .ToDictionary(b => b, b => (Canvas.GetLeft(b), Canvas.GetTop(b)));

        if (_settings.QuickLayout == QuickLayout.Bar)
        {
            var buttons = FanButtons;
            var width = (buttons.Length * BarButtonSize) + ((buttons.Length - 1) * BarGap) + (2 * BarPadding);
            var height = BarButtonSize + (2 * BarPadding);
            FanCanvas.Width = width;
            FanCanvas.Height = height;
            for (var i = 0; i < buttons.Length; i++)
            {
                buttons[i].Width = BarButtonSize;
                buttons[i].Height = BarButtonSize;
                Canvas.SetLeft(buttons[i], BarPadding + (i * (BarButtonSize + BarGap)));
                Canvas.SetTop(buttons[i], BarPadding);
            }

            var flipBar = buttonTop - (height + 12) < SystemParameters.WorkArea.Top;
            ModePopup.HorizontalOffset = QuickButtonHalfWidth - (width / 2);
            ModePopup.Placement = flipBar ? PlacementMode.Bottom : PlacementMode.Top;
            ModePopup.VerticalOffset = flipBar ? 12 : -12;
            return;
        }

        FanCanvas.Width = FanCanvasWidth;
        FanCanvas.Height = FanCanvasHeight;
        ModePopup.HorizontalOffset = FanHorizontalOffset;
        var flip = buttonTop - FanTopClearance < SystemParameters.WorkArea.Top;
        foreach (var (button, position) in _fanDefaults)
        {
            button.ClearValue(WidthProperty);
            button.ClearValue(HeightProperty);
            Canvas.SetLeft(button, position.Left);
            Canvas.SetTop(button, flip ? FanCanvasHeight - FanButtonSize - position.Top : position.Top);
        }

        ModePopup.Placement = flip ? PlacementMode.Bottom : PlacementMode.Top;
        ModePopup.VerticalOffset = flip ? -FanPopupOffset : FanPopupOffset;
    }

    // Arc order (left to right) is the keyboard order, not XAML order. The bar adds scroll capture; the separate-viewer layout drops the viewer.
    private System.Windows.Controls.Button[] FanButtons => _settings.QuickLayout switch
    {
        QuickLayout.Bar => new[] { ModeTimerButton, ModeDragButton, ModeWindowButton, ModeFullScreenButton, ModeScrollButton, ModeBrowserButton, ModeRegionSetButton, ModeViewerButton },
        QuickLayout.FanSeparateViewer => new[] { ModeTimerButton, ModeDragButton, ModeWindowButton, ModeFullScreenButton, ModeRegionSetButton },
        _ => new[] { ModeTimerButton, ModeDragButton, ModeWindowButton, ModeFullScreenButton, ModeViewerButton, ModeRegionSetButton }
    };

    private void OnFanPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        int step;
        switch (e.Key)
        {
            case Key.Right:
            case Key.Down:
                step = 1;
                break;
            case Key.Left:
            case Key.Up:
                step = -1;
                break;
            case Key.Tab:
                step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
                break;
            default:
                return;
        }

        var buttons = FanButtons;
        var index = Array.FindIndex(buttons, b => b.IsKeyboardFocused);
        buttons[(index + step + buttons.Length) % buttons.Length].Focus();
        e.Handled = true;
    }

    private WpfPoint GetCursorScreenPosition()
    {
        var position = System.Windows.Forms.Cursor.Position;
        var point = new WpfPoint(position.X, position.Y);
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget is null
            ? point
            : source.CompositionTarget.TransformFromDevice.Transform(point);
    }

    private void UpdatePopupPlacement()
    {
        var workArea = SystemParameters.WorkArea;
        var openToRight = Left + (Width / 2) < workArea.Left + (workArea.Width / 2);
        var placement = openToRight ? PlacementMode.Right : PlacementMode.Left;
        var horizontalOffset = openToRight ? 10 : -10;

        StatusPopup.Placement = placement;
        StatusPopup.HorizontalOffset = horizontalOffset;
        ResultPopup.Placement = placement;
        ResultPopup.HorizontalOffset = horizontalOffset;
        TimerPopup.Placement = placement;
        TimerPopup.HorizontalOffset = horizontalOffset;
    }

    private void ClosePopups()
    {
        ModePopup.IsOpen = false;
        TimerPopup.IsOpen = false;
        StatusPopup.IsOpen = false;
        ResultPopup.IsOpen = false;
    }
}
