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
    private void LoadWindowExclusionFields()
    {
        _captureSettings = MiniCaptureSettingsStore.Load();
        WindowExclusionItems.Clear();
        foreach (var target in _captureSettings.WindowCaptureExclusionTargets)
        {
            WindowExclusionItems.Add(new WindowExclusionItem(target));
        }

        WindowExclusionsPanel.WindowExclusionList.SelectedIndex = WindowExclusionItems.Count > 0 ? 0 : -1;
        SyncWindowExclusionRuleSelector();
    }

    private void OnRefreshWindowExclusionProcessesClick(object sender, RoutedEventArgs e)
    {
        RefreshRunningProcesses();
        SetStatus(string.Format(Strings.Settings_Status_ProcessesRefreshed, RunningProcessItems.Count));
    }

    private void OnAddRunningProcessExclusionClick(object sender, RoutedEventArgs e)
    {
        if (WindowExclusionsPanel.RunningProcessBox.SelectedItem is not RunningProcessItem process)
        {
            SetStatus(Strings.Settings_Status_SelectProcessFirst);
            return;
        }

        AddWindowExclusion(process.ExecutablePath, process.ProcessName);
    }

    private void OnBrowseWindowExclusionPathClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Strings.Settings_Dialog_BrowseExecutableTitle,
            CheckFileExists = true,
            Filter = string.Format(
                "{0} (*.exe)|*.exe|{1} (*.*)|*.*",
                Strings.Settings_Dialog_ExecutableFilterName,
                Strings.Settings_Dialog_AllFilesFilterName)
        };
        if (dialog.ShowDialog(this) == true)
        {
            WindowExclusionsPanel.WindowExclusionPathBox.Text = dialog.FileName;
        }
    }

    private void OnAddWindowExclusionPathClick(object sender, RoutedEventArgs e)
    {
        if (!MiniCaptureSettings.TryNormalizeWindowCaptureExcludedExecutablePath(
                WindowExclusionsPanel.WindowExclusionPathBox.Text,
                out _))
        {
            SetStatus(Strings.Settings_Status_InvalidExecutablePathOrBrowse);
            return;
        }

        AddWindowExclusion(
            WindowExclusionsPanel.WindowExclusionPathBox.Text,
            Path.GetFileNameWithoutExtension(WindowExclusionsPanel.WindowExclusionPathBox.Text.Trim()));
    }

    private void OnRemoveWindowExclusionClick(object sender, RoutedEventArgs e)
    {
        if (WindowExclusionsPanel.WindowExclusionList.SelectedItem is not WindowExclusionItem selected)
        {
            SetStatus(Strings.Settings_Status_SelectExclusionToRemove);
            return;
        }

        var settings = MiniCaptureSettingsStore.Load();
        var removed = settings.WindowCaptureExclusionTargets.RemoveAll(target =>
            target.HasSameIdentity(selected.Target));
        if (removed == 0)
        {
            SetStatus(Strings.Settings_Status_ExclusionAlreadyRemoved);
            LoadWindowExclusionFields();
            return;
        }

        if (!TrySaveSettings(settings))
        {
            return;
        }

        LoadWindowExclusionFields();
        SetStatus(string.Format(Strings.Settings_Status_ExclusionRemoved, selected.DisplayName));
    }

    private void OnWindowExclusionSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        SyncWindowExclusionRuleSelector();
    }

    private void OnWindowExclusionRuleChanged(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingWindowExclusionRule ||
            WindowExclusionsPanel.WindowExclusionList.SelectedItem is not WindowExclusionItem selected ||
            sender is not System.Windows.Controls.RadioButton { IsChecked: true })
        {
            return;
        }

        var matchMode = ReferenceEquals(sender, WindowExclusionsPanel.WindowExclusionFilePathRuleRadio)
            ? WindowCaptureExclusionMatchMode.FilePath
            : WindowCaptureExclusionMatchMode.ProcessName;
        if (matchMode == WindowCaptureExclusionMatchMode.FilePath && string.IsNullOrWhiteSpace(selected.ExecutablePath))
        {
            SetStatus(Strings.Settings_Status_ExclusionProcessNameOnly);
            SyncWindowExclusionRuleSelector();
            return;
        }

        if (selected.MatchMode == matchMode)
        {
            return;
        }

        var settings = MiniCaptureSettingsStore.Load();
        var target = settings.WindowCaptureExclusionTargets.FirstOrDefault(candidate =>
            candidate.HasSameIdentity(selected.Target));
        if (target is null)
        {
            SetStatus(Strings.Settings_Status_ExclusionTargetNotFound);
            LoadWindowExclusionFields();
            return;
        }

        target.MatchMode = matchMode;
        if (!TrySaveSettings(settings))
        {
            SyncWindowExclusionRuleSelector();
            return;
        }

        LoadWindowExclusionFields();
        WindowExclusionsPanel.WindowExclusionList.SelectedItem = WindowExclusionItems.FirstOrDefault(item =>
            item.Target.HasSameIdentity(selected.Target));
        SetStatus(matchMode == WindowCaptureExclusionMatchMode.FilePath
            ? Strings.Settings_Status_RuleSwitchedToFilePath
            : Strings.Settings_Status_RuleSwitchedToProcessName);
    }

    private void RefreshRunningProcesses()
    {
        var selectedProcessId = (WindowExclusionsPanel.RunningProcessBox.SelectedItem as RunningProcessItem)?.ProcessId;
        var items = new List<RunningProcessItem>();
        var windowProcessIds = WindowPickerService.GetProcessIdsWithUserWindows();
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (process.Id == Environment.ProcessId ||
                    !windowProcessIds.Contains(process.Id) ||
                    WindowPickerService.IsIgnoredProcessName(process.ProcessName))
                {
                    continue;
                }

                var executablePath = string.Empty;
                if (NativeWindowApi.TryGetProcessExecutablePath(process.Id, out var processImagePath))
                {
                    MiniCaptureSettings.TryNormalizeWindowCaptureExcludedExecutablePath(
                        processImagePath,
                        out executablePath);
                }

                items.Add(new RunningProcessItem(process.ProcessName, process.Id, executablePath));
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // Some protected system processes do not expose their executable path.
            }
            finally
            {
                process.Dispose();
            }
        }

        RunningProcessItems.Clear();
        foreach (var item in items
                     .OrderBy(item => item.ProcessName, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(item => item.ProcessId))
        {
            RunningProcessItems.Add(item);
        }

        if (selectedProcessId is int processId)
        {
            WindowExclusionsPanel.RunningProcessBox.SelectedItem = RunningProcessItems.FirstOrDefault(item =>
                item.ProcessId == processId);
        }
    }

    private void AddWindowExclusion(string? executablePath, string? processName)
    {
        var hasExecutablePath = MiniCaptureSettings.TryNormalizeWindowCaptureExcludedExecutablePath(
            executablePath,
            out var normalizedPath);
        if (hasExecutablePath && !File.Exists(normalizedPath))
        {
            SetStatus(Strings.Settings_Status_InvalidExecutablePathOrSelectProcess);
            return;
        }

        if (!MiniCaptureSettings.TryNormalizeWindowCaptureExcludedProcessName(processName, out var normalizedProcessName))
        {
            SetStatus(Strings.Settings_Status_ProcessNameUnresolved);
            return;
        }

        var settings = MiniCaptureSettingsStore.Load();
        var target = new WindowCaptureExclusionTarget
        {
            ExecutablePath = hasExecutablePath ? normalizedPath : string.Empty,
            ProcessName = normalizedProcessName,
            MatchMode = hasExecutablePath
                ? WindowCaptureExclusionMatchMode.FilePath
                : WindowCaptureExclusionMatchMode.ProcessName
        };
        var existing = settings.WindowCaptureExclusionTargets.FirstOrDefault(candidate =>
            candidate.HasSameIdentity(target));
        if (existing is not null)
        {
            if (hasExecutablePath && string.IsNullOrWhiteSpace(existing.ExecutablePath))
            {
                existing.ExecutablePath = normalizedPath;
                existing.ProcessName = normalizedProcessName;
                existing.MatchMode = WindowCaptureExclusionMatchMode.FilePath;
                if (!TrySaveSettings(settings))
                {
                    return;
                }

                WindowExclusionsPanel.WindowExclusionPathBox.Clear();
                LoadWindowExclusionFields();
                WindowExclusionsPanel.WindowExclusionList.SelectedItem = WindowExclusionItems.FirstOrDefault(item =>
                    item.Target.HasSameIdentity(target));
                SetStatus(string.Format(Strings.Settings_Status_ExclusionUpgradedToFilePath, Path.GetFileName(normalizedPath)));
                return;
            }

            SetStatus(Strings.Settings_Status_ExclusionAlreadyExists);
            return;
        }

        settings.WindowCaptureExclusionTargets.Add(target);
        if (!TrySaveSettings(settings))
        {
            return;
        }

        WindowExclusionsPanel.WindowExclusionPathBox.Clear();
        LoadWindowExclusionFields();
        WindowExclusionsPanel.WindowExclusionList.SelectedItem = WindowExclusionItems.FirstOrDefault(item => item.Target.HasSameIdentity(target));
        SetStatus(hasExecutablePath
            ? string.Format(Strings.Settings_Status_ExclusionAddedFilePath, Path.GetFileName(normalizedPath))
            : string.Format(Strings.Settings_Status_ExclusionAddedProcessName, normalizedProcessName));
    }

    private void SyncWindowExclusionRuleSelector()
    {
        if (WindowExclusionsPanel.WindowExclusionFilePathRuleRadio is null || WindowExclusionsPanel.WindowExclusionProcessNameRuleRadio is null)
        {
            return;
        }

        _isUpdatingWindowExclusionRule = true;
        try
        {
            if (WindowExclusionsPanel.WindowExclusionList.SelectedItem is not WindowExclusionItem selected)
            {
                WindowExclusionsPanel.WindowExclusionFilePathRuleRadio.IsEnabled = false;
                WindowExclusionsPanel.WindowExclusionProcessNameRuleRadio.IsEnabled = false;
                WindowExclusionsPanel.WindowExclusionFilePathRuleRadio.IsChecked = false;
                WindowExclusionsPanel.WindowExclusionProcessNameRuleRadio.IsChecked = false;
                return;
            }

            WindowExclusionsPanel.WindowExclusionFilePathRuleRadio.IsEnabled = !string.IsNullOrWhiteSpace(selected.ExecutablePath);
            WindowExclusionsPanel.WindowExclusionProcessNameRuleRadio.IsEnabled = true;
            WindowExclusionsPanel.WindowExclusionFilePathRuleRadio.IsChecked = selected.MatchMode == WindowCaptureExclusionMatchMode.FilePath;
            WindowExclusionsPanel.WindowExclusionProcessNameRuleRadio.IsChecked = selected.MatchMode == WindowCaptureExclusionMatchMode.ProcessName;
        }
        finally
        {
            _isUpdatingWindowExclusionRule = false;
        }
    }
}
