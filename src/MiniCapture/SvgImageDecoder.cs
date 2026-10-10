using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;
using Svg.Skia;

namespace MiniCapture;

/// <summary>Renders an SVG file to a bitmap once (Svg.Skia); the viewer then treats it like any other image.</summary>
internal static class SvgImageDecoder
{
    public const int MinLongSide = 1024;
    public const int MaxLongSide = 4096;

    public static bool IsSvgPath(string? path) =>
        string.Equals(Path.GetExtension(path), ".svg", StringComparison.OrdinalIgnoreCase);

    /// <param name="longSide">Target length of the longer side in pixels; null = the SVG's own size clamped to 1024..4096.</param>
    public static BitmapSource Decode(string path, int? longSide = null)
    {
        try
        {
            using var svg = new SKSvg();
            using var picture = svg.Load(path) ?? throw new NotSupportedException("The SVG file has no drawable content.");
            var bounds = picture.CullRect;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                throw new NotSupportedException("The SVG file has no size.");
            }

            var natural = Math.Max(bounds.Width, bounds.Height);
            var target = longSide ?? (int)Math.Round(Math.Clamp(natural, MinLongSide, MaxLongSide));
            var scale = target / natural;
            var width = Math.Max(1, (int)Math.Round(bounds.Width * scale));
            var height = Math.Max(1, (int)Math.Round(bounds.Height * scale));

            using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Scale(scale);
                canvas.Translate(-bounds.Left, -bounds.Top);
                canvas.DrawPicture(picture);
            }

            var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, bitmap.GetPixels(), bitmap.ByteCount, bitmap.RowBytes);
            result.Freeze();
            return result;
        }
        catch (Exception ex) when (ex is not NotSupportedException and not IOException and not UnauthorizedAccessException)
        {
            throw new NotSupportedException($"Cannot render the SVG file: {ex.Message}", ex);
        }
    }
}
