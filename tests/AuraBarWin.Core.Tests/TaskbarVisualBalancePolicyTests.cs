using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class TaskbarVisualBalancePolicyTests
{
    [Fact]
    public void ResolveBalancedBarCount_MatchesRightOccupiedWidth()
    {
        // Taskbar 0..1920, right occupied starts at 1420 -> right width = 500.
        // Left prefix (Start/Search/TaskView) ends at 120 -> desired spectrum width = 380.
        // BarWidth = 4, BarGap = 1 -> step = 5 -> (380 + 1) / 5 = 76.2 -> 76 bars (visual width 379).
        var bars = TaskbarVisualBalancePolicy.ResolveBalancedBarCount(
            taskbarLeft: 0,
            taskbarWidth: 1920,
            spectrumLeft: 120,
            rightOccupiedLeft: 1420,
            barWidth: 4,
            barGap: 1,
            iconContentWidth: 300);

        Assert.Equal(76, bars);
    }

    [Fact]
    public void ResolveBalancedBarCount_ShrinksWhenTrayGetsNarrower()
    {
        var wider = TaskbarVisualBalancePolicy.ResolveBalancedBarCount(0, 1920, 120, 1400, 4, 1, 300);
        var narrower = TaskbarVisualBalancePolicy.ResolveBalancedBarCount(0, 1920, 120, 1450, 4, 1, 300);

        Assert.True(wider.HasValue && narrower.HasValue);
        Assert.True(narrower.Value < wider.Value);
        Assert.Equal(10, wider.Value - narrower.Value);
    }

    [Fact]
    public void ResolveBalancedBarCount_CapsBeforeCenteredIcons()
    {
        // Taskbar center = 960, icons width = 900 -> icons left = 510, safety gap = 16 -> max spectrum right = 494.
        // spectrumLeft = 120 -> max width = 374 -> (374 + 1) / 5 = 75 bars even though right side is 600px wide.
        var bars = TaskbarVisualBalancePolicy.ResolveBalancedBarCount(
            taskbarLeft: 0,
            taskbarWidth: 1920,
            spectrumLeft: 120,
            rightOccupiedLeft: 1320,
            barWidth: 4,
            barGap: 1,
            iconContentWidth: 900,
            safetyGap: 16);

        Assert.Equal(75, bars);
    }

    [Fact]
    public void ResolveBalancedBarCount_ReturnsNullWhenSpectrumIsInRightHalf()
    {
        var bars = TaskbarVisualBalancePolicy.ResolveBalancedBarCount(0, 1920, 1000, 1420, 4, 1, 300);

        Assert.Null(bars);
    }
}
