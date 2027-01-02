using AuraBarWin.Core.Optimization;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Theme;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class ThemeAndOptimizationTests
{
    [Fact]
    public void ThemeScheduleResolver_HandlesDaytimeNighttimeAndAccentRules()
    {
        var settings = new ThemeSwitchSettings
        {
            WindowsMode = ThemeModePolicy.Scheduled,
            AppMode = AppThemeModePolicy.FollowWindows,
            LightStartHour = 7,
            DarkStartHour = 19,
            AccentColorOnTitleBars = true,
            AccentColorOnTaskbarInDarkMode = true,
            ColorFilterEnabled = false,
        };

        var noon = ThemeScheduleResolver.Resolve(settings, new TimeOnly(12, 0));
        Assert.True(noon.SystemUsesLightTheme);
        Assert.True(noon.AppsUseLightTheme);
        Assert.True(noon.AccentOnTitleBars);
        Assert.False(noon.AccentOnTaskbar);

        var night = ThemeScheduleResolver.Resolve(settings, new TimeOnly(21, 30));
        Assert.False(night.SystemUsesLightTheme);
        Assert.False(night.AppsUseLightTheme);
        Assert.True(night.AccentOnTaskbar);
    }

    [Fact]
    public void SystemTweakCatalog_HasUniqueIdsAndCoversKeyOptimizations()
    {
        var ids = SystemTweakCatalog.AllTweaks.Select(item => item.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Contains("disable-wsearch", ids);
        Assert.Contains("disable-sysmain", ids);
        Assert.Contains("enable-ssd-trim", ids);
        Assert.Contains("unlock-netplwiz-autologon", ids);
        Assert.Contains("show-taskbar-seconds", ids);
        Assert.Contains("disable-windows-update", ids);
        Assert.False(SystemTweakCatalog.AllTweaks.Single(item => item.Id == "disable-windows-update").IsRecommended);
        Assert.True(SystemTweakCatalog.AllTweaks.Single(item => item.Id == "disable-windows-update").CautionWarning);
        Assert.All(SystemTweakCatalog.AllTweaks, item => Assert.False(string.IsNullOrWhiteSpace(item.SystemDetailsZh)));

        var recommended = SystemTweakCatalog.AllTweaks.Where(item => item.IsRecommended).Select(item => item.Id).ToHashSet();
        var expected = new HashSet<string>
        {
            "disable-defrag-task",
            "enable-ssd-trim",
            "enable-fast-startup",
            "disable-onedrive",
            "fast-shutdown",
            "show-taskbar-seconds",
            "unlock-netplwiz-autologon",
            "show-file-extensions",
            "explorer-open-this-pc",
            "disable-start-bing-search",
            "disable-windows-ads",
            "disable-sticky-keys-prompt",
            "enable-long-paths",
            "disable-update-auto-restart",
        };
        Assert.Equal(expected, recommended);
        Assert.Equal("enable-fast-startup", SystemTweakCatalog.AllTweaks.Single(item => item.Id == "disable-hibernation").MutuallyExclusiveTweakId);
        Assert.Equal("disable-hibernation", SystemTweakCatalog.AllTweaks.Single(item => item.Id == "enable-fast-startup").MutuallyExclusiveTweakId);
    }

    [Fact]
    public void OptimizationPlanner_ExpandsMutualExclusionsAndOrdersDisableBeforeEnable()
    {
        var states = SystemTweakCatalog.AllTweaks
            .Select(definition => new SystemTweakState(definition, definition.Id == "disable-hibernation", string.Empty))
            .ToList();
        var desired = new[]
        {
            new SystemTweakPresetChange("enable-fast-startup", true),
        };

        var changes = SystemOptimizationPlanner.GetRequiredChanges(states, desired);

        Assert.Equal(2, changes.Count);
        Assert.Equal(new SystemTweakPresetChange("disable-hibernation", false), changes[0]);
        Assert.Equal(new SystemTweakPresetChange("enable-fast-startup", true), changes[1]);
    }

    [Fact]
    public void OptimizationPlanner_IgnoresUnknownIdsAndUnchangedStates()
    {
        var states = SystemTweakCatalog.AllTweaks
            .Select(definition => new SystemTweakState(definition, definition.Id == "show-file-extensions", string.Empty))
            .ToList();
        var desired = new[]
        {
            new SystemTweakPresetChange("show-file-extensions", true),
            new SystemTweakPresetChange("missing-tweak", true),
        };

        Assert.Empty(SystemOptimizationPlanner.GetRequiredChanges(states, desired));
        Assert.DoesNotContain(SystemOptimizationPresetCatalog.AllPresets.Single(item => item.Id == "clean-daily").Changes,
            change => change.TweakId is "disable-hibernation" or "enable-fast-startup" or "disable-windows-update" or "disable-firewall-profiles");
    }

    [Fact]
    public void OptimizationMarkerSummary_SeparatesProfileHabitsFromRealSystemState()
    {
        var states = SystemTweakCatalog.AllTweaks
            .Select(definition => new SystemTweakState(
                definition,
                definition.Id is "show-file-extensions" or "disable-hibernation",
                string.Empty))
            .ToList();
        var profileEnabledIds = new[] { "show-file-extensions", "disable-start-bing-search", "removed-future-tweak" };

        var summary = SystemOptimizationMarkerPolicy.Summarize(states, profileEnabledIds);

        Assert.Equal(2, summary.ProfileEnabledCount);
        Assert.Equal(1, summary.SystemMatchedCount);
        Assert.Equal(1, summary.PendingManualCount);

        var emptySummary = SystemOptimizationMarkerPolicy.Summarize(states, []);
        Assert.Equal(0, emptySummary.ProfileEnabledCount);
        Assert.Equal(0, emptySummary.SystemMatchedCount);
        Assert.Equal(0, emptySummary.PendingManualCount);
    }

    [Theory]
    [InlineData("NTFS DisableDeleteNotify = 0\r\nReFS DisableDeleteNotify = 1", true)]
    [InlineData("NTFS DisableDeleteNotify = 1\r\nReFS DisableDeleteNotify = 0", false)]
    [InlineData("DisableDeleteNotify = 0", true)]
    [InlineData("DisableDeleteNotify = 1", false)]
    [InlineData("unexpected", false)]
    public void TrimStatusParser_ReadsNtfsStateWithoutBeingConfusedByRefs(string output, bool expected)
    {
        Assert.Equal(expected, TrimStatusParser.IsNtfsTrimEnabled(output));
    }

    [Fact]
    public void PowerPlanParser_FindsLocalizedUltimatePlanAndActiveGuid()
    {
        const string listOutput = """
        现有电源使用方案 (* 表示活动)
        电源方案 GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (平衡) *
        电源方案 GUID: e9a42b02-d5df-448d-aa00-03f14749eb61  (卓越性能)
        """;
        const string activeOutput = "现有电源使用方案: e9a42b02-d5df-448d-aa00-03f14749eb61  (卓越性能)";

        Assert.Equal("e9a42b02-d5df-448d-aa00-03f14749eb61", PowerPlanParser.FindUltimatePerformanceGuid(listOutput));
        Assert.Equal("381b4222-f694-41f0-9685-ff5bb260df2e", PowerPlanParser.GetActiveSchemeGuid(listOutput));
        Assert.Equal("e9a42b02-d5df-448d-aa00-03f14749eb61", PowerPlanParser.GetActiveSchemeGuid(activeOutput));
    }

    [Fact]
    public void StickyKeysFlagsParser_PreservesOtherAccessibilityFlags()
    {
        Assert.False(StickyKeysFlagsParser.IsPromptDisabled("510"));
        Assert.Equal("506", StickyKeysFlagsParser.SetPromptDisabled("510", true));
        Assert.True(StickyKeysFlagsParser.IsPromptDisabled("506"));
        Assert.Equal("510", StickyKeysFlagsParser.SetPromptDisabled("506", false));
    }

    [Fact]
    public void ThemeScheduleResolver_CanFollowWindowsNightLightState()
    {
        var settings = new ThemeSwitchSettings
        {
            WindowsMode = ThemeModePolicy.Scheduled,
            AppMode = AppThemeModePolicy.FollowWindows,
            ScheduleSource = ThemeScheduleSource.FollowWindowsNightLight,
        };

        var enabled = ThemeScheduleResolver.Resolve(settings, new TimeOnly(12, 0), windowsNightLightEnabled: true);
        var disabled = ThemeScheduleResolver.Resolve(settings, new TimeOnly(12, 0), windowsNightLightEnabled: false);
        Assert.False(enabled.SystemUsesLightTheme);
        Assert.True(disabled.SystemUsesLightTheme);
    }

    [Fact]
    public void ThemeScheduleResolver_AppliesSunriseAndSunsetOffsets()
    {
        var settings = new ThemeSwitchSettings
        {
            ScheduleSource = ThemeScheduleSource.GeoCoordinates,
            Latitude = 39.9042,
            Longitude = 116.4074,
            SunriseOffsetMinutes = 30,
            SunsetOffsetMinutes = -20,
        };

        var date = new DateOnly(2027, 6, 1);
        var offset = TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalHours;
        var original = ThemeScheduleResolver.EstimateSunriseSunset(date, settings.Latitude, settings.Longitude, offset);
        var adjusted = ThemeScheduleResolver.ResolveWindowTimes(settings, date);
        Assert.Equal(original.Sunrise.AddMinutes(30), adjusted.LightStart);
        Assert.Equal(original.Sunset.AddMinutes(-20), adjusted.DarkStart);
    }
}
