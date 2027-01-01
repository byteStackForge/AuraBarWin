using AuraBarWin.Core.Settings;

namespace AuraBarWin.Core.Monitoring;

public static class MonitorGraphColorPolicy
{
    public static string ResolveColorHex(
        double? percent,
        TaskbarMonitorBarSettings settings,
        string? systemAccentRgbHex = null,
        bool? followModeIsLight = null)
    {
        var followMode = settings.ResolveGraphThemeFollowMode();
        var darkAccent = !string.IsNullOrWhiteSpace(systemAccentRgbHex) ? systemAccentRgbHex : "#60A5FA";
        var baseHex = followMode switch
        {
            MonitorThemeFollowMode.FollowWindowsMode => followModeIsLight == true ? "#0067C0" : darkAccent,
            MonitorThemeFollowMode.FollowAppMode => followModeIsLight == true ? "#0067C0" : darkAccent,
            _ => settings.GraphColorHex,
        };

        if (settings.GraphThresholdColorEnabled && percent.HasValue)
        {
            var critical = Math.Max(settings.GraphWarningThreshold, settings.GraphCriticalThreshold);
            if (percent.Value >= critical)
            {
                baseHex = settings.GraphCriticalColorHex;
            }
            else if (percent.Value >= settings.GraphWarningThreshold)
            {
                baseHex = settings.GraphWarningColorHex;
            }
        }

        return ApplyOpacity(baseHex, settings.GraphOpacityPercent);
    }

    public static string ResolveBorderColorHex(
        TaskbarMonitorBarSettings settings,
        string? systemAccentRgbHex = null,
        bool? followModeIsLight = null)
    {
        if (settings.GraphBorderUseCustomColor)
        {
            return ApplyOpacity(settings.GraphBorderColorHex, settings.GraphBorderOpacityPercent);
        }

        var followHex = ResolveColorHex(null, settings, systemAccentRgbHex, followModeIsLight);
        return ApplyOpacity(followHex, settings.GraphBorderOpacityPercent);
    }

    public static string ApplyOpacity(string hex, int opacityPercent)
    {
        var rgb = NormalizeRgb(hex, "5A5A5A");
        var alpha = (byte)Math.Round(Math.Clamp(opacityPercent, 0, 100) * 255.0 / 100.0);
        return $"#{alpha:X2}{rgb}";
    }

    private static string NormalizeRgb(string? hex, string fallbackRgb)
    {
        var raw = (hex ?? string.Empty).Trim().TrimStart('#');
        if (raw.Length == 8 && raw.All(Uri.IsHexDigit))
        {
            return raw[2..].ToUpperInvariant();
        }

        if (raw.Length == 6 && raw.All(Uri.IsHexDigit))
        {
            return raw.ToUpperInvariant();
        }

        return fallbackRgb;
    }
}
