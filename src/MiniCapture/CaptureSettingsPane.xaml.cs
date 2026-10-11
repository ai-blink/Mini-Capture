using System.Windows;
using System.Windows.Controls;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace MiniCapture;

// Settings page extracted from SettingsWindow.xaml. Named elements stay internal fields of this class; events are
// forwarded with the original sender so the window's existing handlers keep working unchanged.
public partial class CaptureSettingsPane : WpfUserControl
{
    public CaptureSettingsPane()
    {
        InitializeComponent();
    }

    public event RoutedEventHandler? DetectKeyPartClick;
    public event RoutedEventHandler? ResetCaptureSettingsClick;
    public event RoutedEventHandler? SaveCaptureSettingsClick;

    private void OnDetectKeyPartClick(object sender, RoutedEventArgs e) => DetectKeyPartClick?.Invoke(sender, e);
    private void OnResetCaptureSettingsClick(object sender, RoutedEventArgs e) => ResetCaptureSettingsClick?.Invoke(sender, e);
    private void OnSaveCaptureSettingsClick(object sender, RoutedEventArgs e) => SaveCaptureSettingsClick?.Invoke(sender, e);
}
