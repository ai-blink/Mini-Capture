using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniCapture;

/// <summary>Pure matching maths for scrolling capture: per-row hashes, fixed header/footer detection and the scroll distance between two frames.</summary>
internal static class ScrollMatch
{
    /// <summary>Right-edge columns are not hashed: a scrollbar thumb changes on every step and would break every row.</summary>
    public const int IgnoreRightPixels = 24;

    /// <param name="skipColumns">Columns that never scroll with the content (a browser's side strip, a docked panel); true = leave out.</param>
    public static int[] HashRows(Bitmap bitmap, int ignoreRight = IgnoreRightPixels, int ignoreLeft = 0, bool[]? skipColumns = null)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var hashes = new int[bitmap.Height];
            var first = Math.Clamp(ignoreLeft, 0, Math.Max(0, bitmap.Width - 2));
            var used = Math.Max(first + 1, bitmap.Width - ignoreRight);
            var row = new int[bitmap.Width];
            for (var y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, bitmap.Width);
                var hash = 2166136261u;
                for (var x = first; x < used; x++)
                {
                    if (skipColumns is not null && x < skipColumns.Length && skipColumns[x])
                    {
                        continue;
                    }

                    hash = (hash ^ (uint)(row[x] & 0x00FFFFFF)) * 16777619u;
                }

                hashes[y] = (int)hash;
            }

            return hashes;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    /// <summary>
    /// Columns that hold the same pixels at the same row in (almost) every row of two frames taken at different scroll positions:
    /// they do not scroll (a side strip with icons, a docked bar). Their row-specific content would count as mismatches in
    /// every comparison, so they are left out of the row hashes. Null when nothing useful would be left out, or too little would remain.
    /// </summary>
    public static bool[]? StaticColumns(Bitmap a, Bitmap b, int ignoreLeft, int ignoreRight)
    {
        if (a.Width != b.Width || a.Height != b.Height)
        {
            return null;
        }

        var width = a.Width;
        var height = a.Height;
        var rect = new Rectangle(0, 0, width, height);
        var da = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var db = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var differing = new int[width];
            var varies = new bool[width]; // the column is not one flat colour: it carries row-specific content
            var rowA = new int[width];
            var rowB = new int[width];
            var top = new int[width];
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(da.Scan0 + (y * da.Stride), rowA, 0, width);
                Marshal.Copy(db.Scan0 + (y * db.Stride), rowB, 0, width);
                for (var x = 0; x < width; x++)
                {
                    var pixel = rowA[x] & 0x00FFFFFF;
                    if (y == 0)
                    {
                        top[x] = pixel;
                    }
                    else if (pixel != top[x])
                    {
                        varies[x] = true;
                    }

                    if (pixel != (rowB[x] & 0x00FFFFFF))
                    {
                        differing[x]++;
                    }
                }
            }

            var first = Math.Clamp(ignoreLeft, 0, Math.Max(0, width - 2));
            var used = Math.Max(first + 1, width - ignoreRight);
            var allowed = height / 100; // a blinking caret or a hover highlight must not make a static column look scrolling
            var skip = new bool[width];
            var skipped = 0;
            var remaining = 0;
            for (var x = first; x < used; x++)
            {
                if (differing[x] <= allowed && varies[x])
                {
                    skip[x] = true;
                    skipped++;
                }
                else
                {
                    remaining++;
                }
            }

            // Flat columns (blank margins) are not touched: they hash the same either way. Never leave too few columns to tell rows apart.
            return skipped == 0 || remaining < Math.Max(16, (used - first) / 10) ? null : skip;
        }
        finally
        {
            a.UnlockBits(da);
            b.UnlockBits(db);
        }
    }

    public static bool SameRows(int[] a, int[] b, int from, int to)
    {
        for (var i = from; i < to; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Rows that did not move between two frames at the top (sticky header) and bottom (footer); each capped at <paramref name="maxEach"/>.</summary>
    public static (int Top, int Bottom) StickyRows(int[] previous, int[] next, int maxEach)
    {
        var height = previous.Length;
        var top = 0;
        while (top < maxEach && top < height && previous[top] == next[top])
        {
            top++;
        }

        var bottom = 0;
        while (bottom < maxEach && bottom < height - top && previous[height - 1 - bottom] == next[height - 1 - bottom])
        {
            bottom++;
        }

        return (top, bottom);
    }

    /// <summary>
    /// How many rows the content moved up between two frames (<c>next[y] == previous[y + d]</c> inside the non-sticky band).
    /// 0 = nothing moved, -1 = no confident match. <paramref name="expected"/> (0 = unknown) breaks ties between repeating patterns.
    /// </summary>
    public static int FindShift(int[] previous, int[] next, int top, int bottom, int expected)
    {
        var end = previous.Length - bottom;
        var length = end - top;
        if (length <= 0)
        {
            return -1;
        }

        if (SameRows(previous, next, top, end))
        {
            return 0;
        }

        var minOverlap = Math.Max(8, length / 6);
        var maxShift = length - minOverlap;
        var mismatches = new int[maxShift + 1];
        var best = int.MaxValue;
        for (var d = 1; d <= maxShift; d++)
        {
            var overlap = length - d;
            var allowed = (int)(overlap * 0.03) + 1;
            var count = 0;
            for (var y = 0; y < overlap && count <= allowed; y++)
            {
                if (next[top + y] != previous[top + y + d])
                {
                    count++;
                }
            }

            mismatches[d] = count <= allowed ? count : int.MaxValue;
            best = Math.Min(best, mismatches[d]);
        }

        if (best == int.MaxValue)
        {
            return -1;
        }

        var chosen = -1;
        for (var d = 1; d <= maxShift; d++)
        {
            if (mismatches[d] > best + 1)
            {
                continue;
            }

            if (chosen < 0 || (expected > 0 && Math.Abs(d - expected) < Math.Abs(chosen - expected)))
            {
                chosen = d;
            }
        }

        return chosen;
    }
}
