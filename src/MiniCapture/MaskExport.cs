using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfColor = System.Windows.Media.Color;

namespace MiniCapture;

/// <summary>
/// Pure mask actions on straight-alpha Bgra32 buffers. <c>weights</c> is a mask (0 = untouched, 255 = fully affected,
/// anything between = soft edge from <see cref="MaskOps.Feather"/>) with one byte per pixel of the image.
/// </summary>
internal static class MaskExport
{
    /// <summary>Paints <paramref name="color"/> at <paramref name="alpha"/> scaled by each pixel's weight.</summary>
    public static void FillWeighted(byte[] bgra, byte[] weights, WpfColor color, byte alpha)
    {
        for (var index = 0; index < weights.Length; index++)
        {
            var weight = weights[index];
            if (weight == 0)
            {
                continue;
            }

            var offset = index * 4;
            var source = alpha / 255.0 * weight / 255.0;
            var backdropAlpha = bgra[offset + 3] / 255.0;
            var outAlpha = source + backdropAlpha * (1 - source);
            if (outAlpha <= 0)
            {
                continue;
            }

            bgra[offset] = Mix(color.B, bgra[offset], source, backdropAlpha, outAlpha);
            bgra[offset + 1] = Mix(color.G, bgra[offset + 1], source, backdropAlpha, outAlpha);
            bgra[offset + 2] = Mix(color.R, bgra[offset + 2], source, backdropAlpha, outAlpha);
            bgra[offset + 3] = (byte)Math.Clamp((int)Math.Round(outAlpha * 255), 0, 255);
        }
    }

    /// <summary>Multiplies alpha by (1 - weight): full weight erases the pixel, partial weight fades it.</summary>
    public static void MakeTransparent(byte[] bgra, byte[] weights)
    {
        for (var index = 0; index < weights.Length; index++)
        {
            if (weights[index] == 0)
            {
                continue;
            }

            var offset = index * 4 + 3;
            bgra[offset] = (byte)Math.Clamp((int)Math.Round(bgra[offset] * (255 - weights[index]) / 255.0), 0, 255);
        }
    }

    /// <summary>Replaces pixels with the same-sized <paramref name="patch"/> (e.g. a mosaic of the whole image) by weight.</summary>
    public static void BlendByMask(byte[] bgra, byte[] patch, byte[] weights)
    {
        for (var index = 0; index < weights.Length; index++)
        {
            var weight = weights[index];
            if (weight == 0)
            {
                continue;
            }

            var offset = index * 4;
            for (var channel = 0; channel < 4; channel++)
            {
                bgra[offset + channel] = (byte)Math.Clamp(
                    (int)Math.Round((bgra[offset + channel] * (255 - weight) + patch[offset + channel] * weight) / 255.0), 0, 255);
            }
        }
    }

    /// <summary>
    /// Crops <paramref name="bounds"/> out of the image; pixels keep their alpha scaled by the mask weight, so everything
    /// outside the mask is transparent. Fully transparent pixels are zeroed: their colour would otherwise stay readable
    /// in the copied data although the user hid it.
    /// </summary>
    public static byte[] CropToMask(byte[] bgra, byte[] weights, int width, Int32Rect bounds)
    {
        var result = new byte[bounds.Width * bounds.Height * 4];
        for (var y = 0; y < bounds.Height; y++)
        {
            for (var x = 0; x < bounds.Width; x++)
            {
                var source = (bounds.Y + y) * width + bounds.X + x;
                var target = (y * bounds.Width + x) * 4;
                var alpha = (byte)Math.Clamp((int)Math.Round(bgra[source * 4 + 3] * weights[source] / 255.0), 0, 255);
                if (alpha == 0)
                {
                    continue;
                }

                Array.Copy(bgra, source * 4, result, target, 3);
                result[target + 3] = alpha;
            }
        }

        return result;
    }

    /// <summary>Encodes the mask as an 8-bit grayscale PNG (255 = inside).</summary>
    public static byte[] EncodeMaskGray8(byte[] weights, int width, int height)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, weights, width);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static byte Mix(byte source, byte backdrop, double sourceAlpha, double backdropAlpha, double outAlpha) =>
        (byte)Math.Clamp((int)Math.Round((source * sourceAlpha + backdrop * backdropAlpha * (1 - sourceAlpha)) / outAlpha), 0, 255);
}
