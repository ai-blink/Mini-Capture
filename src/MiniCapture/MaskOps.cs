using System.Windows;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace MiniCapture;

// How a new rectangle / ellipse / region selection joins the existing mask (chosen with buttons, like Photoshop's Shift / Alt).
internal enum MaskCombine
{
    Replace,
    Add,
    Subtract,
    Intersect
}

/// <summary>
/// Pure operations on a mask buffer (width x height bytes, 0 = outside, 255 = inside). Every painting call returns the
/// rectangle it may have changed so an overlay can be refreshed cheaply (empty rect = nothing changed).
/// </summary>
internal static class MaskOps
{
    public const byte On = 255;

    public static readonly Int32Rect NoChange = new(0, 0, 0, 0);

    /// <summary>Stamps a filled disc; a diameter of 1 or less sets exactly the pixel under the center.</summary>
    public static Int32Rect StampDisc(byte[] mask, int width, int height, double centerX, double centerY, double diameter, byte value)
    {
        if (!double.IsFinite(centerX) || !double.IsFinite(centerY) || !double.IsFinite(diameter))
        {
            return NoChange;
        }

        if (diameter <= 1)
        {
            var px = (int)Math.Floor(centerX);
            var py = (int)Math.Floor(centerY);
            if (px < 0 || py < 0 || px >= width || py >= height)
            {
                return NoChange;
            }

            mask[py * width + px] = value;
            return new Int32Rect(px, py, 1, 1);
        }

        var radius = diameter / 2;
        var x0 = Math.Max(0, (int)Math.Floor(centerX - radius));
        var x1 = Math.Min(width - 1, (int)Math.Ceiling(centerX + radius));
        var y0 = Math.Max(0, (int)Math.Floor(centerY - radius));
        var y1 = Math.Min(height - 1, (int)Math.Ceiling(centerY + radius));
        if (x1 < x0 || y1 < y0)
        {
            return NoChange;
        }

        var limit = radius * radius;
        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                double dx = x + 0.5 - centerX, dy = y + 0.5 - centerY;
                if (dx * dx + dy * dy <= limit)
                {
                    mask[y * width + x] = value;
                }
            }
        }

        return new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    /// <summary>Drags a disc from <paramref name="from"/> to <paramref name="to"/> without gaps.</summary>
    public static Int32Rect StampSegment(byte[] mask, int width, int height, WpfPoint from, WpfPoint to, double diameter, byte value)
    {
        var length = Math.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y));
        var step = Math.Max(0.5, Math.Min(diameter, 8) / 4);
        var steps = double.IsFinite(length) ? Math.Max(1, (int)Math.Ceiling(length / step)) : 1;
        var dirty = NoChange;
        for (var i = 0; i <= steps; i++)
        {
            var t = (double)i / steps;
            dirty = Union(dirty, StampDisc(mask, width, height, from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, diameter, value));
        }

        return dirty;
    }

    /// <summary>Fills a polygon (even-odd rule, a pixel counts when its center is inside).</summary>
    public static Int32Rect FillPolygon(byte[] mask, int width, int height, IReadOnlyList<WpfPoint> points, byte value)
    {
        if (points.Count < 3 || points.Any(point => !double.IsFinite(point.X) || !double.IsFinite(point.Y)))
        {
            return NoChange;
        }

        var minY = Math.Max(0, (int)Math.Floor(points.Min(point => point.Y)));
        var maxY = Math.Min(height - 1, (int)Math.Ceiling(points.Max(point => point.Y)));
        var dirty = NoChange;
        var crossings = new List<double>();
        for (var y = minY; y <= maxY; y++)
        {
            var scan = y + 0.5;
            crossings.Clear();
            for (var i = 0; i < points.Count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                if ((a.Y <= scan && b.Y > scan) || (b.Y <= scan && a.Y > scan))
                {
                    crossings.Add(a.X + (scan - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                }
            }

            crossings.Sort();
            for (var i = 0; i + 1 < crossings.Count; i += 2)
            {
                var left = Math.Max(0, (int)Math.Ceiling(crossings[i] - 0.5));
                var right = Math.Min(width - 1, (int)Math.Floor(crossings[i + 1] - 0.5));
                if (right < left)
                {
                    continue;
                }

                for (var x = left; x <= right; x++)
                {
                    mask[y * width + x] = value;
                }

                dirty = Union(dirty, new Int32Rect(left, y, right - left + 1, 1));
            }
        }

        return dirty;
    }

    /// <summary>Fills the pixels whose centre lies inside the rectangle (pixel coordinates, may be fractional).</summary>
    public static void FillRectangle(byte[] region, int width, int height, WpfRect bounds)
    {
        FillShape(region, width, height, bounds, ellipse: false);
    }

    /// <summary>Fills the pixels whose centre lies inside the ellipse that fits the bounds.</summary>
    public static void FillEllipse(byte[] region, int width, int height, WpfRect bounds)
    {
        FillShape(region, width, height, bounds, ellipse: true);
    }

    private static void FillShape(byte[] region, int width, int height, WpfRect bounds, bool ellipse)
    {
        if (bounds.IsEmpty || !double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y) ||
            !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height))
        {
            return;
        }

        var x0 = Math.Max(0, (int)Math.Floor(bounds.Left));
        var x1 = Math.Min(width - 1, (int)Math.Ceiling(bounds.Right));
        var y0 = Math.Max(0, (int)Math.Floor(bounds.Top));
        var y1 = Math.Min(height - 1, (int)Math.Ceiling(bounds.Bottom));
        double cx = bounds.X + bounds.Width / 2, cy = bounds.Y + bounds.Height / 2;
        double rx = bounds.Width / 2, ry = bounds.Height / 2;
        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                double px = x + 0.5, py = y + 0.5;
                var inside = ellipse
                    ? rx > 0 && ry > 0 && ((px - cx) * (px - cx)) / (rx * rx) + ((py - cy) * (py - cy)) / (ry * ry) <= 1
                    : px >= bounds.Left && px <= bounds.Right && py >= bounds.Top && py <= bounds.Bottom;
                if (inside)
                {
                    region[y * width + x] = On;
                }
            }
        }
    }

    /// <summary>Photoshop-style combine of a new selection with the existing one; returns how many pixels changed.</summary>
    public static int Combine(byte[] mask, byte[] region, MaskCombine mode)
    {
        var changed = 0;
        var length = Math.Min(mask.Length, region.Length);
        for (var i = 0; i < length; i++)
        {
            var was = mask[i] != 0;
            var inRegion = region[i] != 0;
            var now = mode switch
            {
                MaskCombine.Replace => inRegion,
                MaskCombine.Add => was || inRegion,
                MaskCombine.Subtract => was && !inRegion,
                _ => was && inRegion
            };
            if (now != was)
            {
                changed++;
            }

            mask[i] = now ? On : (byte)0;
        }

        return changed;
    }

    /// <summary>Sets every pixel of <paramref name="region"/> (non-zero) in <paramref name="mask"/> to <paramref name="value"/>.</summary>
    public static int Merge(byte[] mask, byte[] region, byte value)
    {
        var changed = 0;
        var length = Math.Min(mask.Length, region.Length);
        for (var i = 0; i < length; i++)
        {
            if (region[i] != 0 && mask[i] != value)
            {
                mask[i] = value;
                changed++;
            }
        }

        return changed;
    }

    public static void Invert(byte[] mask)
    {
        for (var i = 0; i < mask.Length; i++)
        {
            mask[i] = (byte)(255 - mask[i]);
        }
    }

    public static int Count(byte[] mask) => mask.Count(value => value != 0);

    /// <summary>Smallest rectangle containing every non-zero pixel, or null for an empty mask.</summary>
    public static Int32Rect? Bounds(byte[] mask, int width, int height)
    {
        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (mask[y * width + x] == 0)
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

    /// <summary>Soft edge: a separable box blur of the given radius (0 returns a copy). Uniform areas stay unchanged.</summary>
    public static byte[] Feather(byte[] mask, int width, int height, int radius)
    {
        if (radius <= 0)
        {
            return (byte[])mask.Clone();
        }

        var horizontal = new byte[mask.Length];
        var result = new byte[mask.Length];
        var window = radius * 2 + 1;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var sum = 0;
                for (var k = -radius; k <= radius; k++)
                {
                    sum += mask[y * width + Math.Clamp(x + k, 0, width - 1)];
                }

                horizontal[y * width + x] = (byte)((sum + window / 2) / window);
            }
        }

        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                var sum = 0;
                for (var k = -radius; k <= radius; k++)
                {
                    sum += horizontal[Math.Clamp(y + k, 0, height - 1) * width + x];
                }

                result[y * width + x] = (byte)((sum + window / 2) / window);
            }
        }

        return result;
    }

    public static Int32Rect Union(Int32Rect first, Int32Rect second)
    {
        if (first.Width <= 0 || first.Height <= 0)
        {
            return second;
        }

        if (second.Width <= 0 || second.Height <= 0)
        {
            return first;
        }

        var left = Math.Min(first.X, second.X);
        var top = Math.Min(first.Y, second.Y);
        var right = Math.Max(first.X + first.Width, second.X + second.Width);
        var bottom = Math.Max(first.Y + first.Height, second.Y + second.Height);
        return new Int32Rect(left, top, right - left, bottom - top);
    }
}
