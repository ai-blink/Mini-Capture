using System.Drawing;

namespace MiniCapture;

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
