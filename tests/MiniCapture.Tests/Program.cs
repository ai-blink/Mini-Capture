using System.Drawing;
using System.ComponentModel;
using MiniCapture;

var tests = new (string Name, Action Run)[]
{
    ("SelectTargetAt_ReturnsFrontMostMatchingCandidate", SelectTargetAt_ReturnsFrontMostMatchingCandidate),
    ("SelectTargetAt_ReturnsLargeFrontWindowBeforeSmallerCoveredWindow", SelectTargetAt_ReturnsLargeFrontWindowBeforeSmallerCoveredWindow),
    ("SelectTargetAt_SkipsCandidatesOutsideCursorPoint", SelectTargetAt_SkipsCandidatesOutsideCursorPoint),
    ("SelectTargetAt_ReturnsNullWhenNoCandidateContainsPoint", SelectTargetAt_ReturnsNullWhenNoCandidateContainsPoint),
    ("IsIgnoredProcessName_RecognizesDimScreenOverlay", IsIgnoredProcessName_RecognizesDimScreenOverlay),
    ("IsSingleColor_DetectsBlankWindowRender", IsSingleColor_DetectsBlankWindowRender),
    ("IsCoveredBy_OnlyOverlappingWindowsAboveCount", IsCoveredBy_OnlyOverlappingWindowsAboveCount),
    ("WindowExclusions_NormalizeAndMatchExecutablePaths", WindowExclusions_NormalizeAndMatchExecutablePaths),
    ("WindowExclusions_RetainProcessNameAndSwitchOnlyByMode", WindowExclusions_RetainProcessNameAndSwitchOnlyByMode),
    ("ImageExtensions_NormalizeAndPreserveCustomRegistration", ImageExtensions_NormalizeAndPreserveCustomRegistration),
    ("OpenFileArgument_AcceptsExistingAssociatedFile", OpenFileArgument_AcceptsExistingAssociatedFile),
    ("GetImages_AllowsExternalFolderWithoutRecursiveScan", GetImages_AllowsExternalFolderWithoutRecursiveScan),
    ("GetImages_DoesNotRecursivelyScanCaptureSubfolders", GetImages_DoesNotRecursivelyScanCaptureSubfolders),
    ("BuildFolderTree_IncludesExternalPathAndChildFolders", BuildFolderTree_IncludesExternalPathAndChildFolders),
    ("BuildFolderTree_QuickAccessIsChildlessShortcutsAndSelectionOpensOnlyThePath", BuildFolderTree_QuickAccessIsChildlessShortcutsAndSelectionOpensOnlyThePath),
    ("CaptureDateIndex_ParsesCaptureTimeFromFileName", CaptureDateIndex_ParsesCaptureTimeFromFileName),
    ("CaptureDateIndex_CountsImagesPerDayAndIgnoresStrayFolders", CaptureDateIndex_CountsImagesPerDayAndIgnoresStrayFolders),
    ("CaptureDateIndex_ListsRangeNewestFirstWithWriteTimeFallback", CaptureDateIndex_ListsRangeNewestFirstWithWriteTimeFallback),
    ("CaptureDateView_ResolvesPresetRanges", CaptureDateView_ResolvesPresetRanges),
    ("CaptureDateView_BuildsDayAndHourHeadersWithCounts", CaptureDateView_BuildsDayAndHourHeadersWithCounts),
    ("CaptureSearch_MatchesNameAndTimeWordsTogether", CaptureSearch_MatchesNameAndTimeWordsTogether),
    ("CaptureSearch_FindsRecursivelyNewestFirstAndHonoursLimitsAndCancel", CaptureSearch_FindsRecursivelyNewestFirstAndHonoursLimitsAndCancel),
    ("ShapeFill_BrushUsesFillColorOrLineColorWithAlpha", ShapeFill_BrushUsesFillColorOrLineColorWithAlpha),
    ("ShapeFill_CloneKeepsFillAndStaysIndependent", ShapeFill_CloneKeepsFillAndStaysIndependent),
    ("ShapeFill_OpacityPercentRoundTripsToAlpha", ShapeFill_OpacityPercentRoundTripsToAlpha),
    ("SeedFill_StopsAtWallsAndHonoursRadiusAndConnectivity", SeedFill_StopsAtWallsAndHonoursRadiusAndConnectivity),
    ("SeedFill_ToleranceExpandAndBlendBehaveAsDocumented", SeedFill_ToleranceExpandAndBlendBehaveAsDocumented),
    ("MaskOps_DiscSegmentAndPolygonPaintExactPixels", MaskOps_DiscSegmentAndPolygonPaintExactPixels),
    ("MaskOps_MergeInvertBoundsAndFeatherBehaveAsDocumented", MaskOps_MergeInvertBoundsAndFeatherBehaveAsDocumented),
    ("MaskExport_FillTransparentAndBlendScaleByWeight", MaskExport_FillTransparentAndBlendScaleByWeight),
    ("MaskExport_CropKeepsOnlyMaskAndGray8PngRoundTrips", MaskExport_CropKeepsOnlyMaskAndGray8PngRoundTrips),
    ("FolderSelection_IgnoresCurrentExternalFolder", FolderSelection_IgnoresCurrentExternalFolder),
    ("OpenImage_UsesIncrementalUpdateForNewFileInCurrentFolder", OpenImage_UsesIncrementalUpdateForNewFileInCurrentFolder),
    ("RequiresDetailsView_ForLargeFolder", RequiresDetailsView_ForLargeFolder),
    ("SortFiles_UsesRequestedColumnAndDirection", SortFiles_UsesRequestedColumnAndDirection),
    ("CalculateCropRectangle_ClampsMarginsAndPreservesOnePixel", CalculateCropRectangle_ClampsMarginsAndPreservesOnePixel),
    ("ClampWindowBounds_PullsOffscreenViewerIntoArea", ClampWindowBounds_PullsOffscreenViewerIntoArea),
    ("MovePixelRect_KeepsSelectionInsideImage", MovePixelRect_KeepsSelectionInsideImage),
    ("CreateMosaicPatch_AveragesBlocksInsideRegionOnly", CreateMosaicPatch_AveragesBlocksInsideRegionOnly),
    ("ResizeBounds_MovesOnlyGrabbedEdgesAndKeepsMinimum", ResizeBounds_MovesOnlyGrabbedEdgesAndKeepsMinimum),
    ("ToolShortcuts_MapConventionalKeys", ToolShortcuts_MapConventionalKeys),
    ("IsClickGesture_SeparatesClickFromDrag", IsClickGesture_SeparatesClickFromDrag),
    ("HasExceededDragThreshold_IgnoresJitterAndLayoutShiftNoise", HasExceededDragThreshold_IgnoresJitterAndLayoutShiftNoise),
    ("EditHistory_UndoRedoWalksOneSnapshotPerAction", EditHistory_UndoRedoWalksOneSnapshotPerAction),
    ("EditHistory_NewActionDropsRedoAndKeepsCapacity", EditHistory_NewActionDropsRedoAndKeepsCapacity),
    ("EditableAnnotationClone_IsIndependentOfOriginal", EditableAnnotationClone_IsIndependentOfOriginal),
    ("EditableAnnotationClone_KeepsLineStyle", EditableAnnotationClone_KeepsLineStyle),
    ("LineCurveMath_ControlPointsAreEvenlySpacedWithoutOffsets", LineCurveMath_ControlPointsAreEvenlySpacedWithoutOffsets),
    ("LineCurveMath_SymmetricModeMirrorsPartnerAndConstrainsCenter", LineCurveMath_SymmetricModeMirrorsPartnerAndConstrainsCenter),
    ("LineCurveMath_ResampleKeepsShapeAndClampsCount", LineCurveMath_ResampleKeepsShapeAndClampsCount),
    ("LineCurveMath_BentSegmentIsHitNearTheCurveNotTheChord", LineCurveMath_BentSegmentIsHitNearTheCurveNotTheChord),
    ("EditableAnnotationClone_SegmentShapesAreIndependent", EditableAnnotationClone_SegmentShapesAreIndependent),
    ("LineVertex_InsertSplitsSegmentAndKeepsCountsAligned", LineVertex_InsertSplitsSegmentAndKeepsCountsAligned),
    ("LineVertex_RemoveMergesNeighborsAndRespectsMinimums", LineVertex_RemoveMergesNeighborsAndRespectsMinimums),
    ("LineShape_CloseAddsClosingSegmentOnlyForThreeOrMorePoints", LineShape_CloseAddsClosingSegmentOnlyForThreeOrMorePoints),
    ("LineCurveMath_ClosestPointProjectsOntoPolyline", LineCurveMath_ClosestPointProjectsOntoPolyline),
    ("LineConnectors_NearestSiteSnapsToSideMidpointsWithinRadius", LineConnectors_NearestSiteSnapsToSideMidpointsWithinRadius),
    ("LineConnectors_AnchorFollowsMoveAndResize", LineConnectors_AnchorFollowsMoveAndResize),
    ("LineConnectors_AnchorsStayAlignedThroughEditsAndClone", LineConnectors_AnchorsStayAlignedThroughEditsAndClone),
    ("ThemeService_ResolvesSettingToLightOrDark", ThemeService_ResolvesSettingToLightOrDark),
    ("ThemeDictionaries_DefineTheSameKeys", ThemeDictionaries_DefineTheSameKeys),
    ("ThemedWindows_ReferenceOnlyDefinedThemeKeys", ThemedWindows_ReferenceOnlyDefinedThemeKeys),
    ("BuildGaussianKernel_NormalizesAndIsSymmetric", BuildGaussianKernel_NormalizesAndIsSymmetric),
    ("ApplyGaussianBlurRegion_PreservesUniformColorAndSoftensSharpEdge", ApplyGaussianBlurRegion_PreservesUniformColorAndSoftensSharpEdge),
    ("DecodeImageFile_AllowsBackgroundDecode", DecodeImageFile_AllowsBackgroundDecode),
    ("IsGifFile_RecognizesGifExtensionOnly", IsGifFile_RecognizesGifExtensionOnly),
    ("ClipboardService_RetriesClipboardCannotOpen", ClipboardService_RetriesClipboardCannotOpen),
    ("ClipboardService_CreatesDetachedBitmap", ClipboardService_CreatesDetachedBitmap),
    ("SingleInstance_ForwardsArgumentsToPrimary", SingleInstance_ForwardsArgumentsToPrimary),
    ("ZoomCursors_BuildMagnifierCursors", ZoomCursors_BuildMagnifierCursors),
    ("ImageOverlay_PlacesRotatesAndBlendsPiece", ImageOverlay_PlacesRotatesAndBlendsPiece),
    ("RegionPanelPlacement_FixedBottomCentre", RegionPanelPlacement_FixedBottomCentre),
    ("ScrollMatch_FindsShiftAndStickyRows", ScrollMatch_FindsShiftAndStickyRows),
    ("ScrollMatch_IgnoresShadedLeftWindowFrame", ScrollMatch_IgnoresShadedLeftWindowFrame),
    ("ImageLayerOps_BuildsFlattensAndReorders", ImageLayerOps_BuildsFlattensAndReorders),
    ("BrowserDebug_ParsesProtocolMessages", BrowserDebug_ParsesProtocolMessages),
    ("BrowserDebug_CapturesFullPageThroughFakeBrowser", BrowserDebug_CapturesFullPageThroughFakeBrowser),
    ("ScrollCapture_StitchesSyntheticPageWithHeaderAndFooter", ScrollCapture_StitchesSyntheticPageWithHeaderAndFooter),
    ("ScrollCapture_RecoversFromTransientBadFrame", ScrollCapture_RecoversFromTransientBadFrame),
    ("ScrollCapture_SurvivesFramesThatCannotBeRendered", ScrollCapture_SurvivesFramesThatCannotBeRendered),
    ("ScrollCapture_IgnoresFixedSideStripWithIcons", ScrollCapture_IgnoresFixedSideStripWithIcons),
    ("ScrollCapture_SwitchesToFallbackScrollWhenFirstWayIsIgnored", ScrollCapture_SwitchesToFallbackScrollWhenFirstWayIsIgnored),
    ("HoldRepeatTiming_AcceleratesOnlyForFineSteps", HoldRepeatTiming_AcceleratesOnlyForFineSteps),
    ("RegionAdjustMath_SetAndMoveEdgesKeepOppositeEdge", RegionAdjustMath_SetAndMoveEdgesKeepOppositeEdge),
    ("RegionAdjustMath_MovesResizesAndClampsInsideBounds", RegionAdjustMath_MovesResizesAndClampsInsideBounds),
    ("SvgImageDecoder_RendersShapesAtRequestedSize", SvgImageDecoder_RendersShapesAtRequestedSize),
    ("PixelPen_StampPaletteAndShadeBehaveAsDocumented", PixelPen_StampPaletteAndShadeBehaveAsDocumented),
    ("ImageTransform_FlipMovesPixelsAndKeepsSize", ImageTransform_FlipMovesPixelsAndKeepsSize),
    ("ImageTransform_ResizeHitsExactSizeAndSharpKeepsHardEdges", ImageTransform_ResizeHitsExactSizeAndSharpKeepsHardEdges),
};

foreach (var test in tests)
{
    test.Run();
    Console.WriteLine($"PASS {test.Name}");
}

static void SelectTargetAt_ReturnsFrontMostMatchingCandidate()
{
    var front = Target(1, new Rectangle(0, 0, 240, 200), "front");
    var behind = Target(2, new Rectangle(10, 10, 80, 70), "behind");

    var selected = WindowPickerService.SelectTargetAt(new Point(20, 20), [front, behind]);

    AssertEqual(front, selected);
}

static void SelectTargetAt_ReturnsLargeFrontWindowBeforeSmallerCoveredWindow()
{
    var largeFront = Target(3, new Rectangle(0, 0, 1920, 1080), "large front");
    var smallBehind = Target(4, new Rectangle(300, 240, 420, 320), "small behind");

    var selected = WindowPickerService.SelectTargetAt(new Point(360, 300), [largeFront, smallBehind]);

    AssertEqual(largeFront, selected);
}

static void SelectTargetAt_SkipsCandidatesOutsideCursorPoint()
{
    var outside = Target(5, new Rectangle(0, 0, 100, 100), "outside");
    var inside = Target(6, new Rectangle(200, 200, 100, 100), "inside");

    var selected = WindowPickerService.SelectTargetAt(new Point(240, 240), [outside, inside]);

    AssertEqual(inside, selected);
}

static void SelectTargetAt_ReturnsNullWhenNoCandidateContainsPoint()
{
    var selected = WindowPickerService.SelectTargetAt(
        new Point(500, 500),
        [Target(7, new Rectangle(0, 0, 100, 100), "outside")]);

    if (selected is not null)
    {
        throw new InvalidOperationException($"Expected no target, got {selected.Value.Title}.");
    }
}

static void IsIgnoredProcessName_RecognizesDimScreenOverlay()
{
    AssertTrue(WindowPickerService.IsIgnoredProcessName("DimScreen"), "DimScreen overlay process should not be selectable");
    AssertTrue(!WindowPickerService.IsIgnoredProcessName("notepad"), "ordinary processes should remain selectable");
}

static void IsSingleColor_DetectsBlankWindowRender()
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

static void IsCoveredBy_OnlyOverlappingWindowsAboveCount()
{
    var target = new Rectangle(100, 100, 400, 300);

    AssertTrue(WindowPickerService.IsCoveredBy(target, [new Rectangle(450, 350, 200, 200)]), "overlapping excluded window covers the target");
    AssertTrue(!WindowPickerService.IsCoveredBy(target, [new Rectangle(600, 100, 200, 200)]), "a window beside the target does not cover it");
    AssertTrue(!WindowPickerService.IsCoveredBy(target, []), "no excluded window above means no cover");
}

static void WindowExclusions_NormalizeAndMatchExecutablePaths()
{
    var paths = MiniCaptureSettings.NormalizeWindowCaptureExcludedExecutablePaths(
        [@"C:\\Apps\\DimScreen.exe", @"c:\\apps\\dimscreen.exe", "", "DimScreen"]);

    AssertIntEqual(1, paths.Count, "normalized exclusion count");
    AssertTrue(
        WindowPickerService.IsExcludedExecutablePath(@"C:\\Apps\\DimScreen.exe", paths.ToHashSet(StringComparer.OrdinalIgnoreCase)),
        "configured executable path should be excluded");
}

static void WindowExclusions_RetainProcessNameAndSwitchOnlyByMode()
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

static void ImageExtensions_NormalizeAndPreserveCustomRegistration()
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

static void OpenFileArgument_AcceptsExistingAssociatedFile()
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

static void GetImages_AllowsExternalFolderWithoutRecursiveScan()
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

static void BuildFolderTree_IncludesExternalPathAndChildFolders()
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

static void BuildFolderTree_QuickAccessIsChildlessShortcutsAndSelectionOpensOnlyThePath()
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

static void CaptureDateIndex_ParsesCaptureTimeFromFileName()
{
    AssertTrue(CaptureDateIndex.TryParseCaptureTime("20261005_201157_432.png", out var time), "plain capture name should parse");
    AssertTrue(time == new DateTime(2026, 10, 5, 20, 11, 57, 432), $"parsed time should keep milliseconds, got {time:O}");
    AssertTrue(CaptureDateIndex.TryParseCaptureTime("20261005_201157_432_window.png", out var suffixed) && suffixed == time,
        "a suffix after the milliseconds should be ignored");
    AssertTrue(!CaptureDateIndex.TryParseCaptureTime("photo.png", out _), "a free-form name should not parse");
    AssertTrue(!CaptureDateIndex.TryParseCaptureTime("20261305_000000_000.png", out _), "an impossible month should not parse");
    AssertTrue(!CaptureDateIndex.TryParseCaptureTime(null, out _), "null should not parse");
}

static void CaptureDateIndex_CountsImagesPerDayAndIgnoresStrayFolders()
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

static void CaptureDateIndex_ListsRangeNewestFirstWithWriteTimeFallback()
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

static void CaptureDateView_ResolvesPresetRanges()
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

static void CaptureDateView_BuildsDayAndHourHeadersWithCounts()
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

static void CaptureSearch_MatchesNameAndTimeWordsTogether()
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

static void CaptureSearch_FindsRecursivelyNewestFirstAndHonoursLimitsAndCancel()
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

static void GetImages_DoesNotRecursivelyScanCaptureSubfolders()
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

static void OpenImage_UsesIncrementalUpdateForNewFileInCurrentFolder()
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

static void RequiresDetailsView_ForLargeFolder()
{
    AssertTrue(!ViewerWindow.RequiresDetailsView(ViewerWindow.MaxIconViewFiles), "icon views should remain available at the threshold");
    AssertTrue(ViewerWindow.RequiresDetailsView(ViewerWindow.MaxIconViewFiles + 1), "large folders should use the virtualized details view");
    AssertTrue(!ViewerWindow.RequiresDetailsView(1), "small folders should allow icon views");
}

static void SortFiles_UsesRequestedColumnAndDirection()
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

static void FolderSelection_IgnoresCurrentExternalFolder()
{
    const string activeFolder = @"C:\images\external";

    AssertTrue(
        ViewerWindow.IsSameFolderSelection(activeFolder, @"c:\IMAGES\EXTERNAL"),
        "selecting the active external folder should be recognized as the same navigation target");
    AssertTrue(
        !ViewerWindow.IsSameFolderSelection(activeFolder, @"C:\images\other"),
        "selecting another external folder should still navigate");
}

static void CalculateCropRectangle_ClampsMarginsAndPreservesOnePixel()
{
    var regularCrop = ViewerWindow.CalculateCropRectangle(100, 80, 10, 20, 5, 15);
    AssertIntEqual(10, regularCrop.X, "crop left");
    AssertIntEqual(5, regularCrop.Y, "crop top");
    AssertIntEqual(70, regularCrop.Width, "crop width");
    AssertIntEqual(60, regularCrop.Height, "crop height");

    var constrainedCrop = ViewerWindow.CalculateCropRectangle(10, 8, 99, 99, 99, 99);
    AssertIntEqual(9, constrainedCrop.X, "constrained crop x");
    AssertIntEqual(7, constrainedCrop.Y, "constrained crop y");
    AssertIntEqual(1, constrainedCrop.Width, "constrained crop width");
    AssertIntEqual(1, constrainedCrop.Height, "constrained crop height");
}

static void ClampWindowBounds_PullsOffscreenViewerIntoArea()
{
    var area = new System.Windows.Rect(0, 0, 2560, 1440);

    var offscreen = ViewerWindow.ClampWindowBounds(new System.Windows.Rect(-771, 966, 2279, 1031), area);
    AssertTrue(offscreen.Left == 0 && offscreen.Top == 409, $"offscreen viewer should move inside, got {offscreen}");
    AssertTrue(offscreen.Width == 2279 && offscreen.Height == 1031, $"fitting size should be preserved, got {offscreen}");

    var oversized = ViewerWindow.ClampWindowBounds(new System.Windows.Rect(100, 100, 3000, 2000), area);
    AssertTrue(oversized == area, $"oversized viewer should shrink to the area, got {oversized}");

    var inside = new System.Windows.Rect(200, 150, 1200, 800);
    AssertTrue(ViewerWindow.ClampWindowBounds(inside, area) == inside, "visible viewer bounds should stay unchanged");
}

static void MovePixelRect_KeepsSelectionInsideImage()
{
    var start = new System.Windows.Int32Rect(10, 20, 30, 40);

    var moved = ViewerWindow.MovePixelRect(start, 15, -5, 200, 100);
    AssertTrue(moved == new System.Windows.Int32Rect(25, 15, 30, 40), $"selection should move by delta, got {moved}");

    var clampedHigh = ViewerWindow.MovePixelRect(start, 500, 500, 200, 100);
    AssertTrue(clampedHigh == new System.Windows.Int32Rect(170, 60, 30, 40), $"selection should stop at right/bottom edge, got {clampedHigh}");

    var clampedLow = ViewerWindow.MovePixelRect(start, -500, -500, 200, 100);
    AssertTrue(clampedLow == new System.Windows.Int32Rect(0, 0, 30, 40), $"selection should stop at left/top edge, got {clampedLow}");
}

static void CreateMosaicPatch_AveragesBlocksInsideRegionOnly()
{
    // 6x2 이미지: 열마다 파랑 값이 0,100,200,0,100,200. 영역 (1,0,4,2)에 블록 2 → [100,200] [0,100] 두 블록.
    const int width = 6;
    const int height = 2;
    var pixels = new byte[width * height * 4];
    byte[] blues = [0, 100, 200, 0, 100, 200];
    for (var y = 0; y < height; y++)
    {
        for (var x = 0; x < width; x++)
        {
            var offset = (y * width + x) * 4;
            pixels[offset] = blues[x];
            pixels[offset + 3] = 255;
        }
    }

    var image = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, width * 4);
    var patch = ViewerWindow.CreateMosaicPatch(image, new System.Windows.Int32Rect(1, 0, 4, 2), ViewerMosaicType.Block, 2);
    AssertIntEqual(4, patch.PixelWidth, "patch width");
    AssertIntEqual(2, patch.PixelHeight, "patch height");

    var patchPixels = new byte[4 * 2 * 4];
    patch.CopyPixels(patchPixels, 4 * 4, 0);
    AssertIntEqual(150, patchPixels[0], "first block average");
    AssertIntEqual(150, patchPixels[4], "first block is uniform");
    AssertIntEqual(50, patchPixels[8], "second block average");
    AssertIntEqual(50, patchPixels[(4 + 3) * 4], "second block covers bottom row");
}

static void ResizeBounds_MovesOnlyGrabbedEdgesAndKeepsMinimum()
{
    var start = new System.Windows.Rect(100, 100, 50, 40);

    var topLeft = ViewerWindow.ResizeBounds(start, new ResizeEdges(-1, -1), new System.Windows.Vector(-10, -20), 8);
    AssertTrue(topLeft == new System.Windows.Rect(90, 80, 60, 60), $"top-left handle should grow up-left with bottom-right fixed, got {topLeft}");

    var right = ViewerWindow.ResizeBounds(start, new ResizeEdges(1, 0), new System.Windows.Vector(15, 99), 8);
    AssertTrue(right == new System.Windows.Rect(100, 100, 65, 40), $"right handle should ignore vertical drag, got {right}");

    var bottom = ViewerWindow.ResizeBounds(start, new ResizeEdges(0, 1), new System.Windows.Vector(99, -100), 8);
    AssertTrue(bottom == new System.Windows.Rect(100, 100, 50, 8), $"bottom handle should stop at minimum height, got {bottom}");

    var left = ViewerWindow.ResizeBounds(start, new ResizeEdges(-1, 0), new System.Windows.Vector(200, 0), 8);
    AssertTrue(left == new System.Windows.Rect(142, 100, 8, 40), $"left handle should not flip past the right edge, got {left}");
}

static void ToolShortcuts_MapConventionalKeys()
{
    AssertTrue(ViewerWindow.TryGetToolShortcut(System.Windows.Input.Key.V, out var select) && select == ViewerEditTool.Select, "V selects objects");
    AssertTrue(ViewerWindow.TryGetToolShortcut(System.Windows.Input.Key.B, out var mosaic) && mosaic == ViewerEditTool.Mosaic, "B is mosaic");
    AssertTrue(ViewerWindow.TryGetToolShortcut(System.Windows.Input.Key.T, out var text) && text == ViewerEditTool.Text, "T is text");
    AssertTrue(ViewerWindow.TryGetToolShortcut(System.Windows.Input.Key.L, out var line) && line == ViewerEditTool.Line, "L is polyline");
    AssertTrue(!ViewerWindow.TryGetToolShortcut(System.Windows.Input.Key.F, out _), "F stays fit-to-window");
}

static bool Near(double expected, double actual) => Math.Abs(expected - actual) < 1e-6;

static void LineCurveMath_ControlPointsAreEvenlySpacedWithoutOffsets()
{
    var a = new System.Windows.Point(0, 0);
    var b = new System.Windows.Point(40, 0);
    var five = LineSegmentShape.Create(5);
    var points = LineCurveMath.GetControlPoints(a, b, five);
    AssertIntEqual(5, points.Count, "5 control points = 2 ends + 3 interior");
    AssertTrue(Near(10, points[1].X) && Near(20, points[2].X) && Near(30, points[3].X), "interior points split the chord evenly");
    AssertTrue(LineSegmentShape.Create().IsStraight, "no offsets means a straight segment");
    AssertIntEqual(0, LineCurveMath.CenterInteriorIndex(3), "3 points: the only interior point is the center");
    AssertIntEqual(1, LineCurveMath.CenterInteriorIndex(5), "5 points: the middle interior point");
}

static void LineCurveMath_SymmetricModeMirrorsPartnerAndConstrainsCenter()
{
    var a = new System.Windows.Point(0, 0);
    var b = new System.Windows.Point(40, 0);
    var shape = LineSegmentShape.Create(5);
    shape.Mode = LineSegmentMode.Symmetric;

    // 첫 점(직선 위치 10,0)을 (14,-6)으로 끌면 짝(30,0)은 방향 성분만 뒤집힌 (-4,-6) 변위를 갖는다.
    LineCurveMath.SetInteriorPoint(a, b, shape, 0, new System.Windows.Point(14, -6));
    AssertTrue(Near(4, shape.Offsets[0].X) && Near(-6, shape.Offsets[0].Y), "dragged point keeps its own offset");
    AssertTrue(Near(-4, shape.Offsets[2].X) && Near(-6, shape.Offsets[2].Y), "partner mirrors the along-chord component only");

    // 한가운데 점은 수직으로만 움직인다.
    LineCurveMath.SetInteriorPoint(a, b, shape, 1, new System.Windows.Point(25, 9));
    AssertTrue(Near(0, shape.Offsets[1].X) && Near(9, shape.Offsets[1].Y), "center point cannot slide along the chord");

    var straight = LineSegmentShape.Create(3);
    straight.Mode = LineSegmentMode.Straight;
    LineCurveMath.SetInteriorPoint(a, b, straight, 0, new System.Windows.Point(20, 5));
    AssertTrue(straight.Offsets[0].LengthSquared < 1e-9, "straight mode ignores point moves");
}

static void LineCurveMath_ResampleKeepsShapeAndClampsCount()
{
    var shape = LineSegmentShape.Create(3);
    shape.Offsets[0] = new System.Windows.Vector(0, -8);
    LineCurveMath.Resample(shape, 5);
    AssertIntEqual(5, shape.ControlCount, "resampled to 5 points");
    AssertIntEqual(3, shape.Offsets.Count, "5 points = 3 interior offsets");
    AssertTrue(Near(-8, shape.Offsets[1].Y), "the new center keeps the old bulge");
    AssertTrue(Near(-4, shape.Offsets[0].Y) && Near(-4, shape.Offsets[2].Y), "new side points interpolate toward the fixed ends");

    LineCurveMath.Resample(shape, 99);
    AssertIntEqual(LineCurveMath.MaxControlCount, shape.ControlCount, "count is capped at 7");
    LineCurveMath.Resample(shape, 0);
    AssertIntEqual(LineCurveMath.MinControlCount, shape.ControlCount, "count is floored at 3");
}

static void LineCurveMath_BentSegmentIsHitNearTheCurveNotTheChord()
{
    var a = new System.Windows.Point(0, 0);
    var b = new System.Windows.Point(40, 0);
    var shape = LineSegmentShape.Create(3);
    shape.Offsets[0] = new System.Windows.Vector(0, -20);
    var curve = LineCurveMath.Flatten(a, b, shape);
    AssertTrue(LineCurveMath.DistanceToPolyline(new System.Windows.Point(20, -20), curve) < 1, "the bent apex lies on the curve");
    AssertTrue(LineCurveMath.DistanceToPolyline(new System.Windows.Point(20, 0), curve) > 10, "the old chord midpoint is no longer on the segment");

    shape.Mode = LineSegmentMode.Straight;
    var chord = LineCurveMath.Flatten(a, b, shape);
    AssertIntEqual(2, chord.Count, "straight mode flattens to the chord");
}

static void EditableAnnotationClone_SegmentShapesAreIndependent()
{
    var original = new ViewerWindow.EditableAnnotation { Kind = ViewerAnnotationKind.Line };
    original.PixelPoints.Add(new System.Windows.Point(0, 0));
    original.PixelPoints.Add(new System.Windows.Point(10, 0));
    original.PixelPoints.Add(new System.Windows.Point(10, 10));
    original.IsClosed = true;
    original.EnsureSegments();
    AssertIntEqual(3, original.Segments.Count, "closed triangle has 3 segments");
    original.Segments[0].Offsets[0] = new System.Windows.Vector(1, 2);

    var clone = original.Clone();
    original.Segments[0].Offsets[0] = new System.Windows.Vector(9, 9);
    original.Segments[0].Mode = LineSegmentMode.Symmetric;

    AssertTrue(Near(1, clone.Segments[0].Offsets[0].X) && clone.Segments[0].Mode == LineSegmentMode.Smooth, "clone segment shapes are not shared");
    AssertIntEqual(3, clone.Segments.Count, "clone keeps every segment");

    original.IsClosed = false;
    original.EnsureSegments();
    AssertIntEqual(2, original.Segments.Count, "opening the shape drops the closing segment");
}

static ViewerWindow.EditableAnnotation MakePolyline(bool closed, params (double X, double Y)[] points)
{
    var annotation = new ViewerWindow.EditableAnnotation { Kind = ViewerAnnotationKind.Line, IsClosed = closed };
    foreach (var (x, y) in points)
    {
        annotation.PixelPoints.Add(new System.Windows.Point(x, y));
    }

    annotation.EnsureSegments();
    return annotation;
}

static void LineVertex_InsertSplitsSegmentAndKeepsCountsAligned()
{
    var open = MakePolyline(false, (0, 0), (40, 0), (40, 40));
    open.Segments[0].ControlCount = 5;
    open.Segments[0].Mode = LineSegmentMode.Symmetric;
    open.InsertVertex(0, new System.Windows.Point(20, 0));
    AssertIntEqual(4, open.PixelPoints.Count, "one more vertex");
    AssertIntEqual(3, open.Segments.Count, "segments follow the vertex count");
    AssertTrue(open.PixelPoints[1] == new System.Windows.Point(20, 0), "new vertex sits between its neighbors");
    AssertTrue(open.Segments[0].Mode == LineSegmentMode.Symmetric && open.Segments[1].Mode == LineSegmentMode.Symmetric, "both halves inherit the mode");
    AssertIntEqual(5, open.Segments[1].Offsets.Count + 2, "both halves inherit the control count");

    var closed = MakePolyline(true, (0, 0), (40, 0), (40, 40));
    closed.InsertVertex(2, new System.Windows.Point(10, 20)); // 닫는 선분(마지막 → 시작점)
    AssertIntEqual(4, closed.PixelPoints.Count, "closing-segment insert adds a vertex");
    AssertTrue(closed.PixelPoints[3] == new System.Windows.Point(10, 20), "closing-segment insert appends at the end");
    AssertIntEqual(4, closed.Segments.Count, "closed shape: one segment per vertex");
}

static void LineShape_CloseAddsClosingSegmentOnlyForThreeOrMorePoints()
{
    var open = MakePolyline(false, (0, 0), (40, 0), (40, 40));
    open.Segments[0].Offsets[0] = new System.Windows.Vector(0, 5);
    AssertIntEqual(2, open.Segments.Count, "an open triangle has 2 segments");
    AssertTrue(open.CloseShape(), "3 points can be closed");
    AssertTrue(open.IsClosed && open.SegmentCount == 3 && open.Segments.Count == 3, "closing adds the last->first segment");
    AssertTrue(open.GetSegmentEnds(2) == (new System.Windows.Point(40, 40), new System.Windows.Point(0, 0)), "the new segment joins the last point back to the first");
    AssertTrue(Near(5, open.Segments[0].Offsets[0].Y), "existing segment shapes are kept");
    AssertTrue(!open.CloseShape(), "an already closed shape cannot be closed again");

    var twoPoints = MakePolyline(false, (0, 0), (40, 0));
    AssertTrue(!twoPoints.CloseShape() && !twoPoints.IsClosed && twoPoints.Segments.Count == 1, "2 points stay an open line");
}

static void LineVertex_RemoveMergesNeighborsAndRespectsMinimums()
{
    var open = MakePolyline(false, (0, 0), (10, 0), (20, 0), (30, 0));
    open.Segments[1].Offsets[0] = new System.Windows.Vector(0, 5);
    AssertTrue(open.RemoveVertex(1), "middle vertex can be removed");
    AssertIntEqual(3, open.PixelPoints.Count, "vertex removed");
    AssertIntEqual(2, open.Segments.Count, "two neighbors merged into one");
    AssertTrue(open.Segments[0].IsStraight, "the merged segment starts flat");
    AssertTrue(open.RemoveVertex(0) && open.PixelPoints[0] == new System.Windows.Point(20, 0), "removing an end drops that end only");
    AssertTrue(!open.RemoveVertex(0) && open.PixelPoints.Count == 2, "an open line keeps at least 2 points");

    var closed = MakePolyline(true, (0, 0), (40, 0), (40, 40), (0, 40));
    AssertTrue(closed.RemoveVertex(0), "closed shape can drop its first vertex");
    AssertIntEqual(3, closed.PixelPoints.Count, "closed shape lost a vertex");
    AssertIntEqual(3, closed.Segments.Count, "closed segments stay aligned after removing vertex 0");
    AssertTrue(!closed.RemoveVertex(0) && closed.PixelPoints.Count == 3, "a closed shape keeps at least 3 points");
}

static void LineCurveMath_ClosestPointProjectsOntoPolyline()
{
    var polyline = new[] { new System.Windows.Point(0, 0), new System.Windows.Point(10, 0), new System.Windows.Point(10, 10) };
    var (point, distance) = LineCurveMath.ClosestPointOnPolyline(new System.Windows.Point(5, 3), polyline);
    AssertTrue(Near(5, point.X) && Near(0, point.Y) && Near(3, distance), "projects straight down onto the first leg");
    var (corner, cornerDistance) = LineCurveMath.ClosestPointOnPolyline(new System.Windows.Point(14, -3), polyline);
    AssertTrue(Near(10, corner.X) && Near(0, corner.Y) && Near(5, cornerDistance), "clamps to the nearest corner");
}

static void LineConnectors_NearestSiteSnapsToSideMidpointsWithinRadius()
{
    var idA = Guid.NewGuid();
    var idB = Guid.NewGuid();
    var shapes = new[]
    {
        (idA, new System.Windows.Rect(0, 0, 100, 60)),
        (idB, new System.Windows.Rect(200, 0, 100, 60))
    };

    var right = LineConnectors.NearestSite(shapes, new System.Windows.Point(104, 28), 10);
    AssertTrue(right is { } r && r.Anchor.TargetId == idA && Near(100, r.Point.X) && Near(30, r.Point.Y), "snaps to the right-middle site of the first shape");
    var left = LineConnectors.NearestSite(shapes, new System.Windows.Point(197, 33), 10);
    AssertTrue(left is { } l && l.Anchor.TargetId == idB && Near(200, l.Point.X), "snaps to the left-middle site of the second shape");
    AssertTrue(LineConnectors.NearestSite(shapes, new System.Windows.Point(150, 30), 10) is null, "nothing within the radius means no snap");
    AssertTrue(LineConnectors.NearestSite(shapes, new System.Windows.Point(50, 30), 10) is null, "a shape's center is not a connection site");
}

static void LineConnectors_AnchorFollowsMoveAndResize()
{
    var anchor = new LineAnchor(Guid.NewGuid(), 1, 0.5); // 오른쪽 변 중앙
    var original = anchor.Resolve(new System.Windows.Rect(10, 10, 100, 60));
    AssertTrue(Near(110, original.X) && Near(40, original.Y), "anchor resolves to the right-middle of the original bounds");
    var moved = anchor.Resolve(new System.Windows.Rect(50, 70, 100, 60));
    AssertTrue(Near(150, moved.X) && Near(100, moved.Y), "anchor follows when the shape moves");
    var resized = anchor.Resolve(new System.Windows.Rect(10, 10, 200, 20));
    AssertTrue(Near(210, resized.X) && Near(20, resized.Y), "anchor scales when the shape is resized");
}

static void LineConnectors_AnchorsStayAlignedThroughEditsAndClone()
{
    var target = new ViewerWindow.EditableAnnotation { Kind = ViewerAnnotationKind.Rectangle };
    var line = MakePolyline(false, (0, 0), (40, 0), (80, 0));
    line.EnsureAnchors();
    AssertIntEqual(3, line.Anchors.Count, "one anchor slot per vertex");
    line.Anchors[0] = new LineAnchor(target.Id, 0, 0.5);
    line.Anchors[2] = new LineAnchor(target.Id, 1, 0.5);
    AssertTrue(line.HasAnchors, "anchors are reported");

    line.InsertVertex(0, new System.Windows.Point(20, 0));
    AssertIntEqual(4, line.Anchors.Count, "insert adds an empty anchor slot");
    AssertTrue(line.Anchors[0] is not null && line.Anchors[1] is null && line.Anchors[3] is not null, "inserting keeps end anchors on the ends");

    line.RemoveVertex(0);
    AssertIntEqual(3, line.Anchors.Count, "removing a vertex removes its slot");
    AssertTrue(line.Anchors[0] is null && line.Anchors[2] is not null, "removing the anchored first vertex drops that anchor only");

    var clone = line.Clone();
    AssertTrue(clone.Id == line.Id, "clone keeps the id so links survive undo");
    line.ClearAnchors();
    AssertTrue(!line.HasAnchors && clone.HasAnchors, "clearing the original leaves the clone's anchors intact");
}

static void EditableAnnotationClone_KeepsLineStyle()
{
    var original = new ViewerWindow.EditableAnnotation
    {
        Kind = ViewerAnnotationKind.Line,
        Color = System.Windows.Media.Colors.Blue,
        StrokeThickness = 4,
        IsClosed = true,
        IsFilled = true,
        IsDashed = true,
        IsRoundCap = false
    };
    original.PixelPoints.Add(new System.Windows.Point(1, 1));
    original.PixelPoints.Add(new System.Windows.Point(9, 1));
    original.PixelPoints.Add(new System.Windows.Point(5, 8));

    var clone = original.Clone();
    original.IsFilled = false;
    original.PixelPoints.Clear();

    AssertTrue(clone.Kind == ViewerAnnotationKind.Line && clone.IsClosed && clone.IsFilled && clone.IsDashed && !clone.IsRoundCap, "clone keeps polyline style flags");
    AssertIntEqual(3, clone.PixelPoints.Count, "clone keeps polyline points");
}

static void ShapeFill_BrushUsesFillColorOrLineColorWithAlpha()
{
    var line = System.Windows.Media.Color.FromRgb(10, 20, 30);
    var annotation = new ViewerWindow.EditableAnnotation { Kind = ViewerAnnotationKind.Rectangle, Color = line, IsFilled = true };

    var sameAsLine = (System.Windows.Media.SolidColorBrush)ViewerWindow.CreateFillBrush(annotation);
    AssertTrue(sameAsLine.Color == System.Windows.Media.Color.FromArgb(ViewerWindow.EditableAnnotation.DefaultFillAlpha, 10, 20, 30),
        "no fill color should follow the line color with the default alpha");

    annotation.FillColor = System.Windows.Media.Color.FromRgb(200, 100, 50);
    annotation.FillAlpha = 128;
    var custom = (System.Windows.Media.SolidColorBrush)ViewerWindow.CreateFillBrush(annotation);
    AssertTrue(custom.Color == System.Windows.Media.Color.FromArgb(128, 200, 100, 50), "a fill color and alpha override the line color");
    AssertTrue(custom.IsFrozen, "fill brushes are frozen so screen and export can share them");
}

static void ShapeFill_CloneKeepsFillAndStaysIndependent()
{
    var original = new ViewerWindow.EditableAnnotation
    {
        Kind = ViewerAnnotationKind.Ellipse,
        Color = System.Windows.Media.Colors.Red,
        IsFilled = true,
        FillColor = System.Windows.Media.Colors.Yellow,
        FillAlpha = 99
    };

    var clone = original.Clone();
    original.IsFilled = false;
    original.FillColor = null;
    original.FillAlpha = 1;

    AssertTrue(clone.IsFilled && clone.FillColor == System.Windows.Media.Colors.Yellow && clone.FillAlpha == 99,
        "an undo snapshot keeps the fill settings");
}

static void ShapeFill_OpacityPercentRoundTripsToAlpha()
{
    AssertIntEqual(28, ViewerWindow.FillAlphaToPercent(ViewerWindow.EditableAnnotation.DefaultFillAlpha), "default alpha as percent");
    AssertIntEqual(255, ViewerWindow.PercentToFillAlpha(100), "100% is fully opaque");
    AssertIntEqual(13, ViewerWindow.PercentToFillAlpha(5), "5% alpha");
    AssertIntEqual(255, ViewerWindow.PercentToFillAlpha(250), "percent above 100 is clamped");
    for (var percent = 5; percent <= 100; percent++)
    {
        AssertIntEqual(percent, ViewerWindow.FillAlphaToPercent(ViewerWindow.PercentToFillAlpha(percent)), $"{percent}% round trip");
    }
}

static byte[] MakeBgra(int width, int height, Func<int, int, byte> gray)
{
    var pixels = new byte[width * height * 4];
    for (var y = 0; y < height; y++)
    {
        for (var x = 0; x < width; x++)
        {
            var offset = (y * width + x) * 4;
            pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = gray(x, y);
            pixels[offset + 3] = 255;
        }
    }

    return pixels;
}

static void SeedFill_StopsAtWallsAndHonoursRadiusAndConnectivity()
{
    // 10x10 white with a black wall in column 5.
    var wall = MakeBgra(10, 10, (x, _) => (byte)(x == 5 ? 0 : 255));
    var (left, leftCount) = SeedFill.ComputeMask(wall, 10, 10, 2, 5, tolerance: 20, radius: 0);
    AssertIntEqual(50, leftCount, "left side of the wall");
    AssertTrue(left[5 * 10 + 4] == 1 && left[5 * 10 + 5] == 0 && left[5 * 10 + 6] == 0, "the wall and the far side stay unfilled");
    AssertIntEqual(40, SeedFill.ComputeMask(wall, 10, 10, 8, 5, 20, 0).Count, "right side of the wall (columns 6-9)");
    AssertIntEqual(10, SeedFill.ComputeMask(wall, 10, 10, 5, 5, 20, 0).Count, "seeding the wall fills only the wall column");
    AssertIntEqual(50, SeedFill.ComputeMask(wall, 10, 10, 2, 5, SeedFill.MaxTolerance, 0).Count, "even the largest tolerance keeps black and white apart");

    AssertIntEqual(13, SeedFill.ComputeMask(wall, 10, 10, 2, 5, 20, radius: 2).Count, "radius 2 covers the 13 pixels of the disc");

    // Diagonal neighbours are not connected.
    var diagonal = MakeBgra(3, 3, (x, y) => (byte)((x == 1 && y == 0) || (x == 0 && y == 1) ? 0 : 255));
    AssertIntEqual(1, SeedFill.ComputeMask(diagonal, 3, 3, 0, 0, 20, 0).Count, "a pixel walled in on both sides is not reached diagonally");

    AssertIntEqual(0, SeedFill.ComputeMask(wall, 10, 10, -1, 0, 20, 0).Count, "seed left of the image");
    AssertIntEqual(0, SeedFill.ComputeMask(wall, 10, 10, 3, 10, 20, 0).Count, "seed below the image");
    AssertIntEqual(0, SeedFill.ComputeMask(new byte[4], 10, 10, 1, 1, 20, 0).Count, "a buffer that is too small is rejected");
}

static void SeedFill_ToleranceExpandAndBlendBehaveAsDocumented()
{
    // One row: gray 0, 10, 20, 30, 40.
    var ramp = MakeBgra(5, 1, (x, _) => (byte)(x * 10));
    AssertIntEqual(1, SeedFill.ComputeMask(ramp, 5, 1, 0, 0, tolerance: 0, radius: 0).Count, "tolerance 0 matches only the seed color");
    AssertIntEqual(2, SeedFill.ComputeMask(ramp, 5, 1, 0, 0, tolerance: 10, radius: 0).Count, "tolerance 10 reaches gray 10 (|d| sum 30 <= 30)");
    AssertIntEqual(3, SeedFill.ComputeMask(ramp, 5, 1, 0, 0, tolerance: 20, radius: 0).Count, "tolerance 20 reaches gray 20");

    var wall = MakeBgra(10, 10, (x, _) => (byte)(x == 5 ? 0 : 255));
    var (mask, count) = SeedFill.ComputeMask(wall, 10, 10, 2, 5, 20, 0);
    AssertIntEqual(count, SeedFill.Expand(mask, 10, 10, 0).Count, "expanding by 0 changes nothing");
    var (grown, grownCount) = SeedFill.Expand(mask, 10, 10, 1);
    AssertIntEqual(60, grownCount, "expanding by 1 swallows the wall column");
    AssertTrue(grown[5 * 10 + 5] == 1 && grown[5 * 10 + 6] == 0, "growth stops one pixel past the region");
    AssertTrue(mask[5 * 10 + 5] == 0, "expand does not modify its input");

    // Blend: opaque, half transparent and over a transparent backdrop.
    var pixels = new byte[] { 255, 255, 255, 255, 255, 255, 255, 255, 9, 9, 9, 0 };
    var blendMask = new byte[] { 1, 1, 1 };
    var red = System.Windows.Media.Color.FromRgb(255, 0, 0);
    SeedFill.Blend(pixels, [1, 0, 0], red, 255);
    AssertTrue(pixels[0] == 0 && pixels[1] == 0 && pixels[2] == 255 && pixels[3] == 255, "alpha 255 replaces the pixel");
    SeedFill.Blend(pixels, [0, 1, 0], red, 128);
    AssertTrue(pixels[6] == 255 && Math.Abs(pixels[5] - 127) <= 1 && Math.Abs(pixels[4] - 127) <= 1 && pixels[7] == 255, "alpha 128 mixes with white");
    SeedFill.Blend(pixels, [0, 0, 1], red, 128);
    AssertTrue(pixels[10] == 255 && pixels[9] == 0 && pixels[8] == 0 && pixels[11] == 128, "over a transparent backdrop the color stays pure and alpha becomes 128");
    AssertIntEqual(3, blendMask.Length, "blend mask sanity");
}

static void MaskOps_DiscSegmentAndPolygonPaintExactPixels()
{
    // Diameter 1 sets exactly the pixel under the center; outside the buffer changes nothing.
    var one = new byte[20 * 20];
    var dirty = MaskOps.StampDisc(one, 20, 20, 7.9, 3.2, 1, MaskOps.On);
    AssertIntEqual(1, MaskOps.Count(one), "diameter 1 paints one pixel");
    AssertTrue(one[3 * 20 + 7] == MaskOps.On && dirty.Width == 1 && dirty.Height == 1, "that pixel is floor(center)");
    AssertTrue(MaskOps.StampDisc(one, 20, 20, -5, 3, 1, MaskOps.On).Width == 0, "a center outside the buffer changes nothing");
    AssertTrue(MaskOps.StampDisc(one, 20, 20, double.NaN, 3, 4, MaskOps.On).Width == 0, "a non-finite center is ignored");

    // Diameter 5 centered on a pixel corner: the 16 pixels whose centers lie within 2.5.
    var disc = new byte[20 * 20];
    MaskOps.StampDisc(disc, 20, 20, 10, 10, 5, MaskOps.On);
    AssertIntEqual(16, MaskOps.Count(disc), "diameter 5 disc pixel count");
    MaskOps.StampDisc(disc, 20, 20, 10, 10, 5, 0);
    AssertIntEqual(0, MaskOps.Count(disc), "stamping value 0 erases the same pixels");

    // A disc partly outside the buffer is clamped, and the dirty rect stays inside.
    var edge = new byte[20 * 20];
    var edgeDirty = MaskOps.StampDisc(edge, 20, 20, 0, 0, 10, MaskOps.On);
    AssertTrue(edgeDirty.X == 0 && edgeDirty.Y == 0 && edgeDirty.X + edgeDirty.Width <= 20 && edgeDirty.Y + edgeDirty.Height <= 20, "dirty rect is clamped to the buffer");

    // A dragged segment leaves no gap.
    var line = new byte[30 * 10];
    MaskOps.StampSegment(line, 30, 10, new System.Windows.Point(2.5, 5.5), new System.Windows.Point(20.5, 5.5), 1, MaskOps.On);
    for (var x = 2; x <= 20; x++)
    {
        AssertTrue(line[5 * 30 + x] == MaskOps.On, $"segment pixel x={x} is painted");
    }

    AssertIntEqual(19, MaskOps.Count(line), "a 1px horizontal segment paints exactly the pixels along it");
    var diagonal = new byte[10 * 10];
    MaskOps.StampSegment(diagonal, 10, 10, new System.Windows.Point(0.5, 0.5), new System.Windows.Point(9.5, 9.5), 1, MaskOps.On);
    for (var i = 0; i < 10; i++)
    {
        AssertTrue(diagonal[i * 10 + i] == MaskOps.On, $"diagonal pixel {i} is painted");
    }

    // Polygon: a square covers exactly the pixels whose centers are inside.
    var square = new byte[10 * 10];
    var squareDirty = MaskOps.FillPolygon(square, 10, 10,
        [new System.Windows.Point(2, 2), new System.Windows.Point(6, 2), new System.Windows.Point(6, 6), new System.Windows.Point(2, 6)], MaskOps.On);
    AssertIntEqual(16, MaskOps.Count(square), "4x4 square polygon pixel count");
    AssertTrue(squareDirty.X == 2 && squareDirty.Y == 2 && squareDirty.Width == 4 && squareDirty.Height == 4, "polygon dirty rect");
    MaskOps.FillPolygon(square, 10, 10,
        [new System.Windows.Point(3, 3), new System.Windows.Point(5, 3), new System.Windows.Point(5, 5), new System.Windows.Point(3, 5)], 0);
    AssertIntEqual(12, MaskOps.Count(square), "subtracting an inner square leaves a ring of 12");
    AssertTrue(MaskOps.FillPolygon(square, 10, 10, [new System.Windows.Point(1, 1), new System.Windows.Point(5, 5)], MaskOps.On).Width == 0, "fewer than three points paints nothing");
}

static void MaskOps_MergeInvertBoundsAndFeatherBehaveAsDocumented()
{
    var mask = new byte[10 * 10];
    var region = new byte[10 * 10];
    region[0] = region[1] = region[55] = 1;
    AssertIntEqual(3, MaskOps.Merge(mask, region, MaskOps.On), "merge reports the changed pixels");
    AssertIntEqual(0, MaskOps.Merge(mask, region, MaskOps.On), "merging again changes nothing");
    AssertIntEqual(3, MaskOps.Merge(mask, region, 0), "subtracting the region clears them");
    AssertIntEqual(0, MaskOps.Count(mask), "mask is empty again");

    AssertTrue(MaskOps.Bounds(mask, 10, 10) is null, "an empty mask has no bounds");
    mask[2 * 10 + 3] = MaskOps.On;
    mask[7 * 10 + 8] = MaskOps.On;
    var bounds = MaskOps.Bounds(mask, 10, 10)!.Value;
    AssertTrue(bounds.X == 3 && bounds.Y == 2 && bounds.Width == 6 && bounds.Height == 6, "bounds cover both pixels");

    MaskOps.Invert(mask);
    AssertIntEqual(98, MaskOps.Count(mask), "inverting 2 set pixels leaves 98");
    MaskOps.Invert(mask);
    AssertIntEqual(2, MaskOps.Count(mask), "inverting twice restores");

    // Feather: uniform areas are unchanged, a hard edge becomes a ramp, radius 0 is a copy.
    var full = Enumerable.Repeat(MaskOps.On, 6 * 6).ToArray();
    AssertTrue(MaskOps.Feather(full, 6, 6, 2).All(value => value == MaskOps.On), "a full mask stays full");
    AssertTrue(MaskOps.Feather(new byte[36], 6, 6, 2).All(value => value == 0), "an empty mask stays empty");
    var edgeRow = new byte[10];
    for (var x = 0; x < 5; x++)
    {
        edgeRow[x] = MaskOps.On;
    }

    var soft = MaskOps.Feather(edgeRow, 10, 1, 1);
    AssertTrue(soft[3] == 255 && soft[4] == 170 && soft[5] == 85 && soft[6] == 0, $"edge ramp 255,170,85,0 expected, got {soft[3]},{soft[4]},{soft[5]},{soft[6]}");
    var copy = MaskOps.Feather(edgeRow, 10, 1, 0);
    AssertTrue(copy.SequenceEqual(edgeRow) && !ReferenceEquals(copy, edgeRow), "radius 0 returns an equal copy");
}

static byte[] OpaqueGray(int pixels, byte gray)
{
    var data = new byte[pixels * 4];
    for (var i = 0; i < pixels; i++)
    {
        data[i * 4] = data[i * 4 + 1] = data[i * 4 + 2] = gray;
        data[i * 4 + 3] = 255;
    }

    return data;
}

static void MaskExport_FillTransparentAndBlendScaleByWeight()
{
    var red = System.Windows.Media.Color.FromRgb(255, 0, 0);
    var weights = new byte[] { 0, 255, 128 };

    var filled = OpaqueGray(3, 0);
    MaskExport.FillWeighted(filled, weights, red, 255);
    AssertTrue(filled[2] == 0 && filled[3] == 255, "weight 0 leaves the pixel untouched");
    AssertTrue(filled[4 + 2] == 255 && filled[4 + 3] == 255, "weight 255 at alpha 255 is solid red");
    AssertTrue(filled[8 + 2] == 128 && filled[8 + 3] == 255, $"weight 128 mixes half red over black, got R={filled[8 + 2]}");

    var half = OpaqueGray(1, 0);
    MaskExport.FillWeighted(half, [255], red, 128);
    AssertTrue(half[2] == 128 && half[3] == 255, "alpha 128 over an opaque backdrop mixes half red");

    var clear = OpaqueGray(3, 200);
    MaskExport.MakeTransparent(clear, weights);
    AssertTrue(clear[3] == 255, "weight 0 keeps alpha");
    AssertTrue(clear[4 + 3] == 0 && clear[4] == 200, "weight 255 erases alpha and keeps the color channels");
    AssertTrue(clear[8 + 3] == 127, $"weight 128 halves alpha, got {clear[8 + 3]}");

    var baseImage = OpaqueGray(3, 0);
    var patch = OpaqueGray(3, 255);
    MaskExport.BlendByMask(baseImage, patch, weights);
    AssertTrue(baseImage[0] == 0 && baseImage[4] == 255 && baseImage[8] == 128, $"patch replaces by weight, got {baseImage[0]},{baseImage[4]},{baseImage[8]}");
    AssertTrue(baseImage[3] == 255 && baseImage[7] == 255 && baseImage[11] == 255, "alpha stays opaque when both layers are opaque");
}

static void MaskExport_CropKeepsOnlyMaskAndGray8PngRoundTrips()
{
    // 4x3 image, mask covers (1,1) and (2,2) -> bounds 2x2 at (1,1).
    var image = OpaqueGray(12, 90);
    var mask = new byte[12];
    mask[1 * 4 + 1] = MaskOps.On;
    mask[2 * 4 + 2] = MaskOps.On;
    var bounds = MaskOps.Bounds(mask, 4, 3)!.Value;
    var crop = MaskExport.CropToMask(image, mask, 4, bounds);
    AssertIntEqual(2 * 2 * 4, crop.Length, "cropped buffer is bounds-sized Bgra32");
    AssertTrue(crop[3] == 255 && crop[15] == 255, "mask pixels (top-left and bottom-right) stay opaque");
    AssertTrue(crop[7] == 0 && crop[11] == 0, "pixels inside the bounds but outside the mask are transparent");
    AssertTrue(crop[0] == 90, "color channels are copied");

    var soft = new byte[] { 0, 128 };
    var softCrop = MaskExport.CropToMask(OpaqueGray(2, 40), soft, 2, new System.Windows.Int32Rect(0, 0, 2, 1));
    AssertTrue(softCrop[3] == 0 && softCrop[7] == 128, "feathered weight scales the alpha");

    var png = MaskExport.EncodeMaskGray8(mask, 4, 3);
    using var stream = new MemoryStream(png);
    var decoded = new System.Windows.Media.Imaging.PngBitmapDecoder(stream, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
    AssertTrue(decoded.Format == System.Windows.Media.PixelFormats.Gray8, $"mask PNG is Gray8, got {decoded.Format}");
    AssertTrue(decoded.PixelWidth == 4 && decoded.PixelHeight == 3, "mask PNG keeps the image size");
    var back = new byte[12];
    decoded.CopyPixels(back, 4, 0);
    AssertTrue(back.SequenceEqual(mask), "mask PNG pixels round-trip exactly");
}

static void IsClickGesture_SeparatesClickFromDrag()
{
    AssertTrue(ViewerWindow.IsClickGesture(new System.Windows.Rect(10, 10, 0, 0)), "no movement is a click");
    AssertTrue(ViewerWindow.IsClickGesture(new System.Windows.Rect(10, 10, 3, 2)), "hand jitter under 4px is a click");
    AssertTrue(!ViewerWindow.IsClickGesture(new System.Windows.Rect(10, 10, 4, 1)), "4px horizontal drag draws");
    AssertTrue(!ViewerWindow.IsClickGesture(new System.Windows.Rect(10, 10, 1, 30)), "a thin vertical drag still draws");
}

static void HasExceededDragThreshold_IgnoresJitterAndLayoutShiftNoise()
{
    // 누른 채로 손이 떨리거나 레이아웃이 바뀌어도(창 좌표상 포인터는 그대로) 객체를 끌기 시작하지 않는다.
    AssertTrue(!ViewerWindow.HasExceededDragThreshold(new System.Windows.Vector(0, 0)), "a stationary pointer is not a drag");
    AssertTrue(!ViewerWindow.HasExceededDragThreshold(new System.Windows.Vector(3, -3)), "jitter under 4px is not a drag");
    AssertTrue(ViewerWindow.HasExceededDragThreshold(new System.Windows.Vector(4, 0)), "4px horizontal movement starts a drag");
    AssertTrue(ViewerWindow.HasExceededDragThreshold(new System.Windows.Vector(-1, -9)), "a mostly vertical drag starts too");
}

static void EditHistory_UndoRedoWalksOneSnapshotPerAction()
{
    // 상태 "a"에서 동작 두 번(→"b"→"c"). 각 동작 직전 상태를 쌓는다.
    var history = new EditHistory<string>(20);
    history.Push("a");
    history.Push("b");
    var current = "c";

    AssertTrue(history.TryUndo(current, out current) && current == "b", "first undo returns the state before the last action");
    AssertTrue(history.TryUndo(current, out current) && current == "a", "second undo returns the initial state");
    AssertTrue(!history.TryUndo(current, out _), "nothing left to undo");
    AssertTrue(history.TryRedo(current, out current) && current == "b", "redo re-applies the first action");
    AssertTrue(history.TryRedo(current, out current) && current == "c", "redo re-applies the second action");
    AssertTrue(!history.CanRedo && history.UndoCount == 2, "redo moves states back to the undo side");
}

static void EditHistory_NewActionDropsRedoAndKeepsCapacity()
{
    var history = new EditHistory<int>(3);
    history.Push(1);
    history.Push(2);
    AssertTrue(history.TryUndo(3, out var current) && current == 2, "undo before a new action");
    history.Push(current);
    AssertTrue(!history.CanRedo, "a new action discards the redo branch");

    for (var i = 10; i < 20; i++)
    {
        history.Push(i);
    }

    AssertIntEqual(3, history.UndoCount, "capacity trims the oldest snapshots");
    AssertTrue(history.TryUndo(99, out var newest) && newest == 19, "the newest snapshot survives trimming");
    history.Clear();
    AssertTrue(!history.CanUndo && !history.CanRedo, "clear empties both sides");
}

static void EditableAnnotationClone_IsIndependentOfOriginal()
{
    var original = new ViewerWindow.EditableAnnotation
    {
        Kind = ViewerAnnotationKind.Pen,
        Color = System.Windows.Media.Colors.Red,
        StrokeThickness = 3,
        PixelBounds = new System.Windows.Rect(1, 2, 30, 40),
        Text = "before",
        MosaicType = ViewerMosaicType.Blur,
        MosaicBlockSize = 12
    };
    original.PixelPoints.Add(new System.Windows.Point(1, 2));
    original.PixelPoints.Add(new System.Windows.Point(31, 42));

    var clone = original.Clone();
    original.PixelBounds = new System.Windows.Rect(100, 100, 5, 5);
    original.PixelPoints[0] = new System.Windows.Point(100, 100);
    original.PixelPoints.Add(new System.Windows.Point(7, 7));
    original.Text = "after";
    original.MosaicBlockSize = 30;

    AssertTrue(clone.Kind == ViewerAnnotationKind.Pen && clone.Color == System.Windows.Media.Colors.Red && clone.StrokeThickness == 3, "clone keeps style");
    AssertTrue(clone.PixelBounds == new System.Windows.Rect(1, 2, 30, 40), "clone bounds are not shared");
    AssertIntEqual(2, clone.PixelPoints.Count, "clone point list is not shared");
    AssertTrue(clone.PixelPoints[0] == new System.Windows.Point(1, 2), "clone points keep their values");
    AssertTrue(clone.Text == "before" && clone.MosaicType == ViewerMosaicType.Blur && clone.MosaicBlockSize == 12, "clone keeps text and mosaic settings");
    AssertTrue(clone.Element is null, "clone does not carry the on-screen element");
}

static void ThemeService_ResolvesSettingToLightOrDark()
{
    AssertTrue(ThemeService.Resolve(AppTheme.Light, false) == AppTheme.Light, "explicit light ignores the system");
    AssertTrue(ThemeService.Resolve(AppTheme.Dark, true) == AppTheme.Dark, "explicit dark ignores the system");
    AssertTrue(ThemeService.Resolve(AppTheme.System, true) == AppTheme.Light, "system light mode");
    AssertTrue(ThemeService.Resolve(AppTheme.System, false) == AppTheme.Dark, "system dark mode");
    AssertTrue(ThemeService.Resolve(AppTheme.System, null) == AppTheme.Light, "unreadable system setting falls back to light");
    AssertTrue(new MiniCaptureSettings { Theme = AppTheme.Dark }.Clone().Theme == AppTheme.Dark, "settings clone keeps the theme");
}

static void ThemeDictionaries_DefineTheSameKeys()
{
    // 한 테마에만 있는 키는 그 테마에서 StaticResource 예외로 창이 뜨지 않는다.
    var themes = Path.Combine(RepoRoot(), "src", "MiniCapture", "Themes");
    HashSet<string> Keys(string file) =>
        System.Xml.Linq.XDocument.Load(Path.Combine(themes, file)).Root!.Elements()
            .Select(element => (string?)element.Attribute(System.Xml.Linq.XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")) ?? string.Empty)
            .ToHashSet();
    var light = Keys("Light.xaml");
    var dark = Keys("Dark.xaml");
    AssertTrue(light.Count > 20, $"light theme should define the palette, got {light.Count} keys");
    AssertTrue(light.SetEquals(dark), $"theme keys differ: {string.Join(", ", light.Except(dark).Concat(dark.Except(light)))}");
}

static void ThemedWindows_ReferenceOnlyDefinedThemeKeys()
{
    // 창에서 참조하는 Viewer*/Settings* 색 이름은 테마 파일이나 그 창 자체 리소스에 있어야 한다(없으면 창을 여는 순간 예외).
    var app = Path.Combine(RepoRoot(), "src", "MiniCapture");
    var themeKeys = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(app, "Themes", "Light.xaml")), "x:Key=\"(\\w+)\"")
        .Select(match => match.Groups[1].Value)
        .ToHashSet();
    foreach (var file in new[] { "ViewerWindow.xaml", "SettingsWindow.xaml", "HotkeyDetectDialog.xaml" })
    {
        var xaml = File.ReadAllText(Path.Combine(app, file));
        var localKeys = System.Text.RegularExpressions.Regex.Matches(xaml, "x:Key=\"(\\w+)\"").Select(match => match.Groups[1].Value).ToHashSet();
        var missing = System.Text.RegularExpressions.Regex.Matches(xaml, "(?:StaticResource|ResourceKey=\")\\s*((?:Viewer|Settings)\\w*Brush)")
            .Select(match => match.Groups[1].Value)
            .Where(key => !themeKeys.Contains(key) && !localKeys.Contains(key))
            .Distinct()
            .ToList();
        AssertTrue(missing.Count == 0, $"{file} references undefined theme keys: {string.Join(", ", missing)}");
    }
}

static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string testFile = "") =>
    Path.GetFullPath(Path.Combine(Path.GetDirectoryName(testFile)!, "..", ".."));

static void BuildGaussianKernel_NormalizesAndIsSymmetric()
{
    var kernel = ViewerWindow.BuildGaussianKernel(5, 2.5);
    AssertIntEqual(11, kernel.Length, "kernel length for radius 5");

    var sum = 0.0;
    foreach (var weight in kernel)
    {
        sum += weight;
    }

    AssertTrue(Math.Abs(sum - 1.0) < 0.0001, $"kernel weights should normalize to 1.0, got {sum}");

    for (var i = 0; i < kernel.Length / 2; i++)
    {
        AssertTrue(
            Math.Abs(kernel[i] - kernel[kernel.Length - 1 - i]) < 0.0000001,
            "kernel should be symmetric around its center");
    }
}

static void ApplyGaussianBlurRegion_PreservesUniformColorAndSoftensSharpEdge()
{
    const int width = 20;
    const int height = 20;
    const int stride = width * 4;

    var uniformPixels = new byte[stride * height];
    for (var i = 0; i < uniformPixels.Length; i += 4)
    {
        uniformPixels[i] = 100;
        uniformPixels[i + 1] = 150;
        uniformPixels[i + 2] = 200;
        uniformPixels[i + 3] = 255;
    }

    ViewerWindow.ApplyGaussianBlurRegion(uniformPixels, stride, 2, 2, 18, 18, 4.0);

    var centerOffset = (10 * stride) + (10 * 4);
    AssertIntEqual(100, uniformPixels[centerOffset], "uniform region blue after blur");
    AssertIntEqual(150, uniformPixels[centerOffset + 1], "uniform region green after blur");
    AssertIntEqual(200, uniformPixels[centerOffset + 2], "uniform region red after blur");
    AssertIntEqual(255, uniformPixels[centerOffset + 3], "uniform region alpha after blur");

    var splitPixels = new byte[stride * height];
    for (var y = 0; y < height; y++)
    {
        for (var x = 0; x < width; x++)
        {
            var offset = (y * stride) + (x * 4);
            var value = (byte)(x < width / 2 ? 0 : 255);
            splitPixels[offset] = value;
            splitPixels[offset + 1] = value;
            splitPixels[offset + 2] = value;
            splitPixels[offset + 3] = 255;
        }
    }

    ViewerWindow.ApplyGaussianBlurRegion(splitPixels, stride, 0, 0, width, height, 4.0);

    var edgeOffset = (10 * stride) + ((width / 2) * 4);
    AssertTrue(
        splitPixels[edgeOffset] > 0 && splitPixels[edgeOffset] < 255,
        $"blurred edge pixel should sit strictly between 0 and 255, got {splitPixels[edgeOffset]}");
}

static void DecodeImageFile_AllowsBackgroundDecode()
{
    var folder = CreateTemporaryFolder();
    try
    {
        var path = Path.Combine(folder, "image.png");
        using (var bitmap = new System.Drawing.Bitmap(7, 5))
        {
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }

        var image = Task.Run(() => ViewerWindow.DecodeImageFile(path)).GetAwaiter().GetResult();

        AssertIntEqual(7, image.PixelWidth, "decoded image width");
        AssertIntEqual(5, image.PixelHeight, "decoded image height");
        AssertTrue(image.IsFrozen, "background-decoded image should be frozen before UI use");
    }
    finally
    {
        Directory.Delete(folder, recursive: true);
    }
}

static void IsGifFile_RecognizesGifExtensionOnly()
{
    AssertTrue(ViewerWindow.IsGifFile(@"C:\captures\animation.GIF"), "GIF extension should enable animated preview");
    AssertTrue(!ViewerWindow.IsGifFile(@"C:\captures\still.png"), "non-GIF extension should keep the standard preview");
}

static void ClipboardService_RetriesClipboardCannotOpen()
{
    const string expectedText = @"C:\captures\sample.png";
    var attempts = 0;
    var delays = new List<TimeSpan>();
    string? copiedText = null;

    ClipboardService.SetTextAsync(
        expectedText,
        text =>
        {
            attempts++;
            if (attempts < 3)
            {
                throw new System.Runtime.InteropServices.COMException(
                    "The clipboard is temporarily unavailable.",
                    unchecked((int)0x800401D0));
            }

            copiedText = text;
        },
        delay =>
        {
            delays.Add(delay);
            return Task.CompletedTask;
        },
        maxAttempts: 5).GetAwaiter().GetResult();

    AssertIntEqual(3, attempts, "clipboard write attempts");
    AssertIntEqual(2, delays.Count, "clipboard retry delays");
    AssertTrue(copiedText == expectedText, "clipboard retry should eventually copy the requested path");
}

static void ClipboardService_CreatesDetachedBitmap()
{
    var pixels = new byte[]
    {
        0x10, 0x20, 0x30, 0xFF,
        0x40, 0x50, 0x60, 0xFF
    };
    var source = System.Windows.Media.Imaging.BitmapSource.Create(
        2,
        1,
        96,
        96,
        System.Windows.Media.PixelFormats.Bgra32,
        palette: null,
        pixels,
        stride: 8);

    using var bitmap = ClipboardService.CreateClipboardBitmap(source);

    AssertIntEqual(2, bitmap.Width, "clipboard bitmap width");
    AssertIntEqual(1, bitmap.Height, "clipboard bitmap height");
    var firstPixel = bitmap.GetPixel(0, 0);
    AssertIntEqual(0x30, firstPixel.R, "clipboard bitmap red channel");
    AssertIntEqual(0x20, firstPixel.G, "clipboard bitmap green channel");
    AssertIntEqual(0x10, firstPixel.B, "clipboard bitmap blue channel");
}

static void SingleInstance_ForwardsArgumentsToPrimary()
{
    var id = Guid.NewGuid().ToString("N");
    var mutexName = $"Local\\MiniCapture.Tests.{id}";
    var pipeName = $"MiniCapture.Tests.{id}";
    using var primary = CreatePrimary(mutexName, pipeName);
    using var received = new ManualResetEventSlim();
    string[]? deliveredArguments = null;
    primary.StartListening(arguments =>
    {
        deliveredArguments = arguments;
        received.Set();
    });

    var expectedArguments = new[] { @"C:\\images\\sample.png" };
    AssertTrue(SingleInstanceCoordinator.NotifyPrimary(pipeName, expectedArguments), "secondary instance should reach the primary");
    AssertTrue(received.Wait(TimeSpan.FromSeconds(2)), "primary should receive forwarded arguments");
    AssertTrue(deliveredArguments is not null && deliveredArguments.SequenceEqual(expectedArguments), "forwarded arguments should be unchanged");
}

static SingleInstanceCoordinator CreatePrimary(string mutexName, string pipeName)
{
    if (!SingleInstanceCoordinator.TryCreate(mutexName, pipeName, out var primary) || primary is null)
    {
        throw new InvalidOperationException("Expected the isolated test instance to acquire its mutex.");
    }

    return primary;
}

static WindowCaptureTarget Target(int hwnd, Rectangle bounds, string title)
{
    return new WindowCaptureTarget(new IntPtr(hwnd), bounds, title);
}

static string CreateTemporaryFolder()
{
    var folder = Path.Combine(Path.GetTempPath(), $"MiniCapture.Tests.{Guid.NewGuid():N}");
    Directory.CreateDirectory(folder);
    return folder;
}

static IEnumerable<FolderTreeNode> Flatten(IEnumerable<FolderTreeNode> nodes)
{
    foreach (var node in nodes)
    {
        yield return node;
        foreach (var child in Flatten(node.Children))
        {
            yield return child;
        }
    }
}

static bool PathsEqual(string? left, string? right)
{
    return !string.IsNullOrWhiteSpace(left) &&
        !string.IsNullOrWhiteSpace(right) &&
        string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
}

static System.Windows.Media.Imaging.BitmapSource MakeFlipSource(int width, int height, Func<int, int, uint> pixel)
{
    var pixels = new byte[width * height * 4];
    for (var y = 0; y < height; y++)
    {
        for (var x = 0; x < width; x++)
        {
            BitConverter.GetBytes(pixel(x, y)).CopyTo(pixels, ((y * width) + x) * 4);
        }
    }

    return System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, width * 4);
}

static uint ReadFlipPixel(System.Windows.Media.Imaging.BitmapSource image, int x, int y)
{
    var converted = new System.Windows.Media.Imaging.FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0);
    var pixel = new byte[4];
    converted.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), pixel, 4, 0);
    return BitConverter.ToUInt32(pixel, 0);
}

static void ImageTransform_FlipMovesPixelsAndKeepsSize()
{
    // 3x2 image: left column red, right column blue; top row opaque, bottom row opaque.
    const uint red = 0xFFFF0000, blue = 0xFF0000FF, green = 0xFF00FF00;
    var source = MakeFlipSource(3, 2, (x, y) => y == 1 ? green : x == 0 ? red : blue);
    var horizontal = ImageTransformService.Flip(source, horizontal: true);
    AssertIntEqual(3, horizontal.PixelWidth, "flipH width");
    AssertIntEqual(2, horizontal.PixelHeight, "flipH height");
    AssertTrue(ReadFlipPixel(horizontal, 2, 0) == red && ReadFlipPixel(horizontal, 0, 0) == blue, "horizontal flip should swap columns");
    var vertical = ImageTransformService.Flip(source, horizontal: false);
    AssertTrue(ReadFlipPixel(vertical, 0, 0) == green && ReadFlipPixel(vertical, 0, 1) == red, "vertical flip should swap rows");
}

static void ImageTransform_ResizeHitsExactSizeAndSharpKeepsHardEdges()
{
    const uint black = 0xFF000000, white = 0xFFFFFFFF;
    var source = MakeFlipSource(2, 2, (x, y) => (x + y) % 2 == 0 ? black : white);
    var sharp = ImageTransformService.Resize(source, 8, 6, sharp: true);
    AssertIntEqual(8, sharp.PixelWidth, "resize width");
    AssertIntEqual(6, sharp.PixelHeight, "resize height");
    for (var y = 0; y < 6; y++)
    {
        for (var x = 0; x < 8; x++)
        {
            var value = ReadFlipPixel(sharp, x, y);
            AssertTrue(value == black || value == white, $"sharp resize must not blend colours (pixel {x},{y} = {value:X8})");
        }
    }

    var smooth = ImageTransformService.Resize(source, 5, 7, sharp: false);
    AssertTrue(smooth.PixelWidth == 5 && smooth.PixelHeight == 7, "smooth resize size");
    var threw = false;
    try { ImageTransformService.Resize(source, 0, 5, sharp: false); } catch (ArgumentOutOfRangeException) { threw = true; }
    AssertTrue(threw, "zero size must be rejected");
}

static void ZoomCursors_BuildMagnifierCursors()
{
    AssertTrue(ZoomCursors.ZoomIn is not null, "zoom-in cursor should build");
    AssertTrue(ZoomCursors.ZoomOut is not null, "zoom-out cursor should build");
    AssertTrue(!ReferenceEquals(ZoomCursors.ZoomIn, ZoomCursors.ZoomOut), "in/out cursors differ");
}

static void ImageOverlay_PlacesRotatesAndBlendsPiece()
{
    const uint white = 0xFFFFFFFF, red = 0xFFFF0000, black = 0xFF000000;
    var baseImage = MakeFlipSource(6, 6, (_, _) => white);
    var redPiece = MakeFlipSource(2, 2, (_, _) => red);
    var placed = ImageTransformService.Overlay(baseImage, redPiece, 3, 3, 1, 0, 1, sharp: true);
    AssertIntEqual(6, placed.PixelWidth, "overlay width");
    AssertTrue(ReadFlipPixel(placed, 3, 3) == red && ReadFlipPixel(placed, 2, 2) == red, "piece should cover its centre pixels");
    AssertTrue(ReadFlipPixel(placed, 0, 0) == white && ReadFlipPixel(placed, 5, 5) == white, "pixels outside the piece stay untouched");

    var scaled = ImageTransformService.Overlay(baseImage, redPiece, 3, 3, 2, 0, 1, sharp: true);
    AssertTrue(ReadFlipPixel(scaled, 1, 1) == red && ReadFlipPixel(scaled, 4, 4) == red && ReadFlipPixel(scaled, 0, 0) == white, "scale 2 should cover a 4x4 area");

    // 4x2 piece rotated 90 degrees about (5,5) on a 10x10 image covers x 4..5, y 3..6 instead of x 3..6, y 4..5.
    var wide = MakeFlipSource(4, 2, (_, _) => red);
    var big = MakeFlipSource(10, 10, (_, _) => white);
    var rotated = ImageTransformService.Overlay(big, wide, 5, 5, 1, 90, 1, sharp: true);
    AssertTrue(ReadFlipPixel(rotated, 4, 3) == red && ReadFlipPixel(rotated, 5, 6) == red, "rotated piece should be tall");
    AssertTrue(ReadFlipPixel(rotated, 3, 4) == white && ReadFlipPixel(rotated, 6, 5) == white, "rotated piece should no longer reach the old sides");

    var half = ImageTransformService.Overlay(baseImage, MakeFlipSource(2, 2, (_, _) => black), 3, 3, 1, 0, 0.5, sharp: true);
    var blended = ReadFlipPixel(half, 3, 3);
    var channel = (int)(blended & 0xFF);
    AssertTrue(channel is > 110 and < 145, $"50% black over white should be mid grey, got {blended:X8}");
}

static void RegionPanelPlacement_FixedBottomCentre()
{
    var canvas = new System.Windows.Size(1000, 600);
    var panel = new System.Windows.Size(330, 300);
    var at = RegionPanelPlacement.Choose(panel, canvas);
    AssertTrue(Math.Abs(at.X - 335) < 1, $"panel is horizontally centred, got {at}");
    AssertTrue(at.Y + panel.Height < canvas.Height && at.Y + panel.Height > canvas.Height - 100, $"panel hugs the bottom edge, got {at}");
    var tiny = RegionPanelPlacement.Choose(panel, new System.Windows.Size(200, 200));
    AssertTrue(tiny.X == 0 && tiny.Y == 0, $"a panel larger than the canvas stays at the origin, got {tiny}");
}

static void HoldRepeatTiming_AcceleratesOnlyForFineSteps()
{
    AssertTrue(HoldRepeatTiming.NextIntervalMs(0, accelerate: true) == HoldRepeatTiming.RepeatMs, "starts at the normal repeat");
    AssertTrue(HoldRepeatTiming.NextIntervalMs(1500, accelerate: true) == HoldRepeatTiming.FastRepeatMs, "speeds up after a second");
    AssertTrue(HoldRepeatTiming.NextIntervalMs(1500, accelerate: false) == HoldRepeatTiming.RepeatMs, "coarse steps never accelerate");
}

static int[] ScrollTestRows(int count, int seed)
{
    var rng = new Random(seed);
    return Enumerable.Range(0, count).Select(_ => rng.Next()).ToArray();
}

static void ScrollMatch_FindsShiftAndStickyRows()
{
    var page = ScrollTestRows(400, 1);
    // Frame = 10 fixed header rows + 80 page rows + 5 fixed footer rows.
    var header = ScrollTestRows(10, 2);
    var footer = ScrollTestRows(5, 3);
    int[] Frame(int offset) => header.Concat(page.Skip(offset).Take(80)).Concat(footer).ToArray();
    var first = Frame(0);
    var second = Frame(30);
    var (top, bottom) = ScrollMatch.StickyRows(first, second, first.Length / 3);
    AssertTrue(top == 10 && bottom == 5, $"sticky rows should be 10/5, got {top}/{bottom}");
    AssertTrue(ScrollMatch.FindShift(first, second, top, bottom, 0) == 30, "shift of 30 rows is found");
    AssertTrue(ScrollMatch.FindShift(second, second, top, bottom, 0) == 0, "identical frames mean the end");
    var unrelated = ScrollTestRows(95, 99);
    AssertTrue(ScrollMatch.FindShift(first, unrelated, top, bottom, 0) == -1, "unrelated frames give no match");
}

static void ScrollMatch_IgnoresShadedLeftWindowFrame()
{
    // A dark window frame whose shade changes by one level per row (seen in Chrome) must not break row matching.
    using var a = ScrollTestBitmap(60, 40, 5);
    using var b = new System.Drawing.Bitmap(a);
    for (var y = 0; y < b.Height; y++)
    {
        for (var x = 0; x < 3; x++)
        {
            b.SetPixel(x, y, System.Drawing.Color.FromArgb(255, 26, 34 + (y % 2), 39));
        }
    }

    AssertTrue(!ScrollMatch.SameRows(ScrollMatch.HashRows(a, 4), ScrollMatch.HashRows(b, 4), 0, 40), "edge noise changes the hashes when the left edge is compared");
    AssertTrue(ScrollMatch.SameRows(ScrollMatch.HashRows(a, 4, 8), ScrollMatch.HashRows(b, 4, 8), 0, 40), "ignoring the left edge makes the rows equal again");
}

static System.Drawing.Bitmap ScrollTestBitmap(int width, int height, int seed)
{
    var rng = new Random(seed);
    var bitmap = new System.Drawing.Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    for (var y = 0; y < height; y++)
    {
        for (var x = 0; x < width; x++)
        {
            bitmap.SetPixel(x, y, System.Drawing.Color.FromArgb(255, rng.Next(256), rng.Next(256), rng.Next(256)));
        }
    }

    return bitmap;
}

static void ScrollCapture_StitchesSyntheticPageWithHeaderAndFooter()
{
    const int width = 60;
    using var page = ScrollTestBitmap(width, 1500, 11);
    using var header = ScrollTestBitmap(width, 20, 12);
    using var footer = ScrollTestBitmap(width, 12, 13);
    var source = new FakeScrollSource(page, header, footer, viewRows: 200, pixelsPerNotch: 40);
    var result = MiniCapture.ScrollCaptureRunner.RunAsync(source, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
    using var image = result.Image;
    AssertTrue(image is not null && result.End == MiniCapture.ScrollEnd.ReachedEnd, $"should reach the end, got {result.End}");
    AssertTrue(image!.Height == 20 + 1500 + 12, $"stitched height should be 1532, got {image.Height}");

    bool SameRow(System.Drawing.Bitmap a, int ay, System.Drawing.Bitmap b, int by)
    {
        for (var x = 0; x < width; x += 7)
        {
            if (a.GetPixel(x, ay) != b.GetPixel(x, by))
            {
                return false;
            }
        }

        return true;
    }

    var wrong = 0;
    for (var y = 0; y < image.Height; y++)
    {
        var ok = y < 20 ? SameRow(image, y, header, y) : y < 20 + 1500 ? SameRow(image, y, page, y - 20) : SameRow(image, y, footer, y - 1520);
        wrong += ok ? 0 : 1;
    }

    AssertTrue(wrong == 0, $"{wrong} stitched rows differ from the original page");

    var aborted = MiniCapture.ScrollCaptureRunner.RunAsync(
        new FakeScrollSource(page, header, footer, 200, 40), 30000, new MiniCapture.ScrollCaptureControl { Abort = true }, null).GetAwaiter().GetResult();
    AssertTrue(aborted.Image is null && aborted.End == MiniCapture.ScrollEnd.Aborted, "abort returns no image");

    var capped = MiniCapture.ScrollCaptureRunner.RunAsync(
        new FakeScrollSource(page, header, footer, 200, 40), 600, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
    using var cappedImage = capped.Image;
    AssertTrue(capped.End == MiniCapture.ScrollEnd.HitMaxHeight && cappedImage is not null && cappedImage.Height < 1000, $"max height stops early, got {capped.End}/{cappedImage?.Height}");
}

static void ScrollCapture_SwitchesToFallbackScrollWhenFirstWayIsIgnored()
{
    const int width = 60;
    using var page = ScrollTestBitmap(width, 1500, 11);
    using var header = ScrollTestBitmap(width, 20, 12);
    using var footer = ScrollTestBitmap(width, 12, 13);

    // The target ignores the first way of scrolling (e.g. posted wheel messages): the runner must switch once and then finish.
    var stubborn = new FakeScrollSource(page, header, footer, 200, 40, messageScrollWorks: false);
    var result = MiniCapture.ScrollCaptureRunner.RunAsync(stubborn, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
    using var image = result.Image;
    AssertTrue(stubborn.FallbackSwitches == 1, $"should switch scroll way exactly once, got {stubborn.FallbackSwitches}");
    AssertTrue(result.End == MiniCapture.ScrollEnd.ReachedEnd && image is not null && image.Height == 20 + 1500 + 12, $"fallback should still stitch the whole page, got {result.End}/{image?.Height}");

    // A source whose first way works never switches.
    var fine = new FakeScrollSource(page, header, footer, 200, 40);
    using var fineResult = MiniCapture.ScrollCaptureRunner.RunAsync(fine, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult().Image;
    AssertTrue(fine.FallbackSwitches == 0, "no switch when the first way works");

    // Nothing scrolls at all: after the one switch the page is reported as not scrollable.
    var dead = new FakeScrollSource(page, header, footer, 200, 0);
    var deadResult = MiniCapture.ScrollCaptureRunner.RunAsync(dead, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
    deadResult.Image?.Dispose();
    AssertTrue(deadResult.End == MiniCapture.ScrollEnd.NotScrollable && dead.FallbackSwitches == 1, $"unscrollable page ends NotScrollable after one switch, got {deadResult.End}/{dead.FallbackSwitches}");
}

static void ScrollCapture_IgnoresFixedSideStripWithIcons()
{
    const int width = 60;
    const int strip = 12;
    using var page = ScrollTestBitmap(width, 1500, 11);
    using var header = ScrollTestBitmap(width, 20, 12);
    using var footer = ScrollTestBitmap(width, 12, 13);

    // Two icons on a strip that never scrolls differ from row to row: ~45 of ~230 rows, far above the 3% mismatch tolerance.
    // Without leaving the strip out of the hashes the first step cannot be matched and the capture stops after one frame.
    var source = new FakeScrollSource(page, header, footer, 200, 40) { SidebarColumns = strip };
    var result = MiniCapture.ScrollCaptureRunner.RunAsync(source, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
    using var image = result.Image;
    AssertTrue(result.End == MiniCapture.ScrollEnd.ReachedEnd && image is not null, $"a fixed side strip must not stop the capture, got {result.End}");
    AssertTrue(image!.Height == 20 + 1500 + 12, $"stitched height should be 1532, got {image.Height}");

    // Outside the strip the stitched rows are exactly the page.
    var wrong = 0;
    for (var y = 0; y < image.Height; y++)
    {
        for (var x = strip + 2; x < width; x += 5)
        {
            var expected = y < 20 ? header.GetPixel(x, y) : y < 20 + 1500 ? page.GetPixel(x, y - 20) : footer.GetPixel(x, y - 1520);
            wrong += image.GetPixel(x, y) == expected ? 0 : 1;
        }
    }

    AssertTrue(wrong == 0, $"{wrong} sampled pixels outside the strip differ from the page");

    // Pure helper: a flat strip is left alone, icon rows make it a skipped column, a normally scrolling pair yields nothing.
    using var a = new System.Drawing.Bitmap(80, 200, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    using var b = new System.Drawing.Bitmap(80, 200, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
    using (var ga = System.Drawing.Graphics.FromImage(a))
    using (var gb = System.Drawing.Graphics.FromImage(b))
    {
        ga.Clear(System.Drawing.Color.White);
        gb.Clear(System.Drawing.Color.White);
        for (var y = 0; y < 200; y += 3)
        {
            // page content (columns 20..79) moves between the frames; columns 0..9 hold the same icon in both
            ga.FillRectangle(System.Drawing.Brushes.Black, 20, y, 40, 1);
            gb.FillRectangle(System.Drawing.Brushes.Black, 20, y + 1, 40, 1);
        }

        ga.FillRectangle(System.Drawing.Brushes.Blue, 0, 30, 10, 10);
        gb.FillRectangle(System.Drawing.Brushes.Blue, 0, 30, 10, 10);
    }

    var skip = MiniCapture.ScrollMatch.StaticColumns(a, b, 0, 0);
    AssertTrue(skip is not null && skip[3] && !skip[30] && !skip[15], "icon strip columns are skipped, moving and flat columns are not");
}

static void ScrollCapture_SurvivesFramesThatCannotBeRendered()
{
    const int width = 60;
    using var page = ScrollTestBitmap(width, 1500, 11);
    using var header = ScrollTestBitmap(width, 20, 12);
    using var footer = ScrollTestBitmap(width, 12, 13);

    // One whole look (3 tries) at step 3 delivers nothing: the runner looks again in place and the page still stitches completely.
    var busy = new FakeScrollSource(page, header, footer, 200, 40) { NoFrameOnScroll = 3, NoFrameCount = 3 };
    var recovered = MiniCapture.ScrollCaptureRunner.RunAsync(busy, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
    using var recoveredImage = recovered.Image;
    AssertTrue(recovered.End == MiniCapture.ScrollEnd.ReachedEnd && recoveredImage is not null && recoveredImage.Height == 20 + 1500 + 12, $"a busy target should not end the capture, got {recovered.End}/{recoveredImage?.Height}");

    // The target stops delivering frames for good: the capture ends with what it has (MatchLost) instead of hanging or mixing sources.
    var dead = new FakeScrollSource(page, header, footer, 200, 40) { NoFrameOnScroll = 3, NoFrameCount = int.MaxValue };
    var partial = MiniCapture.ScrollCaptureRunner.RunAsync(dead, 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
    using var partialImage = partial.Image;
    AssertTrue(partial.End == MiniCapture.ScrollEnd.MatchLost && partialImage is not null && partialImage.Height > 200 && partialImage.Height < 1532, $"a dead target ends with a partial result, got {partial.End}/{partialImage?.Height}");
}

static void ScrollCapture_RecoversFromTransientBadFrame()
{
    const int width = 60;
    using var page = ScrollTestBitmap(width, 1500, 11);
    using var header = ScrollTestBitmap(width, 20, 12);
    using var footer = ScrollTestBitmap(width, 12, 13);

    // The 3rd step shows only noise while settling (a repaint in progress); the next look at the same position is clean.
    var flaky = MiniCapture.ScrollCaptureRunner.RunAsync(
        new FakeScrollSource(page, header, footer, 200, 40, glitchOnScroll: 3), 30000, new MiniCapture.ScrollCaptureControl(), null).GetAwaiter().GetResult();
    using var flakyImage = flaky.Image;
    AssertTrue(flaky.End == MiniCapture.ScrollEnd.ReachedEnd, $"a transient bad frame should not end the capture, got {flaky.End}");
    AssertTrue(flakyImage is not null && flakyImage.Height == 20 + 1500 + 12, $"stitched height should be 1532, got {flakyImage?.Height}");
}

static void BrowserDebug_ParsesProtocolMessages()
{
    const string list = "[{\"type\":\"page\",\"title\":\"Docs\",\"url\":\"https://example.com/\",\"webSocketDebuggerUrl\":\"ws://127.0.0.1:9222/devtools/page/A\"},"
        + "{\"type\":\"service_worker\",\"title\":\"sw\",\"url\":\"https://example.com/sw.js\",\"webSocketDebuggerUrl\":\"ws://x\"},"
        + "{\"type\":\"page\",\"title\":\"\",\"url\":\"https://b.example/\",\"webSocketDebuggerUrl\":\"ws://127.0.0.1:9222/devtools/page/B\"},"
        + "{\"type\":\"page\",\"title\":\"tools\",\"url\":\"devtools://devtools/x\",\"webSocketDebuggerUrl\":\"ws://y\"}]";
    var tabs = MiniCapture.BrowserDebugProtocol.ParseTabs(list, "Chrome");
    AssertTrue(tabs.Count == 2, $"only real pages are listed, got {tabs.Count}");
    AssertTrue(tabs[0].Title == "Docs" && tabs[1].Title == "https://b.example/", "an empty title falls back to the url");
    AssertTrue(MiniCapture.BrowserDebugProtocol.ParseBrowserName("{\"Browser\":\"Edg/118.0\"}") == "Edge", "Edg/ is Edge");
    AssertTrue(MiniCapture.BrowserDebugProtocol.ParseBrowserName("{\"Browser\":\"Chrome/118.0\"}") == "Chrome", "Chrome/ is Chrome");

    using var reply = System.Text.Json.JsonDocument.Parse("{\"id\":1,\"result\":{\"cssContentSize\":{\"x\":0,\"y\":0,\"width\":1200.5,\"height\":8000}}}");
    var result = MiniCapture.BrowserDebugProtocol.ReplyFor(reply, 1);
    AssertTrue(result is not null && MiniCapture.BrowserDebugProtocol.ParseContentSize(result.Value) == (1200.5, 8000), "content size is read");
    AssertTrue(MiniCapture.BrowserDebugProtocol.ReplyFor(reply, 2) is null, "another id is ignored");
    using var eventMessage = System.Text.Json.JsonDocument.Parse("{\"method\":\"Page.frameNavigated\"}");
    AssertTrue(MiniCapture.BrowserDebugProtocol.ReplyFor(eventMessage, 1) is null, "events are ignored");
    using var error = System.Text.Json.JsonDocument.Parse("{\"id\":3,\"error\":{\"code\":-32000,\"message\":\"Cannot take screenshot\"}}");
    var failed = false;
    try
    {
        MiniCapture.BrowserDebugProtocol.ReplyFor(error, 3);
    }
    catch (InvalidOperationException ex)
    {
        failed = ex.Message.Contains("Cannot take screenshot");
    }

    AssertTrue(failed, "a protocol error is raised with its message");
    var command = MiniCapture.BrowserDebugProtocol.ScreenshotCommand(2, 1201, 8000);
    AssertTrue(command.Contains("\"captureBeyondViewport\":true") && command.Contains("\"height\":8000"), "screenshot command asks for the whole page");
}

static void BrowserDebug_CapturesFullPageThroughFakeBrowser()
{
    var port = 0;
    using (var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0))
    {
        probe.Start();
        port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
    }

    using var listener = new System.Net.HttpListener();
    listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    try
    {
        listener.Start();
    }
    catch (System.Net.HttpListenerException)
    {
        Console.WriteLine("SKIP fake-browser e2e: local HTTP listener not allowed");
        return; // the parsing test above still covers the protocol
    }

    byte[] png;
    using (var bitmap = new System.Drawing.Bitmap(40, 25))
    using (var memory = new MemoryStream())
    {
        bitmap.Save(memory, System.Drawing.Imaging.ImageFormat.Png);
        png = memory.ToArray();
    }

    string? screenshotCommand = null;
    var server = Task.Run(async () =>
    {
        while (listener.IsListening)
        {
            System.Net.HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception)
            {
                return;
            }

            var path = context.Request.Url!.AbsolutePath;
            if (context.Request.IsWebSocketRequest)
            {
                var socketContext = await context.AcceptWebSocketAsync(null);
                var socket = socketContext.WebSocket;
                var buffer = new byte[16384];
                for (var i = 0; i < 3; i++)
                {
                    var received = await socket.ReceiveAsync(buffer, CancellationToken.None);
                    var text = System.Text.Encoding.UTF8.GetString(buffer, 0, received.Count);
                    string reply;
                    if (text.Contains("bringToFront"))
                    {
                        reply = "{\"id\":1,\"result\":{}}";
                    }
                    else if (text.Contains("getLayoutMetrics"))
                    {
                        reply = "{\"id\":2,\"result\":{\"cssContentSize\":{\"width\":40,\"height\":250}}}";
                        var noise = System.Text.Encoding.UTF8.GetBytes("{\"method\":\"Page.noise\"}");
                        await socket.SendAsync(noise, System.Net.WebSockets.WebSocketMessageType.Text, true, CancellationToken.None);
                    }
                    else
                    {
                        screenshotCommand = text;
                        reply = "{\"id\":3,\"result\":{\"data\":\"" + Convert.ToBase64String(png) + "\"}}";
                    }

                    await socket.SendAsync(System.Text.Encoding.UTF8.GetBytes(reply), System.Net.WebSockets.WebSocketMessageType.Text, true, CancellationToken.None);
                }

                await socket.CloseOutputAsync(System.Net.WebSockets.WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
                continue;
            }

            var body = path == "/json/version"
                ? "{\"Browser\":\"Edg/118.0\"}"
                : "[{\"type\":\"page\",\"title\":\"Fake\",\"url\":\"https://fake/\",\"webSocketDebuggerUrl\":\"ws://127.0.0.1:" + port + "/devtools/page/1\"}]";
            var bytes = System.Text.Encoding.UTF8.GetBytes(body);
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    });

    try
    {
        var tabs = MiniCapture.BrowserDebugClient.ListTabsAsync([port]).GetAwaiter().GetResult();
        AssertTrue(tabs.Count == 1 && tabs[0].Browser == "Edge" && tabs[0].Title == "Fake", "the fake browser tab is listed as Edge");
        var (image, trimmed) = MiniCapture.BrowserDebugClient.CaptureFullPageAsync(tabs[0], 200, CancellationToken.None).GetAwaiter().GetResult();
        AssertTrue(image.Length == png.Length && trimmed, "the png comes back and the 250 px page is trimmed to the 200 px limit");
        AssertTrue(screenshotCommand is not null && screenshotCommand.Contains("\"height\":200"), $"the clip height is the limit, got {screenshotCommand}");
    }
    finally
    {
        listener.Stop();
        server.Wait(2000);
    }
}

static void ImageLayerOps_BuildsFlattensAndReorders()
{
    const uint white = 0xFFFFFFFF, red = 0xFFFF0000, blue = 0xFF0000FF, clear = 0x00000000;
    var redPiece = MakeFlipSource(4, 2, (_, _) => red);

    // A 4x2 piece centred at (10,5) on a 20x12 canvas becomes a 4x2 layer at (8,4).
    var layer = ImageLayerOps.FromPiece(20, 12, redPiece, 10, 5, 1, 0, 0.8, sharp: true, "L1");
    AssertTrue(layer is not null && layer.X == 8 && layer.Y == 4 && layer.Image.PixelWidth == 4 && layer.Image.PixelHeight == 2, $"layer keeps only the painted rectangle, got {layer?.X},{layer?.Y} {layer?.Image.PixelWidth}x{layer?.Image.PixelHeight}");
    AssertTrue(Math.Abs(layer!.Opacity - 0.8) < 0.001 && layer.Visible && !layer.Locked, "layer starts visible, unlocked, with the piece opacity");
    AssertTrue(ImageLayerOps.FromPiece(20, 12, redPiece, -50, -50, 1, 0, 1, sharp: true, "off") is null, "a piece outside the canvas makes no layer");

    var background = MakeFlipSource(20, 12, (_, _) => white);
    var full = layer with { Opacity = 1 };
    var flat = ImageLayerOps.Flatten(background, [full]);
    AssertTrue(ReadFlipPixel(flat, 8, 4) == red && ReadFlipPixel(flat, 11, 5) == red && ReadFlipPixel(flat, 7, 4) == white && ReadFlipPixel(flat, 12, 4) == white, "flatten paints the layer at its offset only");
    var hidden = ImageLayerOps.Flatten(background, [full with { Visible = false }]);
    AssertTrue(ReadFlipPixel(hidden, 9, 4) == white, "a hidden layer is not drawn");
    var half = ImageLayerOps.Flatten(background, [full with { Opacity = 0.5 }]);
    var green = (int)((ReadFlipPixel(half, 9, 4) >> 8) & 0xFF);
    AssertTrue(green is > 110 and < 145, $"50% red over white keeps ~half the green channel, got {green}");

    // Stack order: the later (upper) layer wins.
    var bluePiece = MakeFlipSource(4, 2, (_, _) => blue);
    var upper = ImageLayerOps.FromPiece(20, 12, bluePiece, 10, 5, 1, 0, 1, sharp: true, "L2")!;
    var stacked = ImageLayerOps.Flatten(background, [full, upper]);
    AssertTrue(ReadFlipPixel(stacked, 9, 4) == blue, "the upper layer covers the lower one");

    var order = ImageLayerOps.Move([full, upper], 0, 1);
    AssertTrue(order[0].Id == upper.Id && order[1].Id == full.Id, "move up swaps with the layer above");
    AssertTrue(ReferenceEquals(ImageLayerOps.Move([full, upper], 1, 1), ImageLayerOps.Move([full, upper], 1, 1)) || ImageLayerOps.Move([full, upper], 1, 1).Count == 2, "moving past the top changes nothing");
    var same = new[] { full, upper };
    AssertTrue(ReferenceEquals(ImageLayerOps.Move(same, 1, 1), same), "moving the top layer up returns the same list");

    var copy = ImageLayerOps.Duplicate(full, "copy");
    AssertTrue(copy.Id != full.Id && copy.X == full.X + 12 && copy.Y == full.Y + 12 && copy.Name == "copy", "duplicate gets a new id and an offset");

    var small = new ImageLayer(Guid.NewGuid(), "a", MakeFlipSource(2, 2, (_, _) => red), 2, 2, 1, true, false);
    var other = new ImageLayer(Guid.NewGuid(), "b", MakeFlipSource(2, 2, (_, _) => blue), 3, 3, 1, true, false);
    var fadedLower = small with { Opacity = 0.5 };
    var bakedMerge = ImageLayerOps.MergeDown(fadedLower, other);
    AssertTrue(Math.Abs(bakedMerge.Opacity - 1) < 0.001, "merge bakes the lower opacity into the pixels and resets it to 1");
    var bakedPixel = ReadFlipPixel(bakedMerge.Image, 0, 0);
    AssertTrue(((bakedPixel >> 24) & 0xFF) is > 110 and < 145, $"the lower layer's own pixels keep ~50% alpha, got {bakedPixel:X8}");
    var merged = ImageLayerOps.MergeDown(small, other);
    AssertTrue(merged.X == 2 && merged.Y == 2 && merged.Image.PixelWidth == 3 && merged.Image.PixelHeight == 3 && merged.Name == "a", "merge covers the union and keeps the lower name");
    AssertTrue(ReadFlipPixel(merged.Image, 0, 0) == red && ReadFlipPixel(merged.Image, 2, 2) == blue && ReadFlipPixel(merged.Image, 1, 1) == blue, "merge draws the upper layer over the lower one");
    AssertTrue(ReadFlipPixel(merged.Image, 2, 0) == clear, "uncovered corners stay transparent");
}

static void RegionAdjustMath_MovesResizesAndClampsInsideBounds()
{
    var bounds = new System.Drawing.Rectangle(0, 0, 100, 80);
    var rect = new System.Drawing.Rectangle(10, 10, 20, 20);
    AssertTrue(RegionAdjustMath.Move(rect, 1, 0, bounds) == new System.Drawing.Rectangle(11, 10, 20, 20), "move right by 1");
    AssertTrue(RegionAdjustMath.Move(rect, -50, -50, bounds) == new System.Drawing.Rectangle(0, 0, 20, 20), "move clamps to the top-left");
    AssertTrue(RegionAdjustMath.Move(rect, 500, 500, bounds) == new System.Drawing.Rectangle(80, 60, 20, 20), "move keeps the size inside the bottom-right");
    AssertTrue(RegionAdjustMath.Resize(rect, 10, -5, bounds) == new System.Drawing.Rectangle(10, 10, 30, 15), "resize moves only right/bottom edges");
    AssertTrue(RegionAdjustMath.Resize(rect, -500, -500, bounds) == new System.Drawing.Rectangle(10, 10, 1, 1), "resize never drops below 1x1");
    AssertTrue(RegionAdjustMath.Resize(rect, 500, 500, bounds) == new System.Drawing.Rectangle(10, 10, 90, 70), "resize stops at the bounds");
    var typed = RegionAdjustMath.Clamp(95, 75, 40, 40, bounds);
    AssertTrue(typed == new System.Drawing.Rectangle(60, 40, 40, 40), $"typed values are pulled inside the bounds, got {typed}");
    AssertTrue(RegionAdjustMath.Clamp(5, 5, 0, -3, bounds).Width == 1, "typed zero size becomes 1");
}

static void RegionAdjustMath_SetAndMoveEdgesKeepOppositeEdge()
{
    var bounds = new System.Drawing.Rectangle(0, 0, 100, 80);
    var rect = new System.Drawing.Rectangle(10, 10, 20, 20); // right = 30, bottom = 30
    AssertTrue(RegionAdjustMath.SetEdges(rect, 1, 0, 50, 999, bounds) == new System.Drawing.Rectangle(10, 10, 40, 20), "right-middle handle only moves the right edge");
    AssertTrue(RegionAdjustMath.SetEdges(rect, -1, -1, 4, 6, bounds) == new System.Drawing.Rectangle(4, 6, 26, 24), "top-left corner moves left and top, keeps right/bottom");
    AssertTrue(RegionAdjustMath.SetEdges(rect, -1, 0, 500, 0, bounds) == new System.Drawing.Rectangle(29, 10, 1, 20), "left edge cannot cross the right edge (min width 1)");
    AssertTrue(RegionAdjustMath.SetEdges(rect, 1, 1, 500, 500, bounds) == new System.Drawing.Rectangle(10, 10, 90, 70), "bottom-right stops at the bounds");
    AssertTrue(RegionAdjustMath.MoveEdges(rect, 1, 0, 1, 7, bounds) == new System.Drawing.Rectangle(10, 10, 21, 20), "nudging the right-middle handle ignores the vertical delta");
    AssertTrue(RegionAdjustMath.MoveEdges(rect, -1, 1, -2, 3, bounds) == new System.Drawing.Rectangle(8, 10, 22, 23), "bottom-left handle moves left edge and bottom edge");
}

static void SvgImageDecoder_RendersShapesAtRequestedSize()
{
    var folder = CreateTemporaryFolder();
    try
    {
        var path = Path.Combine(folder, "red.svg");
        File.WriteAllText(path, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"50\" viewBox=\"0 0 100 50\"><rect x=\"0\" y=\"0\" width=\"50\" height=\"50\" fill=\"#ff0000\"/></svg>");
        var natural = SvgImageDecoder.Decode(path);
        AssertIntEqual(SvgImageDecoder.MinLongSide, natural.PixelWidth, "small SVG is rendered up to the minimum long side");
        AssertIntEqual(SvgImageDecoder.MinLongSide / 2, natural.PixelHeight, "aspect ratio is kept");
        AssertTrue(ReadFlipPixel(natural, 10, 10) == 0xFFFF0000, "the red square covers the left half");
        AssertTrue((ReadFlipPixel(natural, natural.PixelWidth - 10, 10) >> 24) == 0, "the right half stays transparent");
        var thumbnail = SvgImageDecoder.Decode(path, 200);
        AssertIntEqual(200, thumbnail.PixelWidth, "thumbnail long side");
        AssertTrue(CaptureFileIndex.GetImageExtensions().Contains(".svg"), "svg is a default image extension");
        var broken = Path.Combine(folder, "broken.svg");
        File.WriteAllText(broken, "not svg at all");
        var failed = false;
        try { SvgImageDecoder.Decode(broken); } catch (NotSupportedException) { failed = true; }
        AssertTrue(failed, "a broken SVG should raise NotSupportedException so the viewer shows an open error");
    }
    finally
    {
        Directory.Delete(folder, recursive: true);
    }
}

static void PixelPen_StampPaletteAndShadeBehaveAsDocumented()
{
    var pixels = new byte[4 * 4 * 4];
    var red = System.Windows.Media.Color.FromRgb(255, 0, 0);
    AssertIntEqual(4, PixelPen.Stamp(pixels, 4, 4, 1, 1, 2, red, erase: false), "a 2x2 block inside the image writes 4 pixels");
    AssertTrue(pixels[((1 * 4) + 1) * 4 + 2] == 255 && pixels[((1 * 4) + 1) * 4 + 3] == 255, "stamped pixel is opaque red (BGRA)");
    AssertTrue(pixels[0] == 0 && pixels[3] == 0, "pixels outside the block are untouched");
    AssertIntEqual(1, PixelPen.Stamp(pixels, 4, 4, 3, 3, 2, red, erase: false), "a block hanging over the corner is clipped to the image");
    PixelPen.Stamp(pixels, 4, 4, 1, 1, 1, red, erase: true);
    AssertTrue(pixels[((1 * 4) + 1) * 4 + 3] == 0, "erase makes the pixel transparent");
    AssertIntEqual(0, PixelPen.Stamp(pixels, 4, 4, -5, -5, 2, red, erase: false), "a block fully outside writes nothing");

    AssertIntEqual(1, PixelPen.Cycle(0, 16, 1), "next colour");
    AssertIntEqual(15, PixelPen.Cycle(0, 16, -1), "previous colour wraps");
    AssertIntEqual(0, PixelPen.Cycle(-1, 16, 1), "unknown colour starts at the first entry");
    AssertIntEqual(15, PixelPen.Cycle(-1, 16, -1), "unknown colour steps back to the last entry");
    AssertIntEqual(16, PixelPen.DefaultPalette.Count, "palette has 16 colours");

    var lighter = PixelPen.Shade(red, 0.1);
    var darker = PixelPen.Shade(red, -0.1);
    AssertTrue(lighter.G > red.G && darker.R < red.R, "lighter adds white, darker lowers the red channel");
    AssertTrue(PixelPen.Shade(System.Windows.Media.Color.FromRgb(255, 255, 255), 0.5) == System.Windows.Media.Color.FromRgb(255, 255, 255), "white cannot get lighter");
    AssertTrue(PixelPen.Shade(System.Windows.Media.Color.FromRgb(128, 128, 128), 0.1).R > 128, "grey keeps no hue and gets lighter");
}

static void AssertTrue(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static void AssertIntEqual(int expected, int actual, string label)
{
    if (expected != actual)
    {
        throw new InvalidOperationException($"Expected {label} {expected}, got {actual}.");
    }
}

static void AssertFileOrder(
    IReadOnlyList<string> expectedNames,
    IReadOnlyList<CaptureImageFile> actual,
    string label)
{
    var actualNames = actual.Select(file => file.FileName).ToArray();
    if (!expectedNames.SequenceEqual(actualNames, StringComparer.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            $"Expected {label} [{string.Join(", ", expectedNames)}], got [{string.Join(", ", actualNames)}].");
    }
}

static void AssertEqual(WindowCaptureTarget expected, WindowCaptureTarget? actual)
{
    if (actual is null)
    {
        throw new InvalidOperationException($"Expected {expected.Title}, got no target.");
    }

    if (actual.Value.Hwnd != expected.Hwnd || actual.Value.Bounds != expected.Bounds || actual.Value.Title != expected.Title)
    {
        throw new InvalidOperationException($"Expected {expected.Title}, got {actual.Value.Title}.");
    }
}

sealed class FakeScrollSource : MiniCapture.IScrollSource
{
    private readonly System.Drawing.Bitmap _page;
    private readonly System.Drawing.Bitmap _header;
    private readonly System.Drawing.Bitmap _footer;
    private readonly int _viewRows;
    private readonly int _pixelsPerNotch;
    private int _offset;

    private readonly int _glitchOnScroll;
    private int _scrolls;
    private int _noisyCaptures;
    private int _noiseSeed = 1000;

    /// <param name="glitchOnScroll">1-based scroll step whose settle phase only sees changing noise frames (0 = never).</param>
    private readonly bool _messageScrollWorks;
    private bool _fallback;

    public int FallbackSwitches { get; private set; }

    public bool UseFallbackScroll()
    {
        if (_fallback)
        {
            return false;
        }

        _fallback = true;
        FallbackSwitches++;
        return true;
    }

    public FakeScrollSource(System.Drawing.Bitmap page, System.Drawing.Bitmap header, System.Drawing.Bitmap footer, int viewRows, int pixelsPerNotch, int glitchOnScroll = 0, bool messageScrollWorks = true)
    {
        _messageScrollWorks = messageScrollWorks;
        _glitchOnScroll = glitchOnScroll;
        _page = page;
        _header = header;
        _footer = footer;
        _viewRows = viewRows;
        _pixelsPerNotch = pixelsPerNotch;
    }

    public int SettleDelayMilliseconds => 0;

    public Task<bool> ScrollDownAsync(int notches)
    {
        if (_messageScrollWorks || _fallback)
        {
            _offset = Math.Min(_page.Height - _viewRows, _offset + (notches * _pixelsPerNotch));
        }

        _scrolls++;
        if (_scrolls == _glitchOnScroll)
        {
            _noisyCaptures = 1; // this source has no settle delay, so one look = one capture: the first look is noise
        }

        return Task.FromResult(true);
    }

    /// <summary>1-based scroll step after which the source delivers no frame for <see cref="NoFrameCount"/> captures (0 = never).</summary>
    public int NoFrameOnScroll { get; init; }

    public int NoFrameCount { get; init; }

    private int _noFrames;

    public Task<System.Drawing.Bitmap?> CaptureFrameAsync()
    {
        if (_scrolls == NoFrameOnScroll && NoFrameOnScroll > 0 && _noFrameArmed == false)
        {
            _noFrameArmed = true;
            _noFrames = NoFrameCount;
        }

        if (_noFrames > 0)
        {
            _noFrames--;
            return Task.FromResult<System.Drawing.Bitmap?>(null);
        }

        return Task.FromResult<System.Drawing.Bitmap?>(RenderFrame());
    }

    private bool _noFrameArmed;

    private System.Drawing.Bitmap RenderFrame()
    {
        if (_noisyCaptures > 0)
        {
            _noisyCaptures--;
            var noise = new System.Drawing.Bitmap(_page.Width, _header.Height + _viewRows + _footer.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var rng = new Random(_noiseSeed++);
            for (var y = 0; y < noise.Height; y++)
            {
                for (var x = 0; x < noise.Width; x++)
                {
                    noise.SetPixel(x, y, System.Drawing.Color.FromArgb(255, rng.Next(256), rng.Next(256), rng.Next(256)));
                }
            }

            return noise;
        }

        var frame = new System.Drawing.Bitmap(_page.Width, _header.Height + _viewRows + _footer.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = System.Drawing.Graphics.FromImage(frame);
        g.DrawImageUnscaled(_header, 0, 0);
        g.DrawImage(_page, new System.Drawing.Rectangle(0, _header.Height, _page.Width, _viewRows), new System.Drawing.Rectangle(0, _offset, _page.Width, _viewRows), System.Drawing.GraphicsUnit.Pixel);
        g.DrawImageUnscaled(_footer, 0, _header.Height + _viewRows);
        if (SidebarColumns > 0)
        {
            // A strip that never scrolls (a browser's side bar): flat dark with two icons at fixed frame rows.
            using var strip = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 20, 22, 28));
            using var iconA = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 74, 140, 255));
            using var iconB = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 150, 160, 170));
            g.FillRectangle(strip, 0, 0, SidebarColumns, frame.Height);
            g.FillRectangle(iconA, 2, 50, SidebarColumns - 4, 22);
            g.FillRectangle(iconB, 2, frame.Height - 40, SidebarColumns - 4, 22);
        }

        return frame;
    }

    public int SidebarColumns { get; init; }
}
