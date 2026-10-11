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
    private void OnCaptureButtonPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Activate();
        _buttonDragStartScreen = GetCursorScreenPosition();
        _buttonDragStartWindowPosition = new WpfPoint(Left, Top);
        _isDraggingButton = false;
        CaptureButton.CaptureMouse();
        e.Handled = true;
    }

    private void OnCaptureButtonPreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_buttonDragStartScreen is not { } start || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = GetCursorScreenPosition();
        var deltaX = current.X - start.X;
        var deltaY = current.Y - start.Y;

        if (!_isDraggingButton &&
            Math.Abs(deltaX) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(deltaY) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _isDraggingButton = true;
        ClosePopups();
        MoveWithinWorkArea(
            _buttonDragStartWindowPosition.X + deltaX,
            _buttonDragStartWindowPosition.Y + deltaY);
        UpdatePopupPlacement();

        e.Handled = true;
    }

    private void OnCaptureButtonPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_buttonDragStartScreen is null)
        {
            return;
        }

        _buttonDragStartScreen = null;
        CaptureButton.ReleaseMouseCapture();

        if (_isDraggingButton)
        {
            _isDraggingButton = false;
            UpdatePopupPlacement();
            SaveQuickButtonPosition();
            e.Handled = true;
            return;
        }

        _suppressNextCaptureClick = true;
        ToggleModePopup();
        e.Handled = true;

        Dispatcher.BeginInvoke(() =>
        {
            _suppressNextCaptureClick = false;
        }, DispatcherPriority.ContextIdle);
    }

    private void MoveWithinWorkArea(double left, double top)
    {
        var workArea = SystemParameters.WorkArea;
        Left = Math.Clamp(left, workArea.Left, workArea.Right - Width);
        Top = Math.Clamp(top, workArea.Top, workArea.Bottom - Height);
    }

    private void ApplyStoredPosition()
    {
        if (_settings.QuickButtonLeft is double left && _settings.QuickButtonTop is double top)
        {
            MoveWithinWorkArea(left, top);
            return;
        }

        PlaceNearWorkAreaCorner();
        SaveQuickButtonPosition();
    }

    private void SaveQuickButtonPosition()
    {
        _settings.QuickButtonLeft = Left;
        _settings.QuickButtonTop = Top;
        MiniCaptureSettingsStore.Save(_settings, notify: false);
    }

    private void ApplyQuickButtonVisibility()
    {
        ApplyQuickLayout();
        if (_settings.QuickButtonVisible)
        {
            Opacity = 1;
            ShowInTaskbar = true;
            if (!IsVisible)
            {
                Show();
            }

            return;
        }

        ClosePopups();
        if (_settingsWindow is not null)
        {
            _settingsWindow.Owner = null;
        }

        Hide();
        Opacity = 1;
        ShowInTaskbar = true;
    }

    private LauncherWindow? _launcherWindow;

    private void ApplyLauncherVisibility()
    {
        if (!_settings.LauncherWindowVisible)
        {
            _launcherWindow?.Close();
            return;
        }

        if (_launcherWindow is null)
        {
            var launcher = new LauncherWindow();
            launcher.SourceInitialized += (_, _) => ApplyCaptureExclusion(new WindowInteropHelper(launcher).Handle);
            launcher.ActionRequested += OnLauncherActionRequested;
            launcher.Closed += OnLauncherClosed;
            _launcherWindow = launcher;
            launcher.Show();
        }
        else
        {
            ApplyCaptureExclusion(new WindowInteropHelper(_launcherWindow).Handle);
        }
    }

    private void OnLauncherClosed(object? sender, EventArgs e)
    {
        _launcherWindow = null;

        // The user closed it with X: remember that. Skip on app exit so the setting survives a restart.
        if (_settings.LauncherWindowVisible && System.Windows.Application.Current is App { IsExitRequested: false })
        {
            _settings.LauncherWindowVisible = false;
            MiniCaptureSettingsStore.Save(_settings, notify: false);
        }
    }

    private async void OnLauncherActionRequested(string action)
    {
        switch (action)
        {
            case "Viewer":
                OpenInternalViewer(CaptureFileIndex.GetLatestImage()?.Path);
                break;
            case "Settings":
                OpenSettings();
                break;
            case "RegionSet":
                await StartRegionSetAsync();
                break;
            default:
                var mode = CaptureModeInfo.FromKey(action);
                SelectMode(mode, showStatus: false);
                await ExecuteModeAsync(mode);
                break;
        }
    }
}
