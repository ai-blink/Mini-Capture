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
                FileAssociationRegistrar.GetRegistrationExtensions(_captureSettings.AdditionalImageExtensions));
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
                FileAssociationRegistrar.GetRegistrationExtensions(additionalExtensions));
            settings.AdditionalImageExtensions = additionalExtensions.ToList();
            _captureSettings = settings;
            MiniCaptureSettingsStore.Save(settings);
            ExtensionDefaultsPanel.AdditionalImageExtensionBox.Clear();
            LoadExtensionItems();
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
        foreach (var extension in FileAssociationRegistrar.GetRegistrationExtensions(
                     _captureSettings.AdditionalImageExtensions))
        {
            ExtensionItems.Add(new ExtensionAssociationItem(
                extension,
                FileAssociationRegistrar.GetDisplayName(extension)));
        }
    }
}
