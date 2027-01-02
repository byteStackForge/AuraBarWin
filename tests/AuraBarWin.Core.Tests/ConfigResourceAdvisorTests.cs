using AuraBarWin.Core.Diagnostics;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class ConfigResourceAdvisorTests
{
    [Fact]
    public void Analyze_FlagsHighCostSpectrumAndMonitorSettings()
    {
        var snapshot = PortableSettingsSnapshot.CreateDefault() with
        {
            AudioSpectrum = new AudioSpectrumSettings
            {
                Enabled = true,
                FadeOutOnIdle = false,
                BarCount = 260,
                FftBufferSize = 16384,
                ShowPeakCaps = true,
            },
            MonitorBar = new TaskbarMonitorBarSettings
            {
                Enabled = true,
                SamplingIntervalMs = 250,
                GraphType = MonitorGraphType.Scrolling,
                ShowUsageGraph = true,
            },
        };

        var report = ConfigResourceAdvisor.Analyze(snapshot);

        Assert.Equal(ResourceImpactLevel.High, report.OverallLevel);
        Assert.True(report.CostItems.Count(item => item.Level == ResourceImpactLevel.High) >= 4);
        Assert.Contains(report.CostItems, item => item.ModuleId == "Spectrum" && item.FeatureTitle.Contains("静音时淡出并休眠"));
        Assert.Contains(report.CostItems, item => item.ModuleId == "Monitor" && item.FeatureTitle.Contains("250ms"));
        Assert.All(report.CostItems, item => Assert.False(string.IsNullOrWhiteSpace(item.TargetControlKey)));
        Assert.Equal("spectrum.fade.idle", report.CostItems.Single(item => item.FeatureTitle.Contains("静音时淡出并休眠")).TargetControlKey);
        Assert.Equal("monitor.interval", report.CostItems.Single(item => item.FeatureTitle.Contains("250ms")).TargetControlKey);
        Assert.InRange(report.ModuleShares.Sum(share => share.Percentage), 99.0, 101.0);
    }

    [Fact]
    public void Analyze_ReportsLowImpactWhenHeavyModulesDisabled()
    {
        var snapshot = PortableSettingsSnapshot.CreateDefault() with
        {
            AudioSpectrum = new AudioSpectrumSettings { Enabled = false },
            MonitorBar = new TaskbarMonitorBarSettings { Enabled = false },
            TaskbarAppearance = new TaskbarAppearanceSettings { Enabled = true, NormalState = TaskbarAccentMode.Clear },
            TaskbarIcons = new TaskbarIconSettings { DynamicCentering = false },
            ThemeSwitch = new ThemeSwitchSettings { Enabled = false },
        };

        var report = ConfigResourceAdvisor.Analyze(snapshot, measuredCpuPercent: 0.2, measuredMemoryMb: 55.0);

        Assert.Equal(ResourceImpactLevel.Low, report.OverallLevel);
        Assert.Empty(report.CostItems);
        Assert.Contains("0.20%", report.OverallSummary);
        Assert.Contains("55.0 MB", report.OverallSummary);
    }
}
