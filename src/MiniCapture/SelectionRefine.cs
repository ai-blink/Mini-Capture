using System.Runtime.InteropServices;
using Cv = OpenCvSharp;

namespace MiniCapture;

// Edge clean-up for a selection mask (0 = outside, 255 = inside): grow, shrink and smooth by a radius in pixels.
// Each call returns a new 0/255 mask; OpenCV types stay inside this file.
internal static class SelectionRefine
{
    public const int MaxRadius = 60;

    /// <summary>Grows the selection outwards by <paramref name="radius"/> pixels (round brush shape).</summary>
    public static byte[] Grow(byte[] mask, int width, int height, int radius) =>
        Morph(mask, width, height, radius, grow: true);

    /// <summary>Shrinks the selection inwards by <paramref name="radius"/> pixels.</summary>
    public static byte[] Shrink(byte[] mask, int width, int height, int radius) =>
        Morph(mask, width, height, radius, grow: false);

    /// <summary>Rounds corners and drops specks: <paramref name="radius"/> passes of a 3x3 median filter.</summary>
    public static byte[] Smooth(byte[] mask, int width, int height, int radius)
    {
        radius = Math.Clamp(radius, 1, MaxRadius);
        if (mask.Length != width * height || width < 1 || height < 1)
        {
            return (byte[])mask.Clone();
        }

        using var source = ToMat(mask, width, height);
        var current = source;
        Cv.Mat? previous = null;
        for (var pass = 0; pass < radius; pass++)
        {
            var next = new Cv.Mat();
            Cv.Cv2.MedianBlur(current, next, 3);
            previous?.Dispose();
            previous = next;
            current = next;
        }

        var smoothed = FromMat(current);
        previous?.Dispose();
        return smoothed;
    }

    private static byte[] Morph(byte[] mask, int width, int height, int radius, bool grow)
    {
        radius = Math.Clamp(radius, 1, MaxRadius);
        if (mask.Length != width * height || width < 1 || height < 1)
        {
            return (byte[])mask.Clone();
        }

        using var source = ToMat(mask, width, height);
        using var kernel = Cv.Cv2.GetStructuringElement(Cv.MorphShapes.Ellipse, new Cv.Size(radius * 2 + 1, radius * 2 + 1));
        using var result = new Cv.Mat();
        if (grow)
        {
            Cv.Cv2.Dilate(source, result, kernel);
        }
        else
        {
            // Beyond the image border counts as inside, so a selection touching the edge is not eaten from that side.
            Cv.Cv2.Erode(source, result, kernel, null, 1, Cv.BorderTypes.Constant, new Cv.Scalar(255));
        }

        return FromMat(result);
    }

    private static Cv.Mat ToMat(byte[] mask, int width, int height)
    {
        var mat = new Cv.Mat(height, width, Cv.MatType.CV_8UC1);
        // A mask may hold 1 (older code) or 255; normalise to 0 / 255.
        var normalised = new byte[mask.Length];
        for (var i = 0; i < mask.Length; i++)
        {
            normalised[i] = mask[i] != 0 ? (byte)255 : (byte)0;
        }

        Marshal.Copy(normalised, 0, mat.Data, normalised.Length);
        return mat;
    }

    private static byte[] FromMat(Cv.Mat mat)
    {
        var output = new byte[mat.Rows * mat.Cols];
        Marshal.Copy(mat.Data, output, 0, output.Length);
        return output;
    }
}
