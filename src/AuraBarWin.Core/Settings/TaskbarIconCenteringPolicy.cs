namespace AuraBarWin.Core.Settings;

public static class TaskbarIconCenteringPolicy
{
    public static double? ResolveCenteredIconLeft(
        double nativeLeft,
        double nativeRight,
        double taskbarTop,
        double taskbarBottom,
        double iconWidth,
        double horizontalOffset,
        IReadOnlyList<TaskbarOverlayBounds> obstacles,
        double obstaclePadding = 0)
    {
        if (iconWidth <= 0 || nativeRight - nativeLeft < iconWidth)
        {
            return null;
        }

        var segments = BuildFreeSegments(nativeLeft, nativeRight, taskbarTop, taskbarBottom, obstacles, obstaclePadding)
            .Where(segment => segment.Right - segment.Left >= iconWidth)
            .OrderByDescending(segment => segment.Right - segment.Left)
            .ThenBy(segment => Math.Abs((segment.Left + segment.Right - nativeLeft - nativeRight) / 2))
            .ToList();
        if (segments.Count == 0)
        {
            return null;
        }

        var selected = segments[0];
        var centeredLeft = selected.Left + (selected.Right - selected.Left - iconWidth) / 2 + horizontalOffset;
        return Math.Clamp(centeredLeft, selected.Left, selected.Right - iconWidth);
    }

    private static IEnumerable<(double Left, double Right)> BuildFreeSegments(
        double nativeLeft,
        double nativeRight,
        double taskbarTop,
        double taskbarBottom,
        IReadOnlyList<TaskbarOverlayBounds> obstacles,
        double obstaclePadding)
    {
        var horizontalObstacles = obstacles
            .Where(obstacle => obstacle.Width > 0 && obstacle.Bottom > taskbarTop && obstacle.Top < taskbarBottom)
            .Select(obstacle => (
                Left: Math.Max(nativeLeft, obstacle.Left - obstaclePadding),
                Right: Math.Min(nativeRight, obstacle.Right + obstaclePadding)))
            .Where(obstacle => obstacle.Right > obstacle.Left)
            .OrderBy(obstacle => obstacle.Left)
            .ToList();

        var cursor = nativeLeft;
        foreach (var obstacle in horizontalObstacles)
        {
            if (obstacle.Left > cursor)
            {
                yield return (cursor, obstacle.Left);
            }

            cursor = Math.Max(cursor, obstacle.Right);
            if (cursor >= nativeRight)
            {
                yield break;
            }
        }

        if (cursor < nativeRight)
        {
            yield return (cursor, nativeRight);
        }
    }
}
