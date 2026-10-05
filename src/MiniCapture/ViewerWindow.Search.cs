using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using MiniCapture.Resources;

namespace MiniCapture;

// Live search over file names and capture times. While the box has text the file list / date view are replaced by the
// results; clearing it brings the previous view back.
public partial class ViewerWindow
{
    private const int SearchDelayMilliseconds = 200;

    private bool _searchScopeFolder;
    private DispatcherTimer? _searchTimer;
    private CancellationTokenSource? _searchCts;
    private List<CaptureImageFile> _searchResults = [];
    private bool _isSelectingSearchRow;

    // SearchBox is null while InitializeComponent is still running.
    private bool SearchActive => SearchBox is { } box && !string.IsNullOrWhiteSpace(box.Text);

    private void ApplySearchVisibility()
    {
        SetViewButtonState(SearchScopeRootButton, !_searchScopeFolder);
        SetViewButtonState(SearchScopeFolderButton, _searchScopeFolder);

        if (SearchActive)
        {
            FileList.Visibility = Visibility.Collapsed;
            DatePanel.Visibility = Visibility.Collapsed;
            ViewModeButtons.Visibility = Visibility.Collapsed;
            FileCountText.Visibility = Visibility.Collapsed;
            SearchPanel.Visibility = Visibility.Visible;
        }
        else
        {
            SearchPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void FocusSearchBox()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        var hasText = SearchBox.Text.Length > 0;
        SearchHint.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        SearchClearButton.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;

        if (!SearchActive)
        {
            CancelSearch();
            UpdateDateModeUi();
            return;
        }

        UpdateDateModeUi();
        ScheduleSearch();
    }

    private void ScheduleSearch()
    {
        if (!SearchActive)
        {
            return;
        }

        SearchSummaryText.Text = Strings.Viewer_Search_Searching;
        if (_searchTimer is null)
        {
            _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SearchDelayMilliseconds) };
            _searchTimer.Tick += (_, _) =>
            {
                _searchTimer.Stop();
                _ = RunSearchAsync();
            };
        }

        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private void CancelSearch()
    {
        _searchTimer?.Stop();
        _searchCts?.Cancel();
        _searchCts = null;
    }

    private async Task RunSearchAsync()
    {
        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        var query = SearchBox.Text;
        var folder = _searchScopeFolder && !string.IsNullOrWhiteSpace(_currentFolderPath)
            ? _currentFolderPath
            : CaptureFileIndex.RootDirectory;
        var extensions = CaptureFileIndex.GetImageExtensions();
        SearchSummaryText.Text = Strings.Viewer_Search_Searching;

        CaptureSearchResult result;
        try
        {
            result = await Task.Run(() => CaptureSearch.Find(folder, query, extensions, cts.Token), cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!cts.IsCancellationRequested)
            {
                SearchSummaryText.Text = Strings.Viewer_ReadFailed;
            }

            return;
        }

        if (cts.IsCancellationRequested || !SearchActive)
        {
            return;
        }

        _searchResults = result.Files.ToList();
        _isSelectingSearchRow = true;
        try
        {
            SearchList.ItemsSource = _searchResults;
            if (_currentFile is not null)
            {
                var current = _searchResults.FirstOrDefault(file =>
                    string.Equals(file.Path, _currentFile.Path, StringComparison.OrdinalIgnoreCase));
                if (current is not null)
                {
                    SearchList.SelectedItem = current;
                    SearchList.ScrollIntoView(current);
                }
            }
        }
        finally
        {
            _isSelectingSearchRow = false;
        }

        SearchSummaryText.Text = _searchResults.Count == 0
            ? Strings.Viewer_Search_Empty
            : string.Format(
                CultureInfo.CurrentCulture,
                result.Truncated ? Strings.Viewer_Search_SummaryLimited : Strings.Viewer_Search_Summary,
                _searchResults.Count);
        UpdateNavigationButtons();
    }

    private void OnSearchScopeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag })
        {
            return;
        }

        _searchScopeFolder = string.Equals(tag, "Folder", StringComparison.Ordinal);
        ApplySearchVisibility();
        if (SearchActive)
        {
            _ = RunSearchAsync();
        }
    }

    private void OnSearchClearClick(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    private void OnSearchBoxPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when SearchBox.Text.Length > 0:
                SearchBox.Clear();
                e.Handled = true;
                break;
            case Key.Down or Key.Enter when _searchResults.Count > 0 && SearchActive:
                if (SearchList.SelectedIndex < 0)
                {
                    SearchList.SelectedIndex = 0;
                }

                SearchList.ScrollIntoView(SearchList.SelectedItem);
                if (e.Key == Key.Down && SearchList.ItemContainerGenerator.ContainerFromItem(SearchList.SelectedItem) is System.Windows.Controls.ListViewItem item)
                {
                    item.Focus();
                }

                e.Handled = true;
                break;
        }
    }

    private void OnSearchListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSelectingSearchRow || SearchList.SelectedItem is not CaptureImageFile file)
        {
            return;
        }

        LoadImage(file);
        UpdateNavigationButtons();
    }

    private void MoveSearchSelection(int offset)
    {
        if (_searchResults.Count == 0)
        {
            return;
        }

        var current = SearchList.SelectedIndex < 0 ? 0 : SearchList.SelectedIndex;
        var target = Math.Clamp(current + offset, 0, _searchResults.Count - 1);
        SearchList.SelectedIndex = target;
        SearchList.ScrollIntoView(SearchList.SelectedItem);
    }

    private void UpdateSearchNavigationButtons()
    {
        var index = SearchList.SelectedIndex;
        PreviousButton.IsEnabled = index > 0;
        NextButton.IsEnabled = index >= 0 && index < _searchResults.Count - 1;

        if (_currentFile is not null)
        {
            StatusText.Text = _currentFile.Path;
            UpdateStatusMetadata(index >= 0 ? index + 1 : 0, _searchResults.Count);
        }
    }

    // A folder change re-runs a folder-scoped search against the new folder.
    private void OnFolderChangedForSearch()
    {
        if (SearchActive && _searchScopeFolder)
        {
            ScheduleSearch();
        }
    }
}
