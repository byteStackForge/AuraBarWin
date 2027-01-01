namespace AuraBarWin.Core.Settings;

public static class SpectrumBarLayoutPolicy
{
    public static double ResolveMaxHeight(double requestedHeight, double availableHeight)
    {
        return Math.Clamp(requestedHeight, 2, Math.Max(2, availableHeight));
    }

    public static double ResolveOverlayHeight(double taskbarHeight, double requestedMaxHeight)
    {
        return Math.Max(taskbarHeight, Math.Max(2, requestedMaxHeight + 2));
    }

    public static double CalculateBarHeight(double normalizedEnergy, double minimumHeight, double maximumHeight)
    {
        return minimumHeight + Math.Clamp(normalizedEnergy, 0, 1) * (maximumHeight - minimumHeight);
    }
}
