using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using MiniCapture.Resources;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;

namespace MiniCapture;

internal enum SettingsSection
{
    ExtensionDefaults,
    CaptureSettings,
    WindowExclusions,
    Language
}

public partial class SettingsWindow : Window
{
    private readonly DispatcherTimer _associationRefreshTimer;
    private MiniCaptureSettings _captureSettings;
    private bool _isUpdatingWindowExclusionRule;

    public ObservableCollection<ExtensionAssociationItem> ExtensionItems { get; } = [];

    public ObservableCollection<CaptureHotkeyGroup> HotkeyGroups { get; }

    public ObservableCollection<RunningProcessItem> RunningProcessItems { get; } = [];

    public ObservableCollection<WindowExclusionItem> WindowExclusionItems { get; } = [];

    public IReadOnlyList<LanguageOption> LanguageOptions { get; } =
        Enum.GetValues<AppLanguage>().Select(language => new LanguageOption(language)).ToList();

    public IReadOnlyList<ThemeOption> ThemeOptions { get; } =
        Enum.GetValues<AppTheme>().Select(theme => new ThemeOption(theme)).ToList();

    private IEnumerable<CaptureHotkeySettingItem> HotkeySettings =>
        HotkeyGroups.SelectMany(group => group.Slots);

    public SettingsWindow()
    {
        InitializeComponent();
        HotkeyGroups =
        [
            new(CaptureHotkeyKind.Window, Strings.Hotkey_Window),
            new(CaptureHotkeyKind.Region, Strings.Hotkey_Region),
            new(CaptureHotkeyKind.FullScreen, Strings.Hotkey_FullScreen),
            new(CaptureHotkeyKind.Timer, Strings.Hotkey_Timer)
        ];
        _captureSettings = MiniCaptureSettingsStore.Load();
        LoadExtensionItems();
        DataContext = this;

        AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => UpdateCaptureSaveButton()));
        AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => UpdateCaptureSaveButton()));
        AddHandler(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, _) => UpdateCaptureSaveButton()));

        _associationRefreshTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        _associationRefreshTimer.Tick += (_, _) => RefreshAssociationStates(Strings.Settings_Status_AutoRefresh10s);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        LoadCaptureSettingsFields();
        LoadExtensionItems();
        LoadWindowExclusionFields();
        LoadLanguageFields();
        RefreshRunningProcesses();
        ExtensionDefaultsPanel.ExecutablePathText.Text = GetExecutablePath();
        ShowSection(SettingsSection.ExtensionDefaults);
        RefreshAssociationStates(Strings.Settings_Status_WindowOpened);
        _associationRefreshTimer.Start();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        RefreshAssociationStates(Strings.Settings_Status_WindowActivated);
    }

    protected override void OnClosed(EventArgs e)
    {
        _associationRefreshTimer.Stop();
        base.OnClosed(e);
    }

    private void OnSectionSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SectionList.SelectedItem is not ListBoxItem { Tag: string tag } ||
            !Enum.TryParse<SettingsSection>(tag, out var section))
        {
            return;
        }

        ShowSection(section);
    }

    private async void OnCopyExecutablePathClick(object sender, RoutedEventArgs e)
    {
        try
        {
            SetStatus(Strings.Main_Status_PathCopying);
            await ClipboardService.SetTextAsync(GetExecutablePath());
            SetStatus(Strings.Settings_Status_PathCopied);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            SetStatus(string.Format(Strings.Settings_Status_PathCopyFailed, ex.Message));
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ShowSection(SettingsSection section)
    {
        if (ExtensionDefaultsPanel is null || CaptureSettingsPanel is null ||
            WindowExclusionsPanel is null || LanguagePanel is null)
        {
            return;
        }

        ExtensionDefaultsPanel.Visibility = section == SettingsSection.ExtensionDefaults
            ? Visibility.Visible
            : Visibility.Collapsed;
        CaptureSettingsPanel.Visibility = section == SettingsSection.CaptureSettings
            ? Visibility.Visible
            : Visibility.Collapsed;
        WindowExclusionsPanel.Visibility = section == SettingsSection.WindowExclusions
            ? Visibility.Visible
            : Visibility.Collapsed;
        LanguagePanel.Visibility = section == SettingsSection.Language
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    // The capture-settings Save button is only enabled while the page differs from what is saved (or the input is
    // invalid, so clicking it can explain why). Any edit bubbles up to the window, so one set of handlers is enough.
    private static string CaptureSignature(MiniCaptureSettings settings) => string.Join(
        "|",
        new object[]
        {
            string.Join(";", Enum.GetValues<CaptureHotkeyKind>().Select(kind => $"{kind}:{string.Join(",", settings.GetHotkeySlots(kind))}")),
            settings.TimerDelaySeconds,
            settings.ShortcutTimerDelaySeconds,
            settings.QuickButtonVisible,
            settings.QuickLayout,
            settings.LauncherWindowVisible,
            settings.RegionAdjustAfterSelect,
            settings.CaptureUiExcludedFromCapture
        });

    private void UpdateCaptureSaveButton()
    {
        if (CaptureSettingsPanel.SaveCaptureSettingsButton is null)
        {
            return;
        }

        CaptureSettingsPanel.SaveCaptureSettingsButton.IsEnabled =
            !TryBuildCaptureSettings(out var candidate, out _) ||
            CaptureSignature(candidate) != CaptureSignature(_captureSettings);
    }

    private void OnSaveCaptureSettingsClick(object sender, RoutedEventArgs e)
    {
        if (!TryBuildCaptureSettings(out var settings, out var error))
        {
            SetStatus(error);
            return;
        }

        if (!TrySaveSettings(settings))
        {
            return;
        }

        LoadCaptureSettingsFields();
        SetStatus(Strings.Settings_Status_CaptureSettingsSaved);
    }

    private bool TrySaveSettings(MiniCaptureSettings settings)
    {
        if (!MiniCaptureSettingsStore.TrySave(settings, out var message))
        {
            SetStatus(message);
            return false;
        }

        _captureSettings = settings;
        return true;
    }

    private void OnResetCaptureSettingsClick(object sender, RoutedEventArgs e)
    {
        var defaults = new MiniCaptureSettings
        {
            QuickButtonLeft = _captureSettings.QuickButtonLeft,
            QuickButtonTop = _captureSettings.QuickButtonTop,
            Language = _captureSettings.Language,
            Theme = _captureSettings.Theme
        };
        if (!TrySaveSettings(defaults))
        {
            return;
        }

        LoadCaptureSettingsFields();
        SetStatus(Strings.Settings_Status_CaptureSettingsReset);
    }

    private void LoadCaptureSettingsFields()
    {
        _captureSettings = MiniCaptureSettingsStore.Load();
        SetHotkeyTexts(CaptureHotkeyKind.Window, _captureSettings.GetHotkeySlots(CaptureHotkeyKind.Window));
        SetHotkeyTexts(CaptureHotkeyKind.Region, _captureSettings.GetHotkeySlots(CaptureHotkeyKind.Region));
        SetHotkeyTexts(CaptureHotkeyKind.FullScreen, _captureSettings.GetHotkeySlots(CaptureHotkeyKind.FullScreen));
        SetHotkeyTexts(CaptureHotkeyKind.Timer, _captureSettings.GetHotkeySlots(CaptureHotkeyKind.Timer));
        CaptureSettingsPanel.TimerDelayBox.Text = _captureSettings.TimerDelaySeconds.ToString();
        CaptureSettingsPanel.ShortcutTimerDelayBox.Text = _captureSettings.ShortcutTimerDelaySeconds.ToString();
        CaptureSettingsPanel.QuickButtonVisibleCheck.IsChecked = _captureSettings.QuickButtonVisible;
        CaptureSettingsPanel.QuickLayoutCombo.SelectedItem = CaptureSettingsPanel.QuickLayoutCombo.Items.OfType<System.Windows.Controls.ComboBoxItem>()
            .FirstOrDefault(item => item.Tag as string == _captureSettings.QuickLayout.ToString()) ?? CaptureSettingsPanel.QuickLayoutCombo.Items[0];
        CaptureSettingsPanel.LauncherVisibleCheck.IsChecked = _captureSettings.LauncherWindowVisible;
        CaptureSettingsPanel.RegionAdjustCheck.IsChecked = _captureSettings.RegionAdjustAfterSelect;
        CaptureSettingsPanel.CaptureUiExcludedCheck.IsChecked = _captureSettings.CaptureUiExcludedFromCapture;
        UpdateCaptureSaveButton();
    }

    private bool TryBuildCaptureSettings(out MiniCaptureSettings settings, out string error)
    {
        settings = _captureSettings.Clone();
        error = string.Empty;

        if (!int.TryParse(CaptureSettingsPanel.TimerDelayBox.Text, out var seconds) || seconds < 0 || seconds > 60)
        {
            error = Strings.Settings_Status_TimerRangeInvalid;
            return false;
        }

        if (!int.TryParse(CaptureSettingsPanel.ShortcutTimerDelayBox.Text, out var shortcutTimerSeconds) ||
            shortcutTimerSeconds < 1 ||
            shortcutTimerSeconds > 60)
        {
            error = Strings.Settings_Status_ShortcutTimerRangeInvalid;
            return false;
        }

        var normalizedByKind = new Dictionary<CaptureHotkeyKind, List<string>>();
        var allNonEmptyHotkeys = new List<(string Label, string Hotkey)>();
        foreach (var group in HotkeyGroups)
        {
            var normalizedHotkeys = new List<string>();
            foreach (var item in group.Slots)
            {
                if (string.IsNullOrWhiteSpace(item.HotkeyText))
                {
                    normalizedHotkeys.Add(string.Empty);
                    continue;
                }

                if (!CaptureHotkey.TryParse(item.HotkeyText, out var hotkey))
                {
                    error = string.Format(Strings.Settings_Status_HotkeyFormatInvalid, item.Label);
                    return false;
                }

                normalizedHotkeys.Add(hotkey.DisplayText);
                allNonEmptyHotkeys.Add((item.Label, hotkey.DisplayText));
            }

            if (normalizedHotkeys.All(string.IsNullOrWhiteSpace))
            {
                error = string.Format(Strings.Settings_Status_HotkeyRequired, group.Label);
                return false;
            }

            normalizedByKind[group.Kind] = normalizedHotkeys;
        }

        if (allNonEmptyHotkeys.Select(item => item.Hotkey).Distinct(StringComparer.OrdinalIgnoreCase).Count() != allNonEmptyHotkeys.Count)
        {
            error = Strings.Settings_Status_HotkeysMustBeDistinct;
            return false;
        }

        settings.SetHotkeySlots(CaptureHotkeyKind.Window, normalizedByKind[CaptureHotkeyKind.Window]);
        settings.SetHotkeySlots(CaptureHotkeyKind.Region, normalizedByKind[CaptureHotkeyKind.Region]);
        settings.SetHotkeySlots(CaptureHotkeyKind.FullScreen, normalizedByKind[CaptureHotkeyKind.FullScreen]);
        settings.SetHotkeySlots(CaptureHotkeyKind.Timer, normalizedByKind[CaptureHotkeyKind.Timer]);
        settings.TimerDelaySeconds = seconds;
        settings.ShortcutTimerDelaySeconds = shortcutTimerSeconds;
        settings.QuickButtonVisible = CaptureSettingsPanel.QuickButtonVisibleCheck.IsChecked == true;
        settings.QuickLayout = CaptureSettingsPanel.QuickLayoutCombo.SelectedItem is System.Windows.Controls.ComboBoxItem { Tag: string layoutTag } && Enum.TryParse<QuickLayout>(layoutTag, out var layout)
            ? layout
            : QuickLayout.Fan;
        settings.LauncherWindowVisible = CaptureSettingsPanel.LauncherVisibleCheck.IsChecked == true;
        settings.RegionAdjustAfterSelect = CaptureSettingsPanel.RegionAdjustCheck.IsChecked == true;
        settings.CaptureUiExcludedFromCapture = CaptureSettingsPanel.CaptureUiExcludedCheck.IsChecked == true;
        return true;
    }

    private void SetStatus(string message)
    {
        ExtensionDefaultsPanel.SettingsStatusText.Text = message;
    }
}
