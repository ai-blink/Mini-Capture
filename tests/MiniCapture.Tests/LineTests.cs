using System.Drawing;
using System.ComponentModel;
using MiniCapture;
using static TestSupport;

internal static class LineTests
{
    internal static void LineCurveMath_ControlPointsAreEvenlySpacedWithoutOffsets()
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

    internal static void LineCurveMath_SymmetricModeMirrorsPartnerAndConstrainsCenter()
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

    internal static void LineCurveMath_ResampleKeepsShapeAndClampsCount()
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

    internal static void LineCurveMath_BentSegmentIsHitNearTheCurveNotTheChord()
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

    internal static void LineVertex_InsertSplitsSegmentAndKeepsCountsAligned()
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

    internal static void LineShape_CloseAddsClosingSegmentOnlyForThreeOrMorePoints()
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

    internal static void LineVertex_RemoveMergesNeighborsAndRespectsMinimums()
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

    internal static void LineCurveMath_ClosestPointProjectsOntoPolyline()
    {
        var polyline = new[] { new System.Windows.Point(0, 0), new System.Windows.Point(10, 0), new System.Windows.Point(10, 10) };
        var (point, distance) = LineCurveMath.ClosestPointOnPolyline(new System.Windows.Point(5, 3), polyline);
        AssertTrue(Near(5, point.X) && Near(0, point.Y) && Near(3, distance), "projects straight down onto the first leg");
        var (corner, cornerDistance) = LineCurveMath.ClosestPointOnPolyline(new System.Windows.Point(14, -3), polyline);
        AssertTrue(Near(10, corner.X) && Near(0, corner.Y) && Near(5, cornerDistance), "clamps to the nearest corner");
    }

    internal static void LineConnectors_NearestSiteSnapsToSideMidpointsWithinRadius()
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

    internal static void LineConnectors_AnchorFollowsMoveAndResize()
    {
        var anchor = new LineAnchor(Guid.NewGuid(), 1, 0.5); // 오른쪽 변 중앙
        var original = anchor.Resolve(new System.Windows.Rect(10, 10, 100, 60));
        AssertTrue(Near(110, original.X) && Near(40, original.Y), "anchor resolves to the right-middle of the original bounds");
        var moved = anchor.Resolve(new System.Windows.Rect(50, 70, 100, 60));
        AssertTrue(Near(150, moved.X) && Near(100, moved.Y), "anchor follows when the shape moves");
        var resized = anchor.Resolve(new System.Windows.Rect(10, 10, 200, 20));
        AssertTrue(Near(210, resized.X) && Near(20, resized.Y), "anchor scales when the shape is resized");
    }

    internal static void LineConnectors_AnchorsStayAlignedThroughEditsAndClone()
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
}
