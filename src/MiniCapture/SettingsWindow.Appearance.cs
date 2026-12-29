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
    private void LoadLanguageFields()
    {
        var settings = MiniCaptureSettingsStore.Load();
        LanguagePanel.LanguageComboBox.SelectedItem = LanguageOptions.FirstOrDefault(option => option.Language == settings.Language);
        LanguagePanel.ThemeComboBox.SelectedItem = ThemeOptions.FirstOrDefault(option => option.Theme == settings.Theme);
    }

    private void OnApplyLanguageClick(object sender, RoutedEventArgs e)
    {
        if (LanguagePanel.LanguageComboBox.SelectedItem is not LanguageOption option || option.Language == _captureSettings.Language)
        {
            return;
        }

        var settings = MiniCaptureSettingsStore.Load();
        settings.Language = option.Language;
        if (!TrySaveSettings(settings))
        {
            return;
        }

        PromptRestart(Strings.Settings_Language_RestartPromptBody);
    }

    private void OnApplyThemeClick(object sender, RoutedEventArgs e)
    {
        if (LanguagePanel.ThemeComboBox.SelectedItem is not ThemeOption option || option.Theme == _captureSettings.Theme)
        {
            return;
        }

        var settings = MiniCaptureSettingsStore.Load();
        settings.Theme = option.Theme;
        if (!TrySaveSettings(settings))
        {
            return;
        }

        PromptRestart(Strings.Settings_Theme_RestartPromptBody);
    }

    // 언어·테마는 시작할 때 한 번 적용되므로 바꾼 뒤 재시작을 권한다. 새 프로세스는 이 PID가 끝날 때까지 기다린다.
    private void PromptRestart(string message)
    {
        var result = System.Windows.MessageBox.Show(
            this,
            message,
            Strings.Settings_Language_RestartPromptTitle,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        // Ask about unsaved viewer edits first: a "stay" answer must not leave a second process waiting for this one.
        if (result == MessageBoxResult.Yes && (System.Windows.Application.Current as App)?.ConfirmExit() != false)
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo(GetExecutablePath())
            {
                UseShellExecute = true
            };
            startInfo.ArgumentList.Add(Program.RestartWaitArgument);
            startInfo.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            System.Diagnostics.Process.Start(startInfo);
            System.Windows.Application.Current.Shutdown();
        }
    }

    private static string GetExecutablePath()
    {
        return Environment.ProcessPath ??
            Process.GetCurrentProcess().MainModule?.FileName ??
            Path.Combine(AppContext.BaseDirectory, "MiniCapture.exe");
    }
}
