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

public sealed class RunningProcessItem(string processName, int processId, string executablePath)
{
    public string ProcessName { get; } = processName;

    public int ProcessId { get; } = processId;

    public string ExecutablePath { get; } = executablePath;

    public string DisplayName => string.IsNullOrWhiteSpace(ExecutablePath)
        ? string.Format(Strings.Settings_Process_DisplayNamePathUnknown, ProcessName, ProcessId)
        : string.Format(Strings.Settings_Process_DisplayName, ProcessName, ProcessId);
}

public sealed class WindowExclusionItem(WindowCaptureExclusionTarget target)
{
    public WindowCaptureExclusionTarget Target { get; } = target.Clone();

    public string ExecutablePath => Target.ExecutablePath;

    public WindowCaptureExclusionMatchMode MatchMode => Target.MatchMode;

    public string DisplayName => Target.ProcessName;

    public string AppliedRuleText => MatchMode == WindowCaptureExclusionMatchMode.FilePath
        ? Strings.Settings_WindowExclusion_AppliedRuleFilePath
        : Strings.Settings_WindowExclusion_AppliedRuleProcessName;
}

public sealed class LanguageOption(AppLanguage language)
{
    public AppLanguage Language { get; } = language;

    public string DisplayName => LocalizationService.GetNativeName(Language);
}

public sealed class ThemeOption(AppTheme theme)
{
    public AppTheme Theme { get; } = theme;

    public string DisplayName => Theme switch
    {
        AppTheme.Dark => Strings.Theme_Dark,
        AppTheme.System => Strings.Theme_System,
        _ => Strings.Theme_Light
    };
}
