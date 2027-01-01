namespace AuraBarWin.Core.Settings;

public readonly record struct TaskbarOverlayBounds(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}

public static class TaskbarOverlayLayoutPolicy
{
    private const double NeighborGap = 8;

    public static double ResolveMonitorLeft(
        double preferredLeft,
        double fallbackRightLeft,
        double monitorWidth,
        double availableRight,
        double horizontalOffset,
        double taskbarTop,
        double taskbarHeight,
        TaskbarOverlayBounds? leftNeighbor)
    {
        if (leftNeighbor is not { } neighbor ||
            !Overlaps(preferredLeft, taskbarTop, monitorWidth, taskbarHeight, neighbor))
        {
            return preferredLeft;
        }

        var neighborRight = neighbor.Right + NeighborGap;
        var candidateLeft = Math.Max(neighborRight, neighborRight + horizontalOffset);
        return candidateLeft + monitorWidth <= availableRight ? candidateLeft : fallbackRightLeft;
    }

    private static bool Overlaps(
        double left,
        double top,
        double width,
        double height,
        TaskbarOverlayBounds neighbor)
    {
        return left < neighbor.Right &&
               left + width > neighbor.Left &&
               top < neighbor.Bottom &&
               top + height > neighbor.Top;
    }
}
