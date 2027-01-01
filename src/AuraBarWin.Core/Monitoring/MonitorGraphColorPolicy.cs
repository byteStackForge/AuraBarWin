using AuraBarWin.Core.Settings;

namespace AuraBarWin.Core.Monitoring;

public static class MonitorGraphColorPolicy
{
    public static string ResolveColorHex(
        double? percent,
        TaskbarMonitorBarSettings settings,
        string? systemAccentRgbHex = null)
    {
        var baseHex = settings.GraphFollowSystemAccent && !string.IsNullOrWhiteSpace(systemAccentRgbHex)
            ? systemAccentRgbHex
            : settings.GraphColorHex;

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
