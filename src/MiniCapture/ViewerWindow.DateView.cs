using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using MiniCapture.Resources;
using WpfBinding = System.Windows.Data.Binding;

namespace MiniCapture;

// Date view of the capture folder: a calendar with per-day counts, quick ranges and a list grouped by day and hour.
public partial class ViewerWindow
{
    // A calendar can hold at most this many selected days; longer ranges (e.g. "all") show no selection highlight.
    private const int MaxCalendarSelectionDays = 400;

    private bool _dateModeWanted;
    private bool _dateViewShown;
    private DateRangePreset _datePreset = DateRangePreset.Today;
    private DateOnly _dateFrom = DateOnly.FromDateTime(DateTime.Now);
    private DateOnly _dateTo = DateOnly.FromDateTime(DateTime.Now);
    private bool _isSyncingDateControls;
    private bool _isSelectingDateRow;
    private int _dateLoadVersion;
    private Dictionary<DateOnly, int> _dateCounts = new();
    private List<DateListRow> _dateRows = [];

    private bool DateModeAvailable =>
        !string.IsNullOrWhiteSpace(_currentFolderPath) && CaptureFileIndex.IsUnderRoot(_currentFolderPath);

    private bool IsDateModeActive => _dateModeWanted && DateModeAvailable;

    private void RestoreDateViewState(MiniCaptureSettings settings)
    {
        _dateModeWanted = settings.ViewerDateModeActive ?? false;
        _datePreset = CaptureDateView.TryParsePreset(settings.ViewerDatePreset, out var preset) ? preset : DateRangePreset.Today;
        if (_datePreset == DateRangePreset.Custom &&
            settings.ViewerDateStart is { } start &&
            settings.ViewerDateEnd is { } end &&
            start <= end)
        {
            _dateFrom = DateOnly.FromDateTime(start);
            _dateTo = DateOnly.FromDateTime(end);
        }
        else if (_datePreset == DateRangePreset.Custom)
        {
            _datePreset = DateRangePreset.Today;
        }
    }

    private void SaveDateViewState(MiniCaptureSettings settings)
    {
        settings.ViewerDateModeActive = _dateModeWanted;
        settings.ViewerDatePreset = _datePreset.ToString();
        settings.ViewerDateStart = _datePreset == DateRangePreset.Custom ? _dateFrom.ToDateTime(TimeOnly.MinValue) : null;
        settings.ViewerDateEnd = _datePreset == DateRangePreset.Custom ? _dateTo.ToDateTime(TimeOnly.MinValue) : null;
    }

    /// <summary>Shows or hides the date view for the current folder; the wish to see it survives folder changes.</summary>
    private void UpdateDateModeUi()
    {
        var available = DateModeAvailable;
        var active = IsDateModeActive;

        ModeToggle.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        SetViewButtonState(FilesModeButton, !active);
        SetViewButtonState(DateModeButton, active);
        FileList.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        ViewModeButtons.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        FileCountText.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        DatePanel.Visibility = active ? Visibility.Visible : Visibility.Collapsed;

        if (active && !_dateViewShown)
        {
            _dateViewShown = true;
            RefreshDateView();
        }
        else if (!active)
        {
            _dateViewShown = false;
        }

        ApplySearchVisibility();
        UpdateNavigationButtons();
    }

    private void OnFilesModeClick(object sender, RoutedEventArgs e)
    {
        _dateModeWanted = false;
        UpdateDateModeUi();
    }

    private void OnDateModeClick(object sender, RoutedEventArgs e)
    {
        _dateModeWanted = true;
        UpdateDateModeUi();
    }

    private void RefreshDateView()
    {
        ReloadDateCounts();
        if (_datePreset != DateRangePreset.Custom)
        {
            ResolvePresetRange();
        }

        SyncDateControls(syncCalendar: true);
        _ = LoadDateListAsync();
    }

    private void ReloadDateCounts()
    {
        _dateCounts = CaptureDateIndex.GetAllDayCounts(CaptureFileIndex.RootDirectory, CaptureFileIndex.GetImageExtensions());
        // A new style instance makes the day buttons re-read the counts.
        DateCalendar.CalendarDayButtonStyle = CreateDayButtonStyle(_dateCounts);
    }

    private void ResolvePresetRange()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        DateOnly? first = _dateCounts.Count > 0 ? _dateCounts.Keys.Min() : null;
        (_dateFrom, _dateTo) = CaptureDateView.ResolveRange(_datePreset, today, first);
    }

    private void SyncDateControls(bool syncCalendar)
    {
        _isSyncingDateControls = true;
        try
        {
            DateStartPicker.SelectedDate = _dateFrom.ToDateTime(TimeOnly.MinValue);
            DateEndPicker.SelectedDate = _dateTo.ToDateTime(TimeOnly.MinValue);

            if (syncCalendar)
            {
                DateCalendar.SelectedDates.Clear();
                if (_dateTo.DayNumber - _dateFrom.DayNumber <= MaxCalendarSelectionDays)
                {
                    DateCalendar.SelectedDates.AddRange(_dateFrom.ToDateTime(TimeOnly.MinValue), _dateTo.ToDateTime(TimeOnly.MinValue));
                }

                DateCalendar.DisplayDate = _dateTo.ToDateTime(TimeOnly.MinValue);
            }

            foreach (var button in DatePresetPanel.Children.OfType<System.Windows.Controls.Button>())
            {
                SetViewButtonState(button, string.Equals(button.Tag as string, _datePreset.ToString(), StringComparison.Ordinal));
            }
        }
        finally
        {
            _isSyncingDateControls = false;
        }
    }

    private void OnDatePresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tag } ||
            !CaptureDateView.TryParsePreset(tag, out var preset))
        {
            return;
        }

        _datePreset = preset;
        ResolvePresetRange();
        SyncDateControls(syncCalendar: true);
        _ = LoadDateListAsync();
    }

    private void OnDateCalendarSelectedDatesChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingDateControls || !IsDateModeActive || DateCalendar.SelectedDates.Count == 0)
        {
            return;
        }

        var from = DateOnly.FromDateTime(DateCalendar.SelectedDates.Min());
        var to = DateOnly.FromDateTime(DateCalendar.SelectedDates.Max());
        if (from == _dateFrom && to == _dateTo && _datePreset == DateRangePreset.Custom)
        {
            return;
        }

        (_dateFrom, _dateTo, _datePreset) = (from, to, DateRangePreset.Custom);
        SyncDateControls(syncCalendar: false);
        _ = LoadDateListAsync();
    }

    private void OnDateRangePickerChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingDateControls || !IsDateModeActive ||
            DateStartPicker.SelectedDate is not { } start || DateEndPicker.SelectedDate is not { } end)
        {
            return;
        }

        var from = DateOnly.FromDateTime(start < end ? start : end);
        var to = DateOnly.FromDateTime(start < end ? end : start);
        (_dateFrom, _dateTo, _datePreset) = (from, to, DateRangePreset.Custom);
        SyncDateControls(syncCalendar: true);
        _ = LoadDateListAsync();
    }

    private async Task LoadDateListAsync()
    {
        var version = ++_dateLoadVersion;
        var from = _dateFrom;
        var to = _dateTo;
        var extensions = CaptureFileIndex.GetImageExtensions();
        DateSummaryText.Text = Strings.Viewer_Reading;

        List<DatedCapture> captures;
        try
        {
            captures = await Task.Run(() => CaptureDateIndex.GetCaptures(CaptureFileIndex.RootDirectory, from, to, extensions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (version == _dateLoadVersion)
            {
                DateSummaryText.Text = Strings.Viewer_ReadFailed;
            }

            return;
        }

        if (version != _dateLoadVersion)
        {
            return;
        }

        _dateRows = CaptureDateView.BuildRows(
            captures,
            Strings.Viewer_Date_DayHeader,
            Strings.Viewer_Date_HourHeader,
            CultureInfo.CurrentCulture);

        _isSelectingDateRow = true;
        try
        {
            DateList.ItemsSource = _dateRows;
            SelectCurrentFileInDateList();
        }
        finally
        {
            _isSelectingDateRow = false;
        }

        var rangeText = from == to
            ? from.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)
            : $"{from.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)} ~ {to.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)}";
        var dayCount = captures.Select(capture => DateOnly.FromDateTime(capture.CaptureTime)).Distinct().Count();
        DateSummaryText.Text = captures.Count == 0
            ? $"{rangeText} · {Strings.Viewer_Date_Empty}"
            : string.Format(CultureInfo.CurrentCulture, Strings.Viewer_Date_Summary, rangeText, captures.Count, dayCount);
        UpdateNavigationButtons();
    }

    private void SelectCurrentFileInDateList()
    {
        if (_currentFile is null)
        {
            return;
        }

        var row = _dateRows.FirstOrDefault(item =>
            item.File is { } file && string.Equals(file.Path, _currentFile.Path, StringComparison.OrdinalIgnoreCase));
        if (row is not null)
        {
            DateList.SelectedItem = row;
            DateList.ScrollIntoView(row);
        }
    }

    private void OnDateListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSelectingDateRow || DateList.SelectedItem is not DateListRow { File: { } file })
        {
            return;
        }

        LoadImage(file);
        UpdateNavigationButtons();
    }

    private List<DateListRow> GetDateCaptureRows() => _dateRows.Where(row => !row.IsHeader).ToList();

    private void MoveDateSelection(int offset)
    {
        var rows = GetDateCaptureRows();
        if (rows.Count == 0)
        {
            return;
        }

        var current = DateList.SelectedItem is DateListRow selected ? rows.IndexOf(selected) : -1;
        var target = Math.Clamp((current < 0 ? 0 : current) + offset, 0, rows.Count - 1);
        DateList.SelectedItem = rows[target];
        DateList.ScrollIntoView(rows[target]);
    }

    private void UpdateDateNavigationButtons()
    {
        var rows = GetDateCaptureRows();
        var index = DateList.SelectedItem is DateListRow selected ? rows.IndexOf(selected) : -1;
        PreviousButton.IsEnabled = index > 0;
        NextButton.IsEnabled = index >= 0 && index < rows.Count - 1;

        if (_currentFile is not null)
        {
            StatusText.Text = _currentFile.Path;
            UpdateStatusMetadata(index >= 0 ? index + 1 : 0, rows.Count);
        }
    }

    // The stock calendar day button keeps its template (today/selected/focus states, UI Automation); only the content
    // and the accessible name are replaced so each day shows its capture count.
    private static Style CreateDayButtonStyle(Dictionary<DateOnly, int> counts)
    {
        var style = new Style(typeof(CalendarDayButton));
        style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 40.0));
        style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 44.0));
        style.Setters.Add(new Setter(AutomationProperties.NameProperty, new WpfBinding { Converter = new DayAutomationNameConverter(counts) }));

        var panel = new FrameworkElementFactory(typeof(StackPanel));
        var day = new FrameworkElementFactory(typeof(System.Windows.Controls.TextBlock));
        day.SetBinding(System.Windows.Controls.TextBlock.TextProperty, new WpfBinding());
        day.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        var count = new FrameworkElementFactory(typeof(System.Windows.Controls.TextBlock));
        count.SetBinding(System.Windows.Controls.TextBlock.TextProperty, new WpfBinding
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(CalendarDayButton), 1),
            Path = new PropertyPath(nameof(FrameworkElement.DataContext)),
            Converter = new DayCountTextConverter(counts)
        });
        count.SetValue(System.Windows.Controls.TextBlock.FontSizeProperty, 12.0);
        count.SetValue(System.Windows.Controls.TextBlock.FontWeightProperty, FontWeights.Bold);
        count.SetValue(FrameworkElement.HeightProperty, 16.0);
        count.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        panel.AppendChild(day);
        panel.AppendChild(count);

        style.Setters.Add(new Setter(ContentControl.ContentTemplateProperty, new DataTemplate { VisualTree = panel }));
        return style;
    }

    private sealed class DayCountTextConverter(Dictionary<DateOnly, int> counts) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is DateTime date && counts.TryGetValue(DateOnly.FromDateTime(date), out var count)
                ? count.ToString(culture)
                : string.Empty;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private sealed class DayAutomationNameConverter(Dictionary<DateOnly, int> counts) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not DateTime date)
            {
                return string.Empty;
            }

            var dateText = date.ToString("m", culture);
            return counts.TryGetValue(DateOnly.FromDateTime(date), out var count)
                ? string.Format(culture, Strings.Viewer_Date_DayAutomation, dateText, count)
                : dateText;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
