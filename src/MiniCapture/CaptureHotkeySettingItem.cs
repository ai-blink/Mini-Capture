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

public enum CaptureHotkeyKind
{
    Window,
    Region,
    FullScreen,
    Timer
}

public enum CaptureHotkeyPart
{
    First,
    Second,
    Main
}

public sealed class CaptureHotkeyGroup
{
    public CaptureHotkeyGroup(CaptureHotkeyKind kind, string label)
    {
        Kind = kind;
        Label = label;
        Slots =
        [
            new(kind, label, 1)
        ];
    }

    public CaptureHotkeyKind Kind { get; }

    public string Label { get; }

    public ObservableCollection<CaptureHotkeySettingItem> Slots { get; }
}

public sealed class CaptureHotkeySettingItem(
    CaptureHotkeyKind kind,
    string label,
    int slotNumber) : INotifyPropertyChanged
{
    private string _firstKey = string.Empty;
    private string _secondKey = string.Empty;
    private string _mainKey = string.Empty;
    private string _statusText = Strings.Hotkey_StatusWaiting;
    private bool _isSelected;

    public event PropertyChangedEventHandler? PropertyChanged;

    public CaptureHotkeyKind Kind { get; } = kind;

    public string Label { get; } = label;

    public int SlotNumber { get; } = slotNumber;

    public string HotkeyAutomationName => $"{Label} {Strings.Hotkey_Suffix}";

    public string DetectAutomationName => $"{Label} {Strings.Hotkey_DetectSuffix}";

    public string FirstKeyAutomationId => $"{Kind}Hotkey{SlotNumber}FirstKeyCombo";

    public string SecondKeyAutomationId => $"{Kind}Hotkey{SlotNumber}SecondKeyCombo";

    public string MainKeyAutomationId => $"{Kind}Hotkey{SlotNumber}MainKeyCombo";

    public string FirstKeyAutomationName => $"{Label} {Strings.Hotkey_FirstKeyPart}";

    public string SecondKeyAutomationName => $"{Label} {Strings.Hotkey_SecondKeyPart}";

    public string MainKeyAutomationName => $"{Label} {Strings.Hotkey_MainKeyPart}";

    public string SlotLabel => Strings.Hotkey_Suffix;

    public string PlusText => string.Empty;

    public string ListAutomationId => $"{Kind}HotkeyList{SlotNumber}";

    public string DetectAutomationId => $"Detect{Kind}HotkeyButton{SlotNumber}";

    public string DetectFirstKeyAutomationId => $"Detect{Kind}Hotkey{SlotNumber}FirstKeyButton";

    public string DetectSecondKeyAutomationId => $"Detect{Kind}Hotkey{SlotNumber}SecondKeyButton";

    public string DetectMainKeyAutomationId => $"Detect{Kind}Hotkey{SlotNumber}MainKeyButton";

    public string DetectFirstKeyAutomationName => $"{Label} {Strings.Hotkey_FirstKeyPart} {Strings.Hotkey_DetectSuffix}";

    public string DetectSecondKeyAutomationName => $"{Label} {Strings.Hotkey_SecondKeyPart} {Strings.Hotkey_DetectSuffix}";

    public string DetectMainKeyAutomationName => $"{Label} {Strings.Hotkey_MainKeyPart} {Strings.Hotkey_DetectSuffix}";

    public IReadOnlyList<string> ModifierOptions { get; } =
    [
        "",
        "Ctrl",
        "Alt",
        "Shift",
        "Win"
    ];

    public IReadOnlyList<string> MainKeyOptions { get; } =
    [
        "",
        "A",
        "B",
        "C",
        "D",
        "E",
        "F",
        "G",
        "H",
        "I",
        "J",
        "K",
        "L",
        "M",
        "N",
        "O",
        "P",
        "Q",
        "R",
        "S",
        "T",
        "U",
        "V",
        "W",
        "X",
        "Y",
        "Z",
        "D0",
        "D1",
        "D2",
        "D3",
        "D4",
        "D5",
        "D6",
        "D7",
        "D8",
        "D9"
    ];

    public IEnumerable<CaptureHotkeySettingItem> SingleItem
    {
        get
        {
            yield return this;
        }
    }

    public string DisplayHotkeyText => string.IsNullOrWhiteSpace(HotkeyText) ? Strings.Hotkey_EmptyPlaceholder : HotkeyText;

    public string HotkeyText
    {
        get
        {
            var parts = new[] { FirstKey, SecondKey, MainKey }
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToArray();
            return parts.Length == 0 ? string.Empty : string.Join("+", parts);
        }
        set
        {
            ApplyHotkeyText(value);
        }
    }

    public string FirstKey
    {
        get => _firstKey;
        set => SetKeyPart(ref _firstKey, value, nameof(FirstKey));
    }

    public string SecondKey
    {
        get => _secondKey;
        set => SetKeyPart(ref _secondKey, value, nameof(SecondKey));
    }

    public string MainKey
    {
        get => _mainKey;
        set => SetKeyPart(ref _mainKey, value, nameof(MainKey));
    }

    public string StatusText
    {
        get => _statusText;
        set => SetField(ref _statusText, value, nameof(StatusText));
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value, nameof(IsSelected));
    }

    private void ApplyHotkeyText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            FirstKey = string.Empty;
            SecondKey = string.Empty;
            MainKey = string.Empty;
            return;
        }

        if (!CaptureHotkey.TryParse(text, out var hotkey))
        {
            MainKey = text.Trim();
            return;
        }

        var modifiers = new List<string>();
        if (hotkey.Modifiers.HasFlag(ModifierKeys.Control))
        {
            modifiers.Add("Ctrl");
        }

        if (hotkey.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            modifiers.Add("Alt");
        }

        if (hotkey.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            modifiers.Add("Shift");
        }

        if (hotkey.Modifiers.HasFlag(ModifierKeys.Windows))
        {
            modifiers.Add("Win");
        }

        FirstKey = modifiers.ElementAtOrDefault(0) ?? string.Empty;
        SecondKey = modifiers.ElementAtOrDefault(1) ?? string.Empty;
        MainKey = hotkey.Key.ToString();
    }

    private void SetKeyPart(ref string field, string? value, string propertyName)
    {
        if (SetField(ref field, value ?? string.Empty, propertyName))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HotkeyText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayHotkeyText)));
        }
    }

    private bool SetField<T>(ref T field, T value, string propertyName)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
