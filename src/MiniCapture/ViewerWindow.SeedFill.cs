using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MiniCapture.Resources;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace MiniCapture;

// Paint-bucket tool: a click fills the connected region of similar color around the click with the current color.
// The region is found on the composed view (image + annotations, so shape outlines act as walls), but the paint goes
// into the image pixels only; annotations stay editable on top. Hovering previews the region.
public partial class ViewerWindow
{
    // The radius slider's right end means "no limit".
    private const int SeedRadiusSliderMax = 1000;
    private const int SeedPreviewDelayMilliseconds = 180;

    private int _seedTolerance = 20;
    private int _seedRadius;
    private int _seedExpand;
    private byte _seedAlpha = 255;
    private DispatcherTimer? _seedPreviewTimer;
    private WpfPoint _seedPreviewPoint;
    private System.Windows.Controls.Image? _seedPreviewElement;
    private int _seedPreviewVersion;

    private void InitializeSeedFill()
    {
        AnnotationOverlay.MouseLeave += (_, _) => ClearSeedPreview();
    }

    private void OnSeedOptionChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // The sliders raise ValueChanged while InitializeComponent is still building the toolbar.
        if (SeedOpacityText is null)
        {
            return;
        }

        _seedTolerance = (int)Math.Round(SeedToleranceSlider.Value);
        SeedToleranceText.Text = _seedTolerance.ToString();
        var radius = (int)Math.Round(SeedRadiusSlider.Value);
        _seedRadius = radius >= SeedRadiusSliderMax ? 0 : radius;
        SeedRadiusText.Text = _seedRadius == 0 ? Strings.Viewer_Seed_RadiusUnlimited : $"{_seedRadius}px";
        _seedExpand = (int)Math.Round(SeedExpandSlider.Value);
        SeedExpandText.Text = $"{_seedExpand}px";
        var percent = (int)Math.Round(SeedOpacitySlider.Value);
        _seedAlpha = PercentToFillAlpha(percent);
        SeedOpacityText.Text = $"{percent}%";

        // The region changes with the options, so refresh the preview where the cursor last was.
        if (_editTool == ViewerEditTool.SeedFill && _seedPreviewElement is not null)
        {
            ScheduleSeedPreview(_seedPreviewPoint);
        }
    }

    private static byte[] CopyBgra(BitmapSource source)
    {
        var converted = ConvertToBgra32(source);
        var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
        return pixels;
    }

    private bool TryGetSeedPixel(WpfPoint displayPoint, out int x, out int y)
    {
        x = y = 0;
        if (_editableImage is null)
        {
            return false;
        }

        var pixel = DisplayToPixel(displayPoint);
        x = (int)Math.Floor(pixel.X);
        y = (int)Math.Floor(pixel.Y);
        return x >= 0 && y >= 0 && x < _editableImage.PixelWidth && y < _editableImage.PixelHeight;
    }

    private void ApplySeedFill(WpfPoint displayPoint)
    {
        ClearSeedPreview();
        if (_editableImage is null || !TryGetSeedPixel(displayPoint, out var seedX, out var seedY))
        {
            return;
        }

        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        var composed = CopyBgra(ComposeImageForExport());
        var (mask, count) = SeedFill.ComputeMask(composed, width, height, seedX, seedY, _seedTolerance, _seedRadius);
        if (count > 0 && _seedExpand > 0)
        {
            (mask, count) = SeedFill.Expand(mask, width, height, _seedExpand);
        }

        if (count == 0)
        {
            SetViewerStatus(Strings.Viewer_Status_SeedNothing);
            return;
        }

        var pixels = CopyBgra(_editableImage);
        SeedFill.Blend(pixels, mask, _selectedColor, _seedAlpha);
        var bitmap = BitmapSource.Create(width, height, _editableImage.DpiX, _editableImage.DpiY, PixelFormats.Bgra32, null, pixels, width * 4);

        PushUndoSnapshot();
        SetEditableImage(bitmap, string.Format(Strings.Viewer_Status_SeedFilled, count));
        // Mosaic objects show a patch cut from the old pixels; cut them again from the painted image.
        foreach (var mosaic in _annotations.Where(annotation => annotation.Kind == ViewerAnnotationKind.Mosaic))
        {
            RefreshAnnotationVisual(mosaic);
        }
    }

    private void ScheduleSeedPreview(WpfPoint displayPoint)
    {
        _seedPreviewPoint = displayPoint;
        if (_seedPreviewTimer is null)
        {
            _seedPreviewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SeedPreviewDelayMilliseconds) };
            _seedPreviewTimer.Tick += (_, _) =>
            {
                _seedPreviewTimer.Stop();
                _ = UpdateSeedPreviewAsync();
            };
        }

        _seedPreviewTimer.Stop();
        _seedPreviewTimer.Start();
    }

    private async Task UpdateSeedPreviewAsync()
    {
        if (_editTool != ViewerEditTool.SeedFill || _editableImage is null ||
            !TryGetSeedPixel(_seedPreviewPoint, out var seedX, out var seedY))
        {
            ClearSeedPreview();
            return;
        }

        var version = ++_seedPreviewVersion;
        var width = _editableImage.PixelWidth;
        var height = _editableImage.PixelHeight;
        var composed = CopyBgra(ComposeImageForExport());
        int tolerance = _seedTolerance, radius = _seedRadius, expand = _seedExpand;

        var (mask, count) = await Task.Run(() =>
        {
            var region = SeedFill.ComputeMask(composed, width, height, seedX, seedY, tolerance, radius);
            return region.Count > 0 && expand > 0 ? SeedFill.Expand(region.Mask, width, height, expand) : region;
        });

        if (version != _seedPreviewVersion || _editTool != ViewerEditTool.SeedFill || _editableImage is null)
        {
            return;
        }

        RemoveSeedPreviewElement();
        if (count == 0)
        {
            return;
        }

        // Pbgra32 (premultiplied) teal at ~45% so the area underneath stays readable.
        const int alpha = 115;
        byte b = (byte)(212 * alpha / 255), g = (byte)(234 * alpha / 255), r = (byte)(94 * alpha / 255);
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < mask.Length; i++)
        {
            if (mask[i] == 0)
            {
                continue;
            }

            var offset = i * 4;
            pixels[offset] = b;
            pixels[offset + 1] = g;
            pixels[offset + 2] = r;
            pixels[offset + 3] = alpha;
        }

        var preview = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        preview.Freeze();
        var rect = PixelToDisplayRect(new WpfRect(0, 0, width, height));
        var element = new System.Windows.Controls.Image
        {
            Source = preview,
            Width = Math.Max(1, rect.Width),
            Height = Math.Max(1, rect.Height),
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(element, BitmapScalingMode.NearestNeighbor);
        Canvas.SetLeft(element, rect.Left);
        Canvas.SetTop(element, rect.Top);
        AnnotationOverlay.Children.Add(element);
        _seedPreviewElement = element;
    }

    private void RemoveSeedPreviewElement()
    {
        if (_seedPreviewElement is not null)
        {
            AnnotationOverlay.Children.Remove(_seedPreviewElement);
            _seedPreviewElement = null;
        }
    }

    private void ClearSeedPreview()
    {
        _seedPreviewTimer?.Stop();
        _seedPreviewVersion++;
        RemoveSeedPreviewElement();
    }
}
