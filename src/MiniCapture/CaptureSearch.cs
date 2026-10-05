using System.Globalization;
using System.IO;

namespace MiniCapture;

internal sealed record CaptureSearchResult(IReadOnlyList<CaptureImageFile> Files, bool Truncated);

/// <summary>
/// Name/time search below a folder. Every whitespace-separated word must match either the file name or the capture
/// time (yyyy-MM-dd HH:mm:ss, also as plain digits), so "1005 2011" and "2026-10-05" both find 20261005_2011xx files.
/// </summary>
internal static class CaptureSearch
{
    public const int MaxResults = 500;
    public const int MaxScannedFiles = 200_000;

    public static string[] ParseWords(string? query) =>
        (query ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static bool Matches(string fileName, DateTime captureTime, IReadOnlyList<string> words)
    {
        if (words.Count == 0)
        {
            return false;
        }

        var timeText = captureTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var timeDigits = new string(timeText.Where(char.IsAsciiDigit).ToArray());
        foreach (var word in words)
        {
            if (fileName.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                timeText.Contains(word, StringComparison.Ordinal))
            {
                continue;
            }

            // "10:05", "10/05" or "2026.10" style input: compare the digits against the digits of the time.
            var digits = new string(word.Where(char.IsAsciiDigit).ToArray());
            var onlyDigitsAndSeparators = word.All(c => char.IsAsciiDigit(c) || c is '-' or ':' or '/' or '.');
            if (onlyDigitsAndSeparators && digits.Length >= 2 && timeDigits.Contains(digits, StringComparison.Ordinal))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    /// <summary>Searches <paramref name="folder"/> and its subfolders; newest capture first.</summary>
    public static CaptureSearchResult Find(
        string folder,
        string? query,
        IReadOnlySet<string> imageExtensions,
        CancellationToken cancellationToken)
    {
        var words = ParseWords(query);
        if (words.Length == 0 || !Directory.Exists(folder))
        {
            return new CaptureSearchResult([], false);
        }

        var hits = new List<(FileInfo File, DateTime Time)>();
        var scanned = 0;
        var truncated = false;
        foreach (var file in CaptureFileIndex.EnumerateImageFiles(folder, recursive: true, imageExtensions))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++scanned > MaxScannedFiles)
            {
                truncated = true;
                break;
            }

            var time = CaptureDateIndex.TryParseCaptureTime(file.Name, out var parsed) ? parsed : file.LastWriteTime;
            if (!Matches(file.Name, time, words))
            {
                continue;
            }

            hits.Add((file, time));
            if (hits.Count >= MaxResults)
            {
                truncated = true;
                break;
            }
        }

        hits.Sort((left, right) =>
        {
            var byTime = right.Time.CompareTo(left.Time);
            return byTime != 0 ? byTime : string.Compare(left.File.Name, right.File.Name, StringComparison.OrdinalIgnoreCase);
        });
        return new CaptureSearchResult(hits.Select(hit => new CaptureImageFile(hit.File)).ToList(), truncated);
    }
}
