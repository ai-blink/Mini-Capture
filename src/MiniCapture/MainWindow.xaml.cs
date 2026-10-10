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

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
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
        MiniCaptureSettingsStore.Save(latest, notify: false);
        _settings.LastRegionX = region.X;
        _settings.LastRegionY = region.Y;
        _settings.LastRegionWidth = region.Width;
        _settings.LastRegionHeight = region.Height;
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
        MiniCaptureSettingsStore.Save(_settings);
        ApplyTimerButtonText();
        TimerPopup.IsOpen = false;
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

    private void ApplyTimerButtonText()
    {
        ModeTimerButton.Content = _captureDelaySeconds > 0 ? string.Format(Strings.Main_SecondsFormat, _captureDelaySeconds) : Strings.Main_Mode_Timer;
        AutomationProperties.SetName(ModeTimerButton, _captureDelaySeconds > 0
            ? $"Timer delay {_captureDelaySeconds} seconds"
            : "Timer delay off");
    }

    private void ToggleModePopup()
    {
        UpdatePopupPlacement();
        UpdateFanOrientation();
        ModePopup.IsOpen = !ModePopup.IsOpen;
        if (ModePopup.IsOpen)
        {
            Dispatcher.BeginInvoke(new Action(() => ModeDragButton.Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    // Fan canvas height 208 and popup offset 102 are defined in MainWindow.xaml; the fan occupies [btnTop-106, btnTop+102].
    private const double FanCanvasHeight = 208;
    private const double FanCanvasWidth = 160;
    private const double FanButtonSize = 44;
    private const double FanTopClearance = 106;
    private const double FanPopupOffset = 102;
    private const double FanHorizontalOffset = -48;
    private const double BarButtonSize = 48;
    private const double BarGap = 8;
    private const double BarPadding = 4;
    private const double QuickButtonHalfWidth = 29;

    private Dictionary<System.Windows.Controls.Button, (double Left, double Top)>? _fanDefaults;

    /// <summary>
    /// Applies the chosen quick layout (UX rework S1b): which icons exist (separate viewer button, scroll buttons) and,
    /// for the bar, their positions. Fan positions are restored from the XAML values.
    /// </summary>
    private void ApplyQuickLayout()
    {
        var layout = _settings.QuickLayout;
        QuickViewerButton.Visibility = layout == QuickLayout.FanSeparateViewer ? Visibility.Visible : Visibility.Collapsed;
        ModeViewerButton.Visibility = layout == QuickLayout.FanSeparateViewer ? Visibility.Collapsed : Visibility.Visible;
        var barOnly = layout == QuickLayout.Bar ? Visibility.Visible : Visibility.Collapsed;
        ModeScrollButton.Visibility = barOnly;
        ModeBrowserButton.Visibility = barOnly;
        if (ModePopup.IsOpen)
        {
            ModePopup.IsOpen = false;
        }
    }

    /// <summary>
    /// Fan: when it would be cut off at the top of the work area, place it below the button and mirror the slots vertically
    /// about the button centre instead of letting WPF flip the popup (which shifts it ~34px). Bar: one row above (or below) the button.
    /// </summary>
    private void UpdateFanOrientation()
    {
        var buttonTop = Top + ((Height - CaptureButton.Height) / 2);
        _fanDefaults ??= new[] { ModeTimerButton, ModeDragButton, ModeWindowButton, ModeFullScreenButton, ModeViewerButton, ModeRegionSetButton }
            .ToDictionary(b => b, b => (Canvas.GetLeft(b), Canvas.GetTop(b)));

        if (_settings.QuickLayout == QuickLayout.Bar)
        {
            var buttons = FanButtons;
            var width = (buttons.Length * BarButtonSize) + ((buttons.Length - 1) * BarGap) + (2 * BarPadding);
            var height = BarButtonSize + (2 * BarPadding);
            FanCanvas.Width = width;
            FanCanvas.Height = height;
            for (var i = 0; i < buttons.Length; i++)
            {
                buttons[i].Width = BarButtonSize;
                buttons[i].Height = BarButtonSize;
                Canvas.SetLeft(buttons[i], BarPadding + (i * (BarButtonSize + BarGap)));
                Canvas.SetTop(buttons[i], BarPadding);
            }

            var flipBar = buttonTop - (height + 12) < SystemParameters.WorkArea.Top;
            ModePopup.HorizontalOffset = QuickButtonHalfWidth - (width / 2);
            ModePopup.Placement = flipBar ? PlacementMode.Bottom : PlacementMode.Top;
            ModePopup.VerticalOffset = flipBar ? 12 : -12;
            return;
        }

        FanCanvas.Width = FanCanvasWidth;
        FanCanvas.Height = FanCanvasHeight;
        ModePopup.HorizontalOffset = FanHorizontalOffset;
        var flip = buttonTop - FanTopClearance < SystemParameters.WorkArea.Top;
        foreach (var (button, position) in _fanDefaults)
        {
            button.ClearValue(WidthProperty);
            button.ClearValue(HeightProperty);
            Canvas.SetLeft(button, position.Left);
            Canvas.SetTop(button, flip ? FanCanvasHeight - FanButtonSize - position.Top : position.Top);
        }

        ModePopup.Placement = flip ? PlacementMode.Bottom : PlacementMode.Top;
        ModePopup.VerticalOffset = flip ? -FanPopupOffset : FanPopupOffset;
    }

    // Arc order (left to right) is the keyboard order, not XAML order. The bar adds scroll capture; the separate-viewer layout drops the viewer.
    private System.Windows.Controls.Button[] FanButtons => _settings.QuickLayout switch
    {
        QuickLayout.Bar => new[] { ModeTimerButton, ModeDragButton, ModeWindowButton, ModeFullScreenButton, ModeScrollButton, ModeBrowserButton, ModeRegionSetButton, ModeViewerButton },
        QuickLayout.FanSeparateViewer => new[] { ModeTimerButton, ModeDragButton, ModeWindowButton, ModeFullScreenButton, ModeRegionSetButton },
        _ => new[] { ModeTimerButton, ModeDragButton, ModeWindowButton, ModeFullScreenButton, ModeViewerButton, ModeRegionSetButton }
    };

    private void OnFanPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        int step;
        switch (e.Key)
        {
            case Key.Right:
            case Key.Down:
                step = 1;
                break;
            case Key.Left:
            case Key.Up:
                step = -1;
                break;
            case Key.Tab:
                step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
                break;
            default:
                return;
        }

        var buttons = FanButtons;
        var index = Array.FindIndex(buttons, b => b.IsKeyboardFocused);
        buttons[(index + step + buttons.Length) % buttons.Length].Focus();
        e.Handled = true;
    }

    private WpfPoint GetCursorScreenPosition()
    {
        var position = System.Windows.Forms.Cursor.Position;
        var point = new WpfPoint(position.X, position.Y);
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget is null
            ? point
            : source.CompositionTarget.TransformFromDevice.Transform(point);
    }

    private void UpdatePopupPlacement()
    {
        var workArea = SystemParameters.WorkArea;
        var openToRight = Left + (Width / 2) < workArea.Left + (workArea.Width / 2);
        var placement = openToRight ? PlacementMode.Right : PlacementMode.Left;
        var horizontalOffset = openToRight ? 10 : -10;

        StatusPopup.Placement = placement;
        StatusPopup.HorizontalOffset = horizontalOffset;
        ResultPopup.Placement = placement;
        ResultPopup.HorizontalOffset = horizontalOffset;
        TimerPopup.Placement = placement;
        TimerPopup.HorizontalOffset = horizontalOffset;
    }

    private void ClosePopups()
    {
        ModePopup.IsOpen = false;
        TimerPopup.IsOpen = false;
        StatusPopup.IsOpen = false;
        ResultPopup.IsOpen = false;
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
    private int _resultElapsedMilliseconds;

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

    private void ShowCaptureResult(string path)
    {
        _lastCapturePath = path;
        ResultPathText.Text = System.IO.Path.GetFileName(path);
        ResultPathText.ToolTip = path;
        AutomationProperties.SetName(ResultPathText, path);
        AutomationProperties.SetName(CaptureButton, string.Format(Strings.Main_SavedName, path));
        LoadResultThumbnail(path);
        StatusPopup.IsOpen = false;
        UpdatePopupPlacement();
        ResultPopup.VerticalOffset = 58; // back to the default spot; the card can be dragged from there
        ResultPopup.IsOpen = true;
        StartResultAutoClose();
    }

    private void LoadResultThumbnail(string path)
    {
        ResultThumb.Source = null;
        ResultMetaText.Text = string.Empty;
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var size = Math.Max(1, stream.Length / 1024);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            ResultMetaText.Text = $"{frame.PixelWidth} × {frame.PixelHeight} · {size:N0} KB";
            stream.Position = 0;
            var thumb = new BitmapImage();
            thumb.BeginInit();
            thumb.CacheOption = BitmapCacheOption.OnLoad;
            thumb.DecodePixelWidth = 660; // 2x of the 330 px preview area, sharp on high-DPI
            thumb.StreamSource = stream;
            thumb.EndInit();
            thumb.Freeze();
            ResultThumb.Source = thumb;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
        {
            // The card still works without a preview.
        }

        if (_resultNote is not null)
        {
            ResultMetaText.Text = string.IsNullOrEmpty(ResultMetaText.Text) ? _resultNote : $"{ResultMetaText.Text} · {_resultNote}";
            _resultNote = null;
        }
    }

    // The card closes itself after a while; the bar and the caption show the time left.
    private void StartResultAutoClose()
    {
        _resultElapsedMilliseconds = 0;
        ((System.Windows.Media.ScaleTransform)ResultTimeBar.RenderTransform).ScaleX = 1;
        ResultCloseText.Text = string.Format(Strings.Main_Result_AutoClose, ResultAutoCloseMilliseconds / 1000);
        _resultCloseTimer.Tick -= OnResultCloseTick;
        _resultCloseTimer.Tick += OnResultCloseTick;
        _resultCloseTimer.Start();
    }

    private void OnResultCloseTick(object? sender, EventArgs e)
    {
        if (!ResultPopup.IsOpen)
        {
            _resultCloseTimer.Stop();
            return;
        }

        var bar = (System.Windows.Media.ScaleTransform)ResultTimeBar.RenderTransform;
        _resultElapsedMilliseconds += (int)_resultCloseTimer.Interval.TotalMilliseconds;
        bar.ScaleX = Math.Clamp(1 - ((double)_resultElapsedMilliseconds / ResultAutoCloseMilliseconds), 0, 1);
        ResultCloseText.Text = string.Format(Strings.Main_Result_AutoClose, (int)Math.Ceiling((ResultAutoCloseMilliseconds - _resultElapsedMilliseconds) / 1000.0));
        if (_resultElapsedMilliseconds >= ResultAutoCloseMilliseconds)
        {
            _resultCloseTimer.Stop();
            ResultPopup.IsOpen = false;
        }
    }

    private void ShowStatus(string message)
    {
        StatusText.Text = message;
        StatusText.Foreground = WpfBrushes.White;
        AutomationProperties.SetName(StatusText, message);
        StatusPopup.IsOpen = true;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void OnOpenFileClick(object sender, RoutedEventArgs e)
    {
        if (_lastCapturePath is not null)
        {
            ShellService.OpenFile(_lastCapturePath);
        }
    }

    private void OnOpenFolderClick(object sender, RoutedEventArgs e)
    {
        if (_lastCapturePath is not null)
        {
            ShellService.OpenContainingFolder(_lastCapturePath);
        }
    }

    private void OnOpenViewerClick(object sender, RoutedEventArgs e)
    {
        if (_lastCapturePath is not null)
        {
            OpenInternalViewer(_lastCapturePath);
        }
    }

    private async void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        if (_lastCapturePath is null)
        {
            return;
        }

        try
        {
            await ClipboardService.SetTextAsync(_lastCapturePath);
            ShowStatus(Strings.Main_Status_PathCopied);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            ShowStatus(string.Format(Strings.Main_Status_PathCopyFailed, ex.Message));
        }
    }

    private void OnCopyImageClick(object sender, RoutedEventArgs e)
    {
        if (_lastCapturePath is null || !File.Exists(_lastCapturePath))
        {
            return;
        }

        try
        {
            using var stream = File.Open(_lastCapturePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            ClipboardService.SetImage(image);
            ShowStatus(Strings.Main_Status_ImageCopied);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
        {
            ShowStatus(string.Format(Strings.Main_Status_ImageCopyFailed, ex.Message));
        }
    }

    private void OnDismissResultClick(object sender, RoutedEventArgs e)
    {
        ResultPopup.IsOpen = false;
    }

    private void OpenInternalViewer(string? path)
    {
        if (_viewerWindow is null || !_viewerWindow.IsVisible)
        {
            _viewerWindow = new ViewerWindow(path);
            _viewerWindow.Closed += (_, _) => _viewerWindow = null;
            _viewerWindow.Show();
            _viewerWindow.RestoreAndActivate();
            return;
        }

        _viewerWindow.OpenImage(path);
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
