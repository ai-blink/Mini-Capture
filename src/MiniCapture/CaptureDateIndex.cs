using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace MiniCapture;

internal sealed record DatedCapture(CaptureImageFile File, DateTime CaptureTime);

/// <summary>
/// Date view over the capture folder (root\yyyy\MM\dd). Day counts come from folder names and a file listing only,
/// so no image is decoded; the capture time comes from the file name (yyyyMMdd_HHmmss_fff).
/// </summary>
internal static class CaptureDateIndex
{
    private static readonly Regex CaptureTimeName = new(
        @"^(?<d>\d{8})_(?<t>\d{6})_(?<f>\d{3})",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool TryParseCaptureTime(string? fileName, out DateTime captureTime)
    {
        captureTime = default;
        var match = CaptureTimeName.Match(fileName ?? string.Empty);
        if (!match.Success ||
            !DateTime.TryParseExact(
                match.Groups["d"].Value + match.Groups["t"].Value,
                "yyyyMMddHHmmss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var seconds))
        {
            return false;
        }

        captureTime = seconds.AddMilliseconds(int.Parse(match.Groups["f"].Value, CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>Number of image files per day over every capture folder; days without images are absent.</summary>
    public static Dictionary<DateOnly, int> GetAllDayCounts(string root, IReadOnlySet<string> imageExtensions)
    {
        var counts = new Dictionary<DateOnly, int>();
        foreach (var (date, path) in EnumerateDayFolders(root))
        {
            var count = CountImages(path, imageExtensions);
            if (count > 0)
            {
                counts[date] = count;
            }
        }

        return counts;
    }

    /// <summary>Number of image files per day for one month; days without images are absent.</summary>
    public static Dictionary<DateOnly, int> GetDayCounts(
        string root,
        int year,
        int month,
        IReadOnlySet<string> imageExtensions)
    {
        var counts = new Dictionary<DateOnly, int>();
        foreach (var (date, path) in EnumerateDayFolders(root))
        {
            if (date.Year != year || date.Month != month)
            {
                continue;
            }

            var count = CountImages(path, imageExtensions);
            if (count > 0)
            {
                counts[date] = count;
            }
        }

        return counts;
    }

    /// <summary>Months that have a capture folder, ascending; used to bound month navigation.</summary>
    public static IReadOnlyList<(int Year, int Month)> GetMonthsWithFolders(string root) =>
        EnumerateDayFolders(root)
            .Select(day => (day.Date.Year, day.Date.Month))
            .Distinct()
            .OrderBy(month => month.Year)
            .ThenBy(month => month.Month)
            .ToList();

    /// <summary>Captures from <paramref name="from"/> to <paramref name="to"/> inclusive, newest first.</summary>
    public static List<DatedCapture> GetCaptures(
        string root,
        DateOnly from,
        DateOnly to,
        IReadOnlySet<string> imageExtensions)
    {
        var captures = new List<DatedCapture>();
        foreach (var (date, path) in EnumerateDayFolders(root))
        {
            if (date < from || date > to)
            {
                continue;
            }

            foreach (var file in EnumerateImageFiles(path, imageExtensions))
            {
                var time = TryParseCaptureTime(file.Name, out var parsed) ? parsed : file.LastWriteTime;
                captures.Add(new DatedCapture(new CaptureImageFile(file), time));
            }
        }

        captures.Sort((left, right) =>
        {
            var byTime = right.CaptureTime.CompareTo(left.CaptureTime);
            return byTime != 0
                ? byTime
                : string.Compare(left.File.FileName, right.File.FileName, StringComparison.OrdinalIgnoreCase);
        });
        return captures;
    }

    private static IEnumerable<(DateOnly Date, string Path)> EnumerateDayFolders(string root)
    {
        foreach (var yearFolder in EnumerateDirectories(root))
        {
            if (!TryParseFolder(yearFolder, 4, out var year))
            {
                continue;
            }

            foreach (var monthFolder in EnumerateDirectories(yearFolder))
            {
                if (!TryParseFolder(monthFolder, 2, out var month) || month is < 1 or > 12)
                {
                    continue;
                }

                foreach (var dayFolder in EnumerateDirectories(monthFolder))
                {
                    if (TryParseFolder(dayFolder, 2, out var day) &&
                        day >= 1 && day <= DateTime.DaysInMonth(year, month))
                    {
                        yield return (new DateOnly(year, month, day), dayFolder);
                    }
                }
            }
        }
    }

    private static bool TryParseFolder(string path, int digits, out int value)
    {
        var name = Path.GetFileName(path);
        value = 0;
        return name.Length == digits &&
            name.All(char.IsAsciiDigit) &&
            int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out value) &&
            value > 0;
    }

    private static int CountImages(string folder, IReadOnlySet<string> imageExtensions) =>
        EnumerateImageFiles(folder, imageExtensions).Count();

    private static IEnumerable<FileInfo> EnumerateImageFiles(string folder, IReadOnlySet<string> imageExtensions)
    {
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(folder).ToArray();
        }
        catch (IOException)
        {
            yield break;
        }
        catch (UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var file in files)
        {
            if (!imageExtensions.Contains(Path.GetExtension(file)))
            {
                continue;
            }

            FileInfo info;
            try
            {
                info = new FileInfo(file);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            yield return info;
        }
    }

    private static string[] EnumerateDirectories(string folder)
    {
        try
        {
            return Directory.EnumerateDirectories(folder).ToArray();
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }
}
