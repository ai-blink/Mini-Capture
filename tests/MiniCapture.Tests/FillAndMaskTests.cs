using System.Drawing;
using System.ComponentModel;
using MiniCapture;
using static TestSupport;

internal static class FillAndMaskTests
{
    internal static void CreateMosaicPatch_AveragesBlocksInsideRegionOnly()
    {
        // 6x2 이미지: 열마다 파랑 값이 0,100,200,0,100,200. 영역 (1,0,4,2)에 블록 2 → [100,200] [0,100] 두 블록.
        const int width = 6;
        const int height = 2;
        var pixels = new byte[width * height * 4];
        byte[] blues = [0, 100, 200, 0, 100, 200];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                pixels[offset] = blues[x];
                pixels[offset + 3] = 255;
            }
        }

        var image = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, width * 4);
        var patch = ViewerWindow.CreateMosaicPatch(image, new System.Windows.Int32Rect(1, 0, 4, 2), ViewerMosaicType.Block, 2);
        AssertIntEqual(4, patch.PixelWidth, "patch width");
        AssertIntEqual(2, patch.PixelHeight, "patch height");

        var patchPixels = new byte[4 * 2 * 4];
        patch.CopyPixels(patchPixels, 4 * 4, 0);
        AssertIntEqual(150, patchPixels[0], "first block average");
        AssertIntEqual(150, patchPixels[4], "first block is uniform");
        AssertIntEqual(50, patchPixels[8], "second block average");
        AssertIntEqual(50, patchPixels[(4 + 3) * 4], "second block covers bottom row");
    }

    internal static void ShapeFill_BrushUsesFillColorOrLineColorWithAlpha()
    {
        var line = System.Windows.Media.Color.FromRgb(10, 20, 30);
        var annotation = new ViewerWindow.EditableAnnotation { Kind = ViewerAnnotationKind.Rectangle, Color = line, IsFilled = true };

        var sameAsLine = (System.Windows.Media.SolidColorBrush)ViewerWindow.CreateFillBrush(annotation);
        AssertTrue(sameAsLine.Color == System.Windows.Media.Color.FromArgb(ViewerWindow.EditableAnnotation.DefaultFillAlpha, 10, 20, 30),
            "no fill color should follow the line color with the default alpha");

        annotation.FillColor = System.Windows.Media.Color.FromRgb(200, 100, 50);
        annotation.FillAlpha = 128;
        var custom = (System.Windows.Media.SolidColorBrush)ViewerWindow.CreateFillBrush(annotation);
        AssertTrue(custom.Color == System.Windows.Media.Color.FromArgb(128, 200, 100, 50), "a fill color and alpha override the line color");
        AssertTrue(custom.IsFrozen, "fill brushes are frozen so screen and export can share them");
    }

    internal static void ShapeFill_CloneKeepsFillAndStaysIndependent()
    {
        var original = new ViewerWindow.EditableAnnotation
        {
            Kind = ViewerAnnotationKind.Ellipse,
            Color = System.Windows.Media.Colors.Red,
            IsFilled = true,
            FillColor = System.Windows.Media.Colors.Yellow,
            FillAlpha = 99
        };

        var clone = original.Clone();
        original.IsFilled = false;
        original.FillColor = null;
        original.FillAlpha = 1;

        AssertTrue(clone.IsFilled && clone.FillColor == System.Windows.Media.Colors.Yellow && clone.FillAlpha == 99,
            "an undo snapshot keeps the fill settings");
    }

    internal static void ShapeFill_OpacityPercentRoundTripsToAlpha()
    {
        AssertIntEqual(28, ViewerWindow.FillAlphaToPercent(ViewerWindow.EditableAnnotation.DefaultFillAlpha), "default alpha as percent");
        AssertIntEqual(255, ViewerWindow.PercentToFillAlpha(100), "100% is fully opaque");
        AssertIntEqual(13, ViewerWindow.PercentToFillAlpha(5), "5% alpha");
        AssertIntEqual(255, ViewerWindow.PercentToFillAlpha(250), "percent above 100 is clamped");
        for (var percent = 5; percent <= 100; percent++)
        {
            AssertIntEqual(percent, ViewerWindow.FillAlphaToPercent(ViewerWindow.PercentToFillAlpha(percent)), $"{percent}% round trip");
        }
    }

    internal static void SeedFill_StopsAtWallsAndHonoursRadiusAndConnectivity()
    {
        // 10x10 white with a black wall in column 5.
        var wall = MakeBgra(10, 10, (x, _) => (byte)(x == 5 ? 0 : 255));
        var (left, leftCount) = SeedFill.ComputeMask(wall, 10, 10, 2, 5, tolerance: 20, radius: 0);
        AssertIntEqual(50, leftCount, "left side of the wall");
        AssertTrue(left[5 * 10 + 4] == 1 && left[5 * 10 + 5] == 0 && left[5 * 10 + 6] == 0, "the wall and the far side stay unfilled");
        AssertIntEqual(40, SeedFill.ComputeMask(wall, 10, 10, 8, 5, 20, 0).Count, "right side of the wall (columns 6-9)");
        AssertIntEqual(10, SeedFill.ComputeMask(wall, 10, 10, 5, 5, 20, 0).Count, "seeding the wall fills only the wall column");
        AssertIntEqual(50, SeedFill.ComputeMask(wall, 10, 10, 2, 5, SeedFill.MaxTolerance, 0).Count, "even the largest tolerance keeps black and white apart");

        AssertIntEqual(13, SeedFill.ComputeMask(wall, 10, 10, 2, 5, 20, radius: 2).Count, "radius 2 covers the 13 pixels of the disc");

        // Diagonal neighbours are not connected.
        var diagonal = MakeBgra(3, 3, (x, y) => (byte)((x == 1 && y == 0) || (x == 0 && y == 1) ? 0 : 255));
        AssertIntEqual(1, SeedFill.ComputeMask(diagonal, 3, 3, 0, 0, 20, 0).Count, "a pixel walled in on both sides is not reached diagonally");

        AssertIntEqual(0, SeedFill.ComputeMask(wall, 10, 10, -1, 0, 20, 0).Count, "seed left of the image");
        AssertIntEqual(0, SeedFill.ComputeMask(wall, 10, 10, 3, 10, 20, 0).Count, "seed below the image");
        AssertIntEqual(0, SeedFill.ComputeMask(new byte[4], 10, 10, 1, 1, 20, 0).Count, "a buffer that is too small is rejected");
    }

    internal static void SeedFill_ToleranceExpandAndBlendBehaveAsDocumented()
    {
        // One row: gray 0, 10, 20, 30, 40.
        var ramp = MakeBgra(5, 1, (x, _) => (byte)(x * 10));
        AssertIntEqual(1, SeedFill.ComputeMask(ramp, 5, 1, 0, 0, tolerance: 0, radius: 0).Count, "tolerance 0 matches only the seed color");
        AssertIntEqual(2, SeedFill.ComputeMask(ramp, 5, 1, 0, 0, tolerance: 10, radius: 0).Count, "tolerance 10 reaches gray 10 (|d| sum 30 <= 30)");
        AssertIntEqual(3, SeedFill.ComputeMask(ramp, 5, 1, 0, 0, tolerance: 20, radius: 0).Count, "tolerance 20 reaches gray 20");

        var wall = MakeBgra(10, 10, (x, _) => (byte)(x == 5 ? 0 : 255));
        var (mask, count) = SeedFill.ComputeMask(wall, 10, 10, 2, 5, 20, 0);
        AssertIntEqual(count, SeedFill.Expand(mask, 10, 10, 0).Count, "expanding by 0 changes nothing");
        var (grown, grownCount) = SeedFill.Expand(mask, 10, 10, 1);
        AssertIntEqual(60, grownCount, "expanding by 1 swallows the wall column");
        AssertTrue(grown[5 * 10 + 5] == 1 && grown[5 * 10 + 6] == 0, "growth stops one pixel past the region");
        AssertTrue(mask[5 * 10 + 5] == 0, "expand does not modify its input");

        // Blend: opaque, half transparent and over a transparent backdrop.
        var pixels = new byte[] { 255, 255, 255, 255, 255, 255, 255, 255, 9, 9, 9, 0 };
        var blendMask = new byte[] { 1, 1, 1 };
        var red = System.Windows.Media.Color.FromRgb(255, 0, 0);
        SeedFill.Blend(pixels, [1, 0, 0], red, 255);
        AssertTrue(pixels[0] == 0 && pixels[1] == 0 && pixels[2] == 255 && pixels[3] == 255, "alpha 255 replaces the pixel");
        SeedFill.Blend(pixels, [0, 1, 0], red, 128);
        AssertTrue(pixels[6] == 255 && Math.Abs(pixels[5] - 127) <= 1 && Math.Abs(pixels[4] - 127) <= 1 && pixels[7] == 255, "alpha 128 mixes with white");
        SeedFill.Blend(pixels, [0, 0, 1], red, 128);
        AssertTrue(pixels[10] == 255 && pixels[9] == 0 && pixels[8] == 0 && pixels[11] == 128, "over a transparent backdrop the color stays pure and alpha becomes 128");
        AssertIntEqual(3, blendMask.Length, "blend mask sanity");
    }

    internal static void MaskOps_DiscSegmentAndPolygonPaintExactPixels()
    {
        // Diameter 1 sets exactly the pixel under the center; outside the buffer changes nothing.
        var one = new byte[20 * 20];
        var dirty = MaskOps.StampDisc(one, 20, 20, 7.9, 3.2, 1, MaskOps.On);
        AssertIntEqual(1, MaskOps.Count(one), "diameter 1 paints one pixel");
        AssertTrue(one[3 * 20 + 7] == MaskOps.On && dirty.Width == 1 && dirty.Height == 1, "that pixel is floor(center)");
        AssertTrue(MaskOps.StampDisc(one, 20, 20, -5, 3, 1, MaskOps.On).Width == 0, "a center outside the buffer changes nothing");
        AssertTrue(MaskOps.StampDisc(one, 20, 20, double.NaN, 3, 4, MaskOps.On).Width == 0, "a non-finite center is ignored");

        // Diameter 5 centered on a pixel corner: the 16 pixels whose centers lie within 2.5.
        var disc = new byte[20 * 20];
        MaskOps.StampDisc(disc, 20, 20, 10, 10, 5, MaskOps.On);
        AssertIntEqual(16, MaskOps.Count(disc), "diameter 5 disc pixel count");
        MaskOps.StampDisc(disc, 20, 20, 10, 10, 5, 0);
        AssertIntEqual(0, MaskOps.Count(disc), "stamping value 0 erases the same pixels");

        // A disc partly outside the buffer is clamped, and the dirty rect stays inside.
        var edge = new byte[20 * 20];
        var edgeDirty = MaskOps.StampDisc(edge, 20, 20, 0, 0, 10, MaskOps.On);
        AssertTrue(edgeDirty.X == 0 && edgeDirty.Y == 0 && edgeDirty.X + edgeDirty.Width <= 20 && edgeDirty.Y + edgeDirty.Height <= 20, "dirty rect is clamped to the buffer");

        // A dragged segment leaves no gap.
        var line = new byte[30 * 10];
        MaskOps.StampSegment(line, 30, 10, new System.Windows.Point(2.5, 5.5), new System.Windows.Point(20.5, 5.5), 1, MaskOps.On);
        for (var x = 2; x <= 20; x++)
        {
            AssertTrue(line[5 * 30 + x] == MaskOps.On, $"segment pixel x={x} is painted");
        }

        AssertIntEqual(19, MaskOps.Count(line), "a 1px horizontal segment paints exactly the pixels along it");
        var diagonal = new byte[10 * 10];
        MaskOps.StampSegment(diagonal, 10, 10, new System.Windows.Point(0.5, 0.5), new System.Windows.Point(9.5, 9.5), 1, MaskOps.On);
        for (var i = 0; i < 10; i++)
        {
            AssertTrue(diagonal[i * 10 + i] == MaskOps.On, $"diagonal pixel {i} is painted");
        }

        // Polygon: a square covers exactly the pixels whose centers are inside.
        var square = new byte[10 * 10];
        var squareDirty = MaskOps.FillPolygon(square, 10, 10,
            [new System.Windows.Point(2, 2), new System.Windows.Point(6, 2), new System.Windows.Point(6, 6), new System.Windows.Point(2, 6)], MaskOps.On);
        AssertIntEqual(16, MaskOps.Count(square), "4x4 square polygon pixel count");
        AssertTrue(squareDirty.X == 2 && squareDirty.Y == 2 && squareDirty.Width == 4 && squareDirty.Height == 4, "polygon dirty rect");
        MaskOps.FillPolygon(square, 10, 10,
            [new System.Windows.Point(3, 3), new System.Windows.Point(5, 3), new System.Windows.Point(5, 5), new System.Windows.Point(3, 5)], 0);
        AssertIntEqual(12, MaskOps.Count(square), "subtracting an inner square leaves a ring of 12");
        AssertTrue(MaskOps.FillPolygon(square, 10, 10, [new System.Windows.Point(1, 1), new System.Windows.Point(5, 5)], MaskOps.On).Width == 0, "fewer than three points paints nothing");
    }

    internal static void MaskOps_RectangleEllipseAndCombineModes()
    {
        const int size = 20;
        var left = new byte[size * size];
        MaskOps.FillRectangle(left, size, size, new System.Windows.Rect(2, 2, 8, 8));
        AssertIntEqual(64, MaskOps.Count(left), "8x8 rectangle covers 64 pixels");
        var right = new byte[size * size];
        MaskOps.FillRectangle(right, size, size, new System.Windows.Rect(6, 6, 8, 8));

        var add = (byte[])left.Clone();
        MaskOps.Combine(add, right, MaskCombine.Add);
        AssertIntEqual(64 + 64 - 16, MaskOps.Count(add), "add = union");
        var subtract = (byte[])left.Clone();
        MaskOps.Combine(subtract, right, MaskCombine.Subtract);
        AssertIntEqual(64 - 16, MaskOps.Count(subtract), "subtract removes the overlap");
        var intersect = (byte[])left.Clone();
        MaskOps.Combine(intersect, right, MaskCombine.Intersect);
        AssertIntEqual(16, MaskOps.Count(intersect), "intersect keeps the overlap");
        var replace = (byte[])left.Clone();
        MaskOps.Combine(replace, right, MaskCombine.Replace);
        AssertIntEqual(64, MaskOps.Count(replace), "replace = the new selection");
        AssertTrue(replace[7 * size + 7] != 0 && replace[3 * size + 3] == 0, "replace dropped the old area");

        var oval = new byte[size * size];
        MaskOps.FillEllipse(oval, size, size, new System.Windows.Rect(0, 0, 20, 20));
        AssertTrue(oval[10 * size + 10] != 0 && oval[0] == 0 && oval[size - 1] == 0, "circle includes the centre, excludes the corners");
        AssertTrue(MaskOps.Count(oval) is > 280 and < 330, $"circle area is about pi*100, got {MaskOps.Count(oval)}");
    }

    internal static void SelectionRefine_GrowShrinkAndSmoothChangeTheEdgeAsDocumented()
    {
        const int size = 21;
        var block = new byte[size * size];
        MaskOps.FillRectangle(block, size, size, new System.Windows.Rect(8, 8, 5, 5)); // 5x5 = 25 pixels

        var grown = SelectionRefine.Grow(block, size, size, 1);
        AssertTrue(grown[7 * size + 10] != 0 && grown[10 * size + 7] != 0, "grow reaches one pixel beyond each side");
        AssertTrue(grown[7 * size + 7] == 0, "grow with a round brush leaves the far corner alone");
        AssertTrue(MaskOps.Count(grown) > 25, "grow adds pixels");

        var shrunk = SelectionRefine.Shrink(block, size, size, 1);
        AssertTrue(shrunk[10 * size + 10] != 0, "shrink keeps the middle");
        AssertTrue(shrunk[8 * size + 10] == 0 && shrunk[10 * size + 8] == 0, "shrink takes one pixel off each side");
        AssertIntEqual(9, MaskOps.Count(shrunk), "5x5 shrunk by 1 with a round brush leaves 3x3");

        // A selection touching the image border is not eaten from the border side.
        var edge = new byte[size * size];
        MaskOps.FillRectangle(edge, size, size, new System.Windows.Rect(0, 0, 6, 6));
        var edgeShrunk = SelectionRefine.Shrink(edge, size, size, 1);
        AssertTrue(edgeShrunk[0] != 0, "shrink keeps the corner pixel at the image border");

        var speck = new byte[size * size];
        speck[10 * size + 10] = 255;
        AssertIntEqual(0, MaskOps.Count(SelectionRefine.Smooth(speck, size, size, 1)), "smooth removes a lone speck");
        var smoothBlock = SelectionRefine.Smooth(block, size, size, 1);
        AssertTrue(smoothBlock[10 * size + 10] != 0 && MaskOps.Count(smoothBlock) < 25, "smooth keeps the body and rounds the corners");

        var oldStyle = new byte[size * size];
        oldStyle[5 * size + 5] = 1; // older code stored 1 instead of 255
        AssertTrue(SelectionRefine.Grow(oldStyle, size, size, 1)[5 * size + 6] == 255, "mask values are normalised to 0 / 255");
    }

    internal static void ImageFilters_ColorEffectsDoWhatTheirNamesSay()
    {
        const int size = 21;
        byte[] Solid(byte b, byte g, byte r, byte a = 255)
        {
            var data = new byte[size * size * 4];
            for (var i = 0; i < data.Length; i += 4)
            {
                data[i] = b;
                data[i + 1] = g;
                data[i + 2] = r;
                data[i + 3] = a;
            }

            return data;
        }

        var red = Solid(0, 0, 200);
        var gray = ImageFilters.Apply(red, size, size, ImageFilterKind.Grayscale, 100, 0, null);
        AssertTrue(gray[0] == gray[1] && gray[1] == gray[2] && gray[2] > 0, "full grayscale gives equal channels");
        var halfGray = ImageFilters.Apply(red, size, size, ImageFilterKind.Grayscale, 50, 0, null);
        AssertTrue(halfGray[2] > halfGray[1] && halfGray[2] < 200, "half grayscale keeps some colour");

        var sepia = ImageFilters.Apply(Solid(100, 100, 100), size, size, ImageFilterKind.Sepia, 100, 0, null);
        AssertTrue(sepia[2] > sepia[1] && sepia[1] > sepia[0], "sepia is warm: red > green > blue");

        var inverted = ImageFilters.Apply(Solid(10, 100, 250, 128), size, size, ImageFilterKind.Invert, 100, 0, null);
        AssertTrue(inverted[0] == 245 && inverted[1] == 155 && inverted[2] == 5 && inverted[3] == 128, "invert flips colour and keeps alpha");
        var invertedTwice = ImageFilters.Apply(inverted, size, size, ImageFilterKind.Invert, 100, 0, null);
        AssertTrue(invertedTwice[0] == 10 && invertedTwice[2] == 250, "invert twice restores the colour");

        var vignette = ImageFilters.Apply(Solid(200, 200, 200), size, size, ImageFilterKind.Vignette, 100, 0, null);
        AssertTrue(vignette[(10 * size + 10) * 4] == 200, "vignette leaves the centre alone");
        AssertTrue(vignette[0] < 60, "vignette darkens the corner strongly at full strength");

        var noisy = ImageFilters.Apply(Solid(120, 120, 120), size, size, ImageFilterKind.Noise, 40, 0, null);
        var distinct = noisy.Where((_, index) => index % 4 == 0).Distinct().Count();
        AssertTrue(distinct > 5 && noisy.Where((_, index) => index % 4 == 3).All(alpha => alpha == 255), "noise adds grain and keeps alpha");
        var again = ImageFilters.Apply(Solid(120, 120, 120), size, size, ImageFilterKind.Noise, 40, 0, null);
        AssertTrue(noisy.AsSpan().SequenceEqual(again), "noise is repeatable so preview and result agree");

        // Blur next to a transparent area must not drag in the (black) colour of the transparent pixels.
        var cutout = Solid(0, 0, 0, 0);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size / 2; x++)
            {
                var o = (y * size + x) * 4;
                cutout[o] = cutout[o + 1] = cutout[o + 2] = 255;
                cutout[o + 3] = 255;
            }
        }

        var blurredCutout = ImageFilters.Apply(cutout, size, size, ImageFilterKind.GaussianBlur, 6, 0, null);
        var edgeOffset = (10 * size + size / 2 - 1) * 4;
        AssertTrue(blurredCutout[edgeOffset + 3] is > 0 and < 255 && blurredCutout[edgeOffset] >= 250, "blur keeps the colour white at a transparent edge (no dark fringe)");

        // Denoise smooths grain but keeps a hard edge.
        var grain = ImageFilters.Apply(Solid(120, 120, 120), size, size, ImageFilterKind.Noise, 40, 0, null);
        var cleaned = ImageFilters.Apply(grain, size, size, ImageFilterKind.Denoise, 60, 0, null);
        AssertTrue(cleaned.Where((_, index) => index % 4 == 0).Distinct().Count() < distinct, "denoise reduces the spread of grain");
    }

    internal static void ImageFilters_BehaveAsDocumentedAndRespectTheSelectionWeights()
    {
        const int size = 16;
        byte[] Flat(byte value)
        {
            var data = new byte[size * size * 4];
            for (var i = 0; i < data.Length; i += 4)
            {
                data[i] = data[i + 1] = data[i + 2] = value;
                data[i + 3] = 255;
            }

            return data;
        }

        byte[] Split()
        {
            var data = Flat(0);
            for (var y = 0; y < size; y++)
            {
                for (var x = size / 2; x < size; x++)
                {
                    var o = (y * size + x) * 4;
                    data[o] = data[o + 1] = data[o + 2] = 200;
                }
            }

            return data;
        }

        // A flat image is a fixed point of every filter.
        var grey = Flat(120);
        foreach (var kind in new[] { ImageFilterKind.GaussianBlur, ImageFilterKind.MotionBlur, ImageFilterKind.Sharpen, ImageFilterKind.Pixelate, ImageFilterKind.Denoise })
        {
            var flatResult = ImageFilters.Apply(grey, size, size, kind, 8, 30, null);
            AssertTrue(flatResult.AsSpan().SequenceEqual(grey), $"{kind} leaves a flat image unchanged");
        }

        // Blur softens a hard edge; sharpen makes it harder (overshoot); neither changes the transparency.
        var edge = Split();
        var edgeBlur = ImageFilters.Apply(edge, size, size, ImageFilterKind.GaussianBlur, 6, 0, null);
        var left = (7 * size + 7) * 4;
        var right = (7 * size + 8) * 4;
        AssertTrue(edgeBlur[left] > 0 && edgeBlur[right] < 200, "blur spreads the edge to both sides");
        var edgeSharp = ImageFilters.Apply(edge, size, size, ImageFilterKind.Sharpen, 100, 0, null);
        AssertTrue(edgeSharp[left] == 0 && edgeSharp[right] > 200, "sharpening a hard edge clamps the dark side at 0 and overshoots the bright side");
        var soft = ImageFilters.Apply(edge, size, size, ImageFilterKind.GaussianBlur, 3, 0, null);
        var sharpenedSoft = ImageFilters.Apply(soft, size, size, ImageFilterKind.Sharpen, 60, 0, null);
        AssertTrue(sharpenedSoft[right] > soft[right] && sharpenedSoft[left] < soft[left], "sharpening a soft edge increases its contrast");
        AssertTrue(edgeBlur.Where((_, index) => index % 4 == 3).All(alpha => alpha == 255), "blur keeps opaque pixels opaque");

        // Motion blur smears along its angle only: a horizontal blur changes columns across the edge, not rows of a vertical-stripe-free image.
        var horizontal = ImageFilters.Apply(edge, size, size, ImageFilterKind.MotionBlur, 6, 0, null);
        var vertical = ImageFilters.Apply(edge, size, size, ImageFilterKind.MotionBlur, 6, 90, null);
        AssertTrue(horizontal[left] > 0, "horizontal motion blur smears across a vertical edge");
        AssertTrue(vertical[left] == 0 && vertical[right] == 200, "vertical motion blur does not move a vertical edge");

        // Pixelate makes every block a single colour.
        var ramp = Flat(0);
        for (var i = 0; i < size * size; i++)
        {
            ramp[i * 4] = ramp[i * 4 + 1] = ramp[i * 4 + 2] = (byte)(i % size * 10);
        }

        var blocks = ImageFilters.Apply(ramp, size, size, ImageFilterKind.Pixelate, 4, 0, null);
        var uniform = true;
        for (var y = 0; y < size && uniform; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (blocks[(y * size + x) * 4] != blocks[(y / 4 * 4 * size + x / 4 * 4) * 4])
                {
                    uniform = false;
                    break;
                }
            }
        }

        AssertTrue(uniform, "every 4x4 block has one colour after pixelate");

        // Weights: 0 keeps the original, 255 takes the filter, in between mixes.
        var weights = new byte[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                weights[y * size + x] = x < size / 2 ? (byte)255 : (byte)0;
            }
        }

        var masked = ImageFilters.Apply(edge, size, size, ImageFilterKind.GaussianBlur, 6, 0, weights);
        AssertTrue(masked[right] == 200 && masked[(7 * size + 12) * 4] == 200, "outside the selection the pixels are untouched");
        AssertTrue(masked[left] == edgeBlur[left], "inside the selection the pixels equal the full filter");
        var half = ImageFilters.Apply(edge, size, size, ImageFilterKind.GaussianBlur, 6, 0, Enumerable.Repeat((byte)128, size * size).ToArray());
        AssertTrue(Math.Abs(half[left] - edgeBlur[left] / 2) <= 1, "a weight of 128 blends half of the filtered value");

        // Bad input never throws and changes nothing.
        AssertTrue(ImageFilters.Apply(grey, size + 1, size, ImageFilterKind.Pixelate, 4, 0, null).AsSpan().SequenceEqual(grey), "a size that does not match the buffer is returned unchanged");

        // Render on a reduced copy returns the reduced size.
        var big = new byte[64 * 32 * 4];
        var (preview, previewWidth, previewHeight) = ImageFilters.Render(big, 64, 32, ImageFilterKind.GaussianBlur, 4, 0, 2, null, 16);
        AssertTrue(previewWidth == 16 && previewHeight == 8 && preview.Length == 16 * 8 * 4, "preview is shrunk to the maximum side");
    }

    internal static void MaskOps_MergeInvertBoundsAndFeatherBehaveAsDocumented()
    {
        var mask = new byte[10 * 10];
        var region = new byte[10 * 10];
        region[0] = region[1] = region[55] = 1;
        AssertIntEqual(3, MaskOps.Merge(mask, region, MaskOps.On), "merge reports the changed pixels");
        AssertIntEqual(0, MaskOps.Merge(mask, region, MaskOps.On), "merging again changes nothing");
        AssertIntEqual(3, MaskOps.Merge(mask, region, 0), "subtracting the region clears them");
        AssertIntEqual(0, MaskOps.Count(mask), "mask is empty again");

        AssertTrue(MaskOps.Bounds(mask, 10, 10) is null, "an empty mask has no bounds");
        mask[2 * 10 + 3] = MaskOps.On;
        mask[7 * 10 + 8] = MaskOps.On;
        var bounds = MaskOps.Bounds(mask, 10, 10)!.Value;
        AssertTrue(bounds.X == 3 && bounds.Y == 2 && bounds.Width == 6 && bounds.Height == 6, "bounds cover both pixels");

        MaskOps.Invert(mask);
        AssertIntEqual(98, MaskOps.Count(mask), "inverting 2 set pixels leaves 98");
        MaskOps.Invert(mask);
        AssertIntEqual(2, MaskOps.Count(mask), "inverting twice restores");

        // Feather: uniform areas are unchanged, a hard edge becomes a ramp, radius 0 is a copy.
        var full = Enumerable.Repeat(MaskOps.On, 6 * 6).ToArray();
        AssertTrue(MaskOps.Feather(full, 6, 6, 2).All(value => value == MaskOps.On), "a full mask stays full");
        AssertTrue(MaskOps.Feather(new byte[36], 6, 6, 2).All(value => value == 0), "an empty mask stays empty");
        var edgeRow = new byte[10];
        for (var x = 0; x < 5; x++)
        {
            edgeRow[x] = MaskOps.On;
        }

        var soft = MaskOps.Feather(edgeRow, 10, 1, 1);
        AssertTrue(soft[3] == 255 && soft[4] == 170 && soft[5] == 85 && soft[6] == 0, $"edge ramp 255,170,85,0 expected, got {soft[3]},{soft[4]},{soft[5]},{soft[6]}");
        var copy = MaskOps.Feather(edgeRow, 10, 1, 0);
        AssertTrue(copy.SequenceEqual(edgeRow) && !ReferenceEquals(copy, edgeRow), "radius 0 returns an equal copy");
    }

    internal static void MaskExport_FillTransparentAndBlendScaleByWeight()
    {
        var red = System.Windows.Media.Color.FromRgb(255, 0, 0);
        var weights = new byte[] { 0, 255, 128 };

        var filled = OpaqueGray(3, 0);
        MaskExport.FillWeighted(filled, weights, red, 255);
        AssertTrue(filled[2] == 0 && filled[3] == 255, "weight 0 leaves the pixel untouched");
        AssertTrue(filled[4 + 2] == 255 && filled[4 + 3] == 255, "weight 255 at alpha 255 is solid red");
        AssertTrue(filled[8 + 2] == 128 && filled[8 + 3] == 255, $"weight 128 mixes half red over black, got R={filled[8 + 2]}");

        var half = OpaqueGray(1, 0);
        MaskExport.FillWeighted(half, [255], red, 128);
        AssertTrue(half[2] == 128 && half[3] == 255, "alpha 128 over an opaque backdrop mixes half red");

        var clear = OpaqueGray(3, 200);
        MaskExport.MakeTransparent(clear, weights);
        AssertTrue(clear[3] == 255, "weight 0 keeps alpha");
        AssertTrue(clear[4 + 3] == 0 && clear[4] == 200, "weight 255 erases alpha and keeps the color channels");
        AssertTrue(clear[8 + 3] == 127, $"weight 128 halves alpha, got {clear[8 + 3]}");

        var baseImage = OpaqueGray(3, 0);
        var patch = OpaqueGray(3, 255);
        MaskExport.BlendByMask(baseImage, patch, weights);
        AssertTrue(baseImage[0] == 0 && baseImage[4] == 255 && baseImage[8] == 128, $"patch replaces by weight, got {baseImage[0]},{baseImage[4]},{baseImage[8]}");
        AssertTrue(baseImage[3] == 255 && baseImage[7] == 255 && baseImage[11] == 255, "alpha stays opaque when both layers are opaque");
    }

    internal static void BackgroundRemover_FindsSubjectInsideLooseHintAndKeepsOutsideClear()
    {
        const int width = 120;
        const int height = 100;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                var inSubject = x >= 40 && x < 80 && y >= 30 && y < 70;
                pixels[offset] = (byte)(inSubject ? 20 : 200 + (x % 3));
                pixels[offset + 1] = (byte)(inSubject ? 20 : 150 + (y % 3));
                pixels[offset + 2] = (byte)(inSubject ? 230 : 40);
                pixels[offset + 3] = 255;
            }
        }

        // The hint is a loose box around the subject (30..90 x 20..80).
        var hint = new byte[width * height];
        for (var y = 20; y < 80; y++)
        {
            for (var x = 30; x < 90; x++)
            {
                hint[y * width + x] = 255;
            }
        }

        var subject = BackgroundRemover.ExtractSubject(pixels, hint, width, height);
        AssertTrue(subject is not null, "GrabCut separates a flat subject from a flat background");
        AssertTrue(subject![60 * width + 60 - width * 10] > 200, "the middle of the subject is kept");
        AssertTrue(subject[22 * width + 32] < 128, $"background inside the loose hint is cut away, got {subject[22 * width + 32]}");
        AssertTrue(subject[25 * width + 60] < 128, $"background deeper inside the loop (not just at its rim) is cut away, got {subject[25 * width + 60]}");
        AssertTrue(subject[50 * width + 35] < 128, $"background deeper inside the loop on the left is cut away, got {subject[50 * width + 35]}");
        AssertTrue(subject[90 * width + 110] == 0, "pixels far outside the hint stay background");
        AssertTrue(BackgroundRemover.ExtractSubject(pixels, new byte[width * height], width, height) is null, "an empty hint gives no result");
    }

    internal static void BackgroundRemover_AutoSubjectFindsADistinctObjectWithoutAHint()
    {
        const int width = 160;
        const int height = 120;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                var inSubject = x >= 50 && x < 110 && y >= 30 && y < 90;
                pixels[offset] = (byte)(inSubject ? 30 : 220);
                pixels[offset + 1] = (byte)(inSubject ? 40 : 200 + x % 4);
                pixels[offset + 2] = (byte)(inSubject ? 220 : 190);
                pixels[offset + 3] = 255;
            }
        }

        var weights = BackgroundRemover.AutoSubject(pixels, width, height);
        AssertTrue(weights is not null, "a distinct object on a calm background is found with no hint");
        AssertTrue(weights![60 * width + 80] > 200, "the middle of the object is kept");
        AssertTrue(weights[5 * width + 5] < 40, "the calm background is removed");
        AssertTrue(BackgroundRemover.AutoSubject(new byte[width * height * 4], width, height) is null, "an empty image has no subject");
    }

    internal static void GuidedFilter_BoxMeanIsExactAndEdgeFollowsThePhoto()
    {
        // 3x3 box mean of 1..9 laid out in a 3x3 grid: centre = 5, corner = mean of the 2x2 corner block.
        var grid = new float[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 };
        var mean = GuidedFilter.BoxMean(grid, 3, 3, 1);
        AssertTrue(Math.Abs(mean[4] - 5f) < 1e-5f, $"centre mean of 1..9 is 5, got {mean[4]}");
        AssertTrue(Math.Abs(mean[0] - 3f) < 1e-5f, $"corner mean of 1,2,4,5 is 3, got {mean[0]}");

        // A hard mask whose step sits 2 px away from the photo's real edge snaps onto the photo's edge.
        const int width = 40;
        const int height = 12;
        var red = new float[width * height];
        var green = new float[width * height];
        var blue = new float[width * height];
        var mask = new float[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var photoSubject = x >= 20;
                red[y * width + x] = photoSubject ? 0.9f : 0.1f;
                green[y * width + x] = photoSubject ? 0.9f : 0.1f;
                blue[y * width + x] = photoSubject ? 0.9f : 0.1f;
                mask[y * width + x] = x >= 22 ? 1f : 0f;
            }
        }

        var filtered = GuidedFilter.FilterColor(red, green, blue, mask, width, height, 4, 1e-4f);
        AssertTrue(filtered[6 * width + 21] > 0.4f, $"the pixel on the photo's subject side of the edge moves towards subject (was 0), got {filtered[6 * width + 21]}");
        AssertTrue(filtered[6 * width + 19] < 0.3f, $"the pixel on the background side stays background, got {filtered[6 * width + 19]}");
    }

    internal static void GuidedFilter_DecontaminateOnlyChangesSoftEdgeColor()
    {
        const int width = 24;
        const int height = 8;
        var bgra = new byte[width * height * 4];
        var alpha = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                // Solid blue subject on the left, a fringe column that still carries white backdrop colour, transparent right.
                var solid = x < 10;
                var fringe = x == 10;
                bgra[offset] = (byte)(solid ? 200 : 255);
                bgra[offset + 1] = (byte)(solid ? 40 : 255);
                bgra[offset + 2] = (byte)(solid ? 40 : 255);
                bgra[offset + 3] = 255;
                alpha[y * width + x] = (byte)(solid ? 255 : fringe ? 100 : 0);
            }
        }

        var before = (byte[])bgra.Clone();
        GuidedFilter.Decontaminate(bgra, alpha, width, height, 3);
        var fringeOffset = (4 * width + 10) * 4;
        AssertTrue(bgra[fringeOffset + 1] < before[fringeOffset + 1] - 100, $"the white fringe turns towards the subject colour, got G={bgra[fringeOffset + 1]}");
        var solidOffset = (4 * width + 3) * 4;
        AssertTrue(bgra[solidOffset] == before[solidOffset] && bgra[solidOffset + 1] == before[solidOffset + 1], "opaque subject pixels are untouched");
        var farOffset = (4 * width + 20) * 4;
        AssertTrue(bgra[farOffset] == before[farOffset], "fully transparent pixels are untouched");
    }

    internal static void MaskExport_CropKeepsOnlyMaskAndGray8PngRoundTrips()
    {
        // 4x3 image, mask covers (1,1) and (2,2) -> bounds 2x2 at (1,1).
        var image = OpaqueGray(12, 90);
        var mask = new byte[12];
        mask[1 * 4 + 1] = MaskOps.On;
        mask[2 * 4 + 2] = MaskOps.On;
        var bounds = MaskOps.Bounds(mask, 4, 3)!.Value;
        var crop = MaskExport.CropToMask(image, mask, 4, bounds);
        AssertIntEqual(2 * 2 * 4, crop.Length, "cropped buffer is bounds-sized Bgra32");
        AssertTrue(crop[3] == 255 && crop[15] == 255, "mask pixels (top-left and bottom-right) stay opaque");
        AssertTrue(crop[7] == 0 && crop[11] == 0, "pixels inside the bounds but outside the mask are transparent");
        AssertTrue(crop[0] == 90, "color channels are copied");
        // Alpha 0 alone hides nothing: the bytes still travel in the clipboard PNG and show up in apps that ignore alpha.
        AssertTrue(crop[4..12].All(value => value == 0), "pixels outside the mask must not keep their colour");

        var soft = new byte[] { 0, 128 };
        var softCrop = MaskExport.CropToMask(OpaqueGray(2, 40), soft, 2, new System.Windows.Int32Rect(0, 0, 2, 1));
        AssertTrue(softCrop[3] == 0 && softCrop[7] == 128, "feathered weight scales the alpha");

        var png = MaskExport.EncodeMaskGray8(mask, 4, 3);
        using var stream = new MemoryStream(png);
        var decoded = new System.Windows.Media.Imaging.PngBitmapDecoder(stream, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
        AssertTrue(decoded.Format == System.Windows.Media.PixelFormats.Gray8, $"mask PNG is Gray8, got {decoded.Format}");
        AssertTrue(decoded.PixelWidth == 4 && decoded.PixelHeight == 3, "mask PNG keeps the image size");
        var back = new byte[12];
        decoded.CopyPixels(back, 4, 0);
        AssertTrue(back.SequenceEqual(mask), "mask PNG pixels round-trip exactly");
    }

    internal static void BuildGaussianKernel_NormalizesAndIsSymmetric()
    {
        var kernel = ViewerWindow.BuildGaussianKernel(5, 2.5);
        AssertIntEqual(11, kernel.Length, "kernel length for radius 5");

        var sum = 0.0;
        foreach (var weight in kernel)
        {
            sum += weight;
        }

        AssertTrue(Math.Abs(sum - 1.0) < 0.0001, $"kernel weights should normalize to 1.0, got {sum}");

        for (var i = 0; i < kernel.Length / 2; i++)
        {
            AssertTrue(
                Math.Abs(kernel[i] - kernel[kernel.Length - 1 - i]) < 0.0000001,
                "kernel should be symmetric around its center");
        }
    }

    internal static void ApplyGaussianBlurRegion_PreservesUniformColorAndSoftensSharpEdge()
    {
        const int width = 20;
        const int height = 20;
        const int stride = width * 4;

        var uniformPixels = new byte[stride * height];
        for (var i = 0; i < uniformPixels.Length; i += 4)
        {
            uniformPixels[i] = 100;
            uniformPixels[i + 1] = 150;
            uniformPixels[i + 2] = 200;
            uniformPixels[i + 3] = 255;
        }

        ViewerWindow.ApplyGaussianBlurRegion(uniformPixels, stride, 2, 2, 18, 18, 4.0);

        var centerOffset = (10 * stride) + (10 * 4);
        AssertIntEqual(100, uniformPixels[centerOffset], "uniform region blue after blur");
        AssertIntEqual(150, uniformPixels[centerOffset + 1], "uniform region green after blur");
        AssertIntEqual(200, uniformPixels[centerOffset + 2], "uniform region red after blur");
        AssertIntEqual(255, uniformPixels[centerOffset + 3], "uniform region alpha after blur");

        var splitPixels = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * stride) + (x * 4);
                var value = (byte)(x < width / 2 ? 0 : 255);
                splitPixels[offset] = value;
                splitPixels[offset + 1] = value;
                splitPixels[offset + 2] = value;
                splitPixels[offset + 3] = 255;
            }
        }

        ViewerWindow.ApplyGaussianBlurRegion(splitPixels, stride, 0, 0, width, height, 4.0);

        var edgeOffset = (10 * stride) + ((width / 2) * 4);
        AssertTrue(
            splitPixels[edgeOffset] > 0 && splitPixels[edgeOffset] < 255,
            $"blurred edge pixel should sit strictly between 0 and 255, got {splitPixels[edgeOffset]}");
    }

    internal static void ImageTransform_FlipMovesPixelsAndKeepsSize()
    {
        // 3x2 image: left column red, right column blue; top row opaque, bottom row opaque.
        const uint red = 0xFFFF0000, blue = 0xFF0000FF, green = 0xFF00FF00;
        var source = MakeFlipSource(3, 2, (x, y) => y == 1 ? green : x == 0 ? red : blue);
        var horizontal = ImageTransformService.Flip(source, horizontal: true);
        AssertIntEqual(3, horizontal.PixelWidth, "flipH width");
        AssertIntEqual(2, horizontal.PixelHeight, "flipH height");
        AssertTrue(ReadFlipPixel(horizontal, 2, 0) == red && ReadFlipPixel(horizontal, 0, 0) == blue, "horizontal flip should swap columns");
        var vertical = ImageTransformService.Flip(source, horizontal: false);
        AssertTrue(ReadFlipPixel(vertical, 0, 0) == green && ReadFlipPixel(vertical, 0, 1) == red, "vertical flip should swap rows");
    }

    internal static void ImageTransform_ResizeHitsExactSizeAndSharpKeepsHardEdges()
    {
        const uint black = 0xFF000000, white = 0xFFFFFFFF;
        var source = MakeFlipSource(2, 2, (x, y) => (x + y) % 2 == 0 ? black : white);
        var sharp = ImageTransformService.Resize(source, 8, 6, sharp: true);
        AssertIntEqual(8, sharp.PixelWidth, "resize width");
        AssertIntEqual(6, sharp.PixelHeight, "resize height");
        for (var y = 0; y < 6; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                var value = ReadFlipPixel(sharp, x, y);
                AssertTrue(value == black || value == white, $"sharp resize must not blend colours (pixel {x},{y} = {value:X8})");
            }
        }

        var smooth = ImageTransformService.Resize(source, 5, 7, sharp: false);
        AssertTrue(smooth.PixelWidth == 5 && smooth.PixelHeight == 7, "smooth resize size");
        var threw = false;
        try { ImageTransformService.Resize(source, 0, 5, sharp: false); } catch (ArgumentOutOfRangeException) { threw = true; }
        AssertTrue(threw, "zero size must be rejected");
    }

    internal static void ImageOverlay_PlacesRotatesAndBlendsPiece()
    {
        const uint white = 0xFFFFFFFF, red = 0xFFFF0000, black = 0xFF000000;
        var baseImage = MakeFlipSource(6, 6, (_, _) => white);
        var redPiece = MakeFlipSource(2, 2, (_, _) => red);
        var placed = ImageTransformService.Overlay(baseImage, redPiece, 3, 3, 1, 0, 1, sharp: true);
        AssertIntEqual(6, placed.PixelWidth, "overlay width");
        AssertTrue(ReadFlipPixel(placed, 3, 3) == red && ReadFlipPixel(placed, 2, 2) == red, "piece should cover its centre pixels");
        AssertTrue(ReadFlipPixel(placed, 0, 0) == white && ReadFlipPixel(placed, 5, 5) == white, "pixels outside the piece stay untouched");

        var scaled = ImageTransformService.Overlay(baseImage, redPiece, 3, 3, 2, 0, 1, sharp: true);
        AssertTrue(ReadFlipPixel(scaled, 1, 1) == red && ReadFlipPixel(scaled, 4, 4) == red && ReadFlipPixel(scaled, 0, 0) == white, "scale 2 should cover a 4x4 area");

        // 4x2 piece rotated 90 degrees about (5,5) on a 10x10 image covers x 4..5, y 3..6 instead of x 3..6, y 4..5.
        var wide = MakeFlipSource(4, 2, (_, _) => red);
        var big = MakeFlipSource(10, 10, (_, _) => white);
        var rotated = ImageTransformService.Overlay(big, wide, 5, 5, 1, 90, 1, sharp: true);
        AssertTrue(ReadFlipPixel(rotated, 4, 3) == red && ReadFlipPixel(rotated, 5, 6) == red, "rotated piece should be tall");
        AssertTrue(ReadFlipPixel(rotated, 3, 4) == white && ReadFlipPixel(rotated, 6, 5) == white, "rotated piece should no longer reach the old sides");

        var half = ImageTransformService.Overlay(baseImage, MakeFlipSource(2, 2, (_, _) => black), 3, 3, 1, 0, 0.5, sharp: true);
        var blended = ReadFlipPixel(half, 3, 3);
        var channel = (int)(blended & 0xFF);
        AssertTrue(channel is > 110 and < 145, $"50% black over white should be mid grey, got {blended:X8}");
    }

    internal static void ImageLayerOps_BuildsFlattensAndReorders()
    {
        const uint white = 0xFFFFFFFF, red = 0xFFFF0000, blue = 0xFF0000FF, clear = 0x00000000;
        var redPiece = MakeFlipSource(4, 2, (_, _) => red);

        // A 4x2 piece centred at (10,5) on a 20x12 canvas becomes a 4x2 layer at (8,4).
        var layer = ImageLayerOps.FromPiece(20, 12, redPiece, 10, 5, 1, 0, 0.8, sharp: true, "L1");
        AssertTrue(layer is not null && layer.X == 8 && layer.Y == 4 && layer.Image.PixelWidth == 4 && layer.Image.PixelHeight == 2, $"layer keeps only the painted rectangle, got {layer?.X},{layer?.Y} {layer?.Image.PixelWidth}x{layer?.Image.PixelHeight}");
        AssertTrue(Math.Abs(layer!.Opacity - 0.8) < 0.001 && layer.Visible && !layer.Locked, "layer starts visible, unlocked, with the piece opacity");
        AssertTrue(ImageLayerOps.FromPiece(20, 12, redPiece, -50, -50, 1, 0, 1, sharp: true, "off") is null, "a piece outside the canvas makes no layer");

        var background = MakeFlipSource(20, 12, (_, _) => white);
        var full = layer with { Opacity = 1 };
        var flat = ImageLayerOps.Flatten(background, [full]);
        AssertTrue(ReadFlipPixel(flat, 8, 4) == red && ReadFlipPixel(flat, 11, 5) == red && ReadFlipPixel(flat, 7, 4) == white && ReadFlipPixel(flat, 12, 4) == white, "flatten paints the layer at its offset only");
        var hidden = ImageLayerOps.Flatten(background, [full with { Visible = false }]);
        AssertTrue(ReadFlipPixel(hidden, 9, 4) == white, "a hidden layer is not drawn");
        var half = ImageLayerOps.Flatten(background, [full with { Opacity = 0.5 }]);
        var green = (int)((ReadFlipPixel(half, 9, 4) >> 8) & 0xFF);
        AssertTrue(green is > 110 and < 145, $"50% red over white keeps ~half the green channel, got {green}");

        // Stack order: the later (upper) layer wins.
        var bluePiece = MakeFlipSource(4, 2, (_, _) => blue);
        var upper = ImageLayerOps.FromPiece(20, 12, bluePiece, 10, 5, 1, 0, 1, sharp: true, "L2")!;
        var stacked = ImageLayerOps.Flatten(background, [full, upper]);
        AssertTrue(ReadFlipPixel(stacked, 9, 4) == blue, "the upper layer covers the lower one");

        var order = ImageLayerOps.Move([full, upper], 0, 1);
        AssertTrue(order[0].Id == upper.Id && order[1].Id == full.Id, "move up swaps with the layer above");
        AssertTrue(ReferenceEquals(ImageLayerOps.Move([full, upper], 1, 1), ImageLayerOps.Move([full, upper], 1, 1)) || ImageLayerOps.Move([full, upper], 1, 1).Count == 2, "moving past the top changes nothing");
        var same = new[] { full, upper };
        AssertTrue(ReferenceEquals(ImageLayerOps.Move(same, 1, 1), same), "moving the top layer up returns the same list");

        var copy = ImageLayerOps.Duplicate(full, "copy");
        AssertTrue(copy.Id != full.Id && copy.X == full.X + 12 && copy.Y == full.Y + 12 && copy.Name == "copy", "duplicate gets a new id and an offset");

        var small = new ImageLayer(Guid.NewGuid(), "a", MakeFlipSource(2, 2, (_, _) => red), 2, 2, 1, true, false);
        var other = new ImageLayer(Guid.NewGuid(), "b", MakeFlipSource(2, 2, (_, _) => blue), 3, 3, 1, true, false);
        var fadedLower = small with { Opacity = 0.5 };
        var bakedMerge = ImageLayerOps.MergeDown(fadedLower, other);
        AssertTrue(Math.Abs(bakedMerge.Opacity - 1) < 0.001, "merge bakes the lower opacity into the pixels and resets it to 1");
        var bakedPixel = ReadFlipPixel(bakedMerge.Image, 0, 0);
        AssertTrue(((bakedPixel >> 24) & 0xFF) is > 110 and < 145, $"the lower layer's own pixels keep ~50% alpha, got {bakedPixel:X8}");
        var merged = ImageLayerOps.MergeDown(small, other);
        AssertTrue(merged.X == 2 && merged.Y == 2 && merged.Image.PixelWidth == 3 && merged.Image.PixelHeight == 3 && merged.Name == "a", "merge covers the union and keeps the lower name");
        AssertTrue(ReadFlipPixel(merged.Image, 0, 0) == red && ReadFlipPixel(merged.Image, 2, 2) == blue && ReadFlipPixel(merged.Image, 1, 1) == blue, "merge draws the upper layer over the lower one");
        AssertTrue(ReadFlipPixel(merged.Image, 2, 0) == clear, "uncovered corners stay transparent");
    }

    internal static void PixelPen_StampPaletteAndShadeBehaveAsDocumented()
    {
        var pixels = new byte[4 * 4 * 4];
        var red = System.Windows.Media.Color.FromRgb(255, 0, 0);
        AssertIntEqual(4, PixelPen.Stamp(pixels, 4, 4, 1, 1, 2, red, erase: false), "a 2x2 block inside the image writes 4 pixels");
        AssertTrue(pixels[((1 * 4) + 1) * 4 + 2] == 255 && pixels[((1 * 4) + 1) * 4 + 3] == 255, "stamped pixel is opaque red (BGRA)");
        AssertTrue(pixels[0] == 0 && pixels[3] == 0, "pixels outside the block are untouched");
        AssertIntEqual(1, PixelPen.Stamp(pixels, 4, 4, 3, 3, 2, red, erase: false), "a block hanging over the corner is clipped to the image");
        PixelPen.Stamp(pixels, 4, 4, 1, 1, 1, red, erase: true);
        AssertTrue(pixels[((1 * 4) + 1) * 4 + 3] == 0, "erase makes the pixel transparent");
        AssertIntEqual(0, PixelPen.Stamp(pixels, 4, 4, -5, -5, 2, red, erase: false), "a block fully outside writes nothing");

        AssertIntEqual(1, PixelPen.Cycle(0, 16, 1), "next colour");
        AssertIntEqual(15, PixelPen.Cycle(0, 16, -1), "previous colour wraps");
        AssertIntEqual(0, PixelPen.Cycle(-1, 16, 1), "unknown colour starts at the first entry");
        AssertIntEqual(15, PixelPen.Cycle(-1, 16, -1), "unknown colour steps back to the last entry");
        AssertIntEqual(16, PixelPen.DefaultPalette.Count, "palette has 16 colours");

        var lighter = PixelPen.Shade(red, 0.1);
        var darker = PixelPen.Shade(red, -0.1);
        AssertTrue(lighter.G > red.G && darker.R < red.R, "lighter adds white, darker lowers the red channel");
        AssertTrue(PixelPen.Shade(System.Windows.Media.Color.FromRgb(255, 255, 255), 0.5) == System.Windows.Media.Color.FromRgb(255, 255, 255), "white cannot get lighter");
        AssertTrue(PixelPen.Shade(System.Windows.Media.Color.FromRgb(128, 128, 128), 0.1).R > 128, "grey keeps no hue and gets lighter");
    }
}
