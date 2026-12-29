using System.Drawing;
using System.ComponentModel;
using MiniCapture;
using static TestSupport;

internal static class WindowCaptureTests
{
    internal static void WindowPickerClick_KeyboardAndCancelButtonAreNotCaptured()
    {
        var cancel = new Rectangle(900, 16, 180, 64);
        Rectangle[] keyboards = [new(200, 700, 1200, 300)];
        WindowPickerClickAction Click(int x, int y, bool hasTarget = true, bool frozen = false) =>
            WindowPickerClick.Decide(new Point(x, y), cancel, keyboards, hasTarget, frozen);

        AssertTrue(Click(950, 40) == WindowPickerClickAction.Cancel, "the cancel button cancels even with a window below it");
        AssertTrue(Click(300, 750) == WindowPickerClickAction.PassThrough, "keyboard clicks reach the keyboard");
        AssertTrue(Click(300, 750, frozen: true) == WindowPickerClickAction.PassThrough, "also over the frozen picture");
        AssertTrue(Click(300, 300) == WindowPickerClickAction.Select, "a window is picked");
        AssertTrue(Click(300, 300, hasTarget: false) == WindowPickerClickAction.PassThrough, "an empty spot is left alone");
        AssertTrue(Click(300, 300, hasTarget: false, frozen: true) == WindowPickerClickAction.Swallow, "the frozen picture blocks clicks");
    }

    internal static void WindowPickerClick_CancelButtonAvoidsKeyboardsAndStaysOnItsMonitor()
    {
        var secondMonitor = new Rectangle(-1920, 0, 1920, 1040);
        var size = new Size(180, 64);
        AssertTrue(WindowPickerClick.PlaceCancelButton(secondMonitor, size, []) == new Point(-1050, 16), "top centre by default");

        Rectangle[] topKeyboard = [new(-1920, 0, 1920, 400)];
        var spot = new Rectangle(WindowPickerClick.PlaceCancelButton(secondMonitor, size, topKeyboard), size);
        AssertTrue(!spot.IntersectsWith(topKeyboard[0]) && secondMonitor.Contains(spot), $"moves away from a keyboard at the top, got {spot}");
    }

    private sealed class FakeHiddenWindows(List<string> log) : IHiddenWindows
    {
        public int Count => 1;

        public void Dispose() => log.Add("restore");
    }

    internal static void ExcludedWindows_ComeBackBeforeTheCaptureIsSaved()
    {
        var log = new List<string>();
        FakeHiddenWindows Hide()
        {
            log.Add("hide");
            return new FakeHiddenWindows(log);
        }

        var saved = Task.Run(async () =>
        {
            var picture = await ExcludedWindowHider.CopyAsync(Hide, () =>
            {
                log.Add("copy");
                return "picture";
            });
            log.Add("save");
            return picture;
        }).GetAwaiter().GetResult();
        AssertTrue(saved == "picture" && string.Join(",", log) == "hide,copy,restore,save", $"got {string.Join(",", log)}");

        log.Clear();
        try
        {
            ExcludedWindowHider.CopyAsync<string>(Hide, () => throw new InvalidOperationException("copy failed")).GetAwaiter().GetResult();
            AssertTrue(false, "the failure should come through");
        }
        catch (InvalidOperationException ex) when (ex.Message == "copy failed")
        {
        }

        AssertTrue(log[^1] == "restore", "a failed copy restores the windows too");
    }

    internal static void QuickButtonKeeper_RaisesOnlyWhenCoveredAndNeverOverAKeyboard()
    {
        var button = new Rectangle(100, 900, 58, 58);
        var elsewhere = new Rectangle(500, 100, 300, 300);
        var covering = new Rectangle(0, 850, 400, 200);
        AssertTrue(!QuickButtonKeeper.ShouldRaise(button, [], []), "nothing above: leave the order alone");
        AssertTrue(!QuickButtonKeeper.ShouldRaise(button, [elsewhere], []), "a window above that does not cover the button is no reason");
        AssertTrue(QuickButtonKeeper.ShouldRaise(button, [elsewhere, covering], []), "a covering window is");
        AssertTrue(!QuickButtonKeeper.ShouldRaise(button, [covering], [covering]), "never raise over an on-screen keyboard");
        AssertTrue(!QuickButtonKeeper.ShouldRaise(button, [elsewhere, covering], [new Rectangle(90, 940, 900, 100)]), "not even when another window covers it too");
    }

    internal static void OnScreenKeyboards_RecognizesKeyboardsByName()
    {
        AssertTrue(OnScreenKeyboards.LooksLikeKeyboard("osk", "화상 키보드", "OSKMainClass"), "Windows keyboard");
        AssertTrue(OnScreenKeyboards.LooksLikeKeyboard("FlowType.OSK", "FlowKey OSK", "HwndWrapper"), "FlowType OSK");
        AssertTrue(!OnScreenKeyboards.LooksLikeKeyboard("notepad", "memo", "Notepad"), "ordinary window");
    }

    internal static void SelectTargetAt_ReturnsFrontMostMatchingCandidate()
    {
        var front = Target(1, new Rectangle(0, 0, 240, 200), "front");
        var behind = Target(2, new Rectangle(10, 10, 80, 70), "behind");

        var selected = WindowPickerService.SelectTargetAt(new Point(20, 20), [front, behind]);

        AssertEqual(front, selected);
    }

    internal static void SelectTargetAt_ReturnsLargeFrontWindowBeforeSmallerCoveredWindow()
    {
        var largeFront = Target(3, new Rectangle(0, 0, 1920, 1080), "large front");
        var smallBehind = Target(4, new Rectangle(300, 240, 420, 320), "small behind");

        var selected = WindowPickerService.SelectTargetAt(new Point(360, 300), [largeFront, smallBehind]);

        AssertEqual(largeFront, selected);
    }

    internal static void SelectTargetAt_SkipsCandidatesOutsideCursorPoint()
    {
        var outside = Target(5, new Rectangle(0, 0, 100, 100), "outside");
        var inside = Target(6, new Rectangle(200, 200, 100, 100), "inside");

        var selected = WindowPickerService.SelectTargetAt(new Point(240, 240), [outside, inside]);

        AssertEqual(inside, selected);
    }

    internal static void SelectTargetAt_ReturnsNullWhenNoCandidateContainsPoint()
    {
        var selected = WindowPickerService.SelectTargetAt(
            new Point(500, 500),
            [Target(7, new Rectangle(0, 0, 100, 100), "outside")]);

        if (selected is not null)
        {
            throw new InvalidOperationException($"Expected no target, got {selected.Value.Title}.");
        }
    }

    internal static void IsIgnoredProcessName_RecognizesDimScreenOverlay()
    {
        AssertTrue(WindowPickerService.IsIgnoredProcessName("DimScreen"), "DimScreen overlay process should not be selectable");
        AssertTrue(!WindowPickerService.IsIgnoredProcessName("notepad"), "ordinary processes should remain selectable");
    }

    internal static void IsSingleColor_DetectsBlankWindowRender()
    {
        using var blank = new Bitmap(300, 200);
        using (var graphics = Graphics.FromImage(blank))
        {
            graphics.Clear(Color.Black);
        }

        AssertTrue(NativeWindowApi.IsSingleColor(blank), "an all-black PrintWindow result should fall back to screen copy");

        blank.SetPixel(1, 1, Color.White);
        AssertTrue(!NativeWindowApi.IsSingleColor(blank), "a single off-grid content pixel should keep the render");
    }

    internal static void IsCoveredBy_OnlyOverlappingWindowsAboveCount()
    {
        var target = new Rectangle(100, 100, 400, 300);

        AssertTrue(WindowPickerService.IsCoveredBy(target, [new Rectangle(450, 350, 200, 200)]), "overlapping excluded window covers the target");
        AssertTrue(!WindowPickerService.IsCoveredBy(target, [new Rectangle(600, 100, 200, 200)]), "a window beside the target does not cover it");
        AssertTrue(!WindowPickerService.IsCoveredBy(target, []), "no excluded window above means no cover");
    }

    internal static void WindowExclusions_NormalizeAndMatchExecutablePaths()
    {
        var paths = MiniCaptureSettings.NormalizeWindowCaptureExcludedExecutablePaths(
            [@"C:\\Apps\\DimScreen.exe", @"c:\\apps\\dimscreen.exe", "", "DimScreen"]);

        AssertIntEqual(1, paths.Count, "normalized exclusion count");
        AssertTrue(
            WindowPickerService.IsExcludedExecutablePath(@"C:\\Apps\\DimScreen.exe", paths.ToHashSet(StringComparer.OrdinalIgnoreCase)),
            "configured executable path should be excluded");
    }

    internal static void WindowExclusions_RetainProcessNameAndSwitchOnlyByMode()
    {
        var targets = MiniCaptureSettings.NormalizeWindowCaptureExclusionTargets(
            [
                new WindowCaptureExclusionTarget
                {
                    ExecutablePath = @"C:\ai\projects\key-demo-osk\KeyDemoOsk.exe",
                    ProcessName = "KeyDemoOsk",
                    MatchMode = WindowCaptureExclusionMatchMode.FilePath
                }
            ],
            legacyExecutablePaths: []);

        AssertIntEqual(1, targets.Count, "normalized exclusion target count");
        AssertTrue(
            string.Equals("KeyDemoOsk", targets[0].ProcessName, StringComparison.Ordinal),
            "process name should be retained beside the executable path");
        AssertTrue(
            targets[0].MatchMode == WindowCaptureExclusionMatchMode.FilePath,
            "a target with an executable path should default to file-path matching");
        AssertTrue(
            WindowPickerService.IsExcludedWindowTarget(
                @"C:\ai\projects\key-demo-osk\KeyDemoOsk.exe",
                "OtherProcess",
                targets),
            "file-path mode should use the stored executable path");
        AssertTrue(
            !WindowPickerService.IsExcludedWindowTarget(
                @"C:\other\KeyDemoOsk.exe",
                "KeyDemoOsk",
                targets),
            "file-path mode should not fall through to the stored process name");

        targets[0].MatchMode = WindowCaptureExclusionMatchMode.ProcessName;
        AssertTrue(
            WindowPickerService.IsExcludedWindowTarget(
                @"C:\other\KeyDemoOsk.exe",
                "KeyDemoOsk",
                targets),
            "process-name mode should use the retained process name after the radio-mode change");
        AssertTrue(
            string.Equals(@"C:\ai\projects\key-demo-osk\KeyDemoOsk.exe", targets[0].ExecutablePath, StringComparison.Ordinal),
            "changing match mode must retain the executable path");

        var nameOnlyTargets = MiniCaptureSettings.NormalizeWindowCaptureExclusionTargets(
            [
                new WindowCaptureExclusionTarget
                {
                    ProcessName = "PathUnavailableProcess",
                    MatchMode = WindowCaptureExclusionMatchMode.FilePath
                }
            ],
            legacyExecutablePaths: []);

        AssertIntEqual(1, nameOnlyTargets.Count, "path-unavailable exclusion target count");
        AssertTrue(
            nameOnlyTargets[0].MatchMode == WindowCaptureExclusionMatchMode.ProcessName,
            "a target without an executable path should fall back to process-name matching");
        AssertTrue(
            WindowPickerService.IsExcludedWindowTarget(
                executablePath: null,
                processName: "PathUnavailableProcess",
                nameOnlyTargets),
            "path-unavailable target should match by process name");

        var upgradedTargets = MiniCaptureSettings.NormalizeWindowCaptureExclusionTargets(
            [
                new WindowCaptureExclusionTarget
                {
                    ProcessName = "KeyDemoOsk",
                    MatchMode = WindowCaptureExclusionMatchMode.ProcessName
                },
                new WindowCaptureExclusionTarget
                {
                    ExecutablePath = @"C:\ai\projects\key-demo-osk\KeyDemoOsk.exe",
                    ProcessName = "KeyDemoOsk",
                    MatchMode = WindowCaptureExclusionMatchMode.FilePath
                }
            ],
            legacyExecutablePaths: []);

        AssertIntEqual(1, upgradedTargets.Count, "path-upgraded exclusion target count");
        AssertTrue(
            string.Equals(@"C:\ai\projects\key-demo-osk\KeyDemoOsk.exe", upgradedTargets[0].ExecutablePath, StringComparison.Ordinal),
            "a later resolved executable path should upgrade the name-only target");
        AssertTrue(
            upgradedTargets[0].MatchMode == WindowCaptureExclusionMatchMode.FilePath,
            "a later resolved executable path should restore the file-path default");
    }
}
