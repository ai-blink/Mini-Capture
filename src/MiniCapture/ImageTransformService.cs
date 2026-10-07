using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MiniCapture;

/// <summary>Whole-image flips and resize (UX rework S2c-1). Pure: no window state, so it is unit-tested directly.</summary>
internal static class ImageTransformService
{
    public const int MaxSide = 16384;

    public static BitmapSource Flip(BitmapSource source, bool horizontal)
    {
        var flipped = new TransformedBitmap(source, horizontal ? new ScaleTransform(-1, 1) : new ScaleTransform(1, -1));
        flipped.Freeze();
        return flipped;
    }

    /// <summary>Resizes to exactly <paramref name="width"/> x <paramref name="height"/> pixels (96 dpi). <paramref name="sharp"/> = nearest neighbour for pixel art.</summary>
    public static BitmapSource Resize(BitmapSource source, int width, int height, bool sharp)
    {
        if (width < 1 || height < 1 || width > MaxSide || height > MaxSide)
        {
            throw new ArgumentOutOfRangeException(nameof(width), $"Size must be 1..{MaxSide} pixels.");
        }

        if (sharp)
        {
            return ResizeNearest(source, width, height);
        }

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(source, new Rect(0, 0, width, height));
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    // Exact copy of the nearest source pixel: WPF's NearestNeighbor mode still blends at non-integer ratios.
    private static BitmapSource ResizeNearest(BitmapSource source, int width, int height)
    {
        var bgra = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        var sourceWidth = bgra.PixelWidth;
        var sourceHeight = bgra.PixelHeight;
        var sourcePixels = new byte[sourceWidth * sourceHeight * 4];
        bgra.CopyPixels(sourcePixels, sourceWidth * 4, 0);

        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var sourceY = Math.Min(sourceHeight - 1, (int)((y + 0.5) * sourceHeight / height));
            for (var x = 0; x < width; x++)
            {
                var sourceX = Math.Min(sourceWidth - 1, (int)((x + 0.5) * sourceWidth / width));
                Buffer.BlockCopy(sourcePixels, ((sourceY * sourceWidth) + sourceX) * 4, pixels, ((y * width) + x) * 4, 4);
            }
        }

        var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        result.Freeze();
        return result;
    }

    /// <summary>Merges <paramref name="piece"/> onto <paramref name="baseImage"/>: centre in base-image pixels, scale 1 = piece's own pixel size, angle in degrees, opacity 0..1.</summary>
    public static BitmapSource Overlay(BitmapSource baseImage, BitmapSource piece, double centerX, double centerY, double scale, double angleDegrees, double opacity, bool sharp)
    {
        var width = baseImage.PixelWidth;
        var height = baseImage.PixelHeight;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, sharp ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(baseImage, new Rect(0, 0, width, height));
            context.PushTransform(new TranslateTransform(centerX, centerY));
            context.PushTransform(new RotateTransform(angleDegrees));
            context.PushOpacity(Math.Clamp(opacity, 0, 1));
            var pieceWidth = piece.PixelWidth * scale;
            var pieceHeight = piece.PixelHeight * scale;
            context.DrawImage(piece, new Rect(-pieceWidth / 2, -pieceHeight / 2, pieceWidth, pieceHeight));
            context.Pop();
            context.Pop();
            context.Pop();
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }
}
