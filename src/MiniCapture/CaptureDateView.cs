using System.Globalization;

namespace MiniCapture;

internal enum DateRangePreset
{
    Today,
    Last7Days,
    Last30Days,
    ThisMonth,
    All,
    Custom
}

internal enum DateRowKind
{
    DayHeader,
    HourHeader,
    Capture
}

internal sealed record DateListRow(DateRowKind Kind, string Text, CaptureImageFile? File = null, DateTime CaptureTime = default)
{
    public bool IsHeader => Kind != DateRowKind.Capture;

    public bool IsDayHeader => Kind == DateRowKind.DayHeader;

    public string TimeText => Kind == DateRowKind.Capture ? CaptureTime.ToString("HH:mm:ss", CultureInfo.CurrentCulture) : string.Empty;

    // Screen readers announce this instead of the record's default ToString.
    public string AutomationText => Kind == DateRowKind.Capture ? $"{TimeText}, {Text}" : Text;
}

/// <summary>Range presets and the flat row list (day header, hour header, captures) behind the date view.</summary>
internal static class CaptureDateView
{
    public static (DateOnly From, DateOnly To) ResolveRange(DateRangePreset preset, DateOnly today, DateOnly? firstCaptureDay) =>
        preset switch
        {
            DateRangePreset.Last7Days => (today.AddDays(-6), today),
            DateRangePreset.Last30Days => (today.AddDays(-29), today),
            DateRangePreset.ThisMonth => (new DateOnly(today.Year, today.Month, 1),
                new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month))),
            DateRangePreset.All => (firstCaptureDay is { } first && first < today ? first : today, today),
            _ => (today, today)
        };

    public static bool TryParsePreset(string? text, out DateRangePreset preset) =>
        Enum.TryParse(text, ignoreCase: false, out preset) && Enum.IsDefined(preset);

    /// <summary>
    /// Flattens captures (already newest first) into day headers, hour headers and capture rows so one virtualized
    /// list can show them. Header texts use the given formats: day {0}=date text {1}=count, hour {0}=hour {1}=count.
    /// </summary>
    public static List<DateListRow> BuildRows(
        IReadOnlyList<DatedCapture> captures,
        string dayHeaderFormat,
        string hourHeaderFormat,
        CultureInfo culture)
    {
        var rows = new List<DateListRow>(captures.Count + 16);
        foreach (var day in captures.GroupBy(capture => DateOnly.FromDateTime(capture.CaptureTime)))
        {
            var dayText = day.Key.ToString("yyyy-MM-dd (ddd)", culture);
            rows.Add(new DateListRow(DateRowKind.DayHeader, string.Format(culture, dayHeaderFormat, dayText, day.Count())));

            foreach (var hour in day.GroupBy(capture => capture.CaptureTime.Hour))
            {
                rows.Add(new DateListRow(
                    DateRowKind.HourHeader,
                    string.Format(culture, hourHeaderFormat, hour.Key.ToString("00", culture), hour.Count())));
                foreach (var capture in hour)
                {
                    rows.Add(new DateListRow(DateRowKind.Capture, capture.File.FileName, capture.File, capture.CaptureTime));
                }
            }
        }

        return rows;
    }
}
