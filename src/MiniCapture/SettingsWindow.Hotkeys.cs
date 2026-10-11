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

public partial class SettingsWindow
{
    private void OnDetectKeyPartClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { DataContext: CaptureHotkeySettingItem item, Tag: string partText } ||
            !Enum.TryParse<CaptureHotkeyPart>(partText, out var part))
        {
            return;
        }

        SelectHotkeyList(item);
        var dialog = new HotkeyDetectDialog(item.Label, part)
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.DetectedValue))
        {
            item.StatusText = Strings.Hotkey_StatusWaiting;
            SetStatus(Strings.Settings_Status_DetectCancelled);
            e.Handled = true;
            return;
        }

        ApplyDetectedHotkeyPart(item, part, dialog.DetectedValue);
        item.StatusText = Strings.Hotkey_StatusDetected;
        SetStatus(string.Format(
            Strings.Settings_Status_HotkeyDetected,
            item.Label,
            CaptureHotkeyPartDisplayName(part),
            dialog.DetectedValue));
        e.Handled = true;
    }

    private void SetHotkeyTexts(CaptureHotkeyKind kind, IReadOnlyList<string> hotkeys)
    {
        var group = HotkeyGroups.FirstOrDefault(setting => setting.Kind == kind);
        if (group is null)
        {
            return;
        }

        for (var index = 0; index < group.Slots.Count; index++)
        {
            group.Slots[index].HotkeyText = index < hotkeys.Count ? hotkeys[index] : string.Empty;
            group.Slots[index].StatusText = Strings.Hotkey_StatusWaiting;
        }
    }

    private void SelectHotkeyList(CaptureHotkeySettingItem item)
    {
        foreach (var setting in HotkeySettings)
        {
            setting.IsSelected = setting == item;
        }
    }

    private static void ApplyDetectedHotkeyPart(CaptureHotkeySettingItem item, CaptureHotkeyPart part, string value)
    {
        switch (part)
        {
            case CaptureHotkeyPart.First:
                item.FirstKey = value;
                break;
            case CaptureHotkeyPart.Second:
                item.SecondKey = value;
                break;
            case CaptureHotkeyPart.Main:
                item.MainKey = value;
                break;
        }
    }

    private static string CaptureHotkeyPartDisplayName(CaptureHotkeyPart part) =>
        part switch
        {
            CaptureHotkeyPart.First => Strings.Hotkey_FirstKeyPart,
            CaptureHotkeyPart.Second => Strings.Hotkey_SecondKeyPart,
            _ => Strings.Hotkey_MainKeyPart
        };
}
