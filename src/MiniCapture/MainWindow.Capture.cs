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
    private async Task ExecuteModeAsync(CaptureMode mode)
    {
        if (_captureInProgress)
        {
            return;
        }

        _captureInProgress = true;
        ResultPopup.IsOpen = false;

        var launcherHidden = _launcherWindow is { IsVisible: true };
        if (launcherHidden)
        {
            _launcherWindow!.Hide();
            await Task.Delay(150);
        }

        try
        {
            var savedPath = mode switch
            {
                CaptureMode.Window => await CaptureWindowAsync(),
                CaptureMode.Timer => await CaptureTimerFullScreenAsync(),
                CaptureMode.Scroll => await CaptureScrollAsync(),
                CaptureMode.ScrollBrowser => await CaptureBrowserAsync(),
                CaptureMode.FullScreen => await CaptureFullScreenAsync(),
                _ => await CaptureDragRegionAsync()
            };

            if (string.IsNullOrWhiteSpace(savedPath))
            {
                ShowStatus(Strings.Main_Status_Cancelled);
                return;
            }

            if (_viewerWindow is { IsVisible: true })
            {
                _viewerWindow.NotifyFileSaved(savedPath);
            }

            ShowCaptureResult(savedPath);
        }
        catch (Exception ex)
        {
            ShowStatus(string.Format(Strings.Main_Status_CaptureFailed, ex.Message));
        }
        finally
        {
            if (launcherHidden)
            {
                _launcherWindow?.Show();
            }

            if (_settings.QuickButtonVisible)
            {
                Show();
                Activate();
            }
            else
            {
                Hide();
            }

            _captureInProgress = false;
        }
    }

    private async void ExecuteModeFromHotkey(CaptureMode mode)
    {
        SelectMode(mode, showStatus: true);
        ClosePopups();
        await ExecuteModeAsync(mode);
    }

    private async Task<string?> CaptureFullScreenAsync()
    {
        ModePopup.IsOpen = false;
        TimerPopup.IsOpen = false;
        if (!await RunCountdownIfNeededAsync())
        {
            return null;
        }

        ShowStatus(Strings.Main_Status_CapturingFull);
        Hide();
        await Task.Delay(180);
        return await CaptureWithExcludedWindowsHiddenAsync(ScreenCaptureService.CaptureFullScreen);
    }

    /// <summary>
    /// Runs a screen copy with the windows of excluded apps moved off-screen (restored afterwards, even on failure),
    /// so region and full-screen captures honour the exclusion list like window picking does.
    /// </summary>
    private static async Task<T> CaptureWithExcludedWindowsHiddenAsync<T>(Func<T> capture)
    {
        using var hider = ExcludedWindowHider.HideConfiguredWindows();
        if (hider.Count > 0)
        {
            await Task.Delay(ExcludedWindowHider.RepaintDelayMilliseconds);
        }

        return capture();
    }

    private async Task<string?> CaptureTimerFullScreenAsync()
    {
        ModePopup.IsOpen = false;
        TimerPopup.IsOpen = false;

        if (!await RunCountdownIfNeededAsync(_shortcutTimerDelaySeconds))
        {
            return null;
        }

        ShowStatus(Strings.Main_Status_CapturingTimerFull);
        Hide();
        await Task.Delay(180);
        return await CaptureWithExcludedWindowsHiddenAsync(ScreenCaptureService.CaptureFullScreen);
    }

    private async Task<string?> CaptureDragRegionAsync()
    {
        var startInAdjust = _regionStartsInAdjust;
        _regionStartsInAdjust = false;
        ShowStatus(Strings.Main_Status_DragRegion);
        ModePopup.IsOpen = false;
        TimerPopup.IsOpen = false;

        ScreenCaptureSnapshot? frozenSnapshot = null;
        if (_captureDelaySeconds > 0)
        {
            if (!await RunCountdownIfNeededAsync())
            {
                return null;
            }

            ShowStatus(Strings.Main_Status_FreezingTimer);
            Hide();
            await Task.Delay(180);
            frozenSnapshot = await CaptureWithExcludedWindowsHiddenAsync(ScreenCaptureService.CaptureSnapshot);
            ShowStatus(Strings.Main_Status_DragRegionFrozen);
        }
        else
        {
            Hide();
        }

        try
        {
            var overlay = frozenSnapshot is null
                ? new RegionCaptureOverlay()
                : new RegionCaptureOverlay(frozenSnapshot.CreatePreviewSource());
            overlay.Owner = null;
            overlay.StartInAdjust = startInAdjust;
            overlay.LastRegion = GetLastRegion();

            var accepted = overlay.ShowDialog() == true;
            if (!accepted || overlay.SelectedRegion is not { } region)
            {
                return null;
            }

            SaveLastRegion(region);

            return frozenSnapshot is null
                ? await CaptureWithExcludedWindowsHiddenAsync(() => ScreenCaptureService.CaptureRegion(region))
                : ScreenCaptureService.SaveSnapshotRegion(frozenSnapshot, region);
        }
        finally
        {
            frozenSnapshot?.Dispose();
        }
    }

    private string? _resultNote; // extra line for the next result card (scrolling capture: pieces / why it stopped)

    /// <summary>Scrolling capture of one window: pick it, then the app scrolls it with the wheel and stitches the frames.</summary>
    private async Task<string?> CaptureScrollAsync()
    {
        ShowStatus(Strings.Main_Status_PickWindow);
        ModePopup.IsOpen = false;
        TimerPopup.IsOpen = false;
        Hide();
        await Task.Delay(180);

        var picker = new WindowPickerOverlay();
        if (picker.ShowDialog() != true || picker.SelectedTarget is not { } target)
        {
            return null;
        }

        await Task.Delay(200);
        var maxHeight = _settings.ScrollCaptureMaxHeight;
        var control = new ScrollCaptureControl();
        var panel = new ScrollCaptureWindow(control, maxHeight, target.Bounds);
        panel.Show();
        using var source = new ScreenScrollSource(target.Bounds, target.Hwnd);
        await source.PrepareAsync();

        var escWatcher = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        escWatcher.Tick += (_, _) =>
        {
            if (ScreenScrollSource.IsEscapeDown())
            {
                control.Abort = true;
            }
        };
        escWatcher.Start();

        ScrollCaptureResult result;
        try
        {
            result = await ScrollCaptureRunner.RunAsync(source, maxHeight, control, panel.Update);
        }
        finally
        {
            escWatcher.Stop();
            panel.Close();
        }

        using var image = result.Image;
        if (image is null)
        {
            return null;
        }

        var savedPath = ScreenCaptureService.SaveBitmap(image);
        _resultNote = result.End switch
        {
            ScrollEnd.HitMaxHeight => string.Format(Strings.Main_Result_ScrollMaxed, maxHeight),
            ScrollEnd.MatchLost => Strings.Main_Result_ScrollLost,
            ScrollEnd.NotScrollable => Strings.Main_Result_ScrollSingle,
            _ => string.Format(Strings.Main_Result_ScrollPieces, result.Pieces)
        };
        return savedPath;
    }

    /// <summary>Whole-page capture of a debug-mode Chrome/Edge tab through the DevTools protocol (no scrolling).</summary>
    private async Task<string?> CaptureBrowserAsync()
    {
        ModePopup.IsOpen = false;
        TimerPopup.IsOpen = false;
        var dialog = new BrowserCaptureWindow();
        if (dialog.ShowDialog() != true || dialog.SelectedTab is not { } tab)
        {
            return null;
        }

        ShowStatus(Strings.Main_Status_BrowserCapturing);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var (png, trimmed) = await BrowserDebugClient.CaptureFullPageAsync(tab, _settings.ScrollCaptureMaxHeight, timeout.Token);
        using var stream = new MemoryStream(png);
        using var bitmap = new System.Drawing.Bitmap(stream);
        var savedPath = ScreenCaptureService.SaveBitmap(bitmap);
        _resultNote = trimmed ? string.Format(Strings.Main_Result_ScrollMaxed, _settings.ScrollCaptureMaxHeight) : Strings.Main_Result_BrowserNote;
        return savedPath;
    }

    private async Task<string?> CaptureWindowAsync()
    {
        ShowStatus(Strings.Main_Status_PickWindow);
        ModePopup.IsOpen = false;
        TimerPopup.IsOpen = false;
        if (!await RunCountdownIfNeededAsync())
        {
            return null;
        }

        ShowStatus(Strings.Main_Status_PickWindow);
        Hide();

        ScreenCaptureSnapshot? frozenSnapshot = null;
        IReadOnlyList<WindowCaptureTarget>? frozenTargets = null;
        // Targets covered by an excluded app, rendered on their own at freeze time (the snapshot would show the app).
        var frozenRenders = new Dictionary<IntPtr, System.Drawing.Bitmap>();
        if (_captureDelaySeconds > 0)
        {
            await Task.Delay(180);
            frozenTargets = WindowPickerService.GetSelectableTargetsInZOrder(Environment.ProcessId);
            frozenSnapshot = ScreenCaptureService.CaptureSnapshot();
            foreach (var covered in WindowPickerService.GetTargetsCoveredByExcludedWindows(frozenTargets))
            {
                if (await ScreenCaptureService.TryRenderWindowAsync(covered) is { } rendered)
                {
                    frozenRenders[covered.Hwnd] = rendered;
                }
            }

            ShowStatus(Strings.Main_Status_PickWindowFrozen);
        }

        try
        {
            var overlay = frozenSnapshot is null || frozenTargets is null
                ? new WindowPickerOverlay()
                : new WindowPickerOverlay(frozenSnapshot.CreatePreviewSource(), frozenTargets);

            var accepted = overlay.ShowDialog() == true;
            if (!accepted || overlay.SelectedTarget is not { } target)
            {
                return null;
            }

            if (frozenRenders.TryGetValue(target.Hwnd, out var frozenRender))
            {
                return ScreenCaptureService.SaveBitmap(frozenRender);
            }

            if (frozenSnapshot is not null)
            {
                return ScreenCaptureService.SaveSnapshotRegion(frozenSnapshot, target.Bounds);
            }

            await Task.Delay(180);
            return await ScreenCaptureService.CaptureWindowAsync(target);
        }
        finally
        {
            frozenSnapshot?.Dispose();
            foreach (var render in frozenRenders.Values)
            {
                render.Dispose();
            }
        }
    }

    private CancellationTokenSource? _countdownCts;
    private const int ResultAutoCloseMilliseconds = 12000;
    private readonly DispatcherTimer _resultCloseTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
}
