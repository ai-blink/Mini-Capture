using WpfColor = System.Windows.Media.Color;

namespace MiniCapture;

/// <summary>Palette and stamp maths of the pixel pen (UX rework S3); pure so it is unit-tested without a window.</summary>
internal static class PixelPen
{
    public const int MaxBrushSize = 64;

    // PICO-8 style 16 colours: a small, well separated palette that suits pixel work.
    public static readonly IReadOnlyList<WpfColor> DefaultPalette =
    [
        WpfColor.FromRgb(0x00, 0x00, 0x00), WpfColor.FromRgb(0x1D, 0x2B, 0x53), WpfColor.FromRgb(0x7E, 0x25, 0x53), WpfColor.FromRgb(0x00, 0x87, 0x51),
        WpfColor.FromRgb(0xAB, 0x52, 0x36), WpfColor.FromRgb(0x5F, 0x57, 0x4F), WpfColor.FromRgb(0xC2, 0xC3, 0xC7), WpfColor.FromRgb(0xFF, 0xF1, 0xE8),
        WpfColor.FromRgb(0xFF, 0x00, 0x4D), WpfColor.FromRgb(0xFF, 0xA3, 0x00), WpfColor.FromRgb(0xFF, 0xEC, 0x27), WpfColor.FromRgb(0x00, 0xE4, 0x36),
        WpfColor.FromRgb(0x29, 0xAD, 0xFF), WpfColor.FromRgb(0x83, 0x76, 0x9C), WpfColor.FromRgb(0xFF, 0x77, 0xA8), WpfColor.FromRgb(0xFF, 0xCC, 0xAA)
    ];

    /// <summary>
    /// Writes a <paramref name="size"/> x <paramref name="size"/> block whose top-left is (x, y) into straight-alpha BGRA pixels.
    /// <paramref name="erase"/> makes the pixels fully transparent. Returns how many pixels lie inside the image.
    /// </summary>
    public static int Stamp(byte[] bgra, int width, int height, int x, int y, int size, WpfColor color, bool erase)
    {
        size = Math.Clamp(size, 1, MaxBrushSize);
        var written = 0;
        for (var row = Math.Max(0, y); row < Math.Min(height, y + size); row++)
        {
            for (var column = Math.Max(0, x); column < Math.Min(width, x + size); column++)
            {
                var offset = ((row * width) + column) * 4;
                bgra[offset] = erase ? (byte)0 : color.B;
                bgra[offset + 1] = erase ? (byte)0 : color.G;
                bgra[offset + 2] = erase ? (byte)0 : color.R;
                bgra[offset + 3] = erase ? (byte)0 : color.A;
                written++;
            }
        }

        return written;
    }

    /// <summary>Moves the lightness by <paramref name="delta"/> (-1..1, in HSL) keeping hue, saturation and alpha.</summary>
    public static WpfColor Shade(WpfColor color, double delta)
    {
        var (h, s, l) = ToHsl(color);
        return FromHsl(h, s, Math.Clamp(l + delta, 0, 1), color.A);
    }

    /// <summary>Next/previous palette index with wrap-around; an unknown current colour (-1) starts at the first/last entry.</summary>
    public static int Cycle(int index, int count, int step)
    {
        if (count <= 0)
        {
            return -1;
        }

        if (index < 0)
        {
            return step >= 0 ? 0 : count - 1;
        }

        return (((index + step) % count) + count) % count;
    }

    private static (double H, double S, double L) ToHsl(WpfColor color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        if (Math.Abs(max - min) < 1e-9)
        {
            return (0, 0, l);
        }

        var d = max - min;
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h;
        if (max == r)
        {
            h = ((g - b) / d) + (g < b ? 6 : 0);
        }
        else if (max == g)
        {
            h = ((b - r) / d) + 2;
        }
        else
        {
            h = ((r - g) / d) + 4;
        }

        return (h / 6, s, l);
    }

    private static WpfColor FromHsl(double h, double s, double l, byte alpha)
    {
        if (s < 1e-9)
        {
            var gray = (byte)Math.Round(l * 255);
            return WpfColor.FromArgb(alpha, gray, gray, gray);
        }

        var q = l < 0.5 ? l * (1 + s) : l + s - (l * s);
        var p = (2 * l) - q;
        return WpfColor.FromArgb(
            alpha,
            (byte)Math.Round(Hue(p, q, h + (1.0 / 3)) * 255),
            (byte)Math.Round(Hue(p, q, h) * 255),
            (byte)Math.Round(Hue(p, q, h - (1.0 / 3)) * 255));
    }

    private static double Hue(double p, double q, double t)
    {
        if (t < 0)
        {
            t += 1;
        }

        if (t > 1)
        {
            t -= 1;
        }

        if (t < 1.0 / 6)
        {
            return p + ((q - p) * 6 * t);
        }

        if (t < 0.5)
        {
            return q;
        }

        return t < 2.0 / 3 ? p + ((q - p) * ((2.0 / 3) - t) * 6) : p;
    }
}
