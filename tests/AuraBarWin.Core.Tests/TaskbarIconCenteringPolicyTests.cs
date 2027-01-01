using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class TaskbarIconCenteringPolicyTests
{
    [Fact]
    public void ResolveCenteredIconLeft_CentersInsideNativeTaskbarArea()
    {
        var left = TaskbarIconCenteringPolicy.ResolveCenteredIconLeft(100, 1700, 1100, 1140, 400, 0, []);

        Assert.Equal(700, left);
    }

    [Fact]
    public void ResolveCenteredIconLeft_CentersInSpaceBesideLeftModules()
    {
        var left = TaskbarIconCenteringPolicy.ResolveCenteredIconLeft(
            100,
            1700,
            1100,
            1140,
            400,
            0,
            [new TaskbarOverlayBounds(100, 1080, 400, 60)]);

        Assert.Equal(900, left);
    }

    [Fact]
    public void ResolveCenteredIconLeft_UsesLargestFreeSegmentAroundCenteredSpectrum()
    {
        var left = TaskbarIconCenteringPolicy.ResolveCenteredIconLeft(
            0,
            1600,
            1100,
            1140,
            300,
            0,
            [new TaskbarOverlayBounds(600, 1080, 200, 60)]);

        Assert.Equal(1050, left);
    }

    [Fact]
    public void ResolveCenteredIconLeft_ReturnsNullWhenNoSegmentFits()
    {
        var left = TaskbarIconCenteringPolicy.ResolveCenteredIconLeft(
            0,
            1000,
            1100,
            1140,
            400,
            0,
            [new TaskbarOverlayBounds(350, 1080, 300, 60)]);

        Assert.Null(left);
    }

    [Fact]
    public void ResolveCenteredIconLeft_PrefersDesktopCenterWhenVisualBalanceEnabled()
    {
        var left = TaskbarIconCenteringPolicy.ResolveCenteredIconLeft(
            100,
            1700,
            1100,
            1140,
            300,
            0,
            [
                new TaskbarOverlayBounds(100, 1080, 500, 60),
                new TaskbarOverlayBounds(1300, 1080, 400, 60),
            ],
            obstaclePadding: 8,
            preferredCenterX: 960);

        Assert.Equal(810, left);
    }
}
