using System.Windows;
using System.Windows.Controls;
using WpfTreeView = System.Windows.Controls.TreeView;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace MiniCapture;

// Left folder tree of the viewer. Owns its two named elements; the window reaches them through Tree/ScopeText and
// gets the selection through SelectedItemChanged (the tree itself stays a plain TreeView bound to FolderTreeNode).
public partial class FolderTreePane : WpfUserControl
{
    public FolderTreePane()
    {
        InitializeComponent();
    }

    public WpfTreeView Tree => FolderTree;

    public TextBlock ScopeText => FolderTreeScopeText;

    public event RoutedPropertyChangedEventHandler<object>? SelectedItemChanged;

    private void OnTreeSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e) => SelectedItemChanged?.Invoke(this, e);
}