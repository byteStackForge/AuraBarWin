using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Settings;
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

    [Fact]
    public void ShellVisibility_KeepsClosingMenuActiveUntilWindowActuallyHides()
    {
        Assert.True(TaskbarShellStatePolicy.ResolveShellExperienceOpen(isVisible: true, isForeground: false));
        Assert.False(TaskbarShellStatePolicy.ResolveShellExperienceOpen(isVisible: false, isForeground: true));
        Assert.True(TaskbarShellStatePolicy.ResolveShellExperienceOpen(isVisible: null, isForeground: true));
        Assert.False(TaskbarShellStatePolicy.ResolveShellExperienceOpen(isVisible: null, isForeground: false));
    }

    [Fact]
    public void ClearTransition_DoesNotRewriteUnchangedTransparentAppearance()
    {
        Assert.False(TaskbarShellStatePolicy.ShouldInvalidateAppliedStates(true, TaskbarAccentMode.Clear));
        Assert.True(TaskbarShellStatePolicy.ShouldInvalidateAppliedStates(true, TaskbarAccentMode.Opaque));
        Assert.False(TaskbarShellStatePolicy.ShouldInvalidateAppliedStates(false, TaskbarAccentMode.Opaque));
    }
}
