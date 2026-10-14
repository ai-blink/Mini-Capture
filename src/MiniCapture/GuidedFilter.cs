namespace MiniCapture;

// Edge helpers for the background remover, pure array code so they are easy to test:
//  - the guided filter (K. He, J. Sun, X. Tang, "Guided Image Filtering", ECCV 2010 / PAMI 2013): filtering a hard 0/1 mask
//    with the photo as the guide fits a local linear model per window, so the mask picks up the photo's real soft edges
//    (hair, motion blur) instead of a staircase;
//  - colour decontamination: fringe pixels that still carry the old background colour are pulled towards the average colour
//    of nearby fully opaque pixels (normalised box filter).
internal static class GuidedFilter
{
    /// <summary>Mean over a (2r+1) square window, clamped at the borders (summed-area table, so cost does not grow with r).</summary>
    public static float[] BoxMean(float[] source, int width, int height, int radius)
    {
        var horizontal = new float[width * height];
        var prefix = new double[Math.Max(width, height) + 1];
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width; x++)
            {
                prefix[x + 1] = prefix[x] + source[row + x];
            }

            for (var x = 0; x < width; x++)
            {
                var low = Math.Max(0, x - radius);
                var high = Math.Min(width, x + radius + 1);
                horizontal[row + x] = (float)((prefix[high] - prefix[low]) / (high - low));
            }
        }

        var result = new float[width * height];
        var column = new double[(height + 1) * width];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                column[(y + 1) * width + x] = column[y * width + x] + horizontal[y * width + x];
            }
        }

        for (var y = 0; y < height; y++)
        {
            var low = Math.Max(0, y - radius);
            var high = Math.Min(height, y + radius + 1);
            var count = high - low;
            for (var x = 0; x < width; x++)
            {
                result[y * width + x] = (float)((column[high * width + x] - column[low * width + x]) / count);
            }
        }

        return result;
    }

    /// <summary>Guided filter with a colour guide (planes in 0..1). <paramref name="eps"/> is the smoothness regulariser (1e-4 works well).</summary>
    public static float[] FilterColor(float[] red, float[] green, float[] blue, float[] p, int width, int height, int radius, float eps)
    {
        var count = width * height;
        var meanR = BoxMean(red, width, height, radius);
        var meanG = BoxMean(green, width, height, radius);
        var meanB = BoxMean(blue, width, height, radius);
        var meanP = BoxMean(p, width, height, radius);
        var meanRP = BoxMean(Multiply(red, p), width, height, radius);
        var meanGP = BoxMean(Multiply(green, p), width, height, radius);
        var meanBP = BoxMean(Multiply(blue, p), width, height, radius);
        var meanRR = BoxMean(Multiply(red, red), width, height, radius);
        var meanRG = BoxMean(Multiply(red, green), width, height, radius);
        var meanRB = BoxMean(Multiply(red, blue), width, height, radius);
        var meanGG = BoxMean(Multiply(green, green), width, height, radius);
        var meanGB = BoxMean(Multiply(green, blue), width, height, radius);
        var meanBB = BoxMean(Multiply(blue, blue), width, height, radius);

        var aR = new float[count];
        var aG = new float[count];
        var aB = new float[count];
        var offset = new float[count];
        for (var i = 0; i < count; i++)
        {
            double mr = meanR[i], mg = meanG[i], mb = meanB[i];
            var rr = meanRR[i] - mr * mr + eps;
            var rg = meanRG[i] - mr * mg;
            var rb = meanRB[i] - mr * mb;
            var gg = meanGG[i] - mg * mg + eps;
            var gb = meanGB[i] - mg * mb;
            var bb = meanBB[i] - mb * mb + eps;
            var covR = meanRP[i] - mr * meanP[i];
            var covG = meanGP[i] - mg * meanP[i];
            var covB = meanBP[i] - mb * meanP[i];

            // Inverse of the symmetric 3x3 covariance matrix (cofactors / determinant).
            var c00 = gg * bb - gb * gb;
            var c01 = gb * rb - rg * bb;
            var c02 = rg * gb - gg * rb;
            var c11 = rr * bb - rb * rb;
            var c12 = rb * rg - rr * gb;
            var c22 = rr * gg - rg * rg;
            var determinant = rr * c00 + rg * c01 + rb * c02;
            double a0 = 0, a1 = 0, a2 = 0;
            if (Math.Abs(determinant) > 1e-30)
            {
                a0 = (c00 * covR + c01 * covG + c02 * covB) / determinant;
                a1 = (c01 * covR + c11 * covG + c12 * covB) / determinant;
                a2 = (c02 * covR + c12 * covG + c22 * covB) / determinant;
            }

            aR[i] = (float)a0;
            aG[i] = (float)a1;
            aB[i] = (float)a2;
            offset[i] = (float)(meanP[i] - a0 * mr - a1 * mg - a2 * mb);
        }

        var smoothR = BoxMean(aR, width, height, radius);
        var smoothG = BoxMean(aG, width, height, radius);
        var smoothB = BoxMean(aB, width, height, radius);
        var smoothOffset = BoxMean(offset, width, height, radius);
        var result = new float[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = smoothR[i] * red[i] + smoothG[i] * green[i] + smoothB[i] * blue[i] + smoothOffset[i];
        }

        return result;
    }

    /// <summary>
    /// Pulls the colour of soft-edge pixels (alpha 3..252) towards the average colour of the opaque pixels around them,
    /// so a removed white/green backdrop does not leave a coloured halo. Alpha is untouched.
    /// </summary>
    public static void Decontaminate(byte[] bgra, byte[] alpha, int width, int height, int radius)
    {
        if (bgra.Length != width * height * 4 || alpha.Length != width * height)
        {
            return;
        }

        int top = height, bottom = -1;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var value = alpha[y * width + x];
                if (value is > 2 and < 253)
                {
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                    break;
                }
            }
        }

        if (bottom < top)
        {
            return;
        }

        radius = Math.Max(3, radius);
        var halo = radius * 4;
        const int strip = 256;
        for (var start = top; start <= bottom; start += strip)
        {
            var coreTop = start;
            var coreBottom = Math.Min(bottom + 1, start + strip);
            var rowTop = Math.Max(0, coreTop - halo);
            var rowBottom = Math.Min(height, coreBottom + halo);
            var rows = rowBottom - rowTop;
            var weights = new float[width * rows];
            var channels = new float[3][];
            for (var c = 0; c < 3; c++)
            {
                channels[c] = new float[width * rows];
            }

            for (var y = 0; y < rows; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var source = (rowTop + y) * width + x;
                    if (alpha[source] < 253 || bgra[source * 4 + 3] < 253)
                    {
                        continue;
                    }

                    var index = y * width + x;
                    weights[index] = 1;
                    for (var c = 0; c < 3; c++)
                    {
                        channels[c][index] = bgra[source * 4 + c];
                    }
                }
            }

            var near = BoxMean(weights, width, rows, radius);
            var far = BoxMean(weights, width, rows, radius * 4);
            var nearColor = new float[3][];
            var farColor = new float[3][];
            for (var c = 0; c < 3; c++)
            {
                nearColor[c] = BoxMean(channels[c], width, rows, radius);
                farColor[c] = BoxMean(channels[c], width, rows, radius * 4);
            }

            for (var y = coreTop; y < coreBottom; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var a = alpha[y * width + x];
                    if (a is <= 2 or >= 253)
                    {
                        continue;
                    }

                    var local = (y - rowTop) * width + x;
                    var amount = Math.Clamp((255 - a) / 255f * 4f, 0f, 1f);
                    for (var c = 0; c < 3; c++)
                    {
                        float target;
                        if (near[local] > 1e-4f)
                        {
                            target = nearColor[c][local] / near[local];
                        }
                        else if (far[local] > 1e-4f)
                        {
                            target = farColor[c][local] / far[local];
                        }
                        else
                        {
                            continue;
                        }

                        var offset = (y * width + x) * 4 + c;
                        bgra[offset] = (byte)Math.Clamp((int)Math.Round(bgra[offset] + (target - bgra[offset]) * amount), 0, 255);
                    }
                }
            }
        }
    }

    private static float[] Multiply(float[] a, float[] b)
    {
        var result = new float[a.Length];
        for (var i = 0; i < a.Length; i++)
        {
            result[i] = a[i] * b[i];
        }

        return result;
    }
}
