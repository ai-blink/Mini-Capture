using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace MiniCapture;

// 꺾은선의 꼭짓점이 어느 도형(TargetId)의 어느 위치에 붙어 있는지. 위치는 도형 경계 안의 비율(0~1)이라
// 도형을 옮기면 같이 움직이고 크기를 바꾸면 비례해서 따라간다.
internal sealed record LineAnchor(Guid TargetId, double RelativeX, double RelativeY)
{
    public WpfPoint Resolve(WpfRect bounds) =>
        new(bounds.X + (RelativeX * bounds.Width), bounds.Y + (RelativeY * bounds.Height));
}

// 연결점(도형 네 변의 중앙) 계산과 가장 가까운 연결점 찾기. 화면·편집 상태와 무관한 순수 함수.
internal static class LineConnectors
{
    private static readonly (double X, double Y)[] SiteRatios = [(0.5, 0), (1, 0.5), (0.5, 1), (0, 0.5)];

    public static IEnumerable<(WpfPoint Point, LineAnchor Anchor)> Sites(Guid targetId, WpfRect bounds)
    {
        foreach (var (x, y) in SiteRatios)
        {
            var anchor = new LineAnchor(targetId, x, y);
            yield return (anchor.Resolve(bounds), anchor);
        }
    }

    // radius 안에서 point에 가장 가까운 연결점. 같은 거리면 목록에서 뒤(위에 그려진) 도형이 이긴다.
    public static (WpfPoint Point, LineAnchor Anchor)? NearestSite(
        IEnumerable<(Guid Id, WpfRect Bounds)> shapes,
        WpfPoint point,
        double radius)
    {
        (WpfPoint Point, LineAnchor Anchor)? best = null;
        var bestDistance = radius;
        foreach (var (id, bounds) in shapes)
        {
            foreach (var site in Sites(id, bounds))
            {
                var distance = (site.Point - point).Length;
                if (distance <= bestDistance)
                {
                    bestDistance = distance;
                    best = site;
                }
            }
        }

        return best;
    }
}
