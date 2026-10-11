using System.Windows;
using System.Windows.Controls;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace MiniCapture;

// Settings page extracted from SettingsWindow.xaml. Named elements stay internal fields of this class; events are
// forwarded with the original sender so the window's existing handlers keep working unchanged.
public partial class WindowExclusionsPane : WpfUserControl
{
    public WindowExclusionsPane()
    {
        InitializeComponent();
    }

    public event RoutedEventHandler? WindowExclusionRuleChanged;
    public event RoutedEventHandler? AddRunningProcessExclusionClick;
    public event RoutedEventHandler? AddWindowExclusionPathClick;
    public event RoutedEventHandler? BrowseWindowExclusionPathClick;
    public event RoutedEventHandler? RefreshWindowExclusionProcessesClick;
    public event RoutedEventHandler? RemoveWindowExclusionClick;
    public event SelectionChangedEventHandler? WindowExclusionSelectionChanged;

    private void OnWindowExclusionRuleChanged(object sender, RoutedEventArgs e) => WindowExclusionRuleChanged?.Invoke(sender, e);
    private void OnAddRunningProcessExclusionClick(object sender, RoutedEventArgs e) => AddRunningProcessExclusionClick?.Invoke(sender, e);
    private void OnAddWindowExclusionPathClick(object sender, RoutedEventArgs e) => AddWindowExclusionPathClick?.Invoke(sender, e);
    private void OnBrowseWindowExclusionPathClick(object sender, RoutedEventArgs e) => BrowseWindowExclusionPathClick?.Invoke(sender, e);
    private void OnRefreshWindowExclusionProcessesClick(object sender, RoutedEventArgs e) => RefreshWindowExclusionProcessesClick?.Invoke(sender, e);
    private void OnRemoveWindowExclusionClick(object sender, RoutedEventArgs e) => RemoveWindowExclusionClick?.Invoke(sender, e);
    private void OnWindowExclusionSelectionChanged(object sender, SelectionChangedEventArgs e) => WindowExclusionSelectionChanged?.Invoke(sender, e);
}
