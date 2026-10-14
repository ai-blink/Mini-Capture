using System.Drawing;
using System.ComponentModel;
using MiniCapture;
using static TestSupport;

internal static class FileBrowserTests
{
    internal static void ImageExtensions_NormalizeAndPreserveCustomRegistration()
    {
        AssertTrue(
            FileAssociationRegistrar.TryNormalizeExtension("BMP", out var bmp) && bmp == ".bmp",
            "extension input should be normalized with a leading lowercase period");
        AssertTrue(
            !FileAssociationRegistrar.TryNormalizeExtension(".image-format", out _),
            "unsafe extension characters should be rejected");

        var additional = FileAssociationRegistrar.NormalizeAdditionalExtensions(
            [".ico", "ICO", ".png", ".gif", ".heic", ".bad-extension"]);
        AssertTrue(
            additional.SequenceEqual([".heic", ".ico"], StringComparer.OrdinalIgnoreCase),
            "custom extensions should be deduplicated and exclude built-in or invalid values");

        var registrations = FileAssociationRegistrar.GetRegistrationExtensions(additional);
        AssertTrue(
            registrations.SequenceEqual([".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".svg", ".heic", ".ico"], StringComparer.OrdinalIgnoreCase),
            "default and custom extensions should be registered together");

        var settings = new MiniCaptureSettings { AdditionalImageExtensions = ["HEIC", ".png", ".gif", ".invalid-extension"] };
        var clone = settings.Clone();
        AssertTrue(
            clone.AdditionalImageExtensions.SequenceEqual([".heic"], StringComparer.OrdinalIgnoreCase),
            "settings copies should retain only valid custom extensions");
    }

    internal static void ImageExtensions_UntickedOnesLeaveViewerAndRegistration()
    {
        var disabled = FileAssociationRegistrar.NormalizeDisabledExtensions([".GIF", "svg", ".gif", ".heic", ".bad-extension"]);
        AssertTrue(
            disabled.SequenceEqual([".gif", ".heic", ".svg"], StringComparer.OrdinalIgnoreCase),
            "unticked extensions should be normalized, deduplicated and sorted; invalid values dropped");

        var enabled = FileAssociationRegistrar.GetEnabledExtensions([".heic", ".ico"], disabled);
        AssertTrue(
            enabled.SequenceEqual([".png", ".jpg", ".jpeg", ".bmp", ".webp", ".tif", ".tiff", ".ico"], StringComparer.OrdinalIgnoreCase),
            "default and custom extensions minus the unticked ones should stay enabled");

        var allDisabled = FileAssociationRegistrar.GetRegistrationExtensions([]);
        AssertTrue(
            FileAssociationRegistrar.GetEnabledExtensions([], allDisabled).SequenceEqual(allDisabled, StringComparer.OrdinalIgnoreCase),
            "a settings file that unticks everything must not leave the viewer with no extension at all");

        var clone = new MiniCaptureSettings { DisabledImageExtensions = ["GIF", ".gif", "bad extension"] }.Clone();
        AssertTrue(
            clone.DisabledImageExtensions.SequenceEqual([".gif"], StringComparer.OrdinalIgnoreCase),
            "settings copies should keep the unticked extensions");
    }

    internal static void OpenFileArgument_AcceptsExistingAssociatedFile()
    {
        var folder = CreateTemporaryFolder();
        try
        {
            var path = Path.Combine(folder, "opened-from-shell.not-an-index-extension");
            File.WriteAllBytes(path, [1]);

            AssertTrue(
                CaptureFileIndex.IsOpenCandidatePath(path),
                "an existing file passed by a Windows file association should be accepted for viewer dispatch");
            AssertTrue(
                !CaptureFileIndex.IsImagePath(path),
                "the associated-file dispatch path must remain independent from the indexed extension list");
            AssertTrue(
                App.GetOpenFileArgument(["--settings", path]) == path,
                "activation should forward the existing associated file instead of discarding it by extension");
            AssertTrue(
                CaptureFileIndex.TryCreateOpenCandidate(path, out var file) && file is not null,
                "the viewer should create an entry for an associated file that is outside the indexed extension list");
            AssertTrue(
                ViewerWindow.CanIncrementallyOpenImage(folder, path),
                "an already open viewer should switch to an associated file in its current folder");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void GetImages_AllowsExternalFolderWithoutRecursiveScan()
    {
        var folder = CreateTemporaryFolder();
        try
        {
            var childFolder = Directory.CreateDirectory(Path.Combine(folder, "child")).FullName;
            var pngPath = Path.Combine(folder, "current.png");
            var jpgPath = Path.Combine(folder, "current.jpg");
            var nestedPath = Path.Combine(childFolder, "nested.png");
            File.WriteAllBytes(pngPath, [1]);
            File.WriteAllBytes(jpgPath, [2]);
            File.WriteAllBytes(nestedPath, [3]);
            File.WriteAllText(Path.Combine(folder, "ignored.txt"), "not an image");

            var images = CaptureFileIndex.GetImages(folder);

            AssertIntEqual(2, images.Count, "external image count");
            AssertTrue(images.Any(image => PathsEqual(image.Path, pngPath)), "external PNG should be indexed");
            AssertTrue(images.Any(image => PathsEqual(image.Path, jpgPath)), "external JPG should be indexed");
            AssertTrue(images.All(image => !PathsEqual(image.Path, nestedPath)), "external child folders should not be scanned recursively");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void BuildFolderTree_IncludesExternalPathAndChildFolders()
    {
        var folder = CreateTemporaryFolder();
        try
        {
            var childFolder = Directory.CreateDirectory(Path.Combine(folder, "child")).FullName;

            var nodes = CaptureFileIndex.BuildFolderTree(folder);
            var flattened = Flatten(nodes).ToList();

            AssertTrue(flattened.Any(node => PathsEqual(node.Path, folder)), "external target folder should appear in the tree");
            AssertTrue(flattened.Any(node => PathsEqual(node.Path, childFolder)), "external child folder should appear in the tree");
            AssertIntEqual(1, flattened.Count(node => PathsEqual(node.Path, folder)), "external target tree node count");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void BuildFolderTree_QuickAccessIsChildlessShortcutsAndSelectionOpensOnlyThePath()
    {
        var parent = Path.Combine(CaptureFileIndex.RootDirectory, $"MiniCapture.Tests.{Guid.NewGuid():N}");
        var dayA = Directory.CreateDirectory(Path.Combine(parent, "2026", "10", "05")).FullName;
        var dayB = Directory.CreateDirectory(Path.Combine(parent, "2026", "11", "02")).FullName;
        var otherYear = Directory.CreateDirectory(Path.Combine(parent, "2025", "12", "31")).FullName;

        try
        {
            var nodes = CaptureFileIndex.BuildFolderTree(dayA);
            var quickAccess = nodes[0];
            AssertTrue(quickAccess.Children.Count > 0 && quickAccess.Children.All(node => node.IsShortcut && node.Children.Count == 0),
                "quick access entries should be childless shortcuts");
            AssertIntEqual(1, Flatten(nodes).Count(node => !node.IsShortcut && PathsEqual(node.Path, CaptureFileIndex.RootDirectory)),
                "canonical capture root node count");

            FolderTreeNode Find(string path) => Flatten(nodes).First(node => !node.IsShortcut && PathsEqual(node.Path, path));
            var parentNode = Find(parent);
            var year2026 = Find(Path.GetDirectoryName(Path.GetDirectoryName(dayA))!);
            var year2025 = Find(Path.GetDirectoryName(Path.GetDirectoryName(otherYear))!);
            var month10 = Find(Path.GetDirectoryName(dayA)!);
            var month11 = Find(Path.GetDirectoryName(dayB)!);

            AssertTrue(FolderTreeNode.SelectPath(nodes, dayA), "selecting an existing folder should succeed");
            AssertTrue(Find(dayA).IsSelected, "selected day node should be marked selected");
            AssertTrue(!quickAccess.Children.Any(node => node.IsSelected), "shortcuts should not take the selection");
            AssertTrue(parentNode.IsExpanded && year2026.IsExpanded && month10.IsExpanded, "ancestors of the selected folder should open");
            AssertTrue(!year2025.IsExpanded && !month11.IsExpanded, "siblings of the selected path should stay closed");

            year2025.IsExpanded = true;
            AssertTrue(FolderTreeNode.SelectPath(nodes, dayB), "selecting another folder should succeed");
            AssertTrue(month11.IsExpanded && !month10.IsExpanded, "auto-opened month should close when the path moves away");
            AssertTrue(year2025.IsExpanded, "a node the user expanded should stay open");
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    internal static void CaptureDateIndex_ParsesCaptureTimeFromFileName()
    {
        AssertTrue(CaptureDateIndex.TryParseCaptureTime("20261005_201157_432.png", out var time), "plain capture name should parse");
        AssertTrue(time == new DateTime(2026, 10, 5, 20, 11, 57, 432), $"parsed time should keep milliseconds, got {time:O}");
        AssertTrue(CaptureDateIndex.TryParseCaptureTime("20261005_201157_432_window.png", out var suffixed) && suffixed == time,
            "a suffix after the milliseconds should be ignored");
        AssertTrue(!CaptureDateIndex.TryParseCaptureTime("photo.png", out _), "a free-form name should not parse");
        AssertTrue(!CaptureDateIndex.TryParseCaptureTime("20261305_000000_000.png", out _), "an impossible month should not parse");
        AssertTrue(!CaptureDateIndex.TryParseCaptureTime(null, out _), "null should not parse");
    }

    internal static void CaptureDateIndex_CountsImagesPerDayAndIgnoresStrayFolders()
    {
        var root = CreateTemporaryFolder();
        try
        {
            var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png" };
            void Touch(string day, string name)
            {
                var folder = Directory.CreateDirectory(Path.Combine(root, day)).FullName;
                File.WriteAllBytes(Path.Combine(folder, name), [1]);
            }

            Touch(Path.Combine("2026", "10", "05"), "20261005_100000_001.png");
            Touch(Path.Combine("2026", "10", "05"), "20261005_100001_002.PNG");
            Touch(Path.Combine("2026", "10", "05"), "20261005_100002_003.png");
            Touch(Path.Combine("2026", "10", "05"), "note.txt");
            Touch(Path.Combine("2026", "10", "02"), "20261002_090000_000.png");
            Touch(Path.Combine("2026", "11", "01"), "20261101_090000_000.png");
            Touch(Path.Combine("2026", "10", "xx"), "20261010_090000_000.png");
            Touch(Path.Combine("2026", "10", "31"), "no-image.txt");
            Touch(Path.Combine("2026", "13", "01"), "20261301_090000_000.png");
            Touch(Path.Combine("2026", "10", "32"), "20261032_090000_000.png");

            var october = CaptureDateIndex.GetDayCounts(root, 2026, 10, extensions);
            AssertIntEqual(2, october.Count, "October day count (only valid days with images)");
            AssertIntEqual(3, october[new DateOnly(2026, 10, 5)], "images on 10/05 (case-insensitive extension, txt ignored)");
            AssertIntEqual(1, october[new DateOnly(2026, 10, 2)], "images on 10/02");
            AssertIntEqual(1, CaptureDateIndex.GetDayCounts(root, 2026, 11, extensions).Count, "November day count");
            var allDays = CaptureDateIndex.GetAllDayCounts(root, extensions);
            AssertIntEqual(3, allDays.Count, "days with images across all months");
            AssertIntEqual(3, allDays[new DateOnly(2026, 10, 5)], "all-days count for 10/05");
            AssertIntEqual(1, allDays[new DateOnly(2026, 11, 1)], "all-days count for 11/01");
            AssertIntEqual(0, CaptureDateIndex.GetDayCounts(root, 2025, 10, extensions).Count, "month without folders");

            var months = CaptureDateIndex.GetMonthsWithFolders(root);
            AssertTrue(months.SequenceEqual([(2026, 10), (2026, 11)]), "months with folders should skip invalid month names");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    internal static void CaptureDateIndex_ListsRangeNewestFirstWithWriteTimeFallback()
    {
        var root = CreateTemporaryFolder();
        try
        {
            var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png" };
            string Make(string day, string name, DateTime? writeTime = null)
            {
                var folder = Directory.CreateDirectory(Path.Combine(root, day)).FullName;
                var path = Path.Combine(folder, name);
                File.WriteAllBytes(path, [1]);
                if (writeTime is { } stamp)
                {
                    File.SetLastWriteTime(path, stamp);
                }

                return path;
            }

            Make(Path.Combine("2026", "10", "05"), "20261005_090000_000.png");
            Make(Path.Combine("2026", "10", "05"), "20261005_183000_500.png");
            Make(Path.Combine("2026", "10", "04"), "20261004_120000_000.png");
            Make(Path.Combine("2026", "10", "03"), "20261003_080000_000.png");
            Make(Path.Combine("2026", "10", "02"), "renamed.png", new DateTime(2026, 10, 2, 23, 59, 0));

            var range = CaptureDateIndex.GetCaptures(root, new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 5), extensions);
            AssertTrue(range.Select(item => item.File.FileName).SequenceEqual(
                    ["20261005_183000_500.png", "20261005_090000_000.png", "20261004_120000_000.png", "20261003_080000_000.png", "renamed.png"]),
                "captures should be newest first: " + string.Join(", ", range.Select(item => item.File.FileName)));
            AssertTrue(range[^1].CaptureTime == new DateTime(2026, 10, 2, 23, 59, 0), "an unparsable name should fall back to the write time");

            var single = CaptureDateIndex.GetCaptures(root, new DateOnly(2026, 10, 4), new DateOnly(2026, 10, 4), extensions);
            AssertIntEqual(1, single.Count, "single-day range count");
            AssertIntEqual(0, CaptureDateIndex.GetCaptures(root, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30), extensions).Count, "empty range count");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    internal static void CaptureDateView_ResolvesPresetRanges()
    {
        var today = new DateOnly(2026, 10, 5);
        var first = new DateOnly(2026, 7, 2);

        AssertTrue(CaptureDateView.ResolveRange(DateRangePreset.Today, today, first) == (today, today), "today range");
        AssertTrue(CaptureDateView.ResolveRange(DateRangePreset.Last7Days, today, first) == (new DateOnly(2026, 9, 29), today), "last 7 days include today");
        AssertTrue(CaptureDateView.ResolveRange(DateRangePreset.Last30Days, today, first) == (new DateOnly(2026, 9, 6), today), "last 30 days include today");
        AssertTrue(CaptureDateView.ResolveRange(DateRangePreset.ThisMonth, today, first) == (new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)), "this month spans the whole month");
        AssertTrue(CaptureDateView.ResolveRange(DateRangePreset.All, today, first) == (first, today), "all starts at the first capture day");
        AssertTrue(CaptureDateView.ResolveRange(DateRangePreset.All, today, null) == (today, today), "all without captures falls back to today");
        AssertTrue(CaptureDateView.ResolveRange(DateRangePreset.All, today, today.AddDays(3)) == (today, today), "a first day in the future must not invert the range");

        AssertTrue(CaptureDateView.TryParsePreset("Last7Days", out var parsed) && parsed == DateRangePreset.Last7Days, "known preset name parses");
        AssertTrue(!CaptureDateView.TryParsePreset("last7days", out _), "preset names are case sensitive");
        AssertTrue(!CaptureDateView.TryParsePreset("99", out _), "a numeric value outside the enum is rejected");
        AssertTrue(!CaptureDateView.TryParsePreset(null, out _), "null preset is rejected");
    }

    internal static void CaptureDateView_BuildsDayAndHourHeadersWithCounts()
    {
        var folder = CreateTemporaryFolder();
        try
        {
            DatedCapture Make(string name, DateTime time)
            {
                var path = Path.Combine(folder, name);
                File.WriteAllBytes(path, [1]);
                return new DatedCapture(new CaptureImageFile(new FileInfo(path)), time);
            }

            var captures = new List<DatedCapture>
            {
                Make("a.png", new DateTime(2026, 10, 5, 20, 11, 0)),
                Make("b.png", new DateTime(2026, 10, 5, 20, 5, 0)),
                Make("c.png", new DateTime(2026, 10, 5, 9, 30, 0)),
                Make("d.png", new DateTime(2026, 10, 4, 12, 0, 0))
            };

            var rows = CaptureDateView.BuildRows(captures, "{0} · {1}", "{0}:00 · {1}", System.Globalization.CultureInfo.InvariantCulture);
            AssertTrue(rows.Select(row => row.Kind).SequenceEqual(
                    [DateRowKind.DayHeader, DateRowKind.HourHeader, DateRowKind.Capture, DateRowKind.Capture,
                     DateRowKind.HourHeader, DateRowKind.Capture, DateRowKind.DayHeader, DateRowKind.HourHeader, DateRowKind.Capture]),
                "row order should be day, hour, captures per group: " + string.Join(",", rows.Select(row => row.Kind)));
            AssertTrue(rows[0].Text.StartsWith("2026-10-05") && rows[0].Text.EndsWith("· 3"), "first day header should count 3: " + rows[0].Text);
            AssertTrue(rows[1].Text == "20:00 · 2", "hour header should count 2: " + rows[1].Text);
            AssertTrue(rows[4].Text == "09:00 · 1", "second hour header should count 1: " + rows[4].Text);
            AssertTrue(rows[6].Text.StartsWith("2026-10-04") && rows[6].Text.EndsWith("· 1"), "second day header should count 1: " + rows[6].Text);
            AssertTrue(rows.Where(row => row.IsHeader).All(row => row.File is null) && rows.Where(row => !row.IsHeader).All(row => row.File is not null),
                "only capture rows carry a file");
            AssertTrue(CaptureDateView.BuildRows([], "{0} · {1}", "{0}:00 · {1}", System.Globalization.CultureInfo.InvariantCulture).Count == 0,
                "no captures should give no rows");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void CaptureSearch_MatchesNameAndTimeWordsTogether()
    {
        var time = new DateTime(2026, 10, 5, 20, 11, 57, 432);
        string[] Words(string query) => CaptureSearch.ParseWords(query);

        AssertTrue(CaptureSearch.Matches("20261005_201157_432.png", time, Words("2011")), "digits in the file name match");
        AssertTrue(CaptureSearch.Matches("20261005_201157_432_window.png", time, Words("WINDOW")), "name match ignores case");
        AssertTrue(CaptureSearch.Matches("20261005_201157_432.png", time, Words("2026-10-05")), "formatted date matches the capture time");
        AssertTrue(CaptureSearch.Matches("20261005_201157_432.png", time, Words("10-05 20:11")), "date and time words match together");
        AssertTrue(CaptureSearch.Matches("20261005_201157_432.png", time, Words("10/05")), "slash separated date matches by digits");
        AssertTrue(CaptureSearch.Matches("renamed.png", time, Words("2026-10-05")), "a renamed file still matches by its time");
        AssertTrue(!CaptureSearch.Matches("20261005_201157_432.png", time, Words("2011 window")), "every word must match");
        AssertTrue(!CaptureSearch.Matches("20261005_201157_432.png", time, Words("2026-10-06")), "another date does not match");
        AssertTrue(!CaptureSearch.Matches("20261005_201157_432.png", time, Words("   ")), "blank query matches nothing");
        AssertIntEqual(2, Words(" a  A b ").Length, "duplicate words collapse ignoring case");
    }

    internal static void CaptureSearch_FindsRecursivelyNewestFirstAndHonoursLimitsAndCancel()
    {
        var root = CreateTemporaryFolder();
        try
        {
            var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png" };
            void Touch(string relativeFolder, string name)
            {
                var folder = Directory.CreateDirectory(Path.Combine(root, relativeFolder)).FullName;
                File.WriteAllBytes(Path.Combine(folder, name), [1]);
            }

            Touch(Path.Combine("2026", "10", "05"), "20261005_201157_432.png");
            Touch(Path.Combine("2026", "10", "05"), "20261005_090000_000.png");
            Touch(Path.Combine("2026", "10", "04"), "20261004_201100_000.png");
            Touch(Path.Combine("2026", "10", "04"), "20261004_201100_000.txt");
            Touch("other", "notes_2011.png");
            // No capture time in the name: its write time is the fallback, so pin it to an old date.
            File.SetLastWriteTime(Path.Combine(root, "other", "notes_2011.png"), new DateTime(2020, 1, 1));

            var found = CaptureSearch.Find(root, "2011", extensions, CancellationToken.None);
            AssertTrue(found.Files.Select(file => file.FileName).SequenceEqual(
                    ["20261005_201157_432.png", "20261004_201100_000.png", "notes_2011.png"]),
                "recursive hits newest first expected: " + string.Join(", ", found.Files.Select(file => file.FileName)));
            AssertTrue(!found.Files.Any(file => file.FileName.EndsWith(".txt")), "non-image files are skipped");
            AssertTrue(!found.Truncated, "a small result is not truncated");

            var oneFolder = CaptureSearch.Find(Path.Combine(root, "2026", "10", "04"), "2011", extensions, CancellationToken.None);
            AssertIntEqual(1, oneFolder.Files.Count, "search limited to one folder");
            AssertIntEqual(0, CaptureSearch.Find(root, "no-such-word", extensions, CancellationToken.None).Files.Count, "no hits");
            AssertIntEqual(0, CaptureSearch.Find(Path.Combine(root, "missing"), "2011", extensions, CancellationToken.None).Files.Count, "missing folder");

            var many = Directory.CreateDirectory(Path.Combine(root, "many")).FullName;
            for (var i = 0; i < CaptureSearch.MaxResults + 2; i++)
            {
                File.WriteAllBytes(Path.Combine(many, $"bulk_{i:0000}.png"), [1]);
            }

            var limited = CaptureSearch.Find(many, "bulk", extensions, CancellationToken.None);
            AssertIntEqual(CaptureSearch.MaxResults, limited.Files.Count, "result cap");
            AssertTrue(limited.Truncated, "hitting the cap should be reported");

            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            var threw = false;
            try
            {
                CaptureSearch.Find(many, "bulk", extensions, cancelled.Token);
            }
            catch (OperationCanceledException)
            {
                threw = true;
            }

            AssertTrue(threw, "a cancelled token should stop the search");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    internal static void GetImages_DoesNotRecursivelyScanCaptureSubfolders()
    {
        var folder = Path.Combine(CaptureFileIndex.RootDirectory, $"MiniCapture.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            var childFolder = Directory.CreateDirectory(Path.Combine(folder, "child")).FullName;
            var directPath = Path.Combine(folder, "direct.png");
            var nestedPath = Path.Combine(childFolder, "nested.png");
            File.WriteAllBytes(directPath, [1]);
            File.WriteAllBytes(nestedPath, [2]);

            var images = CaptureFileIndex.GetImages(folder);

            AssertIntEqual(1, images.Count, "capture-folder direct image count");
            AssertTrue(PathsEqual(images[0].Path, directPath), "capture-folder child images should not be indexed");
            AssertTrue(images.All(image => !PathsEqual(image.Path, nestedPath)), "capture-folder child folders should not be scanned recursively");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void OpenImage_UsesIncrementalUpdateForNewFileInCurrentFolder()
    {
        var folder = CreateTemporaryFolder();
        try
        {
            var imagePath = Path.Combine(folder, "new-capture.png");
            File.WriteAllBytes(imagePath, [1]);

            AssertTrue(
                ViewerWindow.CanIncrementallyOpenImage(folder, imagePath),
                "a new image in the displayed folder should not require a library refresh");
            AssertTrue(
                !ViewerWindow.CanIncrementallyOpenImage(Path.Combine(folder, "other"), imagePath),
                "an image in another folder must still navigate before selection");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void RequiresDetailsView_ForLargeFolder()
    {
        AssertTrue(!ViewerWindow.RequiresDetailsView(ViewerWindow.MaxIconViewFiles), "icon views should remain available at the threshold");
        AssertTrue(ViewerWindow.RequiresDetailsView(ViewerWindow.MaxIconViewFiles + 1), "large folders should use the virtualized details view");
        AssertTrue(!ViewerWindow.RequiresDetailsView(1), "small folders should allow icon views");
    }

    internal static void SortFiles_UsesRequestedColumnAndDirection()
    {
        var folder = CreateTemporaryFolder();
        try
        {
            var alphaPath = Path.Combine(folder, "alpha.png");
            var betaPath = Path.Combine(folder, "beta.jpg");
            var gammaPath = Path.Combine(folder, "gamma.jpeg");
            File.WriteAllBytes(alphaPath, new byte[30]);
            File.WriteAllBytes(betaPath, new byte[10]);
            File.WriteAllBytes(gammaPath, new byte[20]);
            File.SetLastWriteTime(alphaPath, new DateTime(2026, 1, 1, 10, 0, 0));
            File.SetLastWriteTime(betaPath, new DateTime(2026, 1, 2, 10, 0, 0));
            File.SetLastWriteTime(gammaPath, new DateTime(2026, 1, 3, 10, 0, 0));

            var files = new[]
            {
                new CaptureImageFile(new FileInfo(betaPath)),
                new CaptureImageFile(new FileInfo(gammaPath)),
                new CaptureImageFile(new FileInfo(alphaPath))
            };

            AssertFileOrder(
                ["alpha.png", "beta.jpg", "gamma.jpeg"],
                ViewerWindow.SortFiles(files, ViewerFileSortColumn.Name, ListSortDirection.Ascending),
                "name ascending");
            AssertFileOrder(
                ["gamma.jpeg", "beta.jpg", "alpha.png"],
                ViewerWindow.SortFiles(files, ViewerFileSortColumn.ModifiedDate, ListSortDirection.Descending),
                "modified date descending");
            AssertFileOrder(
                ["beta.jpg", "gamma.jpeg", "alpha.png"],
                ViewerWindow.SortFiles(files, ViewerFileSortColumn.Size, ListSortDirection.Ascending),
                "size ascending");
            AssertFileOrder(
                ["alpha.png", "beta.jpg", "gamma.jpeg"],
                ViewerWindow.SortFiles(files, ViewerFileSortColumn.Type, ListSortDirection.Descending),
                "type descending");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static void FolderSelection_IgnoresCurrentExternalFolder()
    {
        const string activeFolder = @"C:\images\external";

        AssertTrue(
            ViewerWindow.IsSameFolderSelection(activeFolder, @"c:\IMAGES\EXTERNAL"),
            "selecting the active external folder should be recognized as the same navigation target");
        AssertTrue(
            !ViewerWindow.IsSameFolderSelection(activeFolder, @"C:\images\other"),
            "selecting another external folder should still navigate");
    }
}
