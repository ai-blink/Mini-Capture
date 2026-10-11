using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MiniCapture;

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
