using AuraBarWin.Core.Audio;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class SpectrumPeakCapTrackerTests
{
    [Fact]
    public void Update_HoldsAtPeakBrieflyThenFallsSmoothly()
    {
        var tracker = new SpectrumPeakCapTracker();
        var initial = tracker.Update([0.9f, 0.4f], deltaTimeMs: 16, fallDurationMs: 800, holdDurationMs: 100);
        Assert.Equal(0.9, initial[0], 3);
        Assert.Equal(0.4, initial[1], 3);

        var duringHold = tracker.Update([0.1f, 0.1f], deltaTimeMs: 60, fallDurationMs: 800, holdDurationMs: 100);
        Assert.Equal(0.9, duringHold[0], 3);

        _ = tracker.Update([0.1f, 0.1f], deltaTimeMs: 60, fallDurationMs: 800, holdDurationMs: 100);
        var falling = tracker.Update([0.1f, 0.1f], deltaTimeMs: 200, fallDurationMs: 800, holdDurationMs: 100);
        Assert.True(falling[0] < 0.9 && falling[0] > 0.1);
    }

    [Fact]
    public void Update_FasterFallDurationDescendsQuickerThanSlowerDuration()
    {
        var fast = new SpectrumPeakCapTracker();
        var slow = new SpectrumPeakCapTracker();
        fast.Update([1.0f], deltaTimeMs: 16, fallDurationMs: 300, holdDurationMs: 0);
        slow.Update([1.0f], deltaTimeMs: 16, fallDurationMs: 1800, holdDurationMs: 0);

        double fastPeak = 1.0;
        double slowPeak = 1.0;
        for (var frame = 0; frame < 10; frame++)
        {
            fastPeak = fast.Update([0.0f], deltaTimeMs: 16, fallDurationMs: 300, holdDurationMs: 0)[0];
            slowPeak = slow.Update([0.0f], deltaTimeMs: 16, fallDurationMs: 1800, holdDurationMs: 0)[0];
        }

        Assert.True(fastPeak < slowPeak);
    }

    [Fact]
    public void Update_ReboundsImmediatelyWhenSignalExceedsPeak()
    {
        var tracker = new SpectrumPeakCapTracker();
        tracker.Update([0.8f], deltaTimeMs: 16, fallDurationMs: 800, holdDurationMs: 0);
        var afterFall = tracker.Update([0.2f], deltaTimeMs: 200, fallDurationMs: 800, holdDurationMs: 0)[0];
        Assert.True(afterFall < 0.8);

        var rebounded = tracker.Update([0.95f], deltaTimeMs: 16, fallDurationMs: 800, holdDurationMs: 0)[0];
        Assert.Equal(0.95, rebounded, 3);
    }
}
