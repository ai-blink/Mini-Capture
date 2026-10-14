using System.Windows;

namespace MiniCapture;

// The capture list (folder tree + file list) can be folded away so the image gets the whole window; the remembered
// widths are kept while it is folded so unfolding and the next start restore the exact layout.
public partial class ViewerWindow
{
    private bool _libraryCollapsed;
    private double _folderTreeWidth = 220;
    private double _fileListWidth = 310;

    // The advanced layout needs the width for its toolbox and dock, so it folds the list on entry and unfolds it again when the
    // simple layout returns. A fold the user chose by hand (the toggle) is never undone and is what gets saved.
    private bool _libraryAutoFolded;

    private void RestoreLibraryCollapsed(MiniCaptureSettings settings)
    {
        if (settings.ViewerLibraryCollapsed == true)
        {
            SetLibraryCollapsed(true);
        }
    }

    private void SaveLibraryCollapsed(MiniCaptureSettings settings) => settings.ViewerLibraryCollapsed = _libraryCollapsed && !_libraryAutoFolded;

    private void ApplyLibraryForMode()
    {
        if (_advancedMode && !_libraryCollapsed)
        {
            SetLibraryCollapsed(true);
            _libraryAutoFolded = true;
        }
        else if (!_advancedMode && _libraryAutoFolded)
        {
            _libraryAutoFolded = false;
            SetLibraryCollapsed(false);
        }
    }

    private void OnLibraryToggleClick(object sender, RoutedEventArgs e)
    {
        _libraryAutoFolded = false;
        SetLibraryCollapsed(!_libraryCollapsed);
        var settings = MiniCaptureSettingsStore.Load();
        SaveLibraryCollapsed(settings);
        MiniCaptureSettingsStore.Save(settings, notify: false);
    }

    private void SetLibraryCollapsed(bool collapsed)
    {
        if (collapsed == _libraryCollapsed)
        {
            return;
        }

        if (collapsed)
        {
            _folderTreeWidth = FolderTreeColumn.ActualWidth > 0 ? FolderTreeColumn.ActualWidth : FolderTreeColumn.Width.Value;
            _fileListWidth = FileListColumn.ActualWidth > 0 ? FileListColumn.ActualWidth : FileListColumn.Width.Value;
            FolderTreeColumn.MinWidth = 0;
            FileListColumn.MinWidth = 0;
            FolderTreeColumn.Width = new GridLength(0);
            FileListColumn.Width = new GridLength(0);
        }
        else
        {
            FolderTreeColumn.MinWidth = 200;
            FileListColumn.MinWidth = 270;
            FolderTreeColumn.Width = new GridLength(_folderTreeWidth);
            FileListColumn.Width = new GridLength(_fileListWidth);
        }

        var visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        FolderTreePane.Visibility = visibility;
        FileListPane.Visibility = visibility;
        LibrarySplitter.Visibility = visibility;
        _libraryCollapsed = collapsed;
    }
}
