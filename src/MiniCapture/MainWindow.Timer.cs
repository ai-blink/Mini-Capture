using System.IO;
using MiniCapture.Resources;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfPoint = System.Windows.Point;
using WpfToolTip = System.Windows.Controls.ToolTip;

namespace MiniCapture;

public partial class MainWindow
{
    private void OnTimerDelayClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string secondsText } && int.TryParse(secondsText, out var seconds))
        {
            ApplyTimerDelay(seconds);
        }
    }

    // Custom delay: 1-60 seconds typed or counted with the hold-repeat -/+ buttons.
    private int ReadCustomDelay() =>
        int.TryParse(TimerCustomBox.Text, out var value) ? Math.Clamp(value, 1, 60) : Math.Clamp(_captureDelaySeconds > 0 ? _captureDelaySeconds : 15, 1, 60);

    private void OnTimerCustomStepClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string step } && int.TryParse(step, out var delta))
        {
            TimerCustomBox.Text = Math.Clamp(ReadCustomDelay() + delta, 1, 60).ToString();
        }
    }

    private void OnTimerCustomApplyClick(object sender, RoutedEventArgs e) => ApplyTimerDelay(ReadCustomDelay());

    private void OnTimerCustomKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyTimerDelay(ReadCustomDelay());
            e.Handled = true;
        }
    }

    private void ApplyTimerDelay(int seconds)
    {
        seconds = Math.Clamp(seconds, 0, 60);
        _captureDelaySeconds = seconds;
        _settings.TimerDelaySeconds = seconds;
        var saved = SaveSettings(_settings);
        ApplyTimerButtonText();
        TimerPopup.IsOpen = false;
        if (!saved)
        {
            return;
        }

        ShowStatus(seconds == 0 ? Strings.Main_Status_TimerOff : string.Format(Strings.Main_Status_GlobalDelaySet, seconds));
    }

    // Highlights the chip that matches the current delay and seeds the custom box.
    private void UpdateTimerChips()
    {
        foreach (var chip in TimerChips.Children.OfType<System.Windows.Controls.Button>())
        {
            var selected = chip.Tag is string tag && int.TryParse(tag, out var value) && value == _captureDelaySeconds;
            chip.Background = (System.Windows.Media.Brush)FindResource(selected ? "SettingsAccentBrush" : "SettingsPanelAltBrush");
            chip.Foreground = (System.Windows.Media.Brush)FindResource(selected ? "ViewerOnAccentTextBrush" : "SettingsTextBrush");
        }

        TimerCustomBox.Text = (_captureDelaySeconds > 0 ? _captureDelaySeconds : 15).ToString();
    }

    private void ApplyTimerButtonText()
    {
        ModeTimerButton.Content = _captureDelaySeconds > 0 ? string.Format(Strings.Main_SecondsFormat, _captureDelaySeconds) : Strings.Main_Mode_Timer;
        AutomationProperties.SetName(ModeTimerButton, _captureDelaySeconds > 0
            ? string.Format(Strings.Main_TimerName, _captureDelaySeconds)
            : Strings.Main_TimerOffName);
    }

    /// <summary>Shrinking ring + big number before a delayed capture; returns false when the user cancels (Esc / Cancel button).</summary>
    private async Task<bool> RunCountdownIfNeededAsync(int? delaySeconds = null)
    {
        var seconds = delaySeconds ?? _captureDelaySeconds;
        if (seconds <= 0)
        {
            return true;
        }

        _statusTimer.Stop();
        StatusPopup.IsOpen = false;
        using var cts = new CancellationTokenSource();
        _countdownCts = cts;
        CountdownPopup.IsOpen = true;
        var started = DateTime.UtcNow;
        var shown = 0;
        try
        {
            while (true)
            {
                var elapsed = (DateTime.UtcNow - started).TotalSeconds;
                if (elapsed >= seconds)
                {
                    break;
                }

                var remaining = (int)Math.Ceiling(seconds - elapsed);
                if (remaining != shown)
                {
                    shown = remaining;
                    CountdownText.Text = remaining.ToString();
                    AutomationProperties.SetName(CountdownText, string.Format(Strings.Main_CountdownName, remaining));
                    System.Media.SystemSounds.Beep.Play();
                }

                // Stroke dashes are measured in stroke widths: circumference = pi * (56 - 6) / 6.
                var length = Math.PI * 50 / 6 * Math.Clamp(1 - (elapsed / seconds), 0, 1);
                CountdownArc.StrokeDashArray = new System.Windows.Media.DoubleCollection { length, 100 };
                await Task.Delay(40, cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Strings.Main_Status_CountdownCancelled);
            return false;
        }
        finally
        {
            CountdownPopup.IsOpen = false;
            _countdownCts = null;
        }

        return true;
    }

    private void OnCountdownCancelClick(object sender, RoutedEventArgs e) => _countdownCts?.Cancel();
}
