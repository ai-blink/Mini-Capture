using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MiniCapture;

public sealed class FolderTreeNode : INotifyPropertyChanged
{
    private bool _isExpanded;
    private bool _isSelected;
    private bool _isAutoExpanded;
    private bool _isApplyingAutoExpand;

    public FolderTreeNode(string name, string? path, string iconGlyph = "\uE8B7", string? detail = null)
    {
        Name = name;
        Path = path;
        IconGlyph = iconGlyph;
        Detail = detail;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; }

    public string? Path { get; }

    public string IconGlyph { get; }

    public string? Detail { get; }

    // Quick-access entry that only jumps to a folder that lives elsewhere in the tree; it has no children and is never the
    // canonical node for a path.
    public bool IsShortcut { get; init; }

    public ObservableCollection<FolderTreeNode> Children { get; } = new();

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (!_isApplyingAutoExpand)
            {
                _isAutoExpanded = false;
            }

            SetField(ref _isExpanded, value);
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    /// <summary>
    /// Clears the selection, collapses nodes a previous call opened on its own, then selects the canonical (non-shortcut)
    /// node for <paramref name="folderPath"/> and opens only its ancestors. Nodes the user expanded stay as they are.
    /// </summary>
    public static bool SelectPath(IEnumerable<FolderTreeNode> roots, string folderPath)
    {
        var rootList = roots as IReadOnlyCollection<FolderTreeNode> ?? roots.ToList();
        ResetAutomaticState(rootList);
        return SelectCanonical(rootList, folderPath);
    }

    private static void ResetAutomaticState(IEnumerable<FolderTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            node.IsSelected = false;
            if (node._isAutoExpanded)
            {
                node.IsExpanded = false;
            }

            ResetAutomaticState(node.Children);
        }
    }

    private static bool SelectCanonical(IEnumerable<FolderTreeNode> nodes, string folderPath)
    {
        foreach (var node in nodes)
        {
            if (!node.IsShortcut &&
                !string.IsNullOrWhiteSpace(node.Path) &&
                string.Equals(node.Path, folderPath, StringComparison.OrdinalIgnoreCase))
            {
                node.IsSelected = true;
                return true;
            }

            if (SelectCanonical(node.Children, folderPath))
            {
                node.ExpandAutomatically();
                return true;
            }
        }

        return false;
    }

    private void ExpandAutomatically()
    {
        if (_isExpanded)
        {
            return;
        }

        _isApplyingAutoExpand = true;
        try
        {
            IsExpanded = true;
        }
        finally
        {
            _isApplyingAutoExpand = false;
        }

        _isAutoExpanded = true;
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
