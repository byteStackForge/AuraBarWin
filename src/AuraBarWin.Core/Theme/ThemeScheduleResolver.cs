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

    public static ResolvedThemeState Resolve(ThemeSwitchSettings settings, TimeOnly localNow, bool? windowsNightLightEnabled = null)
    {
        var (lightStart, darkStart) = ResolveWindowTimes(settings, DateOnly.FromDateTime(DateTime.Now));
        var scheduledIsLight = settings.ScheduleSource == ThemeScheduleSource.FollowWindowsNightLight && windowsNightLightEnabled.HasValue
            ? !windowsNightLightEnabled.Value
            : IsLightTime(localNow, lightStart, darkStart);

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

    public static (TimeOnly LightStart, TimeOnly DarkStart) ResolveWindowTimes(ThemeSwitchSettings settings, DateOnly date)
    {
        if (settings.ScheduleSource == ThemeScheduleSource.GeoCoordinates)
        {
            var (sunrise, sunset) = EstimateSunriseSunset(date, settings.Latitude, settings.Longitude, TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalHours);
            return (sunrise.AddMinutes(settings.SunriseOffsetMinutes), sunset.AddMinutes(settings.SunsetOffsetMinutes));
        }

        var lightStart = new TimeOnly(Math.Clamp(settings.LightStartHour, 0, 23), Math.Clamp(settings.LightStartMinute, 0, 59));
        var darkStart = new TimeOnly(Math.Clamp(settings.DarkStartHour, 0, 23), Math.Clamp(settings.DarkStartMinute, 0, 59));
        return (lightStart, darkStart);
    }

    public static (TimeOnly Sunrise, TimeOnly Sunset) EstimateSunriseSunset(DateOnly date, double latitude, double longitude, double utcOffsetHours)
    {
        var dayOfYear = date.DayOfYear;
        var declRad = 23.44 * Math.PI / 180.0 * Math.Sin(2.0 * Math.PI * (284 + dayOfYear) / 365.0);
        var latRad = Math.Clamp(latitude, -66.0, 66.0) * Math.PI / 180.0;
        var cosHourAngle = Math.Clamp(-Math.Tan(latRad) * Math.Tan(declRad), -0.99, 0.99);
        var halfDayHours = Math.Acos(cosHourAngle) * 180.0 / Math.PI / 15.0;
        var solarNoonLocal = 12.0 + utcOffsetHours - (longitude / 15.0);
        var sunriseHours = Math.Clamp(solarNoonLocal - halfDayHours, 3.0, 10.0);
        var sunsetHours = Math.Clamp(solarNoonLocal + halfDayHours, 14.0, 22.0);
        return (FromDecimalHours(sunriseHours), FromDecimalHours(sunsetHours));
    }

    private static TimeOnly FromDecimalHours(double hours)
    {
        var totalMinutes = (int)Math.Round(hours * 60.0);
        var hh = Math.Clamp(totalMinutes / 60, 0, 23);
        var mm = Math.Clamp(totalMinutes % 60, 0, 59);
        return new TimeOnly(hh, mm);
    }
}
