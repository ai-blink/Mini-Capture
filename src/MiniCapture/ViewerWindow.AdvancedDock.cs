using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MiniCapture.Resources;
using WpfBinding = System.Windows.Data.Binding;
using WpfButton = System.Windows.Controls.Button;
using WpfCursors = System.Windows.Input.Cursors;
using WpfImage = System.Windows.Controls.Image;
using WpfPoint = System.Windows.Point;

namespace MiniCapture;

// Right dock of the advanced layout: navigator (mini map), the layer panel (declared in the XAML) and, built here on first use,
// a colour palette and the edit history.
public partial class ViewerWindow
{
    private static readonly string[] PaletteColors =
    [
        "#ef4444", "#f97316", "#facc15", "#84cc16", "#12a594", "#06b6d4", "#2563eb", "#7c3aed",
        "#db2777", "#fb7185", "#8b5a2b", "#22c55e", "#ffffff", "#9ca3af", "#4b5563", "#111827"
    ];

    private bool _advancedDockBuilt;
    private Grid? _navigatorHost;
    private WpfImage? _navigatorImage;
    private Border? _navigatorViewport;
    private StackPanel? _historyRows;
    private bool _navigatorDragging;

    private void EnsureAdvancedDockBuilt()
    {
        if (_advancedDockBuilt)
        {
            return;
        }

        _advancedDockBuilt = true;
        AdvancedDockPanel.Children.Insert(0, BuildDockSection(Strings.Viewer_Dock_Navigator, BuildNavigator()));
        AdvancedDockPanel.Children.Add(BuildDockSection(Strings.Viewer_Dock_Palette, BuildPalette()));
        AdvancedDockPanel.Children.Add(BuildDockSection(Strings.Viewer_Dock_History, BuildHistory()));
        RefreshHistoryPanel();
        UpdateNavigator();
    }

    private static Border BuildDockSection(string title, UIElement content)
    {
        var stack = new StackPanel { Margin = new Thickness(10) };
        var heading = new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "ViewerTextBrush");
        stack.Children.Add(heading);
        stack.Children.Add(content);
        var border = new Border
        {
            Margin = new Thickness(8, 8, 8, 0),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Child = stack
        };
        border.SetResourceReference(Border.BackgroundProperty, "ViewerPanelBackgroundBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "ViewerBorderBrush");
        return border;
    }

    // ---- navigator ----------------------------------------------------------------------------

    private UIElement BuildNavigator()
    {
        _navigatorImage = new WpfImage { Stretch = Stretch.Uniform };
        _navigatorImage.SetBinding(WpfImage.SourceProperty, new WpfBinding(nameof(PreviewImage.Source)) { Source = PreviewImage });
        _navigatorViewport = new Border { BorderThickness = new Thickness(2), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        _navigatorViewport.SetResourceReference(Border.BorderBrushProperty, "ViewerAccentBrush");
        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(_navigatorViewport);
        _navigatorHost = new Grid { Height = 120, Background = System.Windows.Media.Brushes.Transparent, Cursor = WpfCursors.Hand, ClipToBounds = true };
        _navigatorHost.Children.Add(_navigatorImage);
        _navigatorHost.Children.Add(canvas);
        _navigatorHost.SizeChanged += (_, _) => UpdateNavigator();
        _navigatorHost.MouseLeftButtonDown += (_, e) =>
        {
            _navigatorDragging = true;
            _navigatorHost.CaptureMouse();
            ScrollToNavigatorPoint(e.GetPosition(_navigatorHost));
        };
        _navigatorHost.MouseMove += (_, e) =>
        {
            if (_navigatorDragging && e.LeftButton == MouseButtonState.Pressed)
            {
                ScrollToNavigatorPoint(e.GetPosition(_navigatorHost));
            }
        };
        _navigatorHost.MouseLeftButtonUp += (_, _) =>
        {
            _navigatorDragging = false;
            _navigatorHost.ReleaseMouseCapture();
        };
        AutomationProperties.SetAutomationId(_navigatorHost, "ViewerNavigator");
        AutomationProperties.SetName(_navigatorHost, Strings.Viewer_Dock_Navigator);
        return _navigatorHost;
    }

    // Where the thumbnail image sits inside the host (Uniform stretch centres it).
    private bool TryGetNavigatorImageRect(out Rect rect)
    {
        rect = Rect.Empty;
        if (_navigatorHost is null || _editableImage is not { } bitmap || _navigatorHost.ActualWidth < 1)
        {
            return false;
        }

        var scale = Math.Min(_navigatorHost.ActualWidth / bitmap.PixelWidth, _navigatorHost.ActualHeight / bitmap.PixelHeight);
        var width = bitmap.PixelWidth * scale;
        var height = bitmap.PixelHeight * scale;
        rect = new Rect((_navigatorHost.ActualWidth - width) / 2, (_navigatorHost.ActualHeight - height) / 2, width, height);
        return true;
    }

    private void UpdateNavigator()
    {
        if (_navigatorViewport is null || !TryGetNavigatorImageRect(out var image) ||
            ImageSurface.ActualWidth < 1 || ImageSurface.ActualHeight < 1)
        {
            if (_navigatorViewport is not null)
            {
                _navigatorViewport.Visibility = Visibility.Collapsed;
            }

            return;
        }

        // The top-left corner of the surface in viewport coordinates goes negative once the image is scrolled.
        var origin = ImageSurface.TranslatePoint(new WpfPoint(0, 0), ImageScrollViewer);
        var left = Math.Clamp(-origin.X, 0, ImageSurface.ActualWidth);
        var top = Math.Clamp(-origin.Y, 0, ImageSurface.ActualHeight);
        var right = Math.Clamp(-origin.X + ImageScrollViewer.ViewportWidth, 0, ImageSurface.ActualWidth);
        var bottom = Math.Clamp(-origin.Y + ImageScrollViewer.ViewportHeight, 0, ImageSurface.ActualHeight);
        Canvas.SetLeft(_navigatorViewport, image.X + left / ImageSurface.ActualWidth * image.Width);
        Canvas.SetTop(_navigatorViewport, image.Y + top / ImageSurface.ActualHeight * image.Height);
        _navigatorViewport.Width = Math.Max(4, (right - left) / ImageSurface.ActualWidth * image.Width);
        _navigatorViewport.Height = Math.Max(4, (bottom - top) / ImageSurface.ActualHeight * image.Height);
        _navigatorViewport.Visibility = Visibility.Visible;
    }

    // Centres the main view on the clicked point of the thumbnail.
    private void ScrollToNavigatorPoint(WpfPoint point)
    {
        if (!TryGetNavigatorImageRect(out var image) || ImageSurface.ActualWidth < 1)
        {
            return;
        }

        var targetX = Math.Clamp((point.X - image.X) / image.Width, 0, 1) * ImageSurface.ActualWidth;
        var targetY = Math.Clamp((point.Y - image.Y) / image.Height, 0, 1) * ImageSurface.ActualHeight;
        var origin = ImageSurface.TranslatePoint(new WpfPoint(0, 0), ImageScrollViewer);
        var centerX = -origin.X + ImageScrollViewer.ViewportWidth / 2;
        var centerY = -origin.Y + ImageScrollViewer.ViewportHeight / 2;
        ImageScrollViewer.ScrollToHorizontalOffset(ImageScrollViewer.HorizontalOffset + targetX - centerX);
        ImageScrollViewer.ScrollToVerticalOffset(ImageScrollViewer.VerticalOffset + targetY - centerY);
    }

    // ---- palette ------------------------------------------------------------------------------

    private UIElement BuildPalette()
    {
        var wrap = new WrapPanel();
        foreach (var color in PaletteColors)
        {
            var swatch = new Border { Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color)) };
            swatch.SetResourceReference(FrameworkElement.StyleProperty, "ColorSwatchFillStyle");
            var button = new WpfButton { Tag = color, Content = swatch, ToolTip = color };
            button.SetResourceReference(FrameworkElement.StyleProperty, "ColorSwatchButtonStyle");
            AutomationProperties.SetName(button, color);
            button.Click += OnColorSwatchClick;
            wrap.Children.Add(button);
        }

        return wrap;
    }

    // ---- history ------------------------------------------------------------------------------

    private UIElement BuildHistory()
    {
        _historyRows = new StackPanel();
        var scroll = new ScrollViewer { MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _historyRows };
        AutomationProperties.SetAutomationId(scroll, "ViewerHistoryList");
        return scroll;
    }

    // Position 0 = the state before any edit, position UndoCount = now, the rest are steps that can be redone.
    private void RefreshHistoryPanel()
    {
        if (_historyRows is null)
        {
            return;
        }

        var position = _editHistory.UndoCount;
        var total = position + _editHistory.RedoCount;
        _historyRows.Children.Clear();
        for (var step = 0; step <= total; step++)
        {
            var label = step == 0 ? Strings.Viewer_History_Original : string.Format(Strings.Viewer_History_Step, step);
            var row = new Border { Padding = new Thickness(6, 3, 6, 3), CornerRadius = new CornerRadius(3), Cursor = WpfCursors.Hand, Tag = step };
            var text = new TextBlock { Text = label, FontSize = 12 };
            text.SetResourceReference(TextBlock.ForegroundProperty, step > position ? "ViewerDimTextBrush" : "ViewerTextBrush");
            row.Child = text;
            if (step == position)
            {
                row.SetResourceReference(Border.BackgroundProperty, "ViewerAccentMutedBrush");
            }
            else
            {
                row.Background = System.Windows.Media.Brushes.Transparent;
            }

            AutomationProperties.SetName(row, label);
            row.MouseLeftButtonUp += OnHistoryRowClick;
            _historyRows.Children.Add(row);
        }
    }

    private void OnHistoryRowClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is Border { Tag: int target })
        {
            GoToHistoryStep(target);
        }
    }

    private void GoToHistoryStep(int target)
    {
        // Each undo/redo can refuse (e.g. it only cancels a floating piece), so stop when a call changes nothing.
        for (var guard = 0; guard < 500; guard++)
        {
            var position = _editHistory.UndoCount;
            if (position == target)
            {
                break;
            }

            if (position > target)
            {
                UndoEdit();
            }
            else
            {
                RedoEdit();
            }

            if (_editHistory.UndoCount == position)
            {
                break;
            }
        }
    }
}
