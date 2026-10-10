using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MiniCapture;

/// <summary>One picture layer above the background (UX rework S4). Immutable so undo snapshots can share it.</summary>
internal sealed record ImageLayer(Guid Id, string Name, BitmapSource Image, int X, int Y, double Opacity, bool Visible, bool Locked)
{
    public const int MaxLayers = 20;

    public int Right => X + Image.PixelWidth;

    public int Bottom => Y + Image.PixelHeight;
}

/// <summary>Pure layer maths: build a layer from a floating piece, flatten, reorder, duplicate and merge. Everything is in image pixels.</summary>
internal static class ImageLayerOps
{
    /// <summary>The smallest rectangle holding every pixel with alpha &gt; 0, or null when the image is fully transparent.</summary>
    public static Int32Rect? OpaqueBounds(BitmapSource image)
    {
        var source = image.Format == PixelFormats.Pbgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        var width = source.PixelWidth;
        var height = source.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        source.CopyPixels(pixels, stride, 0);

        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (var y = 0; y < height; y++)
        {
            var row = y * stride;
            for (var x = 0; x < width; x++)
            {
                if (pixels[row + (x * 4) + 3] == 0)
                {
                    continue;
                }

                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        }

        return maxX < 0 ? null : new Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    /// <summary>Renders a floating piece (centre, scale, angle as in the piece UI) on a transparent canvas and keeps only the painted rectangle.</summary>
    public static ImageLayer? FromPiece(int canvasWidth, int canvasHeight, BitmapSource piece, double centerX, double centerY, double scale, double angleDegrees, double opacity, bool sharp, string name)
    {
        var empty = BitmapSource.Create(canvasWidth, canvasHeight, 96, 96, PixelFormats.Pbgra32, null, new byte[canvasWidth * canvasHeight * 4], canvasWidth * 4);
        var rendered = ImageTransformService.Overlay(empty, piece, centerX, centerY, scale, angleDegrees, 1, sharp);
        if (OpaqueBounds(rendered) is not { } bounds)
        {
            return null;
        }

        return new ImageLayer(Guid.NewGuid(), name, CopyRegion(rendered, bounds), bounds.X, bounds.Y, Math.Clamp(opacity, 0, 1), true, false);
    }

    /// <summary>The background with every visible layer drawn in order (bottom first) at its own opacity.</summary>
    public static BitmapSource Flatten(BitmapSource background, IReadOnlyList<ImageLayer> layers)
    {
        var width = background.PixelWidth;
        var height = background.PixelHeight;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(background, new Rect(0, 0, width, height));
            DrawLayers(context, layers, 0, 0);
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    /// <summary>Moves a layer up (+1, towards the top of the stack) or down (-1); returns the same list when it cannot move.</summary>
    public static IReadOnlyList<ImageLayer> Move(IReadOnlyList<ImageLayer> layers, int index, int delta)
    {
        var target = index + delta;
        if (index < 0 || index >= layers.Count || target < 0 || target >= layers.Count || delta == 0)
        {
            return layers;
        }

        var list = layers.ToList();
        (list[index], list[target]) = (list[target], list[index]);
        return list;
    }

    /// <summary>A copy placed 12 px down-right so it is visible next to the original.</summary>
    public static ImageLayer Duplicate(ImageLayer layer, string name) =>
        layer with { Id = Guid.NewGuid(), Name = name, X = layer.X + 12, Y = layer.Y + 12, Locked = false };

    /// <summary>Draws <paramref name="upper"/> (with its opacity) onto <paramref name="lower"/> over their union; both opacities are baked into the pixels (the result is opaque, keeping the lower layer's name and lock).</summary>
    public static ImageLayer MergeDown(ImageLayer lower, ImageLayer upper)
    {
        var left = Math.Min(lower.X, upper.X);
        var top = Math.Min(lower.Y, upper.Y);
        var right = Math.Max(lower.Right, upper.Right);
        var bottom = Math.Max(lower.Bottom, upper.Bottom);
        var width = right - left;
        var height = bottom - top;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushOpacity(Math.Clamp(lower.Opacity, 0, 1));
            context.DrawImage(lower.Image, new Rect(lower.X - left, lower.Y - top, lower.Image.PixelWidth, lower.Image.PixelHeight));
            context.Pop();
            if (upper.Visible)
            {
                context.PushOpacity(Math.Clamp(upper.Opacity, 0, 1));
                context.DrawImage(upper.Image, new Rect(upper.X - left, upper.Y - top, upper.Image.PixelWidth, upper.Image.PixelHeight));
                context.Pop();
            }
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return lower with { Image = target, X = left, Y = top, Opacity = 1 };
    }

    /// <summary>Draws the visible layers into an existing drawing context, shifted by (<paramref name="offsetX"/>, <paramref name="offsetY"/>).</summary>
    public static void DrawLayers(DrawingContext context, IReadOnlyList<ImageLayer> layers, double offsetX, double offsetY)
    {
        foreach (var layer in layers)
        {
            if (!layer.Visible)
            {
                continue;
            }

            context.PushOpacity(Math.Clamp(layer.Opacity, 0, 1));
            context.DrawImage(layer.Image, new Rect(layer.X + offsetX, layer.Y + offsetY, layer.Image.PixelWidth, layer.Image.PixelHeight));
            context.Pop();
        }
    }

    private static BitmapSource CopyRegion(BitmapSource source, Int32Rect region)
    {
        var stride = region.Width * 4;
        var pixels = new byte[stride * region.Height];
        new CroppedBitmap(source, region).CopyPixels(pixels, stride, 0);
        var copy = BitmapSource.Create(region.Width, region.Height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        copy.Freeze();
        return copy;
    }
}
