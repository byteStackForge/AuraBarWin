namespace AuraBarWin.Core.Settings;

public static class TaskbarVisualBalancePolicy
{
    public static int? ResolveBalancedBarCount(
        double taskbarLeft,
        double taskbarWidth,
        double spectrumLeft,
        double rightOccupiedLeft,
        double barWidth,
        double barGap,
        double iconContentWidth = 0,
        double safetyGap = 16)
    {
        if (taskbarWidth <= 0 || barWidth <= 0)
        {
            return null;
        }

        var taskbarRight = taskbarLeft + taskbarWidth;
        var taskbarCenter = taskbarLeft + taskbarWidth / 2.0;
        if (spectrumLeft < taskbarLeft || spectrumLeft >= taskbarCenter)
        {
            return null;
        }

        var clampedRightLeft = Math.Clamp(rightOccupiedLeft, taskbarLeft, taskbarRight);
        var rightOccupiedWidth = taskbarRight - clampedRightLeft;
        var leftPrefixWidth = Math.Max(0, spectrumLeft - taskbarLeft);
        var desiredSpectrumWidth = rightOccupiedWidth - leftPrefixWidth;

        var maxAllowedSpectrumWidth = iconContentWidth > 0
            ? taskbarCenter - iconContentWidth / 2.0 - safetyGap - spectrumLeft
            : taskbarCenter - safetyGap - spectrumLeft;
        var effectiveWidth = Math.Min(desiredSpectrumWidth, maxAllowedSpectrumWidth);
        if (effectiveWidth < barWidth)
        {
            return 2;
        }

        var step = Math.Max(1.0, barWidth + Math.Max(0, barGap));
        var count = (int)Math.Round((effectiveWidth + Math.Max(0, barGap)) / step);
        return Math.Clamp(count, 2, 480);
    }
}
