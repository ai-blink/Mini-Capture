using WpfColor = System.Windows.Media.Color;

namespace MiniCapture;

/// <summary>
/// Paint-bucket style fill on a Bgra32 pixel buffer: 4-connected region around the seed whose colors stay within a
/// tolerance of the seed color (alpha is ignored), optionally limited to a radius around the seed.
/// </summary>
internal static class SeedFill
{
    public const int MaxTolerance = 100;

    /// <summary>
    /// Marks the connected region (1 = filled). A pixel matches when |dR|+|dG|+|dB| to the seed color is at most
    /// 3 x <paramref name="tolerance"/> and it lies within <paramref name="radius"/> pixels of the seed (0 = no limit).
    /// </summary>
    public static (byte[] Mask, int Count) ComputeMask(
        byte[] bgra,
        int width,
        int height,
        int seedX,
        int seedY,
        int tolerance,
        int radius)
    {
        var mask = new byte[width * height];
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4 ||
            seedX < 0 || seedY < 0 || seedX >= width || seedY >= height)
        {
            return (mask, 0);
        }

        var seedOffset = (seedY * width + seedX) * 4;
        int seedB = bgra[seedOffset], seedG = bgra[seedOffset + 1], seedR = bgra[seedOffset + 2];
        var limit = Math.Clamp(tolerance, 0, MaxTolerance) * 3;
        var radiusSquared = radius <= 0 ? long.MaxValue : (long)radius * radius;

        bool Matches(int x, int y)
        {
            var index = y * width + x;
            if (mask[index] != 0)
            {
                return false;
            }

            long dx = x - seedX, dy = y - seedY;
            if (dx * dx + dy * dy > radiusSquared)
            {
                return false;
            }

            var offset = index * 4;
            return Math.Abs(bgra[offset] - seedB) + Math.Abs(bgra[offset + 1] - seedG) + Math.Abs(bgra[offset + 2] - seedR) <= limit;
        }

        var count = 0;
        var pending = new Stack<(int X, int Y)>();
        pending.Push((seedX, seedY));
        while (pending.Count > 0)
        {
            var (x, y) = pending.Pop();
            if (!Matches(x, y))
            {
                continue;
            }

            var left = x;
            while (left > 0 && Matches(left - 1, y))
            {
                left--;
            }

            var right = x;
            while (right < width - 1 && Matches(right + 1, y))
            {
                right++;
            }

            for (var i = left; i <= right; i++)
            {
                mask[y * width + i] = 1;
            }

            count += right - left + 1;

            foreach (var neighborY in new[] { y - 1, y + 1 })
            {
                if (neighborY < 0 || neighborY >= height)
                {
                    continue;
                }

                var inSpan = false;
                for (var i = left; i <= right; i++)
                {
                    if (Matches(i, neighborY))
                    {
                        if (!inSpan)
                        {
                            pending.Push((i, neighborY));
                            inSpan = true;
                        }
                    }
                    else
                    {
                        inSpan = false;
                    }
                }
            }
        }

        return (mask, count);
    }

    /// <summary>Grows the filled region by <paramref name="pixels"/> (4-neighbourhood); used to cover anti-aliased edges.</summary>
    public static (byte[] Mask, int Count) Expand(byte[] mask, int width, int height, int pixels)
    {
        var current = mask;
        for (var step = 0; step < pixels; step++)
        {
            var next = (byte[])current.Clone();
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (current[y * width + x] != 0)
                    {
                        continue;
                    }

                    if ((x > 0 && current[y * width + x - 1] != 0) ||
                        (x < width - 1 && current[y * width + x + 1] != 0) ||
                        (y > 0 && current[(y - 1) * width + x] != 0) ||
                        (y < height - 1 && current[(y + 1) * width + x] != 0))
                    {
                        next[y * width + x] = 1;
                    }
                }
            }

            current = next;
        }

        return (current, current.Count(value => value != 0));
    }

    /// <summary>Paints the mask with <paramref name="color"/> at <paramref name="alpha"/> over the straight-alpha Bgra32 buffer.</summary>
    public static void Blend(byte[] bgra, byte[] mask, WpfColor color, byte alpha)
    {
        var source = alpha / 255.0;
        for (var index = 0; index < mask.Length; index++)
        {
            if (mask[index] == 0)
            {
                continue;
            }

            var offset = index * 4;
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

    private static byte Mix(byte source, byte backdrop, double sourceAlpha, double backdropAlpha, double outAlpha) =>
        (byte)Math.Clamp((int)Math.Round((source * sourceAlpha + backdrop * backdropAlpha * (1 - sourceAlpha)) / outAlpha), 0, 255);
}
