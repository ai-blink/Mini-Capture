using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using MiniCapture.Resources;
using WpfColor = System.Windows.Media.Color;

namespace MiniCapture;

// Shape fill options (rectangle, ellipse, closed polyline): on/off, color (default = the line color) and opacity.
// The tool state is used for new objects and follows the selected object; changing it edits the selected object.
public partial class ViewerWindow
{
    private static bool IsFillable(EditableAnnotation? annotation) =>
        annotation is { Kind: ViewerAnnotationKind.Rectangle or ViewerAnnotationKind.Ellipse or ViewerAnnotationKind.Line };

    internal static byte PercentToFillAlpha(double percent) =>
        (byte)Math.Clamp((int)Math.Round(percent * 255 / 100.0), 0, 255);

    internal static int FillAlphaToPercent(byte alpha) => (int)Math.Round(alpha * 100 / 255.0);

    // The fill palette is the stroke palette plus "same as line", so both always offer the same colors.
    private void BuildFillSwatches()
    {
        FillSwatches.Children.Clear();
        var buttonStyle = (Style)FindResource("ColorSwatchButtonStyle");
        var fillStyle = (Style)FindResource("ColorSwatchFillStyle");

        FillSwatches.Children.Add(CreateFillSwatch(
            string.Empty,
            Strings.Viewer_Fill_SameAsLine,
            new Border
            {
                Style = fillStyle,
                Background = System.Windows.Media.Brushes.Transparent,
                BorderBrush = (System.Windows.Media.Brush)FindResource("ViewerMutedTextBrush"),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = "=",
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = (System.Windows.Media.Brush)FindResource("ViewerTextBrush"),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            },
            buttonStyle));

        foreach (var source in ColorSwatches.Children.OfType<System.Windows.Controls.Button>())
        {
            if (source.Tag is not string colorText ||
                System.Windows.Media.ColorConverter.ConvertFromString(colorText) is not WpfColor color)
            {
                continue;
            }

            var sourceBorder = source.Content as Border;
            FillSwatches.Children.Add(CreateFillSwatch(
                colorText,
                AutomationProperties.GetName(source),
                new Border
                {
                    Style = fillStyle,
                    Background = new SolidColorBrush(color),
                    BorderBrush = sourceBorder?.BorderBrush,
                    BorderThickness = sourceBorder?.BorderThickness ?? new Thickness(0)
                },
                buttonStyle));
        }

        UpdateFillSwatches();
    }

    private System.Windows.Controls.Button CreateFillSwatch(string colorText, string name, Border content, Style buttonStyle)
    {
        var button = new System.Windows.Controls.Button
        {
            Style = buttonStyle,
            Tag = colorText,
            Content = content,
            ToolTip = name
        };
        AutomationProperties.SetName(button, name);
        button.Click += OnFillSwatchClick;
        return button;
    }

    private void UpdateFillSwatches()
    {
        if (FillSwatches is null)
        {
            return;
        }

        foreach (var child in FillSwatches.Children.OfType<System.Windows.Controls.Button>())
        {
            var tag = child.Tag as string ?? string.Empty;
            var selected = tag.Length == 0
                ? _fillColor is null
                : _fillColor is { } color &&
                    System.Windows.Media.ColorConverter.ConvertFromString(tag) is WpfColor tagColor &&
                    color.Equals(tagColor);
            child.BorderBrush = ThemeBrush(selected ? "ViewerAccentBrush" : "ViewerMutedBorderBrush");
            child.BorderThickness = selected ? new Thickness(2) : new Thickness(1);
            child.Padding = selected ? new Thickness(1) : new Thickness(2);
        }
    }

    private void SyncFillOptionsFrom(EditableAnnotation annotation)
    {
        _isSyncingFillOptions = true;
        try
        {
            _fillOn = annotation.IsFilled;
            _fillColor = annotation.FillColor;
            _fillAlpha = annotation.FillAlpha;
            FillToggle.IsChecked = _fillOn;
            FillOpacitySlider.Value = FillAlphaToPercent(_fillAlpha);
            FillOpacityText.Text = $"{FillAlphaToPercent(_fillAlpha)}%";
            UpdateFillSwatches();
        }
        finally
        {
            _isSyncingFillOptions = false;
        }
    }

    private void OnFillToggleChanged(object sender, RoutedEventArgs e)
    {
        // IsChecked is set while InitializeComponent is still creating the toolbar.
        if (_isSyncingFillOptions || FillToggle is null)
        {
            return;
        }

        _fillOn = FillToggle.IsChecked == true;
        ApplyFillToSelection(coalesceKey: null);
    }

    private void OnFillSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string colorText })
        {
            return;
        }

        _fillColor = colorText.Length == 0
            ? null
            : System.Windows.Media.ColorConverter.ConvertFromString(colorText) as WpfColor?;
        // Picking a fill color means the shape should be filled.
        if (!_fillOn)
        {
            _fillOn = true;
            _isSyncingFillOptions = true;
            FillToggle.IsChecked = true;
            _isSyncingFillOptions = false;
        }

        UpdateFillSwatches();
        ApplyFillToSelection(coalesceKey: null);
    }

    private void OnFillOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (FillOpacityText is null)
        {
            return;
        }

        FillOpacityText.Text = $"{(int)Math.Round(e.NewValue)}%";
        if (_isSyncingFillOptions)
        {
            return;
        }

        _fillAlpha = PercentToFillAlpha(e.NewValue);
        // Dragging the slider floods this handler; keep it one undo step.
        ApplyFillToSelection(_selectedAnnotation is { } selected ? (selected, nameof(EditableAnnotation.FillAlpha)) : null);
    }

    private void ApplyFillToSelection(object? coalesceKey)
    {
        if (_selectedAnnotation is not { } annotation || !IsFillable(annotation) ||
            (annotation.IsFilled == _fillOn && annotation.FillColor == _fillColor && annotation.FillAlpha == _fillAlpha))
        {
            return;
        }

        PushUndoSnapshot(coalesceKey);
        annotation.IsFilled = _fillOn;
        annotation.FillColor = _fillColor;
        annotation.FillAlpha = _fillAlpha;
        ReplaceAnnotationElement(annotation);
        MarkAnnotationChanged(Strings.Viewer_Status_FillChanged);
    }
}
