using System.IO;
using System.Windows;
using System.Windows.Input;
using MiniCapture.Resources;

namespace MiniCapture;

/// <summary>Lists the debug-mode browser tabs and lets the user pick the one to capture as a full page.</summary>
public partial class BrowserCaptureWindow : Window
{
    internal BrowserTab? SelectedTab { get; private set; }

    public BrowserCaptureWindow() => InitializeComponent();

    private async void OnLoaded(object sender, RoutedEventArgs e) => await RefreshAsync();

    private void OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.F5)
        {
            _ = RefreshAsync();
            e.Handled = true;
        }
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        var tabs = await BrowserDebugClient.ListTabsAsync([BrowserDebugProtocol.ChromePort, BrowserDebugProtocol.EdgePort]);
        TabList.ItemsSource = tabs;
        EmptyText.Visibility = tabs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TabList.Visibility = tabs.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (tabs.Count > 0)
        {
            TabList.SelectedIndex = 0;
        }
    }

    private void OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        CaptureButton.IsEnabled = TabList.SelectedItem is BrowserTab;

    private void OnOpenChromeClick(object sender, RoutedEventArgs e) => LaunchBrowser(edge: false);

    private void OnOpenEdgeClick(object sender, RoutedEventArgs e) => LaunchBrowser(edge: true);

    private async void LaunchBrowser(bool edge)
    {
        bool launched;
        try
        {
            launched = BrowserLauncher.Launch(edge);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            System.Windows.MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!launched)
        {
            System.Windows.MessageBox.Show(this, string.Format(Strings.Browser_LaunchFailed, edge ? "Edge" : "Chrome"), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        await Task.Delay(1800); // give the browser time to open its debug port
        await RefreshAsync();
    }

    private void OnCaptureClick(object sender, RoutedEventArgs e)
    {
        if (TabList.SelectedItem is BrowserTab tab)
        {
            SelectedTab = tab;
            DialogResult = true;
        }
    }
}
