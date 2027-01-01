using AuraBarWin.Core.Modules;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class TaskbarRefreshTrackerTests
{
    [Fact]
    public void SameWindowMaximizeChange_TriggersImmediateAndDelayedReapply()
    {
        var tracker = new TaskbarRefreshTracker();
        Assert.True(tracker.ShouldForceReapply("browser|normal"));
        Assert.False(tracker.ShouldForceReapply("browser|normal"));

        Assert.True(tracker.ShouldForceReapply("browser|maximized"));
        Assert.False(tracker.ShouldForceReapply("browser|maximized"));
        Assert.True(tracker.ShouldForceReapply("browser|maximized"));
        Assert.False(tracker.ShouldForceReapply("browser|maximized"));
        Assert.True(tracker.ShouldForceReapply("browser|maximized"));

        Assert.False(tracker.ShouldForceReapply("browser|maximized"));
        Assert.False(tracker.ShouldForceReapply("browser|maximized"));
        Assert.False(tracker.ShouldForceReapply("browser|maximized"));
    }

    [Fact]
    public void StartMenuCloseAndSettingsInvalidation_BothForceFreshAppearance()
    {
        var tracker = new TaskbarRefreshTracker();
        Assert.True(tracker.ShouldForceReapply("StartMenuExperienceHost|open"));
        Assert.True(tracker.ShouldForceReapply("explorer|desktop"));

        tracker.Invalidate();

        Assert.True(tracker.ShouldForceReapply("explorer|desktop"));
    }
}
