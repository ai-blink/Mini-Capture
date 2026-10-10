using MiniCapture.Resources;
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
        if (sender is not System.Windows.Controls.Button { Tag: string action } button)
        {
            return;
        }

        if (action == "Scroll")
        {
            // Scrolling capture has two ways: scroll a window, or render a whole browser page.
            var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            var window = new System.Windows.Controls.MenuItem { Header = Strings.Main_Mode_ScrollWindow };
            window.Click += (_, _) => ActionRequested?.Invoke("Scroll");
            var browser = new System.Windows.Controls.MenuItem { Header = Strings.Main_Mode_ScrollBrowser };
            browser.Click += (_, _) => ActionRequested?.Invoke("ScrollBrowser");
            menu.Items.Add(window);
            menu.Items.Add(browser);
            menu.IsOpen = true;
            return;
        }

        ActionRequested?.Invoke(action);
    }
}
