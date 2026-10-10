using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using TextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;
using TreeView = System.Windows.Controls.TreeView;
using Image = System.Windows.Controls.Image;
using Point = System.Windows.Point;
using ScrollBar = System.Windows.Controls.Primitives.ScrollBar;
using Hyperlink = System.Windows.Documents.Hyperlink;
using MenuItem = System.Windows.Controls.MenuItem;
using DataGrid = System.Windows.Controls.DataGrid;
using TabItem = System.Windows.Controls.TabItem;
using PasswordBox = System.Windows.Controls.PasswordBox;

namespace MiniCapture;

/// <summary>
/// Press on an empty part of any window and drag to move it (windows have their title bar, but this also works from the body).
/// "Empty" = nothing interactive under the pointer and no <see cref="IsDisabledProperty"/> region (the viewer's image stage).
/// Popups (e.g. the capture-result card) are not windows, so <see cref="EnablePopupDrag"/> moves them through their offsets.
/// </summary>
internal static class WindowDrag
{
    public static readonly DependencyProperty IsDisabledProperty = DependencyProperty.RegisterAttached(
        "IsDisabled", typeof(bool), typeof(WindowDrag), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetIsDisabled(DependencyObject element) => (bool)element.GetValue(IsDisabledProperty);

    public static void SetIsDisabled(DependencyObject element, bool value) => element.SetValue(IsDisabledProperty, value);

    public static void Install() =>
        EventManager.RegisterClassHandler(typeof(Window), UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler(OnWindowMouseDown));

    private static void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
    {
        // The floating button and the full-screen overlays do their own pointer handling.
        if (e.Handled || e.ButtonState != MouseButtonState.Pressed || sender is not Window window ||
            window is MainWindow or RegionCaptureOverlay or WindowPickerOverlay ||
            window.WindowState != WindowState.Normal || Mouse.Captured is not null)
        {
            return;
        }

        if (e.OriginalSource is DependencyObject source && IsEmptySpace(source))
        {
            try
            {
                window.DragMove();
            }
            catch (InvalidOperationException)
            {
                // The button was already released.
            }
        }
    }

    internal static bool IsEmptySpace(DependencyObject? node)
    {
        while (node is not null)
        {
            if (node is UIElement && GetIsDisabled(node))
            {
                return false;
            }

            if (node is ButtonBase or TextBoxBase or PasswordBox or Selector or TabItem or TreeView or TreeViewItem or DataGrid or
                ScrollBar or Thumb or RangeBase or MenuBase or MenuItem or Popup or Hyperlink or Image)
            {
                return false;
            }

            node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }

        return true;
    }

    /// <summary>Lets the user drag a popup card by its empty areas; the drag only changes the popup offsets.</summary>
    public static void EnablePopupDrag(Popup popup, FrameworkElement card)
    {
        Point startScreen = default;
        double startX = 0;
        double startY = 0;
        var dragging = false;

        Point ScreenDip(MouseEventArgs e)
        {
            var device = card.PointToScreen(e.GetPosition(card));
            var dpi = VisualTreeHelper.GetDpi(card);
            return new Point(device.X / dpi.DpiScaleX, device.Y / dpi.DpiScaleY);
        }

        card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.Handled || !IsEmptySpace(e.OriginalSource as DependencyObject))
            {
                return;
            }

            dragging = true;
            startScreen = ScreenDip(e);
            startX = popup.HorizontalOffset;
            startY = popup.VerticalOffset;
            card.CaptureMouse();
            e.Handled = true;
        };
        card.MouseMove += (_, e) =>
        {
            if (!dragging)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                dragging = false;
                card.ReleaseMouseCapture();
                return;
            }

            var now = ScreenDip(e);
            popup.HorizontalOffset = startX + (now.X - startScreen.X);
            popup.VerticalOffset = startY + (now.Y - startScreen.Y);
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            dragging = false;
            card.ReleaseMouseCapture();
        };
    }
}
