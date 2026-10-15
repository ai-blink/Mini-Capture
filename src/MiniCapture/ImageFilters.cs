using System.Runtime.InteropServices;
using Cv = OpenCvSharp;

namespace MiniCapture;

internal enum ImageFilterKind
{
    GaussianBlur,
    MotionBlur,
    Sharpen,
    Pixelate,
    Noise,
    Denoise,
    Grayscale,
    Sepia,
    Invert,
    Vignette
}

// Filter effects on a straight-alpha BGRA buffer. A filter result is blended into the original by an optional weight map
// (0 = keep the original, 255 = fully filtered), so a selection with a soft edge fades the effect in. Sizes are given in
// image pixels and multiplied by `scale`, so a preview computed on a reduced copy looks like the full-size result.
// OpenCV types stay inside this file.
internal static class ImageFilters
{
    /// <summary>Maximum slider value of the "amount" setting.</summary>
    public const int MaxAmount = 100;

    public static byte[] Apply(byte[] bgra, int width, int height, ImageFilterKind kind, int amount, int angleDegrees, byte[]? weights, double scale = 1.0)
    {
        if (width < 1 || height < 1 || bgra.Length != width * height * 4 || (weights is not null && weights.Length != width * height))
        {
            return (byte[])bgra.Clone();
        }

        amount = Math.Clamp(amount, 1, MaxAmount);
        if (kind is ImageFilterKind.Noise or ImageFilterKind.Grayscale or ImageFilterKind.Sepia or ImageFilterKind.Invert or ImageFilterKind.Vignette)
        {
            return Blend(bgra, ColorEffect(bgra, width, height, kind, amount), weights);
        }

        // Averaging filters must not pull the colour of fully transparent pixels into their neighbours: work on premultiplied colour.
        var premultiply = kind is ImageFilterKind.GaussianBlur or ImageFilterKind.MotionBlur or ImageFilterKind.Pixelate && HasTransparency(bgra);
        using var source = new Cv.Mat(height, width, Cv.MatType.CV_8UC4);
        Marshal.Copy(premultiply ? Premultiplied(bgra, true) : bgra, 0, source.Data, bgra.Length);
        using var result = new Cv.Mat();
        switch (kind)
        {
            case ImageFilterKind.GaussianBlur:
                Cv.Cv2.GaussianBlur(source, result, new Cv.Size(0, 0), Math.Max(0.3, amount * scale / 2.0));
                break;
            case ImageFilterKind.MotionBlur:
                MotionBlur(source, result, Math.Max(1, (int)Math.Round(amount * scale)), angleDegrees);
                break;
            case ImageFilterKind.Sharpen:
                Sharpen(source, result, amount / 50.0, Math.Max(0.5, 1.5 * scale));
                break;
            case ImageFilterKind.Denoise:
                Denoise(source, result, Math.Max(1, (int)Math.Round(amount / 10.0 * Math.Max(0.5, scale))), amount);
                break;
            default:
                Pixelate(source, result, Math.Max(scale < 1.0 ? 1 : 2, (int)Math.Round(amount * scale)));
                break;
        }

        var filtered = new byte[bgra.Length];
        Marshal.Copy(result.Data, filtered, 0, filtered.Length);
        if (premultiply)
        {
            filtered = Premultiplied(filtered, false);
        }

        if (kind is ImageFilterKind.Sharpen or ImageFilterKind.Denoise)
        {
            // Sharpening is a colour effect: keep each pixel's own transparency.
            for (var i = 3; i < filtered.Length; i += 4)
            {
                filtered[i] = bgra[i];
            }
        }

        return Blend(bgra, filtered, weights);
    }

    /// <summary>
    /// Full pipeline for one preview or final render: optionally shrinks the image to <paramref name="maxSide"/> (0 = full size),
    /// feathers the selection edge (in full-size pixels) and applies the filter. Returns the result and its size.
    /// </summary>
    public static (byte[] Pixels, int Width, int Height) Render(
        byte[] bgra, int width, int height, ImageFilterKind kind, int amount, int angleDegrees, int featherPixels, byte[]? selection, int maxSide)
    {
        var pixels = bgra;
        var weights = selection;
        int outWidth = width, outHeight = height;
        var scale = 1.0;
        if (maxSide > 0 && Math.Max(width, height) > maxSide)
        {
            scale = (double)maxSide / Math.Max(width, height);
            outWidth = Math.Max(1, (int)Math.Round(width * scale));
            outHeight = Math.Max(1, (int)Math.Round(height * scale));
            pixels = Resize(bgra, width, height, outWidth, outHeight, 4);
            weights = selection is null ? null : Resize(selection, width, height, outWidth, outHeight, 1);
        }

        if (weights is not null && featherPixels > 0)
        {
            weights = MaskOps.Feather(weights, outWidth, outHeight, Math.Max(1, (int)Math.Round(featherPixels * scale)));
        }

        return (Apply(pixels, outWidth, outHeight, kind, amount, angleDegrees, weights, scale), outWidth, outHeight);
    }

    private static byte[] Resize(byte[] data, int width, int height, int newWidth, int newHeight, int channels)
    {
        using var source = new Cv.Mat(height, width, channels == 4 ? Cv.MatType.CV_8UC4 : Cv.MatType.CV_8UC1);
        Marshal.Copy(data, 0, source.Data, data.Length);
        using var resized = new Cv.Mat();
        Cv.Cv2.Resize(source, resized, new Cv.Size(newWidth, newHeight), 0, 0, Cv.InterpolationFlags.Area);
        var output = new byte[newWidth * newHeight * channels];
        Marshal.Copy(resized.Data, output, 0, output.Length);
        return output;
    }

    private static void MotionBlur(Cv.Mat source, Cv.Mat result, int length, int angleDegrees)
    {
        if (length < 2)
        {
            source.CopyTo(result);
            return;
        }

        var size = length % 2 == 0 ? length + 1 : length;
        using var kernel = new Cv.Mat(size, size, Cv.MatType.CV_32FC1, Cv.Scalar.All(0));
        var radians = angleDegrees * Math.PI / 180.0;
        var half = size / 2;
        var dx = (int)Math.Round(Math.Cos(radians) * half);
        var dy = (int)Math.Round(-Math.Sin(radians) * half);
        Cv.Cv2.Line(kernel, new Cv.Point(half - dx, half - dy), new Cv.Point(half + dx, half + dy), Cv.Scalar.All(1), 1);
        var sum = Cv.Cv2.Sum(kernel).Val0;
        using var normalised = new Cv.Mat();
        kernel.ConvertTo(normalised, Cv.MatType.CV_32FC1, 1.0 / Math.Max(1e-6, sum));
        Cv.Cv2.Filter2D(source, result, -1, normalised, null, 0, Cv.BorderTypes.Reflect101);
    }

    // Unsharp mask: source + k * (source - blurred).
    private static void Sharpen(Cv.Mat source, Cv.Mat result, double strength, double sigma)
    {
        using var blurred = new Cv.Mat();
        Cv.Cv2.GaussianBlur(source, blurred, new Cv.Size(0, 0), sigma);
        Cv.Cv2.AddWeighted(source, 1 + strength, blurred, -strength, 0, result);
    }

    // Edge-preserving smoothing on the colour channels; transparency is restored by the caller.
    private static void Denoise(Cv.Mat source, Cv.Mat result, int radius, int amount)
    {
        using var bgr = new Cv.Mat();
        Cv.Cv2.CvtColor(source, bgr, Cv.ColorConversionCodes.BGRA2BGR);
        using var smooth = new Cv.Mat();
        Cv.Cv2.BilateralFilter(bgr, smooth, Math.Clamp(radius * 2 + 1, 3, 15), 20 + amount, 3 + radius);
        Cv.Cv2.CvtColor(smooth, result, Cv.ColorConversionCodes.BGR2BGRA);
    }

    // Per-pixel colour effects on straight-alpha BGRA. `amount` is a percentage (noise: grain strength) and each pixel keeps its alpha.
    private static byte[] ColorEffect(byte[] bgra, int width, int height, ImageFilterKind kind, int amount)
    {
        var output = new byte[bgra.Length];
        var mix = amount / 100.0;
        var random = new Random(12345);
        var sigma = amount * 0.8;
        var cx = (width - 1) / 2.0;
        var cy = (height - 1) / 2.0;
        var maxDistance = Math.Max(1.0, Math.Sqrt(cx * cx + cy * cy));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                double b = bgra[offset], g = bgra[offset + 1], r = bgra[offset + 2];
                double nb, ng, nr;
                switch (kind)
                {
                    case ImageFilterKind.Noise:
                        // Same grain on all channels (monochrome noise) reads as film grain rather than colour speckle.
                        var grain = (random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5) * 2 * sigma;
                        nb = b + grain;
                        ng = g + grain;
                        nr = r + grain;
                        break;
                    case ImageFilterKind.Grayscale:
                        var luma = 0.114 * b + 0.587 * g + 0.299 * r;
                        nb = b + (luma - b) * mix;
                        ng = g + (luma - g) * mix;
                        nr = r + (luma - r) * mix;
                        break;
                    case ImageFilterKind.Sepia:
                        var sr = 0.393 * r + 0.769 * g + 0.189 * b;
                        var sg = 0.349 * r + 0.686 * g + 0.168 * b;
                        var sb = 0.272 * r + 0.534 * g + 0.131 * b;
                        nb = b + (sb - b) * mix;
                        ng = g + (sg - g) * mix;
                        nr = r + (sr - r) * mix;
                        break;
                    case ImageFilterKind.Invert:
                        nb = b + (255 - 2 * b) * mix;
                        ng = g + (255 - 2 * g) * mix;
                        nr = r + (255 - 2 * r) * mix;
                        break;
                    default:
                        // Vignette: no change inside the inner half of the radius, then darkens smoothly to the corners.
                        var dx = x - cx;
                        var dy = y - cy;
                        var t = Math.Clamp((Math.Sqrt(dx * dx + dy * dy) / maxDistance - 0.5) / 0.5, 0, 1);
                        var factor = 1 - mix * t * t * (3 - 2 * t);
                        nb = b * factor;
                        ng = g * factor;
                        nr = r * factor;
                        break;
                }

                output[offset] = (byte)Math.Clamp((int)Math.Round(nb), 0, 255);
                output[offset + 1] = (byte)Math.Clamp((int)Math.Round(ng), 0, 255);
                output[offset + 2] = (byte)Math.Clamp((int)Math.Round(nr), 0, 255);
                output[offset + 3] = bgra[offset + 3];
            }
        }

        return output;
    }

    private static void Pixelate(Cv.Mat source, Cv.Mat result, int block)
    {
        var smallWidth = Math.Max(1, (source.Cols + block - 1) / block);
        var smallHeight = Math.Max(1, (source.Rows + block - 1) / block);
        using var small = new Cv.Mat();
        Cv.Cv2.Resize(source, small, new Cv.Size(smallWidth, smallHeight), 0, 0, Cv.InterpolationFlags.Area);
        Cv.Cv2.Resize(small, result, new Cv.Size(source.Cols, source.Rows), 0, 0, Cv.InterpolationFlags.Nearest);
    }

    private static bool HasTransparency(byte[] bgra)
    {
        for (var i = 3; i < bgra.Length; i += 4)
        {
            if (bgra[i] != 255)
            {
                return true;
            }
        }

        return false;
    }

    // Straight <-> premultiplied alpha (rounded); un-premultiplying a fully transparent pixel gives black.
    private static byte[] Premultiplied(byte[] source, bool forward)
    {
        var output = new byte[source.Length];
        for (var i = 0; i < source.Length; i += 4)
        {
            var alpha = source[i + 3];
            output[i + 3] = alpha;
            for (var c = 0; c < 3; c++)
            {
                output[i + c] = forward
                    ? (byte)((source[i + c] * alpha + 127) / 255)
                    : alpha == 0 ? (byte)0 : (byte)Math.Min(255, (source[i + c] * 255 + alpha / 2) / alpha);
            }
        }

        return output;
    }

    private static byte[] Blend(byte[] original, byte[] filtered, byte[]? weights)
    {
        if (weights is null)
        {
            return filtered;
        }

        var output = new byte[original.Length];
        for (var pixel = 0; pixel < weights.Length; pixel++)
        {
            var weight = weights[pixel];
            var offset = pixel * 4;
            if (weight == 0)
            {
                Array.Copy(original, offset, output, offset, 4);
            }
            else if (weight == 255)
            {
                Array.Copy(filtered, offset, output, offset, 4);
            }
            else
            {
                for (var channel = 0; channel < 4; channel++)
                {
                    output[offset + channel] = (byte)((original[offset + channel] * (255 - weight) + filtered[offset + channel] * weight + 127) / 255);
                }
            }
        }

        return output;
    }
}
