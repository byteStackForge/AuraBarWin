using AuraBarWin.Core.Settings;

namespace AuraBarWin.Core.Theme;

public sealed record ResolvedThemeState(
    bool SystemUsesLightTheme,
    bool AppsUseLightTheme,
    bool AccentOnTitleBars,
    bool AccentOnTaskbar,
    bool ColorFilterEnabled);

public static class ThemeScheduleResolver
{
    public static bool IsLightTime(TimeOnly now, TimeOnly lightStart, TimeOnly darkStart)
    {
        if (lightStart == darkStart)
        {
            return true;
        }

        if (lightStart < darkStart)
        {
            return now >= lightStart && now < darkStart;
        }

        return now >= lightStart || now < darkStart;
    }

    public static ResolvedThemeState Resolve(ThemeSwitchSettings settings, TimeOnly localNow)
    {
        var lightStart = new TimeOnly(Math.Clamp(settings.LightStartHour, 0, 23), Math.Clamp(settings.LightStartMinute, 0, 59));
        var darkStart = new TimeOnly(Math.Clamp(settings.DarkStartHour, 0, 23), Math.Clamp(settings.DarkStartMinute, 0, 59));
        var scheduledIsLight = IsLightTime(localNow, lightStart, darkStart);

        var systemLight = settings.WindowsMode switch
        {
            ThemeModePolicy.AlwaysLight => true,
            ThemeModePolicy.AlwaysDark => false,
            _ => scheduledIsLight,
        };

        var appsLight = settings.AppMode switch
        {
            AppThemeModePolicy.AlwaysLight => true,
            AppThemeModePolicy.AlwaysDark => false,
            AppThemeModePolicy.Scheduled => scheduledIsLight,
            _ => systemLight,
        };

        var taskbarAccent = settings.AccentColorOnTaskbarInDarkMode && !systemLight;
        return new ResolvedThemeState(
            systemLight,
            appsLight,
            settings.AccentColorOnTitleBars,
            taskbarAccent,
            settings.ColorFilterEnabled);
    }
}
