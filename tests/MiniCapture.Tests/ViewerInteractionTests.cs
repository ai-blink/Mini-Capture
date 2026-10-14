using System.Drawing;
using System.ComponentModel;
using MiniCapture;
using static TestSupport;

internal static class ViewerInteractionTests
{
    internal static void CalculateCropRectangle_ClampsMarginsAndPreservesOnePixel()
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

    internal static void ClampWindowBounds_PullsOffscreenViewerIntoArea()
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

    internal static void MovePixelRect_KeepsSelectionInsideImage()
    {
        var start = new System.Windows.Int32Rect(10, 20, 30, 40);

        var moved = ViewerWindow.MovePixelRect(start, 15, -5, 200, 100);
        AssertTrue(moved == new System.Windows.Int32Rect(25, 15, 30, 40), $"selection should move by delta, got {moved}");

        var clampedHigh = ViewerWindow.MovePixelRect(start, 500, 500, 200, 100);
        AssertTrue(clampedHigh == new System.Windows.Int32Rect(170, 60, 30, 40), $"selection should stop at right/bottom edge, got {clampedHigh}");

        var clampedLow = ViewerWindow.MovePixelRect(start, -500, -500, 200, 100);
        AssertTrue(clampedLow == new System.Windows.Int32Rect(0, 0, 30, 40), $"selection should stop at left/top edge, got {clampedLow}");
    }

    internal static void ResizeBounds_MovesOnlyGrabbedEdgesAndKeepsMinimum()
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

    internal static void ToolShortcuts_MapConventionalKeys()
    {
        AssertTrue(ViewerWindow.TryGetToolShortcut(System.Windows.Input.Key.V, out var select) && select == ViewerEditTool.Select, "V selects objects");
        AssertTrue(ViewerWindow.TryGetToolShortcut(System.Windows.Input.Key.B, out var mosaic) && mosaic == ViewerEditTool.Mosaic, "B is mosaic");
        AssertTrue(ViewerWindow.TryGetToolShortcut(System.Windows.Input.Key.T, out var text) && text == ViewerEditTool.Text, "T is text");
        AssertTrue(ViewerWindow.TryGetToolShortcut(System.Windows.Input.Key.L, out var line) && line == ViewerEditTool.Line, "L is polyline");
        AssertTrue(!ViewerWindow.TryGetToolShortcut(System.Windows.Input.Key.F, out _), "F stays fit-to-window");
    }

    internal static void EditableAnnotationClone_SegmentShapesAreIndependent()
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

    internal static void EditableAnnotationClone_KeepsLineStyle()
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

    internal static void IsClickGesture_SeparatesClickFromDrag()
    {
        AssertTrue(ViewerWindow.IsClickGesture(new System.Windows.Rect(10, 10, 0, 0)), "no movement is a click");
        AssertTrue(ViewerWindow.IsClickGesture(new System.Windows.Rect(10, 10, 3, 2)), "hand jitter under 4px is a click");
        AssertTrue(!ViewerWindow.IsClickGesture(new System.Windows.Rect(10, 10, 4, 1)), "4px horizontal drag draws");
        AssertTrue(!ViewerWindow.IsClickGesture(new System.Windows.Rect(10, 10, 1, 30)), "a thin vertical drag still draws");
    }

    internal static void HasExceededDragThreshold_IgnoresJitterAndLayoutShiftNoise()
    {
        // 누른 채로 손이 떨리거나 레이아웃이 바뀌어도(창 좌표상 포인터는 그대로) 객체를 끌기 시작하지 않는다.
        AssertTrue(!ViewerWindow.HasExceededDragThreshold(new System.Windows.Vector(0, 0)), "a stationary pointer is not a drag");
        AssertTrue(!ViewerWindow.HasExceededDragThreshold(new System.Windows.Vector(3, -3)), "jitter under 4px is not a drag");
        AssertTrue(ViewerWindow.HasExceededDragThreshold(new System.Windows.Vector(4, 0)), "4px horizontal movement starts a drag");
        AssertTrue(ViewerWindow.HasExceededDragThreshold(new System.Windows.Vector(-1, -9)), "a mostly vertical drag starts too");
    }

    internal static void EditHistory_UndoRedoWalksOneSnapshotPerAction()
    {
        // 상태 "a"에서 동작 두 번(→"b"→"c"). 각 동작 직전 상태를 쌓는다.
        var history = new EditHistory<string>(20);
        history.Push("a");
        history.Push("b");
        var current = "c";

        AssertTrue(history.TryUndo(current, out current) && current == "b", "first undo returns the state before the last action");
        AssertTrue(history.TryUndo(current, out current) && current == "a", "second undo returns the initial state");
        AssertTrue(!history.TryUndo(current, out _), "nothing left to undo");
        AssertIntEqual(2, history.RedoCount, "both undone actions can be redone");
        AssertTrue(history.TryRedo(current, out current) && current == "b", "redo re-applies the first action");
        AssertTrue(history.TryRedo(current, out current) && current == "c", "redo re-applies the second action");
        AssertTrue(!history.CanRedo && history.UndoCount == 2 && history.RedoCount == 0, "redo moves states back to the undo side");
    }

    internal static void EditHistory_NewActionDropsRedoAndKeepsCapacity()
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

    internal static void EditableAnnotationClone_IsIndependentOfOriginal()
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

    internal static void ZoomCursors_BuildMagnifierCursors()
    {
        AssertTrue(ZoomCursors.ZoomIn is not null, "zoom-in cursor should build");
        AssertTrue(ZoomCursors.ZoomOut is not null, "zoom-out cursor should build");
        AssertTrue(!ReferenceEquals(ZoomCursors.ZoomIn, ZoomCursors.ZoomOut), "in/out cursors differ");
    }

    internal static void RegionPanelPlacement_FixedBottomCentre()
    {
        var canvas = new System.Windows.Size(1000, 600);
        var panel = new System.Windows.Size(330, 300);
        var at = RegionPanelPlacement.Choose(panel, canvas);
        AssertTrue(Math.Abs(at.X - 335) < 1, $"panel is horizontally centred, got {at}");
        AssertTrue(at.Y + panel.Height < canvas.Height && at.Y + panel.Height > canvas.Height - 100, $"panel hugs the bottom edge, got {at}");
        var tiny = RegionPanelPlacement.Choose(panel, new System.Windows.Size(200, 200));
        AssertTrue(tiny.X == 0 && tiny.Y == 0, $"a panel larger than the canvas stays at the origin, got {tiny}");
    }

    internal static void HoldRepeatTiming_AcceleratesOnlyForFineSteps()
    {
        AssertTrue(HoldRepeatTiming.NextIntervalMs(0, accelerate: true) == HoldRepeatTiming.RepeatMs, "starts at the normal repeat");
        AssertTrue(HoldRepeatTiming.NextIntervalMs(1500, accelerate: true) == HoldRepeatTiming.FastRepeatMs, "speeds up after a second");
        AssertTrue(HoldRepeatTiming.NextIntervalMs(1500, accelerate: false) == HoldRepeatTiming.RepeatMs, "coarse steps never accelerate");
    }

    internal static void RegionAdjustMath_MovesResizesAndClampsInsideBounds()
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

    internal static void RegionAdjustMath_SetAndMoveEdgesKeepOppositeEdge()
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
}
