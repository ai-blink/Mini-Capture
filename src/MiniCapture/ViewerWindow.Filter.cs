using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiniCapture.Resources;
using WpfButton = System.Windows.Controls.Button;

namespace MiniCapture;

// Filter tool: pick an effect, move the sliders and see the result at once, Enter / Apply puts it into the image as one undo step,
// Esc / Cancel drops it. With a pixel region selected the effect applies inside that region only (the region's edge can be feathered);
// without one it applies to the whole image. The preview is computed on a reduced copy off the UI thread; the final render is full size.
public partial class ViewerWindow
{
    private const int FilterPreviewMaxSide = 1000;

    private ImageFilterKind? _filterKind;
    private int _filterAmount = 10;
    private int _filterAngle;
    private int _filterFeather;
    private byte[]? _filterPixels;
    private BitmapSource? _filterPixelsFor;
    private WriteableBitmap? _filterPreviewBitmap;
    private System.Windows.Controls.Image? _filterPreviewElement;
    private int _filterGeneration;
    private bool _filterBusy;

    private bool IsFilterTool => _editTool == ViewerEditTool.Filter;

    private bool FilterActive => IsFilterTool && _filterKind is not null;

    private void OnFilterMenuClick(object sender, RoutedEventArgs e) => SetEditTool(ViewerEditTool.Filter);

    // ---- settings row ----------------------------------------------------------------------------------------------

    private void OnFilterKindClick(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string tag } && Enum.TryParse<ImageFilterKind>(tag, out var kind))
        {
            _filterKind = kind;
            UpdateFilterContext();
            UpdateEditButtons();
            SetViewerStatus(Strings.Viewer_Status_FilterHint);
            _ = UpdateFilterPreviewAsync();
        }
    }

    private void OnFilterOptionChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // The sliders raise ValueChanged while InitializeComponent is still building the toolbar.
        if (FilterFeatherText is null)
        {
            return;
        }

        _filterAmount = (int)Math.Round(FilterAmountSlider.Value);
        _filterAngle = (int)Math.Round(FilterAngleSlider.Value);
        _filterFeather = (int)Math.Round(FilterFeatherSlider.Value);
        FilterAmountText.Text = _filterAmount.ToString();
        FilterAngleText.Text = $"{_filterAngle}°";
        FilterFeatherText.Text = $"{_filterFeather}px";
        if (FilterActive)
        {
            _ = UpdateFilterPreviewAsync();
        }
    }

    private void OnFilterApplyClick(object sender, RoutedEventArgs e) => _ = ApplyFilterAsync();

    private void OnFilterCancelClick(object sender, RoutedEventArgs e)
    {
        if (CancelFilter())
        {
            SetViewerStatus(Strings.Viewer_Status_DrawingCancelled);
        }
    }

    private void UpdateFilterContext()
    {
        foreach (var button in FilterKindPanel.Children.OfType<WpfButton>())
        {
            SetViewButtonState(button, _filterKind is { } kind && string.Equals(button.Tag as string, kind.ToString(), StringComparison.Ordinal));
        }

        FilterAnglePanel.Visibility = _filterKind == ImageFilterKind.MotionBlur ? Visibility.Visible : Visibility.Collapsed;
        FilterApplyButton.IsEnabled = _filterKind is not null && !_filterBusy;
    }

    // ---- preview -------------------------------------------------------------------------------------------------

    private async Task UpdateFilterPreviewAsync()
    {
        if (_filterKind is not { } kind || _editableImage is not { } image)
        {
            return;
        }

        var generation = ++_filterGeneration;
        // Sliders fire many times a second; only the last value of a burst is computed.
        await Task.Delay(60);
        if (generation != _filterGeneration || !FilterActive || !ReferenceEquals(image, _editableImage))
        {
            return;
        }

        if (_filterPixels is null || !ReferenceEquals(_filterPixelsFor, image))
        {
            _filterPixels = CopyBgra(image);
            _filterPixelsFor = image;
        }

        var pixels = _filterPixels;
        var width = image.PixelWidth;
        var height = image.PixelHeight;
        var selection = CurrentPixelSelectionMask(width, height);
        int amount = _filterAmount, angle = _filterAngle, feather = _filterFeather;
        (byte[] Pixels, int Width, int Height) preview;
        try
        {
            preview = await Task.Run(() => ImageFilters.Render(pixels, width, height, kind, amount, angle, feather, selection, FilterPreviewMaxSide));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (generation == _filterGeneration)
            {
                SetViewerStatus(string.Format(Strings.Viewer_Status_FilterFailed, ex.Message));
            }

            return;
        }

        if (generation != _filterGeneration || !FilterActive || !ReferenceEquals(image, _editableImage))
        {
            return;
        }

        if (_filterPreviewBitmap is null || _filterPreviewBitmap.PixelWidth != preview.Width || _filterPreviewBitmap.PixelHeight != preview.Height)
        {
            _filterPreviewBitmap = new WriteableBitmap(preview.Width, preview.Height, 96, 96, PixelFormats.Bgra32, null);
        }

        _filterPreviewBitmap.WritePixels(new Int32Rect(0, 0, preview.Width, preview.Height), preview.Pixels, preview.Width * 4, 0);
        if (_filterPreviewElement is null)
        {
            RefreshFilterVisuals();
        }
    }

    // The overlay children are rebuilt on every zoom/resize, so the preview image is re-added here.
    private void RefreshFilterVisuals()
    {
        if (_filterPreviewElement is not null)
        {
            AnnotationOverlay.Children.Remove(_filterPreviewElement);
            _filterPreviewElement = null;
        }

        if (!FilterActive || _editableImage is null || _filterPreviewBitmap is null)
        {
            return;
        }

        var rect = PixelToDisplayRect(new Rect(0, 0, _editableImage.PixelWidth, _editableImage.PixelHeight));
        _filterPreviewElement = new System.Windows.Controls.Image
        {
            Source = _filterPreviewBitmap,
            Width = Math.Max(1, rect.Width),
            Height = Math.Max(1, rect.Height),
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(_filterPreviewElement, BitmapScalingMode.HighQuality);
        Canvas.SetLeft(_filterPreviewElement, rect.Left);
        Canvas.SetTop(_filterPreviewElement, rect.Top);
        AnnotationOverlay.Children.Add(_filterPreviewElement);
    }

    // ---- apply / cancel ------------------------------------------------------------------------------------------

    private async Task ApplyFilterAsync()
    {
        if (!FilterActive || _filterBusy || _editableImage is not { } image || _filterKind is not { } kind)
        {
            return;
        }

        _filterBusy = true;
        // Esc / undo / another effect while the render runs bump the generation; the result is then dropped.
        var generation = ++_filterGeneration;
        UpdateFilterContext();
        SetViewerStatus(Strings.Viewer_Status_FilterApplying);
        var width = image.PixelWidth;
        var height = image.PixelHeight;
        var pixels = CopyBgra(image);
        var selection = CurrentPixelSelectionMask(width, height);
        int amount = _filterAmount, angle = _filterAngle, feather = _filterFeather;
        byte[] result;
        try
        {
            result = (await Task.Run(() => ImageFilters.Render(pixels, width, height, kind, amount, angle, feather, selection, 0))).Pixels;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _filterBusy = false;
            UpdateFilterContext();
            SetViewerStatus(string.Format(Strings.Viewer_Status_FilterFailed, ex.Message));
            return;
        }

        _filterBusy = false;
        // The image may have changed while the filter ran (undo, another file): then the result no longer belongs to it.
        if (generation != _filterGeneration || !FilterActive || !ReferenceEquals(image, _editableImage))
        {
            UpdateFilterContext();
            return;
        }

        var bitmap = BitmapSource.Create(width, height, image.DpiX, image.DpiY, PixelFormats.Bgra32, null, result, width * 4);
        ResetFilter();
        PushUndoSnapshot();
        SetEditableImage(bitmap, Strings.Viewer_Status_FilterApplied);
        // Mosaic objects show a patch cut from the old pixels; cut them again from the changed image.
        foreach (var mosaic in _annotations.Where(annotation => annotation.Kind == ViewerAnnotationKind.Mosaic))
        {
            RefreshAnnotationVisual(mosaic);
        }
    }

    // Esc / Cancel: drops the preview and the chosen effect. True when something was active.
    private bool CancelFilter()
    {
        if (!FilterActive && !_filterBusy)
        {
            return false;
        }

        ResetFilter();
        return true;
    }

    private void ResetFilter()
    {
        _filterGeneration++;
        _filterKind = null;
        _filterPixels = null;
        _filterPixelsFor = null;
        _filterPreviewBitmap = null;
        if (_filterPreviewElement is not null)
        {
            AnnotationOverlay.Children.Remove(_filterPreviewElement);
            _filterPreviewElement = null;
        }

        if (FilterKindPanel is not null)
        {
            UpdateFilterContext();
        }

        UpdateEditButtons();
    }

    // Undo while an effect is being previewed drops the preview first.
    private bool TryUndoFilter()
    {
        if (!FilterActive)
        {
            return false;
        }

        ResetFilter();
        SetViewerStatus(Strings.Viewer_Status_DrawingCancelled);
        return true;
    }
}
