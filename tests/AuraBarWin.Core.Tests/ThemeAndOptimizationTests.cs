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
}
