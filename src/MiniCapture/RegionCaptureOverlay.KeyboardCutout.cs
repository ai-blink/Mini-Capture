using System.Windows.Interop;

namespace MiniCapture;

public partial class RegionCaptureOverlay
{
    // ---- on-screen keyboard cut-out ------------------------------------------------------------
    // The overlay is a full-screen topmost window (an opaque snapshot in frozen/timer mode), so it covers osk.exe and the
    // keyboard cannot be clicked. Clip the keyboard's rectangle out of the overlay so the real, live keyboard shows
    // through and receives the clicks (osk.exe never takes focus, so the overlay keeps it).
    private System.Windows.Threading.DispatcherTimer? _keyboardTimer;
    private string _keyboardCutoutSignature = string.Empty;

    private void StartKeyboardCutout()
    {
        UpdateKeyboardCutout();
        _keyboardTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _keyboardTimer.Tick += (_, _) => UpdateKeyboardCutout();
        _keyboardTimer.Start();
        Closed += (_, _) => _keyboardTimer?.Stop();
    }

    private void UpdateKeyboardCutout()
    {
        try
        {
            if (!NativeWindowApi.TryGetWindowRectangle(new WindowInteropHelper(this).Handle, out var window))
            {
                return;
            }

            var keyboards = OnScreenKeyboards.FindRectangles();
            var signature = $"{window}|{string.Join(";", keyboards)}";
            if (signature == _keyboardCutoutSignature)
            {
                return;
            }

            _keyboardCutoutSignature = signature;
            OverlayCanvas.Clip = OnScreenKeyboards.CreateOverlayClip(window, keyboards, _fromDevice);
        }
        catch (Exception)
        {
            // Best effort: without the cut-out the overlay simply behaves as before.
        }
    }
}
