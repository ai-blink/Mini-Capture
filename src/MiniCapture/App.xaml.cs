using System.IO;
using MiniCapture.Resources;
using System.Windows;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace MiniCapture;

public partial class App : System.Windows.Application
{
    private readonly bool _openSettingsOnStartup;
    private readonly string? _startupImagePath;
    private Forms.NotifyIcon? _trayIcon;
    private MainWindow? _mainWindow;

    public App()
        : this(Environment.GetCommandLineArgs().Skip(1).ToArray())
    {
    }

    public App(string[] args)
    {
        _openSettingsOnStartup = args.Any(arg => string.Equals(arg, "--settings", StringComparison.OrdinalIgnoreCase));
        _startupImagePath = GetOpenFileArgument(args);
    }

    public bool IsExitRequested { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        EnsureWindowsDirectoryEnvironment();
        SettingsPathHelper.EnsureAppDataDirectory();
        ThemeService.Apply(this, MiniCaptureSettingsStore.Load().Theme);
        WindowDrag.Install();
        TryRegisterDefaultAppCandidates();
        CreateTrayIcon();

        var window = new MainWindow();
        _mainWindow = window;
        MainWindow = window;

        if (_openSettingsOnStartup)
        {
            window.Loaded += (_, _) => Dispatcher.BeginInvoke(
                window.OpenSettings,
                DispatcherPriority.ApplicationIdle);
        }

        window.Show();

        if (MiniCaptureSettingsStore.StartedWithDefaults)
        {
            Dispatcher.BeginInvoke(TellSettingsWereUnreadable, DispatcherPriority.ApplicationIdle);
        }

        if (_startupImagePath is not null)
        {
            Dispatcher.BeginInvoke(() => window.OpenViewer(_startupImagePath));
        }
    }

    private static void TellSettingsWereUnreadable()
    {
        var message = Strings.Settings_LoadProblem_Message;
        if (MiniCaptureSettingsStore.BrokenFileCopy is { } copy)
        {
            message += Environment.NewLine + Environment.NewLine + string.Format(Strings.Settings_LoadProblem_Kept, copy);
        }

        _ = ChoiceDialog.Ask(null, Strings.Settings_LoadProblem_Title, message, Strings.Common_Ok);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        _trayIcon = null;
        base.OnExit(e);
    }

    public void ShowCaptureWindow()
    {
        EnsureMainWindow().ShowFromTray();
    }

    /// <summary>Asks about unsaved viewer edits. During shutdown a window can no longer refuse to close, so ask first.</summary>
    public bool ConfirmExit() => _mainWindow?.ConfirmViewerClose() ?? true;

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (!ConfirmExit())
        {
            e.Cancel = true;
        }
    }

    public void ExitApplication()
    {
        if (!ConfirmExit())
        {
            return;
        }

        IsExitRequested = true;
        _trayIcon?.Dispose();
        _trayIcon = null;
        Shutdown();
    }

    public void HandleActivationArguments(string[] args)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var imagePath = GetOpenFileArgument(args);
            if (imagePath is not null)
            {
                EnsureMainWindow().OpenViewer(imagePath);
                return;
            }

            if (args.Any(arg => string.Equals(arg, "--settings", StringComparison.OrdinalIgnoreCase)))
            {
                EnsureMainWindow().OpenSettings();
                return;
            }

            ShowCaptureWindow();
        });
    }

    internal static string? GetOpenFileArgument(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.FirstOrDefault(CaptureFileIndex.IsOpenCandidatePath);
    }

    private void CreateTrayIcon()
    {
        _trayIcon = new Forms.NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Text = "Mini Capture",
            Visible = true,
            ContextMenuStrip = BuildTrayMenu()
        };
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ShowCaptureWindow);
    }

    private static Drawing.Icon LoadTrayIcon()
    {
        try
        {
            var resource = GetResourceStream(new Uri("pack://application:,,,/Assets/App/MiniCapture.ico", UriKind.Absolute));
            if (resource?.Stream is not null)
            {
                using var icon = new Drawing.Icon(resource.Stream);
                return (Drawing.Icon)icon.Clone();
            }
        }
        catch (ArgumentException)
        {
        }
        catch (IOException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        catch (NotSupportedException)
        {
        }

        return Drawing.SystemIcons.Application;
    }

    private Forms.ContextMenuStrip BuildTrayMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Strings.Tray_Open, null, (_, _) => Dispatcher.Invoke(ShowCaptureWindow));
        menu.Items.Add(Strings.Main_Menu_Settings, null, (_, _) => Dispatcher.Invoke(ShowSettingsWindow));
        menu.Items.Add(Strings.Main_Menu_Exit, null, (_, _) => Dispatcher.Invoke(ExitApplication));
        return menu;
    }

    private void ShowSettingsWindow()
    {
        EnsureMainWindow().OpenSettings();
    }

    private MainWindow EnsureMainWindow()
    {
        if (_mainWindow is null)
        {
            _mainWindow = new MainWindow();
            MainWindow = _mainWindow;
        }

        return _mainWindow;
    }

    private static void EnsureWindowsDirectoryEnvironment()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("windir")))
        {
            return;
        }

        var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(windowsDirectory))
        {
            Environment.SetEnvironmentVariable("windir", windowsDirectory);
        }
    }

    private static void TryRegisterDefaultAppCandidates()
    {
        try
        {
            var executablePath = Environment.ProcessPath ??
                System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ??
                Path.Combine(AppContext.BaseDirectory, "MiniCapture.exe");
            var settings = MiniCaptureSettingsStore.Load();
            FileAssociationRegistrar.RegisterViewerCandidates(
                executablePath,
                FileAssociationRegistrar.GetEnabledExtensions(settings.AdditionalImageExtensions, settings.DisabledImageExtensions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
        }
    }
}
