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
            "disable-hibernation",
            "enable-fast-startup",
            "disable-onedrive",
            "fast-shutdown",
            "show-taskbar-seconds",
            "unlock-netplwiz-autologon",
        };
        Assert.Equal(expected, recommended);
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
