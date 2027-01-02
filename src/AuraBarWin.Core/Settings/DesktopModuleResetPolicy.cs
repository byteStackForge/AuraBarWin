using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Clipboard;
using AuraBarWin.Core.Translation;

namespace AuraBarWin.Core.Settings;

public static class DesktopModuleResetPolicy
{
    public static PortableSettingsSnapshot Reset(PortableSettingsSnapshot snapshot, string moduleId)
    {
        return moduleId switch
        {
            "Taskbar" => snapshot with
            {
                TaskbarAppearance = new TaskbarAppearanceSettings(),
                SliderSteps = RemoveSliderSteps(snapshot.SliderSteps, "taskbar.", "rule."),
            },
            "Spectrum" => snapshot with
            {
                AudioSpectrum = new AudioSpectrumSettings(),
                SliderSteps = RemoveSliderSteps(snapshot.SliderSteps, "spectrum."),
            },
            "Icons" => snapshot with
            {
                TaskbarIcons = new TaskbarIconSettings(),
                SliderSteps = RemoveSliderSteps(snapshot.SliderSteps, "icons."),
            },
            "Monitor" => snapshot with
            {
                MonitorBar = new TaskbarMonitorBarSettings(),
                SliderSteps = RemoveSliderSteps(snapshot.SliderSteps, "monitor."),
            },
            "Brightness" => snapshot with
            {
                DisplayBrightness = new DisplayBrightnessSettings(),
                SliderSteps = RemoveSliderSteps(snapshot.SliderSteps, "brightness."),
            },
            "Theme" => snapshot with { ThemeSwitch = new ThemeSwitchSettings() },
            "Clipboard" => snapshot with
            {
                Clipboard = new ClipboardSettings(),
                SliderSteps = RemoveSliderSteps(snapshot.SliderSteps, "clipboard."),
            },
            "Translation" => snapshot with
            {
                Translation = new TranslationSettings(),
                SliderSteps = RemoveSliderSteps(snapshot.SliderSteps, "translation.", "trans."),
            },
            _ => throw new ArgumentException($"Unsupported desktop module: {moduleId}", nameof(moduleId)),
        };
    }

    public static PortableSettingsSnapshot RestoreModule(
        PortableSettingsSnapshot snapshot,
        PortableSettingsSnapshot profile,
        string moduleId)
    {
        return moduleId switch
        {
            "Taskbar" => snapshot with
            {
                TaskbarAppearance = profile.TaskbarAppearance,
                SliderSteps = MergeSliderSteps(snapshot.SliderSteps, profile.SliderSteps, "taskbar.", "rule."),
            },
            "Spectrum" => snapshot with
            {
                AudioSpectrum = profile.AudioSpectrum,
                SliderSteps = MergeSliderSteps(snapshot.SliderSteps, profile.SliderSteps, "spectrum."),
            },
            "Icons" => snapshot with
            {
                TaskbarIcons = profile.TaskbarIcons,
                SliderSteps = MergeSliderSteps(snapshot.SliderSteps, profile.SliderSteps, "icons."),
            },
            "Monitor" => snapshot with
            {
                MonitorBar = profile.MonitorBar,
                SliderSteps = MergeSliderSteps(snapshot.SliderSteps, profile.SliderSteps, "monitor."),
            },
            "Brightness" => snapshot with
            {
                DisplayBrightness = profile.DisplayBrightness,
                SliderSteps = MergeSliderSteps(snapshot.SliderSteps, profile.SliderSteps, "brightness."),
            },
            "Theme" => snapshot with { ThemeSwitch = profile.ThemeSwitch },
            "Clipboard" => snapshot with
            {
                Clipboard = profile.Clipboard,
                SliderSteps = MergeSliderSteps(snapshot.SliderSteps, profile.SliderSteps, "clipboard."),
            },
            "Translation" => snapshot with
            {
                Translation = profile.Translation,
                SliderSteps = MergeSliderSteps(snapshot.SliderSteps, profile.SliderSteps, "translation.", "trans."),
            },
            _ => throw new ArgumentException($"Unsupported desktop module: {moduleId}", nameof(moduleId)),
        };
    }

    private static Dictionary<string, double> MergeSliderSteps(
        IEnumerable<KeyValuePair<string, double>> currentSteps,
        IEnumerable<KeyValuePair<string, double>> profileSteps,
        params string[] prefixes)
    {
        var merged = RemoveSliderSteps(currentSteps, prefixes);
        foreach (var item in profileSteps)
        {
            if (prefixes.Any(prefix => item.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                merged[item.Key] = item.Value;
            }
        }

        return merged;
    }

    private static Dictionary<string, double> RemoveSliderSteps(
        IEnumerable<KeyValuePair<string, double>> sliderSteps,
        params string[] prefixes)
    {
        return sliderSteps
            .Where(item => !prefixes.Any(prefix => item.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
    }
}
