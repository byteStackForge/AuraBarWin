using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class DesktopModuleResetPolicyTests
{
    [Fact]
    public void ResetSpectrum_RestoresDefaultsAndPreservesOtherModules()
    {
        var original = PortableSettingsSnapshot.CreateDefault() with
        {
            TaskbarAppearance = new TaskbarAppearanceSettings { NormalOpacity = 173 },
            AudioSpectrum = new AudioSpectrumSettings { BarCount = 240, OpacityPercent = 35 },
            MonitorBar = new TaskbarMonitorBarSettings { SamplingIntervalMs = 5000 },
            SliderSteps = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                ["spectrum.width"] = 0.25,
                ["taskbar.normal.opacity"] = 5,
                ["monitor.interval"] = 500,
            },
        };

        var reset = DesktopModuleResetPolicy.Reset(original, "Spectrum");

        Assert.Equal(120, reset.AudioSpectrum.BarCount);
        Assert.Equal(80, reset.AudioSpectrum.OpacityPercent);
        Assert.Equal(173, reset.TaskbarAppearance.NormalOpacity);
        Assert.Equal(5000, reset.MonitorBar.SamplingIntervalMs);
        Assert.False(reset.SliderSteps.ContainsKey("spectrum.width"));
        Assert.Equal(5, reset.SliderSteps["taskbar.normal.opacity"]);
        Assert.Equal(500, reset.SliderSteps["monitor.interval"]);
    }

    [Fact]
    public void ResetMonitor_RestoresDefaultColumnsAndPreservesTheme()
    {
        var original = PortableSettingsSnapshot.CreateDefault() with
        {
            MonitorBar = new TaskbarMonitorBarSettings
            {
                Columns = [],
                SpeedDigits = 9,
            },
            ThemeSwitch = new ThemeSwitchSettings { DarkStartHour = 18 },
        };

        var reset = DesktopModuleResetPolicy.Reset(original, "Monitor");

        Assert.Equal(7, reset.MonitorBar.Columns.Count);
        Assert.Equal(4, reset.MonitorBar.SpeedDigits);
        Assert.Equal(18, reset.ThemeSwitch.DarkStartHour);
    }

    [Fact]
    public void RestoreModule_UsesActiveProfileValuesWithoutReplacingOtherModules()
    {
        var current = PortableSettingsSnapshot.CreateDefault() with
        {
            AudioSpectrum = new AudioSpectrumSettings { BarCount = 240 },
            TaskbarAppearance = new TaskbarAppearanceSettings { NormalOpacity = 177 },
            SliderSteps = new Dictionary<string, double> { ["spectrum.width"] = 0.5 },
        };
        var profile = PortableSettingsSnapshot.CreateDefault() with
        {
            AudioSpectrum = new AudioSpectrumSettings { BarCount = 88, OpacityPercent = 45 },
            SliderSteps = new Dictionary<string, double> { ["spectrum.width"] = 0.25 },
        };

        var restored = DesktopModuleResetPolicy.RestoreModule(current, profile, "Spectrum");

        Assert.Equal(88, restored.AudioSpectrum.BarCount);
        Assert.Equal(45, restored.AudioSpectrum.OpacityPercent);
        Assert.Equal(177, restored.TaskbarAppearance.NormalOpacity);
        Assert.Equal(0.25, restored.SliderSteps["spectrum.width"]);
    }
}
