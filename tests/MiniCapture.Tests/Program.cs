using System.Drawing;
using System.ComponentModel;
using MiniCapture;
using static TestSupport;
using static WindowCaptureTests;
using static FileBrowserTests;
using static FillAndMaskTests;
using static ViewerInteractionTests;
using static LineTests;
using static PlatformTests;
using static ScrollAndBrowserTests;
using static SettingsStoreTests;
using static LocalizationTests;

// Windows and settings tests save settings: keep them away from the user's real file.
var settingsFolder = CreateTemporaryFolder();
MiniCaptureSettingsStore.SettingsPathOverride = Path.Combine(settingsFolder, "settings.json");
AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(settingsFolder, recursive: true);

var tests = new (string Name, Action Run)[]
{
    ("VisibleTexts_AreNotWrittenIntoTheSource", VisibleTexts_AreNotWrittenIntoTheSource),
    ("StringTables_HaveTheSameTextsInEveryLanguage", StringTables_HaveTheSameTextsInEveryLanguage),
    ("ThirdPartyNotices_CoverEveryShippedPackage", ThirdPartyNotices_CoverEveryShippedPackage),
    ("SettingsStore_FailedSaveKeepsTheOldFile", SettingsStore_FailedSaveKeepsTheOldFile),
    ("SettingsStore_KeepsACopyOfAnUnreadableFile", SettingsStore_KeepsACopyOfAnUnreadableFile),
    ("SettingsStore_ListenersCanReadAndSaveInsideTheChangeEvent", SettingsStore_ListenersCanReadAndSaveInsideTheChangeEvent),
    ("WindowPickerClick_KeyboardAndCancelButtonAreNotCaptured", WindowPickerClick_KeyboardAndCancelButtonAreNotCaptured),
    ("WindowPickerClick_CancelButtonAvoidsKeyboardsAndStaysOnItsMonitor", WindowPickerClick_CancelButtonAvoidsKeyboardsAndStaysOnItsMonitor),
    ("ExcludedWindows_ComeBackBeforeTheCaptureIsSaved", ExcludedWindows_ComeBackBeforeTheCaptureIsSaved),
    ("QuickButtonKeeper_RaisesOnlyWhenCoveredAndNeverOverAKeyboard", QuickButtonKeeper_RaisesOnlyWhenCoveredAndNeverOverAKeyboard),
    ("OnScreenKeyboards_RecognizesKeyboardsByName", OnScreenKeyboards_RecognizesKeyboardsByName),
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
    ("ImageExtensions_UntickedOnesLeaveViewerAndRegistration", ImageExtensions_UntickedOnesLeaveViewerAndRegistration),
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
    ("MaskOps_RectangleEllipseAndCombineModes", MaskOps_RectangleEllipseAndCombineModes),
    ("SelectionRefine_GrowShrinkAndSmoothChangeTheEdgeAsDocumented", SelectionRefine_GrowShrinkAndSmoothChangeTheEdgeAsDocumented),
    ("ImageFilters_BehaveAsDocumentedAndRespectTheSelectionWeights", ImageFilters_BehaveAsDocumentedAndRespectTheSelectionWeights),
    ("ImageFilters_ColorEffectsDoWhatTheirNamesSay", ImageFilters_ColorEffectsDoWhatTheirNamesSay),
    ("MaskOps_MergeInvertBoundsAndFeatherBehaveAsDocumented", MaskOps_MergeInvertBoundsAndFeatherBehaveAsDocumented),
    ("MaskExport_FillTransparentAndBlendScaleByWeight", MaskExport_FillTransparentAndBlendScaleByWeight),
    ("BackgroundRemover_FindsSubjectInsideLooseHintAndKeepsOutsideClear", BackgroundRemover_FindsSubjectInsideLooseHintAndKeepsOutsideClear),
    ("BackgroundRemover_AutoSubjectFindsADistinctObjectWithoutAHint", BackgroundRemover_AutoSubjectFindsADistinctObjectWithoutAHint),
    ("GuidedFilter_BoxMeanIsExactAndEdgeFollowsThePhoto", GuidedFilter_BoxMeanIsExactAndEdgeFollowsThePhoto),
    ("GuidedFilter_DecontaminateOnlyChangesSoftEdgeColor", GuidedFilter_DecontaminateOnlyChangesSoftEdgeColor),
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
    ("ViewerSettings_KeepLibraryCollapsedAndEditorMode", ViewerSettings_KeepLibraryCollapsedAndEditorMode),
    ("DecodeImageFile_AllowsBackgroundDecode", DecodeImageFile_AllowsBackgroundDecode),
    ("IsGifFile_RecognizesGifExtensionOnly", IsGifFile_RecognizesGifExtensionOnly),
    ("ClipboardService_RetriesClipboardCannotOpen", ClipboardService_RetriesClipboardCannotOpen),
    ("ClipboardService_RunsClipboardWorkOffCallerThread", ClipboardService_RunsClipboardWorkOffCallerThread),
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
    // Keep last: creates the process-wide WPF Application.
    ("ThemedWindows_ConstructWithoutResourceErrors", ThemedWindows_ConstructWithoutResourceErrors),
};

// A test method added to one of the area classes but not listed above would silently never run: fail instead.
var registered = tests.Select(test => test.Name).ToHashSet();
var unregistered = new[]
    {
        typeof(WindowCaptureTests), typeof(FileBrowserTests), typeof(FillAndMaskTests), typeof(ViewerInteractionTests),
        typeof(LineTests), typeof(PlatformTests), typeof(ScrollAndBrowserTests), typeof(SettingsStoreTests), typeof(LocalizationTests)
    }
    .SelectMany(type => type.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
    .Where(method => method.Name.Contains('_') && !method.Name.Contains('<') && !registered.Contains(method.Name))
    .Select(method => method.Name)
    .ToList();
if (unregistered.Count > 0)
{
    Console.Error.WriteLine("Test methods missing from the registration list: " + string.Join(", ", unregistered));
    return 1;
}

foreach (var test in tests)
{
    test.Run();
    Console.WriteLine($"PASS {test.Name}");
}

return 0;
