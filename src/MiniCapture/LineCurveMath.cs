using WpfPoint = System.Windows.Point;
using WpfVector = System.Windows.Vector;

namespace MiniCapture;

internal enum LineSegmentMode
{
    Straight,
    Smooth,
    Symmetric
}

// 꺾은선의 선분 하나가 가진 모양. 제어점은 끝점 2개 + 안쪽 (ControlCount - 2)개이고,
// 안쪽 점은 선분 위 균등 분할 위치에서 얼마나 벗어났는지(Offsets, 픽셀)로만 저장한다.
// 그래서 선분을 옮기면 그대로 따라가고, 크기를 바꾸면 Offsets만 같은 비율로 곱하면 된다.
internal sealed class LineSegmentShape
{
    public int ControlCount { get; set; } = LineCurveMath.DefaultControlCount;

    public LineSegmentMode Mode { get; set; } = LineSegmentMode.Smooth;

    public List<WpfVector> Offsets { get; } = new();

    public static LineSegmentShape Create(int controlCount = LineCurveMath.DefaultControlCount, LineSegmentMode mode = LineSegmentMode.Smooth)
    {
        var shape = new LineSegmentShape { ControlCount = controlCount, Mode = mode };
        for (var i = 0; i < controlCount - 2; i++)
        {
            shape.Offsets.Add(new WpfVector());
        }

        return shape;
    }

    public LineSegmentShape Clone()
    {
        var clone = new LineSegmentShape { ControlCount = ControlCount, Mode = Mode };
        clone.Offsets.AddRange(Offsets);
        return clone;
    }

    // 직선이거나 모든 점이 직선 위에 있으면 곡선 계산이 필요 없다.
    public bool IsStraight => Mode == LineSegmentMode.Straight || Offsets.All(offset => offset.LengthSquared < 1e-9);
}

// 선분 모양의 순수 계산(화면·편집 상태와 무관). 좌표는 모두 같은 공간(픽셀)이라고 가정한다.
internal static class LineCurveMath
{
    public const int MinControlCount = 3;
    public const int MaxControlCount = 7;
    public const int DefaultControlCount = 3;

    // 안쪽 제어점 index(0부터)의 선분 위 위치 비율. 끝점 사이를 (ControlCount - 1)등분한다.
    public static double ParameterOf(int interiorIndex, int controlCount) =>
        (interiorIndex + 1.0) / (controlCount - 1);

    public static WpfPoint StraightPosition(WpfPoint a, WpfPoint b, int interiorIndex, int controlCount) =>
        a + ((b - a) * ParameterOf(interiorIndex, controlCount));

    // [a, 안쪽 점들…, b]. 안쪽 점은 균등 분할 위치 + 저장된 변위.
    public static List<WpfPoint> GetControlPoints(WpfPoint a, WpfPoint b, LineSegmentShape shape)
    {
        var points = new List<WpfPoint>(shape.ControlCount) { a };
        for (var i = 0; i < shape.ControlCount - 2; i++)
        {
            var offset = i < shape.Offsets.Count ? shape.Offsets[i] : new WpfVector();
            points.Add(StraightPosition(a, b, i, shape.ControlCount) + offset);
        }

        points.Add(b);
        return points;
    }

    // 점들을 모두 지나는 완만한 곡선(Catmull-Rom)을 3차 베지어 조각 목록으로 바꾼다.
    public static List<(WpfPoint Control1, WpfPoint Control2, WpfPoint End)> BuildBeziers(IReadOnlyList<WpfPoint> points)
    {
        var beziers = new List<(WpfPoint, WpfPoint, WpfPoint)>();
        var last = points.Count - 1;
        for (var i = 0; i < last; i++)
        {
            var p0 = points[Math.Max(i - 1, 0)];
            var p1 = points[i];
            var p2 = points[i + 1];
            var p3 = points[Math.Min(i + 2, last)];
            beziers.Add((p1 + ((p2 - p0) / 6.0), p2 - ((p3 - p1) / 6.0), p2));
        }

        return beziers;
    }

    // 클릭이 어느 선분 곁인지 가릴 때 쓰는 근사 折線. 곡선을 베지어 조각마다 steps개로 쪼갠다.
    public static List<WpfPoint> Flatten(WpfPoint a, WpfPoint b, LineSegmentShape shape, int steps = 12)
    {
        if (shape.IsStraight)
        {
            return new List<WpfPoint> { a, b };
        }

        var controls = GetControlPoints(a, b, shape);
        var result = new List<WpfPoint> { a };
        var start = a;
        foreach (var (c1, c2, end) in BuildBeziers(controls))
        {
            for (var step = 1; step <= steps; step++)
            {
                var t = step / (double)steps;
                var u = 1 - t;
                result.Add(new WpfPoint(
                    (u * u * u * start.X) + (3 * u * u * t * c1.X) + (3 * u * t * t * c2.X) + (t * t * t * end.X),
                    (u * u * u * start.Y) + (3 * u * u * t * c1.Y) + (3 * u * t * t * c2.Y) + (t * t * t * end.Y)));
            }

            start = end;
        }

        return result;
    }

    public static double DistanceToPolyline(WpfPoint point, IReadOnlyList<WpfPoint> polyline) =>
        ClosestPointOnPolyline(point, polyline).Distance;

    // 折線 위에서 point에 가장 가까운 점과 그 거리. 점 추가가 누른 곳 바로 아래 선 위에 점을 놓는 데 쓴다.
    public static (WpfPoint Point, double Distance) ClosestPointOnPolyline(WpfPoint point, IReadOnlyList<WpfPoint> polyline)
    {
        var bestPoint = polyline.Count > 0 ? polyline[0] : point;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < polyline.Count - 1; i++)
        {
            var a = polyline[i];
            var ab = polyline[i + 1] - a;
            var lengthSquared = ab.LengthSquared;
            var t = lengthSquared < 1e-12 ? 0 : Math.Clamp(WpfVector.Multiply(point - a, ab) / lengthSquared, 0, 1);
            var candidate = a + (ab * t);
            var distance = (point - candidate).Length;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestPoint = candidate;
            }
        }

        return (bestPoint, bestDistance);
    }

    // 선분 방향(along)과 수직(perpendicular) 단위 벡터. 길이가 0이면 가로 방향으로 본다.
    private static (WpfVector Along, WpfVector Perpendicular) ChordFrame(WpfPoint a, WpfPoint b)
    {
        var along = b - a;
        if (along.LengthSquared < 1e-12)
        {
            along = new WpfVector(1, 0);
        }

        along.Normalize();
        return (along, new WpfVector(-along.Y, along.X));
    }

    // 선분 가운데를 지나는 수직선에 대해 거울상: 방향 성분만 뒤집고 수직 성분은 그대로.
    public static WpfVector Mirror(WpfVector offset, WpfPoint a, WpfPoint b)
    {
        var (along, perpendicular) = ChordFrame(a, b);
        var alongPart = WpfVector.Multiply(offset, along);
        var perpendicularPart = WpfVector.Multiply(offset, perpendicular);
        return (-alongPart * along) + (perpendicularPart * perpendicular);
    }

    // 안쪽 제어점 하나를 target 위치로 옮긴다. 대칭 모드면 짝이 되는 점도 같이 옮기고, 한가운데 점은 수직으로만 움직인다.
    // 직선 모드는 점이 보이지 않으므로 아무것도 하지 않는다.
    public static void SetInteriorPoint(WpfPoint a, WpfPoint b, LineSegmentShape shape, int index, WpfPoint target)
    {
        if (shape.Mode == LineSegmentMode.Straight || index < 0 || index >= shape.Offsets.Count)
        {
            return;
        }

        var offset = target - StraightPosition(a, b, index, shape.ControlCount);
        if (shape.Mode == LineSegmentMode.Symmetric)
        {
            var partner = shape.Offsets.Count - 1 - index;
            if (partner == index)
            {
                var (_, perpendicular) = ChordFrame(a, b);
                offset = WpfVector.Multiply(offset, perpendicular) * perpendicular;
            }
            else
            {
                shape.Offsets[partner] = Mirror(offset, a, b);
            }
        }

        shape.Offsets[index] = offset;
    }

    // 제어점 수를 바꾸되 지금 모양을 최대한 유지한다: 끝점 변위 0을 포함한 변위를 선형 보간해 새 위치에 넣는다.
    public static void Resample(LineSegmentShape shape, int newControlCount)
    {
        newControlCount = Math.Clamp(newControlCount, MinControlCount, MaxControlCount);
        if (newControlCount == shape.ControlCount)
        {
            return;
        }

        var oldCount = shape.ControlCount;
        var oldOffsets = shape.Offsets.ToList();
        shape.Offsets.Clear();
        for (var i = 0; i < newControlCount - 2; i++)
        {
            var position = ParameterOf(i, newControlCount) * (oldCount - 1);
            var lower = (int)Math.Floor(position);
            var fraction = position - lower;
            shape.Offsets.Add((OffsetAt(oldOffsets, lower) * (1 - fraction)) + (OffsetAt(oldOffsets, lower + 1) * fraction));
        }

        shape.ControlCount = newControlCount;
    }

    // 제어점 번호(0 = 시작점, ControlCount-1 = 끝점) 기준 변위. 끝점은 0.
    private static WpfVector OffsetAt(IReadOnlyList<WpfVector> interiorOffsets, int controlIndex) =>
        controlIndex <= 0 || controlIndex > interiorOffsets.Count ? new WpfVector() : interiorOffsets[controlIndex - 1];

    // 대칭 모드로 바꿀 때 한쪽(앞쪽)을 기준으로 맞춘다.
    public static void MakeSymmetric(LineSegmentShape shape, WpfPoint a, WpfPoint b)
    {
        for (var i = 0; i < shape.Offsets.Count; i++)
        {
            var partner = shape.Offsets.Count - 1 - i;
            if (partner == i)
            {
                var (_, perpendicular) = ChordFrame(a, b);
                shape.Offsets[i] = WpfVector.Multiply(shape.Offsets[i], perpendicular) * perpendicular;
            }
            else if (i < partner)
            {
                shape.Offsets[partner] = Mirror(shape.Offsets[i], a, b);
            }
        }
    }

    // 가운데에 가장 가까운 안쪽 제어점(방향키가 처음 움직일 점).
    public static int CenterInteriorIndex(int controlCount) => (controlCount - 2) / 2;
}
