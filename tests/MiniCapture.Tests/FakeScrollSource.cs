using System.Drawing;
using System.ComponentModel;
using MiniCapture;

sealed class FakeScrollSource : MiniCapture.IScrollSource
{
    private readonly System.Drawing.Bitmap _page;
    private readonly System.Drawing.Bitmap _header;
    private readonly System.Drawing.Bitmap _footer;
    private readonly int _viewRows;
    private readonly int _pixelsPerNotch;
    private int _offset;

    private readonly int _glitchOnScroll;
    private int _scrolls;
    private int _noisyCaptures;
    private int _noiseSeed = 1000;

    /// <param name="glitchOnScroll">1-based scroll step whose settle phase only sees changing noise frames (0 = never).</param>
    private readonly bool _messageScrollWorks;
    private bool _fallback;

    public int FallbackSwitches { get; private set; }

    public bool UseFallbackScroll()
    {
        if (_fallback)
        {
            return false;
        }

        _fallback = true;
        FallbackSwitches++;
        return true;
    }

    public FakeScrollSource(System.Drawing.Bitmap page, System.Drawing.Bitmap header, System.Drawing.Bitmap footer, int viewRows, int pixelsPerNotch, int glitchOnScroll = 0, bool messageScrollWorks = true)
    {
        _messageScrollWorks = messageScrollWorks;
        _glitchOnScroll = glitchOnScroll;
        _page = page;
        _header = header;
        _footer = footer;
        _viewRows = viewRows;
        _pixelsPerNotch = pixelsPerNotch;
    }

    public int SettleDelayMilliseconds => 0;

    public Task<bool> ScrollDownAsync(int notches)
    {
        if (_messageScrollWorks || _fallback)
        {
            _offset = Math.Min(_page.Height - _viewRows, _offset + (notches * _pixelsPerNotch));
        }

        _scrolls++;
        if (_scrolls == _glitchOnScroll)
        {
            _noisyCaptures = 1; // this source has no settle delay, so one look = one capture: the first look is noise
        }

        return Task.FromResult(true);
    }

    /// <summary>1-based scroll step after which the source delivers no frame for <see cref="NoFrameCount"/> captures (0 = never).</summary>
    public int NoFrameOnScroll { get; init; }

    public int NoFrameCount { get; init; }

    private int _noFrames;

    public Task<System.Drawing.Bitmap?> CaptureFrameAsync()
    {
        if (_scrolls == NoFrameOnScroll && NoFrameOnScroll > 0 && _noFrameArmed == false)
        {
            _noFrameArmed = true;
            _noFrames = NoFrameCount;
        }

        if (_noFrames > 0)
        {
            _noFrames--;
            return Task.FromResult<System.Drawing.Bitmap?>(null);
        }

        return Task.FromResult<System.Drawing.Bitmap?>(RenderFrame());
    }

    private bool _noFrameArmed;

    private System.Drawing.Bitmap RenderFrame()
    {
        if (_noisyCaptures > 0)
        {
            _noisyCaptures--;
            var noise = new System.Drawing.Bitmap(_page.Width, _header.Height + _viewRows + _footer.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var rng = new Random(_noiseSeed++);
            for (var y = 0; y < noise.Height; y++)
            {
                for (var x = 0; x < noise.Width; x++)
                {
                    noise.SetPixel(x, y, System.Drawing.Color.FromArgb(255, rng.Next(256), rng.Next(256), rng.Next(256)));
                }
            }

            return noise;
        }

        var frame = new System.Drawing.Bitmap(_page.Width, _header.Height + _viewRows + _footer.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = System.Drawing.Graphics.FromImage(frame);
        g.DrawImageUnscaled(_header, 0, 0);
        g.DrawImage(_page, new System.Drawing.Rectangle(0, _header.Height, _page.Width, _viewRows), new System.Drawing.Rectangle(0, _offset, _page.Width, _viewRows), System.Drawing.GraphicsUnit.Pixel);
        g.DrawImageUnscaled(_footer, 0, _header.Height + _viewRows);
        if (SidebarColumns > 0)
        {
            // A strip that never scrolls (a browser's side bar): flat dark with two icons at fixed frame rows.
            using var strip = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 20, 22, 28));
            using var iconA = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 74, 140, 255));
            using var iconB = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 150, 160, 170));
            g.FillRectangle(strip, 0, 0, SidebarColumns, frame.Height);
            g.FillRectangle(iconA, 2, 50, SidebarColumns - 4, 22);
            g.FillRectangle(iconB, 2, frame.Height - 40, SidebarColumns - 4, 22);
        }

        return frame;
    }

    public int SidebarColumns { get; init; }
}
