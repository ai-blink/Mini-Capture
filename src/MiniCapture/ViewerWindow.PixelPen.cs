using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiniCapture.Resources;
using WpfButton = System.Windows.Controls.Button;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfRectangle = System.Windows.Shapes.Rectangle;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace MiniCapture;

// Pixel pen (UX rework S3, advanced mode): a cell cursor moved with the mouse, number boxes, +/- buttons, a direction pad or the
// keyboard, plus a palette. Every action also has a button/number path so it works without a precise mouse.
public partial class ViewerWindow
{
    private int _pixelX;
    private int _pixelY;
    private int _pixelSize = 1;
    private bool _pixelErase;
    private bool _pixelAuto;
    private bool _isPixelStroke;
    private object? _pixelStrokeKey;
    private readonly List<WpfColor> _palette = [.. PixelPen.DefaultPalette];
    private WpfRectangle? _pixelCursor;
    private StackPanel? _paletteStrip;
    private WpfButton? _pixelEraseButton;
    private readonly Dictionary<string, WpfTextBox> _pixelFields = new();
    private bool _pixelPanelBuilt;

    // ---- cursor visual ------------------------------------------------------------------------

    private void LayoutPixelCursor()
    {
        if (_editTool != ViewerEditTool.PixelPen || _editableImage is null)
        {
            PixelCursorCanvas.Visibility = Visibility.Collapsed;
            return;
        }

        _pixelX = Math.Clamp(_pixelX, 0, Math.Max(0, _editableImage.PixelWidth - 1));
        _pixelY = Math.Clamp(_pixelY, 0, Math.Max(0, _editableImage.PixelHeight - 1));
        if (_pixelCursor is null)
        {
            _pixelCursor = new WpfRectangle { StrokeThickness = 1.5, IsHitTestVisible = false };
            PixelCursorCanvas.Children.Add(_pixelCursor);
        }

        var cell = Math.Max(3, _pixelSize * _zoom);
        _pixelCursor.Width = Math.Max(3, _pixelSize * _zoom);
        _pixelCursor.Height = cell;
        _pixelCursor.Stroke = new SolidColorBrush(WpfColor.FromRgb(230, 51, 143));
        _pixelCursor.Fill = _pixelErase
            ? new SolidColorBrush(WpfColor.FromArgb(40, 255, 255, 255))
            : new SolidColorBrush(WpfColor.FromArgb(150, _selectedColor.R, _selectedColor.G, _selectedColor.B));
        Canvas.SetLeft(_pixelCursor, _pixelX * _zoom);
        Canvas.SetTop(_pixelCursor, _pixelY * _zoom);
        PixelCursorCanvas.Visibility = Visibility.Visible;
        SyncPixelPanel();
    }

    // ---- actions ------------------------------------------------------------------------------

    private void MovePixelCursor(int dx, int dy)
    {
        if (_editableImage is null)
        {
            return;
        }

        _pixelX = Math.Clamp(_pixelX + dx, 0, _editableImage.PixelWidth - 1);
        _pixelY = Math.Clamp(_pixelY + dy, 0, _editableImage.PixelHeight - 1);
        LayoutPixelCursor();
        if (_pixelAuto)
        {
            // One undo step for the whole auto-stamp run: the key stays equal until another edit is recorded.
            StampPixel(_pixelStrokeKey ??= new object());
        }
    }

    private void StampPixel(object? coalesceKey = null)
    {
        if (_editableImage is null)
        {
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        var pixels = CopyBgra(_editableImage);
        if (PixelPen.Stamp(pixels, width, height, _pixelX, _pixelY, _pixelSize, _selectedColor, _pixelErase) == 0)
        {
            return;
        }

        var bitmap = BitmapSource.Create(width, height, _editableImage.DpiX, _editableImage.DpiY, PixelFormats.Bgra32, null, pixels, width * 4);
        PushUndoSnapshot(coalesceKey);
        SetEditableImage(bitmap, string.Format(Strings.Pixel_Status_Stamped, _pixelSize, _pixelX, _pixelY));
        foreach (var mosaic in _annotations.Where(annotation => annotation.Kind == ViewerAnnotationKind.Mosaic))
        {
            RefreshAnnotationVisual(mosaic);
        }

        LayoutPixelCursor();
    }

    private void ClearAllPixels()
    {
        if (_editableImage is null)
        {
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        var bitmap = BitmapSource.Create(width, height, _editableImage.DpiX, _editableImage.DpiY, PixelFormats.Bgra32, null, new byte[width * height * 4], width * 4);
        PushUndoSnapshot();
        SetEditableImage(bitmap, Strings.Pixel_Status_Cleared);
        LayoutPixelCursor();
    }

    private void StepPaletteColor(int step)
    {
        var index = PixelPen.Cycle(_palette.FindIndex(c => c == _selectedColor), _palette.Count, step);
        if (index >= 0)
        {
            SetPixelColor(_palette[index]);
        }
    }

    private void SetPixelColor(WpfColor color)
    {
        _selectedColor = color;
        UpdateColorSwatches();
        LayoutPixelCursor();
        SyncPixelPanel();
    }

    // ---- mouse --------------------------------------------------------------------------------

    private void BeginPixelStroke(WpfPoint position)
    {
        _isPixelStroke = true;
        _pixelStrokeKey = new object();
        AnnotationOverlay.CaptureMouse();
        MovePixelCursorToDisplay(position);
        StampPixel(_pixelStrokeKey);
    }

    private void UpdatePixelStroke(WpfPoint position)
    {
        MovePixelCursorToDisplay(position);
        StampPixel(_pixelStrokeKey);
    }

    private void EndPixelStroke()
    {
        _isPixelStroke = false;
        AnnotationOverlay.ReleaseMouseCapture();
    }

    private void MovePixelCursorToDisplay(WpfPoint position)
    {
        var pixel = DisplayToPixel(position);
        _pixelX = (int)Math.Floor(pixel.X) - ((_pixelSize - 1) / 2);
        _pixelY = (int)Math.Floor(pixel.Y) - ((_pixelSize - 1) / 2);
        LayoutPixelCursor();
    }

    // ---- keyboard -----------------------------------------------------------------------------

    private bool HandlePixelPenKey(Key key, bool shift)
    {
        if (_editTool != ViewerEditTool.PixelPen || _editableImage is null)
        {
            return false;
        }

        var step = shift ? 10 : 1;
        switch (key)
        {
            case Key.Left: MovePixelCursor(-step, 0); return true;
            case Key.Right: MovePixelCursor(step, 0); return true;
            case Key.Up: MovePixelCursor(0, -step); return true;
            case Key.Down: MovePixelCursor(0, step); return true;
            case Key.Space: StampPixel(); return true;
            case Key.OemOpenBrackets: StepPaletteColor(-1); return true;
            case Key.OemCloseBrackets: StepPaletteColor(1); return true;
            default: return false;
        }
    }

    // ---- panel --------------------------------------------------------------------------------

    private void EnsurePixelPanel()
    {
        if (_pixelPanelBuilt)
        {
            return;
        }

        _pixelPanelBuilt = true;
        var style = (Style)FindResource("ViewButtonStyle");
        WpfButton Make(string text, string tip, Action click, double minWidth = 0)
        {
            var button = new WpfButton { Content = text, ToolTip = tip, Style = style, Focusable = false, Margin = new Thickness(0, 0, 3, 0), MinWidth = minWidth };
            button.Click += (_, _) => click();
            return button;
        }

        TextBlock Label(string text)
        {
            var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0), FontSize = 11 };
            label.SetResourceReference(TextBlock.ForegroundProperty, "ViewerDimTextBrush");
            return label;
        }

        PixelContextGroup.Children.Add(Label(Strings.Pixel_Palette));
        _paletteStrip = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        PixelContextGroup.Children.Add(_paletteStrip);
        PixelContextGroup.Children.Add(Make("◀", Strings.Pixel_PrevColor, () => StepPaletteColor(-1), 26));
        PixelContextGroup.Children.Add(Make("▶", Strings.Pixel_NextColor, () => StepPaletteColor(1), 26));
        PixelContextGroup.Children.Add(Make(Strings.Pixel_Lighter, Strings.Pixel_Lighter, () => SetPixelColor(PixelPen.Shade(_selectedColor, 0.08))));
        PixelContextGroup.Children.Add(Make(Strings.Pixel_Darker, Strings.Pixel_Darker, () => SetPixelColor(PixelPen.Shade(_selectedColor, -0.08))));
        PixelContextGroup.Children.Add(Make("+", Strings.Pixel_AddColor, () =>
        {
            if (!_palette.Contains(_selectedColor))
            {
                _palette.Add(_selectedColor);
            }

            RebuildPaletteStrip();
        }, 26));

        AddNumberField("x", Strings.Pixel_X, () => _pixelX, v => _pixelX = v, 1);
        AddNumberField("y", Strings.Pixel_Y, () => _pixelY, v => _pixelY = v, 1);
        AddNumberField("size", Strings.Pixel_Size, () => _pixelSize, v => _pixelSize = Math.Clamp(v, 1, PixelPen.MaxBrushSize), 1);

        PixelContextGroup.Children.Add(Label(string.Empty));
        PixelContextGroup.Children.Add(Make("◀", Strings.Pixel_Move, () => MovePixelCursor(-PadStep(), 0), 26));
        PixelContextGroup.Children.Add(Make("▲", Strings.Pixel_Move, () => MovePixelCursor(0, -PadStep()), 26));
        PixelContextGroup.Children.Add(Make("▼", Strings.Pixel_Move, () => MovePixelCursor(0, PadStep()), 26));
        PixelContextGroup.Children.Add(Make("▶", Strings.Pixel_Move, () => MovePixelCursor(PadStep(), 0), 26));
        PixelContextGroup.Children.Add(Make(Strings.Pixel_Stamp, Strings.Pixel_StampTip, () => StampPixel(), 48));

        _pixelEraseButton = Make(Strings.Pixel_Erase, Strings.Pixel_EraseTip, () =>
        {
            _pixelErase = !_pixelErase;
            LayoutPixelCursor();
        });
        PixelContextGroup.Children.Add(_pixelEraseButton);

        var auto = new System.Windows.Controls.CheckBox { Content = Strings.Pixel_Auto, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0), Focusable = false };
        auto.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "ViewerTextBrush");
        auto.Click += (_, _) =>
        {
            _pixelAuto = auto.IsChecked == true;
            _pixelStrokeKey = null;
        };
        PixelContextGroup.Children.Add(auto);
        PixelContextGroup.Children.Add(Make(Strings.Pixel_ClearAll, Strings.Pixel_ClearAll, ClearAllPixels));
        RebuildPaletteStrip();

        int PadStep() => (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? 10 : 1;
    }

    private void AddNumberField(string key, string label, Func<int> get, Action<int> set, int step)
    {
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 3, 0), FontSize = 11 };
        text.SetResourceReference(TextBlock.ForegroundProperty, "ViewerDimTextBrush");
        PixelContextGroup.Children.Add(text);
        var style = (Style)FindResource("ViewButtonStyle");
        WpfButton Nudge(string content, int delta)
        {
            var button = new WpfButton { Content = content, Style = style, Focusable = false, MinWidth = 22, Margin = new Thickness(0, 0, 1, 0) };
            button.Click += (_, _) =>
            {
                set(get() + (delta * ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? 10 : 1)));
                LayoutPixelCursor();
            };
            return button;
        }

        var box = new WpfTextBox { Width = 46, Height = 26, VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        _pixelFields[key] = box;
        void Commit()
        {
            if (int.TryParse(box.Text, out var value))
            {
                set(value);
            }

            LayoutPixelCursor();
        }

        box.LostKeyboardFocus += (_, _) => Commit();
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit();
                Keyboard.ClearFocus();
                Focus();
                e.Handled = true;
            }
        };
        PixelContextGroup.Children.Add(Nudge("−", -step));
        PixelContextGroup.Children.Add(box);
        PixelContextGroup.Children.Add(Nudge("+", step));
    }

    private void RebuildPaletteStrip()
    {
        if (_paletteStrip is null)
        {
            return;
        }

        _paletteStrip.Children.Clear();
        foreach (var color in _palette)
        {
            var swatch = new WpfButton
            {
                Width = 18,
                Height = 18,
                Margin = new Thickness(0, 0, 2, 0),
                Padding = new Thickness(0),
                Focusable = false,
                Tag = color,
                Background = new SolidColorBrush(color),
                BorderThickness = new Thickness(1),
                ToolTip = $"#{color.R:X2}{color.G:X2}{color.B:X2}"
            };
            swatch.Click += (_, _) => SetPixelColor(color);
            _paletteStrip.Children.Add(swatch);
        }

        SyncPixelPanel();
    }

    private void SyncPixelPanel()
    {
        if (!_pixelPanelBuilt)
        {
            return;
        }

        void Put(string key, int value)
        {
            if (_pixelFields.TryGetValue(key, out var box) && !box.IsKeyboardFocusWithin)
            {
                box.Text = value.ToString();
            }
        }

        Put("x", _pixelX);
        Put("y", _pixelY);
        Put("size", _pixelSize);
        if (_paletteStrip is not null)
        {
            foreach (var swatch in _paletteStrip.Children.OfType<WpfButton>())
            {
                var selected = swatch.Tag is WpfColor color && color == _selectedColor;
                swatch.BorderBrush = ThemeBrush(selected ? "ViewerAccentBrush" : "ViewerMutedBorderBrush");
                swatch.BorderThickness = new Thickness(selected ? 3 : 1);
            }
        }

        if (_pixelEraseButton is not null)
        {
            SetViewButtonState(_pixelEraseButton, _pixelErase);
        }
    }
}
