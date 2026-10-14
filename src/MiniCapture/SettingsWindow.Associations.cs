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
    private void OnOpenDefaultAppsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            ShellService.OpenDefaultAppsSettings();
            SetStatus(BuildWindowsSettingsStatus(Strings.Settings_Status_OpenedDefaultApps));
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            SetStatus(string.Format(Strings.Settings_Status_OpenDefaultAppsFailed, ex.Message));
        }
    }

    private void OnShowExtensionHelpClick(object sender, RoutedEventArgs e)
    {
        System.Windows.MessageBox.Show(
            this,
            Strings.Settings_Extension_HelpDialogBody,
            Strings.Settings_Extension_HelpDialogTitle,
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void OnRefreshAssociationsClick(object sender, RoutedEventArgs e)
    {
        RefreshAssociationStates(Strings.Common_Refresh);
    }

    private void OnRegisterAssociationCandidatesClick(object sender, RoutedEventArgs e)
    {
        try
        {
            FileAssociationRegistrar.RegisterViewerCandidates(
                GetExecutablePath(),
                FileAssociationRegistrar.GetEnabledExtensions(_captureSettings.AdditionalImageExtensions, _captureSettings.DisabledImageExtensions));
            RefreshAssociationStates(Strings.Settings_Extension_RestoreCandidates);
            SetStatus(Strings.Settings_Status_RestoreCandidatesDone);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            SetStatus(string.Format(Strings.Settings_Status_RestoreCandidatesFailed, ex.Message));
        }
    }

    private void OnAddImageExtensionClick(object sender, RoutedEventArgs e)
    {
        if (!FileAssociationRegistrar.TryNormalizeExtension(ExtensionDefaultsPanel.AdditionalImageExtensionBox.Text, out var extension))
        {
            SetStatus(Strings.Settings_Status_InvalidExtensionFormat);
            return;
        }

        if (FileAssociationRegistrar.DefaultExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            SetStatus(string.Format(Strings.Settings_Status_ExtensionIsDefault, extension));
            return;
        }

        var settings = MiniCaptureSettingsStore.Load();
        var additionalExtensions = FileAssociationRegistrar.NormalizeAdditionalExtensions(
            settings.AdditionalImageExtensions.Append(extension));
        if (settings.AdditionalImageExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            SetStatus(string.Format(Strings.Settings_Status_ExtensionAlreadyRegistered, extension));
            return;
        }

        try
        {
            FileAssociationRegistrar.RegisterViewerCandidates(
                GetExecutablePath(),
                FileAssociationRegistrar.GetEnabledExtensions(additionalExtensions, settings.DisabledImageExtensions));
            settings.AdditionalImageExtensions = additionalExtensions.ToList();
            _captureSettings = settings;
            MiniCaptureSettingsStore.Save(settings);
            ExtensionDefaultsPanel.AdditionalImageExtensionBox.Clear();
            var stagedTicks = ExtensionItems.ToDictionary(item => item.Extension, item => item.IsEnabled, StringComparer.OrdinalIgnoreCase);
            LoadExtensionItems();
            foreach (var item in ExtensionItems)
            {
                item.IsEnabled = stagedTicks.GetValueOrDefault(item.Extension, true);
            }

            RefreshAssociationStates(string.Format(Strings.Settings_Status_ExtensionRegisteredReason, extension));
            SetStatus(string.Format(Strings.Settings_Status_ExtensionRegistered, extension));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            SetStatus(string.Format(Strings.Settings_Status_ExtensionRegisterFailed, extension, ex.Message));
        }
    }

    private void RefreshAssociationStates(string reason)
    {
        var executablePath = GetExecutablePath();
        var associatedCount = 0;
        var totalCount = 0;

        foreach (var item in GetExtensionItems())
        {
            var state = FileAssociationReader.Read(item.Extension, executablePath);
            item.ApplyState(state);
            totalCount++;
            if (item.IsAssociated)
            {
                associatedCount++;
            }
        }

        ExtensionDefaultsPanel.AssociationSummaryText.Text = string.Format(Strings.Settings_Status_AssociationSummary, associatedCount, totalCount);
        SetStatus(string.Format(Strings.Settings_Status_AssociationsRefreshed, reason, $"{DateTime.Now:HH:mm:ss}"));
    }

    private string BuildWindowsSettingsStatus(string prefix)
    {
        var extensions = string.Join(", ", GetExtensionItems().Select(item => item.Extension));
        return string.Format(Strings.Settings_Status_WindowsSettingsPrompt, prefix, extensions);
    }

    private IEnumerable<ExtensionAssociationItem> GetExtensionItems()
    {
        return ExtensionItems;
    }

    private void LoadExtensionItems()
    {
        ExtensionItems.Clear();
        var disabled = FileAssociationRegistrar.NormalizeDisabledExtensions(_captureSettings.DisabledImageExtensions)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var extension in FileAssociationRegistrar.GetRegistrationExtensions(
                     _captureSettings.AdditionalImageExtensions))
        {
            var item = new ExtensionAssociationItem(
                extension,
                FileAssociationRegistrar.GetDisplayName(extension))
            {
                IsEnabled = !disabled.Contains(extension)
            };
            item.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(ExtensionAssociationItem.IsEnabled))
                {
                    UpdateExtensionApplyButtons();
                }
            };
            ExtensionItems.Add(item);
        }

        UpdateExtensionApplyButtons();
    }

    private IReadOnlyList<string> GetUntickedExtensions() =>
        FileAssociationRegistrar.NormalizeDisabledExtensions(
            ExtensionItems.Where(item => !item.IsEnabled).Select(item => item.Extension));

    private void UpdateExtensionApplyButtons()
    {
        var dirty = !GetUntickedExtensions().SequenceEqual(
            FileAssociationRegistrar.NormalizeDisabledExtensions(_captureSettings.DisabledImageExtensions),
            StringComparer.OrdinalIgnoreCase);
        ExtensionDefaultsPanel.ApplyExtensionsButton.IsEnabled = dirty;
        ExtensionDefaultsPanel.UndoExtensionsButton.IsEnabled = dirty;
        ExtensionDefaultsPanel.ExtensionSelectionCountText.Text = string.Format(
            Strings.Settings_Extension_SelectionCount, ExtensionItems.Count(item => item.IsEnabled), ExtensionItems.Count);
    }

    private void OnSelectAllExtensionsClick(object sender, RoutedEventArgs e) => SetExtensionTicks(_ => true);

    private void OnSelectDefaultExtensionsClick(object sender, RoutedEventArgs e) =>
        SetExtensionTicks(item => FileAssociationRegistrar.DefaultExtensions.Contains(item.Extension, StringComparer.OrdinalIgnoreCase));

    private void OnSelectNoExtensionsClick(object sender, RoutedEventArgs e) => SetExtensionTicks(_ => false);

    private void SetExtensionTicks(Func<ExtensionAssociationItem, bool> isTicked)
    {
        foreach (var item in ExtensionItems)
        {
            item.IsEnabled = isTicked(item);
        }
    }

    private void OnApplyExtensionsClick(object sender, RoutedEventArgs e)
    {
        var unticked = GetUntickedExtensions();
        if (unticked.Count >= ExtensionItems.Count)
        {
            SetStatus(Strings.Settings_Status_NeedOneExtension);
            return;
        }

        try
        {
            var settings = MiniCaptureSettingsStore.Load();
            settings.DisabledImageExtensions = unticked.ToList();
            FileAssociationRegistrar.RegisterViewerCandidates(
                GetExecutablePath(),
                FileAssociationRegistrar.GetEnabledExtensions(settings.AdditionalImageExtensions, settings.DisabledImageExtensions));
            _captureSettings = settings;
            MiniCaptureSettingsStore.Save(settings);
            UpdateExtensionApplyButtons();
            RefreshAssociationStates(Strings.Settings_Extension_Apply);
            SetStatus(Strings.Settings_Status_ExtensionsApplied);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            SetStatus(string.Format(Strings.Settings_Status_ExtensionRegisterFailed, string.Join(", ", unticked), ex.Message));
        }
    }

    private void OnUndoExtensionsClick(object sender, RoutedEventArgs e)
    {
        LoadExtensionItems();
        RefreshAssociationStates(Strings.Settings_Extension_Undo);
    }
}
