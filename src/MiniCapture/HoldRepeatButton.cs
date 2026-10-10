using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace MiniCapture;

/// <summary>Timing of press-and-hold repeat: first step on press, then a delay, then a steady (later faster) repeat.</summary>
internal static class HoldRepeatTiming
{
    public const int InitialDelayMs = 400;
    public const int RepeatMs = 60;
    public const int FastRepeatMs = 30;
    public const int FastAfterMs = 1000;

    /// <summary>Delay before the next repeat, given how long the button has been held. Acceleration only applies to fine (1px) steps.</summary>
    public static int NextIntervalMs(int heldMs, bool accelerate) =>
        accelerate && heldMs >= FastAfterMs ? FastRepeatMs : RepeatMs;
}

/// <summary>A button that raises <see cref="ButtonBase.Click"/> on press and keeps raising it while held (mouse stays captured outside the button too).</summary>
public class HoldRepeatButton : System.Windows.Controls.Button
{
    private readonly DispatcherTimer _timer = new();
    private int _heldMs;

    /// <summary>When true, the repeat speeds up after a second of holding.</summary>
    public bool Accelerate { get; set; } = true;

    public HoldRepeatButton()
    {
        ClickMode = ClickMode.Press;
        Focusable = false;
        _timer.Tick += OnTick;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e); // raises the first Click and captures the mouse
        _heldMs = 0;
        _timer.Interval = TimeSpan.FromMilliseconds(HoldRepeatTiming.InitialDelayMs);
        _timer.Start();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _timer.Stop();
        base.OnMouseLeftButtonUp(e);
    }

    protected override void OnLostMouseCapture(System.Windows.Input.MouseEventArgs e)
    {
        _timer.Stop();
        base.OnLostMouseCapture(e);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!IsMouseCaptured || Mouse.LeftButton != MouseButtonState.Pressed || !IsVisible)
        {
            _timer.Stop();
            return;
        }

        _heldMs += (int)_timer.Interval.TotalMilliseconds;
        OnClick();
        _timer.Interval = TimeSpan.FromMilliseconds(HoldRepeatTiming.NextIntervalMs(_heldMs, Accelerate));
    }
}
