using System.Windows;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace MiniCapture;

// Settings page extracted from SettingsWindow.xaml. Named elements stay internal fields of this class; button clicks are
// forwarded with the original sender so the window's existing handlers keep working unchanged.
public partial class ExtensionsPane : WpfUserControl
{
    public ExtensionsPane()
    {
        InitializeComponent();
    }

    public event RoutedEventHandler? ShowExtensionHelpClick;
    public event RoutedEventHandler? AddImageExtensionClick;
    public event RoutedEventHandler? OpenDefaultAppsClick;
    public event RoutedEventHandler? RegisterAssociationCandidatesClick;
    public event RoutedEventHandler? RefreshAssociationsClick;
    public event RoutedEventHandler? CopyExecutablePathClick;

    private void OnShowExtensionHelpClick(object sender, RoutedEventArgs e) => ShowExtensionHelpClick?.Invoke(sender, e);
    private void OnAddImageExtensionClick(object sender, RoutedEventArgs e) => AddImageExtensionClick?.Invoke(sender, e);
    private void OnOpenDefaultAppsClick(object sender, RoutedEventArgs e) => OpenDefaultAppsClick?.Invoke(sender, e);
    private void OnRegisterAssociationCandidatesClick(object sender, RoutedEventArgs e) => RegisterAssociationCandidatesClick?.Invoke(sender, e);
    private void OnRefreshAssociationsClick(object sender, RoutedEventArgs e) => RefreshAssociationsClick?.Invoke(sender, e);
    private void OnCopyExecutablePathClick(object sender, RoutedEventArgs e) => CopyExecutablePathClick?.Invoke(sender, e);
}
