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

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _statusTimer;
    private WpfPoint? _buttonDragStartScreen;
    private WpfPoint _buttonDragStartWindowPosition;
    private bool _captureInProgress;
    private bool _isDraggingButton;
    private string? _lastCapturePath;
    private bool _suppressNextCaptureClick;
    private SettingsWindow? _settingsWindow;
    private ViewerWindow? _viewerWindow;
    private CaptureMode _selectedMode = CaptureMode.Drag;
    private int _captureDelaySeconds;
    private int _shortcutTimerDelaySeconds;
    private MiniCaptureSettings _settings;
    private CaptureHotkeyManager? _hotkeyManager;

    public MainWindow()
    {
        InitializeComponent();
        WindowDrag.EnablePopupDrag(ResultPopup, ResultCard);
        WindowDrag.EnablePopupDrag(TimerPopup, TimerCard);
        _settings = MiniCaptureSettingsStore.Load();
        _captureDelaySeconds = _settings.TimerDelaySeconds;
        _shortcutTimerDelaySeconds = _settings.ShortcutTimerDelaySeconds;
        MiniCaptureSettingsStore.SettingsChanged += OnSettingsChanged;

        // The window must be shown once so its HWND (hotkeys) and Loaded (launcher) exist. With the quick button turned
        // off, show it fully transparent and out of the taskbar so nothing flashes before ApplyQuickButtonVisibility hides it.
        if (!_settings.QuickButtonVisible)
        {
            Opacity = 0;
            ShowInTaskbar = false;
        }

        _statusTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1.8)
        };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            StatusPopup.IsOpen = false;
        };
    }

    /// <summary>Other apps (and Hide/Show cycles) can push our topmost windows behind theirs; re-raise them without stealing focus.</summary>
    private IntPtr? _keeperHandle;

    private void StartTopmostKeeper()
    {
        var keeper = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        keeper.Tick += (_, _) =>
        {
            // Skip while a capture/dialog/popup/menu is up so the icon never covers them. The settings window is owned by
            // this one, so raising the icon would also push the settings over an on-screen keyboard.
            if (IsVisible && Opacity > 0 && !_captureInProgress && _settingsWindow is null
                && !ModePopup.IsOpen && !TimerPopup.IsOpen && !ResultPopup.IsOpen && !CountdownPopup.IsOpen
                && !StatusPopup.IsOpen && CaptureButton.ContextMenu is not { IsOpen: true })
            {
                RaiseIfCovered(_keeperHandle ??= new WindowInteropHelper(this).Handle);
            }
        };
        keeper.Start();
    }

    private void RaiseIfCovered(IntPtr handle)
    {
        var topLeft = CaptureButton.PointToScreen(new WpfPoint(0, 0));
        var bottomRight = CaptureButton.PointToScreen(new WpfPoint(CaptureButton.ActualWidth, CaptureButton.ActualHeight));
        var button = System.Drawing.Rectangle.FromLTRB((int)topLeft.X, (int)topLeft.Y, (int)bottomRight.X, (int)bottomRight.Y);
        var above = NativeWindowApi.GetVisibleWindowsAbove(handle);
        if (above.Count > 0 && QuickButtonKeeper.ShouldRaise(button, above, OnScreenKeyboards.FindRectangles()))
        {
            NativeWindowApi.TryRaiseTopmost(handle);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        StartTopmostKeeper();
        ApplyStoredPosition();
        ApplyTimerButtonText();
        UpdatePopupPlacement();
        SelectMode(_selectedMode, showStatus: false);
        ApplyQuickButtonVisibility();
        ApplyLauncherVisibility();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var helper = new WindowInteropHelper(this);
        ApplyCaptureExclusion(helper.Handle);

        if (HwndSource.FromHwnd(helper.Handle) is { } source)
        {
            _hotkeyManager = new CaptureHotkeyManager(source, mode => Dispatcher.Invoke(() => ExecuteModeFromHotkey(mode)));
            var registration = _hotkeyManager.Register(_settings);
            if (!registration.Succeeded)
            {
                ShowStatus(registration.Message);
            }
        }
    }

    private void OnCaptureButtonClick(object sender, RoutedEventArgs e)
    {
        if (_suppressNextCaptureClick)
        {
            _suppressNextCaptureClick = false;
            e.Handled = true;
            return;
        }

        ToggleModePopup();
    }

    private void OnOverlayPopupOpened(object? sender, EventArgs e)
    {
        if (sender is Popup popup)
        {
            ApplyCaptureExclusion(popup);
        }
    }

    private void OnCaptureButtonContextMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu menu)
        {
            ApplyCaptureExclusion(menu);
        }
    }

    private void OnOverlayToolTipOpened(object sender, RoutedEventArgs e)
    {
        if (sender is WpfToolTip toolTip)
        {
            ApplyCaptureExclusion(toolTip);
        }
    }

    private async void OnModeButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button button)
        {
            return;
        }

        var mode = CaptureModeInfo.FromKey(button.Tag as string);
        SelectMode(mode, showStatus: true);
        ModePopup.IsOpen = false;
        await ExecuteModeAsync(mode);
    }

    // "영역 지정": region capture that starts in the adjust stage (no drag needed) from the last region.
    private bool _regionStartsInAdjust;

    private async void OnRegionSetClick(object sender, RoutedEventArgs e)
    {
        ModePopup.IsOpen = false;
        await StartRegionSetAsync();
    }

    private async Task StartRegionSetAsync()
    {
        _regionStartsInAdjust = true;
        try
        {
            SelectMode(CaptureMode.Drag, showStatus: false);
            await ExecuteModeAsync(CaptureMode.Drag);
        }
        finally
        {
            _regionStartsInAdjust = false;
        }
    }

    private System.Drawing.Rectangle? GetLastRegion() =>
        _settings is { LastRegionX: { } x, LastRegionY: { } y, LastRegionWidth: > 0 and var w, LastRegionHeight: > 0 and var h }
            ? new System.Drawing.Rectangle(x, y, w, h)
            : null;

    private void SaveLastRegion(System.Drawing.Rectangle region)
    {
        // Read the latest file and change only these four fields: the viewer saves its own settings (mode, zoom state)
        // with notify:false, so this window's copy can be stale and must not overwrite them.
        var latest = MiniCaptureSettingsStore.Load();
        latest.LastRegionX = region.X;
        latest.LastRegionY = region.Y;
        latest.LastRegionWidth = region.Width;
        latest.LastRegionHeight = region.Height;
        SaveSettings(latest, notify: false);
        _settings.LastRegionX = region.X;
        _settings.LastRegionY = region.Y;
        _settings.LastRegionWidth = region.Width;
        _settings.LastRegionHeight = region.Height;
    }

    private bool SaveSettings(MiniCaptureSettings settings, bool notify = true)
    {
        if (MiniCaptureSettingsStore.TrySave(settings, out var message, notify))
        {
            return true;
        }

        ShowStatus(message);
        return false;
    }

    private void OnTimerButtonClick(object sender, RoutedEventArgs e)
    {
        ModePopup.IsOpen = false;
        UpdatePopupPlacement();
        TimerPopup.VerticalOffset = 0; // a dragged popup starts from its default spot every time
        UpdateTimerChips();
        TimerPopup.IsOpen = true;
    }

    private void OnOpenViewerEntryClick(object sender, RoutedEventArgs e)
    {
        ClosePopups();
        OpenInternalViewer(CaptureFileIndex.GetLatestImage()?.Path);
    }

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        ClosePopups();
        OpenSettings();
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Application.Current is App app)
        {
            app.ExitApplication();
            return;
        }

        System.Windows.Application.Current.Shutdown();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (System.Windows.Application.Current is App { IsExitRequested: false })
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        MiniCaptureSettingsStore.SettingsChanged -= OnSettingsChanged;
        _hotkeyManager?.Dispose();
        base.OnClosed(e);
    }

    public void ShowFromTray()
    {
        // With the quick button turned off a relaunch/tray double-click must not bring it back: surface the launcher
        // window if it is enabled, otherwise the settings window so the app stays reachable.
        if (!_settings.QuickButtonVisible)
        {
            if (_launcherWindow is not null)
            {
                _launcherWindow.Show();
                _launcherWindow.WindowState = WindowState.Normal;
                _launcherWindow.Activate();
            }
            else
            {
                OpenSettings();
            }

            return;
        }

        Show();
        WindowState = WindowState.Normal;
        Activate();
        UpdatePopupPlacement();
    }

    private void OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        if (_countdownCts is not null)
        {
            _countdownCts.Cancel();
            e.Handled = true;
            return;
        }

        var fanWasOpen = ModePopup.IsOpen;
        ModePopup.IsOpen = false;
        TimerPopup.IsOpen = false;
        StatusPopup.IsOpen = false;
        ResultPopup.IsOpen = false;
        if (fanWasOpen)
        {
            CaptureButton.Focus();
        }

        e.Handled = true;
    }

    private void PlaceNearWorkAreaCorner()
    {
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + 24;
        Top = Math.Max(workArea.Top + 12, workArea.Bottom - Height - 24);
    }

    private void HideToTray()
    {
        ClosePopups();
        Hide();
    }

    private void SelectMode(CaptureMode mode, bool showStatus)
    {
        _selectedMode = mode;
        CaptureButton.ToolTip = string.Format(Strings.Main_CaptureButtonModeTooltip, CaptureModeInfo.DisplayName(mode));
        AutomationProperties.SetName(CaptureButton, string.Format(Strings.Main_CaptureButtonModeName, CaptureModeInfo.DisplayName(mode)));
        StatusText.Text = CaptureModeInfo.PlaceholderStatus(mode);
        StatusText.Foreground = WpfBrushes.White;
        AutomationProperties.SetName(StatusText, StatusText.Text);

        if (!showStatus)
        {
            return;
        }

        StatusPopup.IsOpen = true;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    // Any setting save (viewer layout, timer delay, ...) raises SettingsChanged; only a real hotkey edit is worth a status popup.
    private static string HotkeySignature(MiniCaptureSettings settings) =>
        string.Join("|", Enum.GetValues<CaptureHotkeyKind>().Select(kind => $"{kind}:{string.Join(",", settings.GetHotkeySlots(kind))}"));

    private void OnSettingsChanged(object? sender, MiniCaptureSettings settings)
    {
        var hotkeysChanged = HotkeySignature(_settings) != HotkeySignature(settings);
        _settings = settings.Clone();
        _captureDelaySeconds = Math.Clamp(_settings.TimerDelaySeconds, 0, 60);
        _shortcutTimerDelaySeconds = Math.Clamp(_settings.ShortcutTimerDelaySeconds, 1, 60);
        ApplyCaptureExclusion(new WindowInteropHelper(this).Handle);
        ApplyCaptureExclusion(ModePopup);
        ApplyCaptureExclusion(TimerPopup);
        ApplyCaptureExclusion(StatusPopup);
        ApplyCaptureExclusion(ResultPopup);
        ApplyCaptureExclusion(CountdownPopup);
        ApplyTimerButtonText();
        ApplyStoredPosition();
        UpdatePopupPlacement();
        ApplyQuickButtonVisibility();
        ApplyLauncherVisibility();

        if (_hotkeyManager is not null)
        {
            var registration = _hotkeyManager.Register(_settings);
            if (hotkeysChanged || !registration.Succeeded)
            {
                ShowStatus(registration.Message);
            }
        }
    }

    public void OpenViewer(string? path)
    {
        OpenInternalViewer(path);
    }

    public void OpenSettings()
    {
        try
        {
            if (_settingsWindow is null || !_settingsWindow.IsVisible)
            {
                _hotkeyManager?.Suspend();
                var signatureAtOpen = HotkeySignature(_settings);
                _settingsWindow = new SettingsWindow
                {
                    Owner = IsVisible ? this : null
                };
                _settingsWindow.Closed += (_, _) =>
                {
                    _settingsWindow = null;
                    if (_hotkeyManager is not null)
                    {
                        var registration = _hotkeyManager.Register(_settings);
                        if (!registration.Succeeded || HotkeySignature(_settings) != signatureAtOpen)
                        {
                            ShowStatus(registration.Message);
                        }
                    }
                };
                _settingsWindow.Show();
                return;
            }

            _settingsWindow.Activate();
        }
        catch (Exception ex) when (ex is InvalidOperationException or XamlParseException)
        {
            ShowStatus(string.Format(Strings.Main_Status_SettingsOpenFailed, ex.Message));
        }
    }

    private void ApplyCaptureExclusion(Popup popup)
    {
        if (popup.Child is not { } child)
        {
            return;
        }

        if (PresentationSource.FromVisual(child) is HwndSource source)
        {
            ApplyCaptureExclusion(source.Handle);
        }
    }

    private void ApplyCaptureExclusion(ContextMenu menu)
    {
        if (PresentationSource.FromVisual(menu) is HwndSource source)
        {
            ApplyCaptureExclusion(source.Handle);
        }
    }

    private void ApplyCaptureExclusion(WpfToolTip toolTip)
    {
        if (PresentationSource.FromVisual(toolTip) is HwndSource source)
        {
            ApplyCaptureExclusion(source.Handle);
        }
    }

    private void ApplyCaptureExclusion(IntPtr hwnd)
    {
        NativeWindowApi.TrySetCaptureExclusion(hwnd, _settings.CaptureUiExcludedFromCapture);
    }
}
