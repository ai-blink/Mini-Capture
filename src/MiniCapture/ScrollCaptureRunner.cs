using System.Drawing;
using System.Drawing.Drawing2D;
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

/// <summary>Where the frames come from and how the target scrolls; real = screen copy + mouse wheel, tests = a synthetic page.</summary>
internal interface IScrollSource
{
    /// <summary>Wait after a scroll before the frame is trusted (smooth-scroll animations).</summary>
    int SettleDelayMilliseconds { get; }

    /// <summary>Right-edge columns left out of the row hashes (the target's scrollbar strip).</summary>
    int IgnoreRightPixels => ScrollMatch.IgnoreRightPixels;

    /// <summary>Left-edge columns are not hashed either: a window frame / border shade can vary per row and never scrolls with the content.</summary>
    int IgnoreLeftPixels => 0;

    /// <summary>Scrolls down; false = nothing was sent (e.g. the pointer is away from the target), so the caller must not treat the frame as an end-of-page.</summary>
    Task<bool> ScrollDownAsync(int notches);

    /// <summary>Called when the first scroll changed nothing: switches to a different way of scrolling. False = no other way left.</summary>
    bool UseFallbackScroll() => false;

    /// <summary>One frame of the target; null = this source could not deliver one right now (the caller retries, it must not mix in another source).</summary>
    Task<Bitmap?> CaptureFrameAsync();
}

internal sealed class ScrollCaptureControl
{
    public volatile bool Abort;
    public volatile bool Finish;
}

internal enum ScrollEnd
{
    ReachedEnd,
    NotScrollable,
    Finished,
    HitMaxHeight,
    MatchLost,
    Aborted
}

internal sealed record ScrollProgress(int Pieces, int Height, Bitmap Frame);

internal sealed record ScrollCaptureResult(Bitmap? Image, ScrollEnd End, int Pieces);

/// <summary>Scrolls a target, captures a frame per step and stitches the new rows together (fixed header/footer are kept once).</summary>
internal static class ScrollCaptureRunner
{
    private const int MaxSettleTries = 8;
    private const int MaxLostRetries = 2;
    private const int MaxFrameTries = 3;
    private const double TargetStepFraction = 0.6;
    private const int DefaultPixelsPerNotch = 100;

    public static async Task<ScrollCaptureResult> RunAsync(IScrollSource source, int maxHeight, ScrollCaptureControl control, Action<ScrollProgress>? report)
    {
        var chunks = new List<Bitmap>();
        Bitmap? previous = null;
        try
        {
            var first = await SettledFrameAsync(source);
            if (first is null)
            {
                return new ScrollCaptureResult(null, ScrollEnd.NotScrollable, 0); // the target never delivered a frame
            }

            previous = first;
            var ignore = source.IgnoreRightPixels;
            var ignoreLeft = source.IgnoreLeftPixels;
            var previousHash = await Task.Run(() => ScrollMatch.HashRows(first, ignore, ignoreLeft));
            var frameHeight = first.Height;
            report?.Invoke(new ScrollProgress(1, frameHeight, first));

            var top = 0;
            var bottom = 0;
            var calibrated = false;
            var total = 0;
            double pixelsPerNotch = DefaultPixelsPerNotch;
            var notches = 1;
            var end = ScrollEnd.Finished;
            bool[]? skipColumns = null;
            var triedFallback = false;
            var lostRetries = 0;
            var recapture = false;
            var zeroRetries = 0; // a stalled or slow scroll looks like "no movement": scroll once more before calling it the end

            while (true)
            {
                if (control.Abort)
                {
                    return new ScrollCaptureResult(null, ScrollEnd.Aborted, chunks.Count);
                }

                if (control.Finish)
                {
                    end = ScrollEnd.Finished;
                    break;
                }

                // After a failed match the page is already scrolled; capture again in place instead of scrolling further.
                if (!recapture && !await source.ScrollDownAsync(notches))
                {
                    continue; // the pointer is away from the target; check Abort/Finish again and wait
                }

                recapture = false;
                var next = await SettledFrameAsync(source);
                if (next is null)
                {
                    // The target could not render right now (busy or hung). Look again in place, a few times, then stop with what we have.
                    if (lostRetries++ < MaxLostRetries)
                    {
                        recapture = true;
                        continue;
                    }

                    end = ScrollEnd.MatchLost;
                    break;
                }

                var nextHash = await Task.Run(() => ScrollMatch.HashRows(next, ignore, ignoreLeft, skipColumns));

                if (!calibrated)
                {
                    if (ScrollMatch.SameRows(previousHash, nextHash, 0, frameHeight))
                    {
                        next.Dispose();
                        if (zeroRetries++ < 1)
                        {
                            continue;
                        }

                        if (!triedFallback && source.UseFallbackScroll())
                        {
                            triedFallback = true; // the target ignored the first way of scrolling; try the next one before calling the page unscrollable
                            zeroRetries = 0;
                            continue;
                        }

                        end = ScrollEnd.NotScrollable;
                        break;
                    }

                    // The first real movement shows which columns stay put (a browser's side strip with icons, a docked bar): their
                    // row-specific pixels would count as mismatches in every comparison, so they leave the hashes for the whole run.
                    skipColumns = ScrollMatch.StaticColumns(first, next, ignoreLeft, ignore);
                    if (skipColumns is not null)
                    {
                        var columns = skipColumns;
                        previousHash = await Task.Run(() => ScrollMatch.HashRows(first, ignore, ignoreLeft, columns));
                        nextHash = await Task.Run(() => ScrollMatch.HashRows(next, ignore, ignoreLeft, columns));
                    }

                    (top, bottom) = ScrollMatch.StickyRows(previousHash, nextHash, frameHeight / 3);
                    calibrated = true;
                    chunks.Add(Crop(first, 0, frameHeight - bottom));
                    total = frameHeight - bottom;
                }

                var expected = (int)Math.Round(pixelsPerNotch * notches);
                var currentPrevious = previousHash;
                var shift = await Task.Run(() => ScrollMatch.FindShift(currentPrevious, nextHash, top, bottom, calibrated && chunks.Count > 1 ? expected : 0));
                if (shift == 0)
                {
                    next.Dispose();
                    if (zeroRetries++ < 1)
                    {
                        continue;
                    }

                    end = ScrollEnd.ReachedEnd;
                    break;
                }

                if (shift < 0)
                {
                    next.Dispose();
                    if (lostRetries++ < MaxLostRetries)
                    {
                        recapture = true; // a half-rendered or momentarily changed frame often matches on the next look
                        continue;
                    }

                    end = ScrollEnd.MatchLost;
                    break;
                }

                zeroRetries = 0;
                lostRetries = 0;
                chunks.Add(Crop(next, frameHeight - bottom - shift, shift));
                total += shift;
                pixelsPerNotch = (double)shift / notches;
                previous.Dispose();
                previous = next;
                previousHash = nextHash;
                report?.Invoke(new ScrollProgress(chunks.Count, total + bottom, next));

                var contentRows = frameHeight - top - bottom;
                notches = Math.Clamp((int)(TargetStepFraction * contentRows / Math.Max(1, pixelsPerNotch)), 1, 40);
                if (total + bottom >= maxHeight)
                {
                    end = ScrollEnd.HitMaxHeight;
                    break;
                }
            }

            if (!calibrated)
            {
                // Never scrolled: the first frame is the whole result.
                return new ScrollCaptureResult(new Bitmap(first), end, 1);
            }

            if (bottom > 0)
            {
                chunks.Add(Crop(previous, frameHeight - bottom, bottom));
            }

            return new ScrollCaptureResult(Compose(chunks), end, chunks.Count);
        }
        finally
        {
            previous?.Dispose();
            foreach (var chunk in chunks)
            {
                chunk.Dispose();
            }
        }
    }

    // Captures until two consecutive frames are identical (animations done) or the tries run out.
    // Null = the source delivered no frame in a few looks (the caller decides what that means).
    private static async Task<Bitmap?> SettledFrameAsync(IScrollSource source)
    {
        if (source.SettleDelayMilliseconds > 0)
        {
            await Task.Delay(source.SettleDelayMilliseconds);
        }

        Bitmap? frame = null;
        for (var attempt = 0; attempt < MaxFrameTries && frame is null; attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(Math.Max(40, source.SettleDelayMilliseconds / 2));
            }

            frame = await source.CaptureFrameAsync();
        }

        if (frame is null)
        {
            return null;
        }

        var ignore = source.IgnoreRightPixels;
        var ignoreLeft = source.IgnoreLeftPixels;
        var hash = await Task.Run(() => ScrollMatch.HashRows(frame, ignore, ignoreLeft));
        for (var i = 0; i < MaxSettleTries && source.SettleDelayMilliseconds > 0; i++)
        {
            await Task.Delay(Math.Max(40, source.SettleDelayMilliseconds / 2));
            var again = await source.CaptureFrameAsync();
            if (again is null)
            {
                continue; // keep the last good frame and look again
            }

            var againHash = await Task.Run(() => ScrollMatch.HashRows(again, ignore, ignoreLeft));
            var same = ScrollMatch.SameRows(hash, againHash, 0, hash.Length);
            frame.Dispose();
            frame = again;
            hash = againHash;
            if (same)
            {
                break;
            }
        }

        return frame;
    }

    private static Bitmap Crop(Bitmap source, int y, int height)
    {
        var piece = new Bitmap(source.Width, height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(piece);
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.DrawImage(source, new Rectangle(0, 0, source.Width, height), new Rectangle(0, y, source.Width, height), GraphicsUnit.Pixel);
        return piece;
    }

    private static Bitmap Compose(List<Bitmap> chunks)
    {
        var width = chunks[0].Width;
        var height = chunks.Sum(chunk => chunk.Height);
        var result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(result);
        graphics.CompositingMode = CompositingMode.SourceCopy;
        var y = 0;
        foreach (var chunk in chunks)
        {
            graphics.DrawImageUnscaled(chunk, 0, y);
            y += chunk.Height;
        }

        return result;
    }
}
