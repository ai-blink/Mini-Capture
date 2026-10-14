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

        // Subject = sure + probable subject, softened a little so the cut-out edge is not a staircase.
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

        using var subjectFull = new Cv.Mat();
        Cv.Cv2.Resize(subjectSmall, subjectFull, new Cv.Size(roiWidth, roiHeight), 0, 0, Cv.InterpolationFlags.Linear);
        using var soft = new Cv.Mat();
        Cv.Cv2.GaussianBlur(subjectFull, soft, new Cv.Size(5, 5), 0);

        var weights = new byte[width * height];
        for (var y = 0; y < roiHeight; y++)
        {
            Marshal.Copy(soft.Data + y * (int)soft.Step(), weights, (top + y) * width + left, roiWidth);
        }

        return weights;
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
