using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class TaskbarOverlayLayoutPolicyTests
{
    [Fact]
    public void ResolveMonitorLeft_MovesRightOfOverlappingSpectrum()
    {
        var spectrum = new TaskbarOverlayBounds(104, 1180, 300, 40);

        var left = TaskbarOverlayLayoutPolicy.ResolveMonitorLeft(
            preferredLeft: 96,
            fallbackRightLeft: 1500,
            monitorWidth: 220,
            availableRight: 1800,
            horizontalOffset: 0,
            taskbarTop: 1180,
            taskbarHeight: 40,
            spectrum);

        Assert.Equal(412, left);
    }

    [Fact]
    public void ResolveMonitorLeft_KeepsPreferredPositionWithoutOverlap()
    {
        var spectrum = new TaskbarOverlayBounds(500, 1180, 300, 40);

        var left = TaskbarOverlayLayoutPolicy.ResolveMonitorLeft(96, 1500, 220, 1800, 0, 1180, 40, spectrum);

        Assert.Equal(96, left);
    }

    [Fact]
    public void ResolveMonitorLeft_FallsBackToRightWhenLeftSpaceIsInsufficient()
    {
        var spectrum = new TaskbarOverlayBounds(104, 1180, 300, 40);

        var left = TaskbarOverlayLayoutPolicy.ResolveMonitorLeft(96, 500, 220, 550, 0, 1180, 40, spectrum);

        Assert.Equal(500, left);
    }
}
