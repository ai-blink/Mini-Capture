using System.Windows;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace MiniCapture;

// Settings page extracted from SettingsWindow.xaml. Named elements stay internal fields of this class; button clicks are
// forwarded with the original sender so the window's existing handlers keep working unchanged.
public partial class LanguagePane : WpfUserControl
{
    public LanguagePane()
    {
        InitializeComponent();
    }

    public event RoutedEventHandler? ApplyLanguageClick;
    public event RoutedEventHandler? ApplyThemeClick;

    private void OnApplyLanguageClick(object sender, RoutedEventArgs e) => ApplyLanguageClick?.Invoke(sender, e);
    private void OnApplyThemeClick(object sender, RoutedEventArgs e) => ApplyThemeClick?.Invoke(sender, e);
}
