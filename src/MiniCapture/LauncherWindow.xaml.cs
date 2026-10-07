using System.Windows;
using System.Windows.Controls;

namespace MiniCapture;

/// <summary>Plain button panel; MainWindow owns what each <c>Tag</c> does (Drag/Window/FullScreen/Timer/Viewer/Settings).</summary>
public partial class LauncherWindow : Window
{
    public LauncherWindow() => InitializeComponent();

    public event Action<string>? ActionRequested;

    private void OnActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string action })
        {
            ActionRequested?.Invoke(action);
        }
    }
}
