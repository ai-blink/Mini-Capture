using System.Runtime.InteropServices;
using Cv = OpenCvSharp;

namespace MiniCapture;

// Automatic background removal for the mask tool: the painted mask is the user's hint (inside = probably the subject,
// outside = background) and OpenCV GrabCut decides the real subject outline. OpenCV types stay inside this file.
internal static class BackgroundRemover
{
    private const int MaxWorkSide = 1000;
    private const int GrabCutIterations = 5;

    /// <summary>
    /// Returns the subject as weights (0 = background, 255 = subject, soft edge in between), or null when the hint is
    /// empty, covers the whole image or GrabCut cannot separate anything. <paramref name="keep"/> / <paramref name="remove"/>
    /// are optional refinement strokes (non-zero = this is surely subject / surely background).
    /// </summary>
    public static byte[]? ExtractSubject(byte[] bgra, byte[] hint, int width, int height, byte[]? keep = null, byte[]? remove = null)
    {
        if (bgra.Length != width * height * 4 || hint.Length != width * height ||
            (keep is not null && keep.Length != hint.Length) || (remove is not null && remove.Length != hint.Length))
        {
            return null;
        }

        var bounds = MaskOps.Bounds(hint, width, height);
        if (keep is not null && MaskOps.Bounds(keep, width, height) is { } keepBox)
        {
            bounds = bounds is { } hintBox ? MaskOps.Union(hintBox, keepBox) : keepBox;
        }

        if (bounds is not { } box || MaskOps.Count(hint) == width * height)
        {
            return null;
        }

        // Work on the hint's box plus a margin: far-away pixels are background, and a small image makes GrabCut fast.
        var margin = Math.Max(8, Math.Max(box.Width, box.Height) / 10);
        var left = Math.Max(0, box.X - margin);
        var top = Math.Max(0, box.Y - margin);
        var right = Math.Min(width, box.X + box.Width + margin);
        var bottom = Math.Min(height, box.Y + box.Height + margin);
        var roiWidth = right - left;
        var roiHeight = bottom - top;
        if (roiWidth < 4 || roiHeight < 4)
        {
            return null;
        }

        var scale = Math.Min(1.0, (double)MaxWorkSide / Math.Max(roiWidth, roiHeight));
        var workWidth = Math.Max(4, (int)Math.Round(roiWidth * scale));
        var workHeight = Math.Max(4, (int)Math.Round(roiHeight * scale));

        using var source = new Cv.Mat(roiHeight, roiWidth, Cv.MatType.CV_8UC4);
        for (var y = 0; y < roiHeight; y++)
        {
            Marshal.Copy(bgra, ((top + y) * width + left) * 4, source.Data + y * (int)source.Step(), roiWidth * 4);
        }

        using var hintRoi = CopyRegion(hint, width, left, top, roiWidth, roiHeight);

        using var colorFull = new Cv.Mat();
        Cv.Cv2.CvtColor(source, colorFull, Cv.ColorConversionCodes.BGRA2BGR);
        using var color = new Cv.Mat();
        using var hintWork = new Cv.Mat();
        var workSize = new Cv.Size(workWidth, workHeight);
        Cv.Cv2.Resize(colorFull, color, workSize, 0, 0, Cv.InterpolationFlags.Area);
        Cv.Cv2.Resize(hintRoi, hintWork, workSize, 0, 0, Cv.InterpolationFlags.Nearest);

        // Mask labels: 0 sure background, 2 probable background, 3 probable subject, 1 sure subject.
        // Sure subject = the hint shrunk a little; probable background = a thin band just outside the hint.
        var ring = Math.Max(2, Math.Min(workWidth, workHeight) / 25);
        using var hintBinary = new Cv.Mat();
        Cv.Cv2.Threshold(hintWork, hintBinary, 0, 255, Cv.ThresholdTypes.Binary);
        using var shrink = Cv.Cv2.GetStructuringElement(Cv.MorphShapes.Ellipse, new Cv.Size(ring * 2 + 1, ring * 2 + 1));
        using var core = new Cv.Mat();
        using var wide = new Cv.Mat();
        Cv.Cv2.Erode(hintBinary, core, shrink);
        Cv.Cv2.Dilate(hintBinary, wide, shrink);

        using var labels = new Cv.Mat(workHeight, workWidth, Cv.MatType.CV_8UC1, new Cv.Scalar(0));
        labels.SetTo(new Cv.Scalar(2), wide);
        labels.SetTo(new Cv.Scalar(3), hintBinary);
        labels.SetTo(new Cv.Scalar(1), core);
        if (keep is not null)
        {
            using var keepRoi = CopyRegion(keep, width, left, top, roiWidth, roiHeight);
            using var keepWork = new Cv.Mat();
            Cv.Cv2.Resize(keepRoi, keepWork, workSize, 0, 0, Cv.InterpolationFlags.Nearest);
            labels.SetTo(new Cv.Scalar(1), keepWork);
        }

        if (remove is not null)
        {
            using var removeRoi = CopyRegion(remove, width, left, top, roiWidth, roiHeight);
            using var removeWork = new Cv.Mat();
            Cv.Cv2.Resize(removeRoi, removeWork, workSize, 0, 0, Cv.InterpolationFlags.Nearest);
            labels.SetTo(new Cv.Scalar(0), removeWork);
        }

        if (Cv.Cv2.CountNonZero(hintBinary) == 0 || Cv.Cv2.CountNonZero(wide) == workWidth * workHeight)
        {
            return null;
        }

        using var backgroundModel = new Cv.Mat();
        using var subjectModel = new Cv.Mat();
        Cv.Cv2.GrabCut(color, labels, default, backgroundModel, subjectModel, GrabCutIterations, Cv.GrabCutModes.InitWithMask);

        // Subject = sure + probable subject at working resolution.
        using var isSure = new Cv.Mat();
        using var isProbable = new Cv.Mat();
        using var subjectSmall = new Cv.Mat();
        Cv.Cv2.Compare(labels, new Cv.Scalar(1), isSure, Cv.CmpType.EQ);
        Cv.Cv2.Compare(labels, new Cv.Scalar(3), isProbable, Cv.CmpType.EQ);
        Cv.Cv2.BitwiseOr(isSure, isProbable, subjectSmall);
        if (Cv.Cv2.CountNonZero(subjectSmall) == 0)
        {
            return null;
        }

        // Tidy: drop stray islands and pinholes, but never undo what the user explicitly painted.
        using var keepSmall = keep is null ? null : ResizeRegion(keep, width, left, top, roiWidth, roiHeight, workSize);
        using var removeSmall = remove is null ? null : ResizeRegion(remove, width, left, top, roiWidth, roiHeight, workSize);
        using var tidy = CleanMask(subjectSmall, keepSmall);
        if (keepSmall is not null)
        {
            tidy.SetTo(new Cv.Scalar(255), keepSmall);
        }

        if (removeSmall is not null)
        {
            tidy.SetTo(new Cv.Scalar(0), removeSmall);
        }

        // Back to full resolution, then let the photo itself shape the edge (guided filter) so hair and soft edges survive.
        using var subjectFull = new Cv.Mat();
        Cv.Cv2.Resize(tidy, subjectFull, new Cv.Size(roiWidth, roiHeight), 0, 0, Cv.InterpolationFlags.Linear);
        var rough = new float[roiWidth * roiHeight];
        for (var y = 0; y < roiHeight; y++)
        {
            for (var x = 0; x < roiWidth; x++)
            {
                rough[y * roiWidth + x] = subjectFull.At<byte>(y, x) / 255f;
            }
        }

        var radius = Math.Clamp((int)Math.Round(Math.Max(roiWidth, roiHeight) / 300.0), 2, 10);
        var refined = RefineEdge(source, rough, roiWidth, roiHeight, radius);

        var weights = new byte[width * height];
        for (var y = 0; y < roiHeight; y++)
        {
            for (var x = 0; x < roiWidth; x++)
            {
                var index = (top + y) * width + left + x;
                var value = (int)Math.Round(Math.Clamp(refined[y * roiWidth + x], 0f, 1f) * 255);
                if (keep is not null && keep[index] != 0)
                {
                    value = 255;
                }
                else if (remove is not null && remove[index] != 0)
                {
                    value = 0;
                }

                weights[index] = (byte)value;
            }
        }

        return weights;
    }

    /// <summary>
    /// Turns a soft subject matte (0..1, e.g. from the AI model) into final weights: the photo shapes the edge inside a band
    /// around the matte's 50% line, so a 1024 px network output still follows the real edge of a large photo.
    /// </summary>
    public static byte[]? RefineMatte(byte[] bgra, float[] matte, int width, int height)
    {
        if (bgra.Length != width * height * 4 || matte.Length != width * height)
        {
            return null;
        }

        using var source = new Cv.Mat(height, width, Cv.MatType.CV_8UC4);
        Marshal.Copy(bgra, 0, source.Data, bgra.Length);
        var radius = Math.Clamp((int)Math.Round(Math.Max(width, height) / 300.0), 2, 10);
        var refined = RefineEdge(source, matte, width, height, radius);
        var weights = new byte[width * height];
        for (var i = 0; i < weights.Length; i++)
        {
            weights[i] = (byte)Math.Round(Math.Clamp(refined[i], 0f, 1f) * 255);
        }

        return weights;
    }

    /// <summary>
    /// Model-free "find the main subject": colour-contrast saliency (distance from the image's mean colour, frequency-tuned
    /// saliency, Achanta et al. CVPR 2009, mixed with the distance from the border colour) -> Otsu threshold -> a rough mask
    /// that seeds the same GrabCut + edge pipeline as the loop tool. A heuristic: good for a distinct object on a calm
    /// background, not a semantic segmenter. Null when nothing stands out.
    /// </summary>
    public static byte[]? AutoSubject(byte[] bgra, int width, int height)
    {
        if (bgra.Length != width * height * 4 || width < 8 || height < 8)
        {
            return null;
        }

        using var source = new Cv.Mat(height, width, Cv.MatType.CV_8UC4);
        Marshal.Copy(bgra, 0, source.Data, bgra.Length);
        using var color = new Cv.Mat();
        Cv.Cv2.CvtColor(source, color, Cv.ColorConversionCodes.BGRA2BGR);

        var scale = Math.Min(1.0, 400.0 / Math.Max(width, height));
        var smallSize = new Cv.Size(Math.Max(8, (int)Math.Round(width * scale)), Math.Max(8, (int)Math.Round(height * scale)));
        using var small = new Cv.Mat();
        Cv.Cv2.Resize(color, small, smallSize, 0, 0, Cv.InterpolationFlags.Area);
        using var smallFloat = new Cv.Mat();
        small.ConvertTo(smallFloat, Cv.MatType.CV_32FC3, 1.0 / 255.0);
        using var lab = new Cv.Mat();
        Cv.Cv2.CvtColor(smallFloat, lab, Cv.ColorConversionCodes.BGR2Lab);
        using var blurred = new Cv.Mat();
        Cv.Cv2.GaussianBlur(lab, blurred, new Cv.Size(5, 5), 0);

        var w = blurred.Cols;
        var h = blurred.Rows;
        var mean = Cv.Cv2.Mean(blurred);
        var frame = Math.Max(2, Math.Min(w, h) / 40);
        double borderL = 0, borderA = 0, borderB = 0;
        var borderCount = 0;
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                if (x >= frame && x < w - frame && y >= frame && y < h - frame)
                {
                    continue;
                }

                var pixel = blurred.At<Cv.Vec3f>(y, x);
                borderL += pixel.Item0;
                borderA += pixel.Item1;
                borderB += pixel.Item2;
                borderCount++;
            }
        }

        borderL /= Math.Max(1, borderCount);
        borderA /= Math.Max(1, borderCount);
        borderB /= Math.Max(1, borderCount);

        var saliency = new float[w * h];
        var low = float.MaxValue;
        var high = float.MinValue;
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var pixel = blurred.At<Cv.Vec3f>(y, x);
                var fromMean = Distance(pixel, mean.Val0, mean.Val1, mean.Val2);
                var fromBorder = Distance(pixel, borderL, borderA, borderB);
                var value = 0.4f * fromMean + 0.6f * fromBorder;
                saliency[y * w + x] = value;
                low = Math.Min(low, value);
                high = Math.Max(high, value);
            }
        }

        var range = Math.Max(1e-6f, high - low);
        using var saliency8 = new Cv.Mat(h, w, Cv.MatType.CV_8UC1);
        for (var i = 0; i < saliency.Length; i++)
        {
            saliency8.Set(i / w, i % w, (byte)Math.Round((saliency[i] - low) / range * 255));
        }

        using var rough = new Cv.Mat();
        var otsu = Cv.Cv2.Threshold(saliency8, rough, 0, 255, Cv.ThresholdTypes.Binary | Cv.ThresholdTypes.Otsu);
        if (otsu < 0.15 * 255 || otsu > 0.85 * 255)
        {
            Cv.Cv2.Threshold(saliency8, rough, Math.Clamp(otsu, 0.15 * 255, 0.85 * 255), 255, Cv.ThresholdTypes.Binary);
        }

        using var tidy = CleanMask(rough, null);
        var covered = Cv.Cv2.CountNonZero(tidy);
        if (covered == 0 || covered > smallSize.Width * smallSize.Height * 0.95)
        {
            return null;
        }

        using var fullHint = new Cv.Mat();
        Cv.Cv2.Resize(tidy, fullHint, new Cv.Size(width, height), 0, 0, Cv.InterpolationFlags.Nearest);
        var hint = new byte[width * height];
        Marshal.Copy(fullHint.Data, hint, 0, hint.Length);
        return ExtractSubject(bgra, hint, width, height);
    }

    private static float Distance(Cv.Vec3f pixel, double l, double a, double b)
    {
        var dl = pixel.Item0 - l;
        var da = pixel.Item1 - a;
        var db = pixel.Item2 - b;
        return (float)Math.Sqrt(dl * dl + da * da + db * db);
    }

    // Keeps components at least a fifth of the largest (or touching a keep stroke) and fills holes smaller than 5% of the area.
    private static Cv.Mat CleanMask(Cv.Mat mask, Cv.Mat? keepSmall)
    {
        using var labels = new Cv.Mat();
        using var stats = new Cv.Mat();
        using var centroids = new Cv.Mat();
        var count = Cv.Cv2.ConnectedComponentsWithStats(mask, labels, stats, centroids, Cv.PixelConnectivity.Connectivity4);
        var largest = 0;
        for (var label = 1; label < count; label++)
        {
            largest = Math.Max(largest, stats.At<int>(label, (int)Cv.ConnectedComponentsTypes.Area));
        }

        var result = new Cv.Mat(mask.Size(), Cv.MatType.CV_8UC1, new Cv.Scalar(0));
        if (largest == 0)
        {
            return result;
        }

        var minimum = (int)Math.Ceiling(largest * 0.2);
        var keepLabel = new bool[count];
        for (var label = 1; label < count; label++)
        {
            keepLabel[label] = stats.At<int>(label, (int)Cv.ConnectedComponentsTypes.Area) >= minimum;
        }

        if (keepSmall is not null)
        {
            for (var y = 0; y < mask.Rows; y++)
            {
                for (var x = 0; x < mask.Cols; x++)
                {
                    if (keepSmall.At<byte>(y, x) != 0)
                    {
                        keepLabel[labels.At<int>(y, x)] = true;
                    }
                }
            }
        }

        keepLabel[0] = false;
        var area = 0;
        for (var y = 0; y < mask.Rows; y++)
        {
            for (var x = 0; x < mask.Cols; x++)
            {
                if (keepLabel[labels.At<int>(y, x)])
                {
                    result.Set(y, x, (byte)255);
                    area++;
                }
            }
        }

        // Holes: background components that do not touch the border.
        using var inverse = new Cv.Mat();
        Cv.Cv2.BitwiseNot(result, inverse);
        using var holeLabels = new Cv.Mat();
        using var holeStats = new Cv.Mat();
        using var holeCentroids = new Cv.Mat();
        var holeCount = Cv.Cv2.ConnectedComponentsWithStats(inverse, holeLabels, holeStats, holeCentroids, Cv.PixelConnectivity.Connectivity4);
        var maximumHole = area * 0.05;
        for (var label = 1; label < holeCount; label++)
        {
            var left = holeStats.At<int>(label, (int)Cv.ConnectedComponentsTypes.Left);
            var top = holeStats.At<int>(label, (int)Cv.ConnectedComponentsTypes.Top);
            var width = holeStats.At<int>(label, (int)Cv.ConnectedComponentsTypes.Width);
            var height = holeStats.At<int>(label, (int)Cv.ConnectedComponentsTypes.Height);
            var holeArea = holeStats.At<int>(label, (int)Cv.ConnectedComponentsTypes.Area);
            var touchesBorder = left == 0 || top == 0 || left + width == mask.Cols || top + height == mask.Rows;
            if (touchesBorder || holeArea > maximumHole)
            {
                continue;
            }

            for (var y = top; y < top + height; y++)
            {
                for (var x = left; x < left + width; x++)
                {
                    if (holeLabels.At<int>(y, x) == label)
                    {
                        result.Set(y, x, (byte)255);
                    }
                }
            }
        }

        return result;
    }

    // Guided-filter soft edge inside a band around the mask boundary, processed in horizontal strips so large photos stay cheap.
    private static float[] RefineEdge(Cv.Mat bgra, float[] rough, int width, int height, int radius)
    {
        var refined = (float[])rough.Clone();
        var halo = radius * 3 + 2;
        const int strip = 256;
        var band = radius + 1;
        using var color = new Cv.Mat();
        Cv.Cv2.CvtColor(bgra, color, Cv.ColorConversionCodes.BGRA2BGR);
        for (var start = 0; start < height; start += strip)
        {
            var coreBottom = Math.Min(height, start + strip);
            var rowTop = Math.Max(0, start - halo);
            var rowBottom = Math.Min(height, coreBottom + halo);
            var rows = rowBottom - rowTop;

            // Boundary of the binarised rough mask inside this strip (with its halo).
            using var binary = new Cv.Mat(rows, width, Cv.MatType.CV_8UC1);
            var hasBoundary = false;
            for (var y = 0; y < rows; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    binary.Set(y, x, (byte)(rough[(rowTop + y) * width + x] >= 0.5f ? 255 : 0));
                }
            }

            using var eroded = new Cv.Mat();
            Cv.Cv2.Erode(binary, eroded, null);
            using var edge = new Cv.Mat();
            Cv.Cv2.Subtract(binary, eroded, edge);
            using var dilatedInverse = new Cv.Mat();
            Cv.Cv2.Dilate(binary, dilatedInverse, null);
            using var outerEdge = new Cv.Mat();
            Cv.Cv2.Subtract(dilatedInverse, binary, outerEdge);
            using var boundary = new Cv.Mat();
            Cv.Cv2.BitwiseOr(edge, outerEdge, boundary);
            hasBoundary = Cv.Cv2.CountNonZero(boundary) > 0;
            if (!hasBoundary)
            {
                continue;
            }

            using var notBoundary = new Cv.Mat();
            Cv.Cv2.BitwiseNot(boundary, notBoundary);
            using var distance = new Cv.Mat();
            Cv.Cv2.DistanceTransform(notBoundary, distance, Cv.DistanceTypes.L2, Cv.DistanceTransformMasks.Mask3);

            var red = new float[width * rows];
            var green = new float[width * rows];
            var blue = new float[width * rows];
            var p = new float[width * rows];
            for (var y = 0; y < rows; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var pixel = color.At<Cv.Vec3b>(rowTop + y, x);
                    var index = y * width + x;
                    blue[index] = pixel.Item0 / 255f;
                    green[index] = pixel.Item1 / 255f;
                    red[index] = pixel.Item2 / 255f;
                    p[index] = rough[(rowTop + y) * width + x];
                }
            }

            var filtered = GuidedFilter.FilterColor(red, green, blue, p, width, rows, radius, 1e-4f);
            for (var y = start; y < coreBottom; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var local = (y - rowTop) * width + x;
                    var weight = Math.Clamp(band - distance.At<float>(y - rowTop, x), 0f, 1f);
                    if (weight <= 0f)
                    {
                        continue;
                    }

                    var original = rough[y * width + x];
                    refined[y * width + x] = original + (Math.Clamp(filtered[local], 0f, 1f) - original) * weight;
                }
            }
        }

        return refined;
    }

    private static Cv.Mat ResizeRegion(byte[] plane, int width, int left, int top, int regionWidth, int regionHeight, Cv.Size workSize)
    {
        using var region = CopyRegion(plane, width, left, top, regionWidth, regionHeight);
        var resized = new Cv.Mat();
        Cv.Cv2.Resize(region, resized, workSize, 0, 0, Cv.InterpolationFlags.Nearest);
        return resized;
    }

    private static Cv.Mat CopyRegion(byte[] plane, int width, int left, int top, int regionWidth, int regionHeight)
    {
        var region = new Cv.Mat(regionHeight, regionWidth, Cv.MatType.CV_8UC1);
        for (var y = 0; y < regionHeight; y++)
        {
            Marshal.Copy(plane, (top + y) * width + left, region.Data + y * (int)region.Step(), regionWidth);
        }

        return region;
    }
}
