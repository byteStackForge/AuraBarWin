using System.Globalization;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Theme;

namespace AuraBarWin.Core.Brightness;

public static class VirtualDisplayFilter
{
    private static readonly string[] VirtualKeywords =
    [
        "GameViewer",
        "Virtual Display",
        "VirtualMonitor",
        "IddSampleDriver",
        "Parsec",
        "Indirect Display",
        "Mirage Driver",
        "Spacedesk",
        "Deskreen",
        "UU Remote",
    ];

    public static bool IsLikelyVirtualDisplay(string? friendlyName, string? adapterDescription, string? devicePath = null)
    {
        foreach (var candidate in new[] { friendlyName, adapterDescription, devicePath })
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            if (VirtualKeywords.Any(keyword => candidate.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }
}

public static class BrightnessValueMapper
{
    public static byte ParseVcpCodeOrDefault(string? hex, byte fallback = 0x10)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        var cleaned = hex.Trim();
        if (cleaned.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[2..];
        }
        else if (cleaned.StartsWith('#'))
        {
            cleaned = cleaned[1..];
        }

        return byte.TryParse(cleaned, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;
    }

    public static string FormatVcpCode(byte code) => $"0x{code:X2}";

    public static int MapBrightnessToRange(int brightnessPercent, int minValue, int maxValue)
    {
        var clampedPercent = Math.Clamp(brightnessPercent, 0, 100);
        var low = Math.Clamp(Math.Min(minValue, maxValue), 0, 100);
        var high = Math.Clamp(Math.Max(minValue, maxValue), 0, 100);
        return (int)Math.Round(low + (high - low) * (clampedPercent / 100.0));
    }

    public static int ClampPercent(int value) => Math.Clamp(value, 0, 100);
}

public static class BrightnessSchedulePolicy
{
    public static int? ResolveTargetBrightness(
        DisplayBrightnessSettings settings,
        ThemeSwitchSettings themeSettings,
        DateTime localNow,
        string? monitorKey = null)
    {
        if (!settings.ScheduleEnabled || settings.ScheduleEntries.Count == 0)
        {
            return null;
        }

        var enabledEntries = settings.ScheduleEntries.Where(entry => entry.Enabled).ToList();
        if (enabledEntries.Count == 0)
        {
            return null;
        }

        var (sunrise, sunset) = ThemeScheduleResolver.ResolveWindowTimes(themeSettings, DateOnly.FromDateTime(localNow));
        var resolvedPoints = enabledEntries
            .Select(entry =>
            {
                var minutes = ResolveTriggerMinuteOfDay(entry, sunrise, sunset);
                var target = ResolveEntryBrightness(entry, settings.SchedulePerMonitor, monitorKey);
                return (Minute: minutes, Brightness: target);
            })
            .OrderBy(item => item.Minute)
            .ToList();

        var currentMinute = localNow.Hour * 60.0 + localNow.Minute + localNow.Second / 60.0;
        var prevIndex = -1;
        for (var i = 0; i < resolvedPoints.Count; i++)
        {
            if (resolvedPoints[i].Minute <= currentMinute)
            {
                prevIndex = i;
            }
        }

        var activeIndex = prevIndex >= 0 ? prevIndex : resolvedPoints.Count - 1;
        var active = resolvedPoints[activeIndex];
        if (!settings.ScheduleSmoothTransition || resolvedPoints.Count < 2)
        {
            return Math.Clamp(active.Brightness, 0, 100);
        }

        var nextIndex = (activeIndex + 1) % resolvedPoints.Count;
        var next = resolvedPoints[nextIndex];
        var startMinute = (double)active.Minute;
        var endMinute = (double)next.Minute;
        var effectiveNow = currentMinute;
        if (endMinute <= startMinute)
        {
            endMinute += 1440.0;
            if (effectiveNow < startMinute)
            {
                effectiveNow += 1440.0;
            }
        }

        var span = Math.Max(1.0, endMinute - startMinute);
        var ratio = Math.Clamp((effectiveNow - startMinute) / span, 0.0, 1.0);
        var interpolated = active.Brightness + (next.Brightness - active.Brightness) * ratio;
        return Math.Clamp((int)Math.Round(interpolated), 0, 100);
    }

    public static int ResolveTriggerMinuteOfDay(BrightnessScheduleEntry entry, TimeOnly sunrise, TimeOnly sunset)
    {
        var baseMinutes = entry.TriggerKind switch
        {
            BrightnessScheduleTriggerKind.Sunrise => sunrise.Hour * 60 + sunrise.Minute + entry.OffsetMinutes,
            BrightnessScheduleTriggerKind.Sunset => sunset.Hour * 60 + sunset.Minute + entry.OffsetMinutes,
            _ => Math.Clamp(entry.Hour, 0, 23) * 60 + Math.Clamp(entry.Minute, 0, 59),
        };

        return ((baseMinutes % 1440) + 1440) % 1440;
    }

    private static int ResolveEntryBrightness(BrightnessScheduleEntry entry, bool perMonitor, string? monitorKey)
    {
        if (perMonitor &&
            !string.IsNullOrWhiteSpace(monitorKey) &&
            entry.PerMonitorBrightness.TryGetValue(monitorKey, out var monitorValue))
        {
            return Math.Clamp(monitorValue, 0, 100);
        }

        return Math.Clamp(entry.BrightnessPercent, 0, 100);
    }
}
