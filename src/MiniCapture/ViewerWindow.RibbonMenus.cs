using System.Windows;
using System.Windows.Controls.Primitives;

namespace MiniCapture;

// The simple layout keeps one row of big icons; actions that are used less often sit behind small drop-down menus
// (Edit, Transform, and the header's "more" button). The button's own context menu is simply opened below it on a left click.
public partial class ViewerWindow
{
    private void OnRibbonMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { ContextMenu: { } menu } element)
        {
            menu.PlacementTarget = element;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }
}
