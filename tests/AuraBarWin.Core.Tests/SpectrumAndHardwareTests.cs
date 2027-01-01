using AuraBarWin.Core.Audio;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class SpectrumAndHardwareTests
{
    [Fact]
    public void SpectrumAnalyzer_UsesIndependentFrequencyBandsWithoutLowEndLockup()
    {
        var analyzer = new SpectrumAnalyzer(fftSize: 4096, barCount: 120, sampleWindowSize: 4096);
        var samples = new float[4096];
        for (var index = 0; index < samples.Length; index++)
        {
            var time = index / 48000.0;
            samples[index] = (float)(0.25 * Math.Sin(2 * Math.PI * 100 * time) +
                                     0.25 * Math.Sin(2 * Math.PI * 1000 * time) +
                                     0.25 * Math.Sin(2 * Math.PI * 5000 * time));
        }

        var bands = analyzer.ProcessSamples(
            samples,
            sensitivity: 35,
            attackFactor: 0,
            decayFactor: 0,
            idleSuspendMs: 1000,
            nowUtc: DateTimeOffset.UtcNow,
            sampleRate: 48000,
            minFrequency: 29.135,
            maxFrequency: 18799);

        Assert.Equal(120, bands.Length);
        Assert.Contains(bands, value => value > 0.1);
        Assert.False(bands.Take(40).All(value => value >= 0.99));
        Assert.Contains(bands, value => value < 0.1);
    }

    [Fact]
    public void SpectrumAnalyzer_DetectsSignalAndSuspendsAfterSilenceWindow()
    {
        var analyzer = new SpectrumAnalyzer(fftSize: 512, barCount: 32);
        var start = DateTimeOffset.UtcNow;

        var sine = new float[512];
        for (var i = 0; i < sine.Length; i++)
        {
            sine[i] = MathF.Sin(2f * MathF.PI * 16f * i / sine.Length) * 0.8f;
        }

        var activeBands = analyzer.ProcessSamples(sine, sensitivity: 35.0, attackFactor: 0.85, decayFactor: 0.5, idleSuspendMs: 1000, nowUtc: start);
        Assert.Equal(32, activeBands.Length);
        Assert.False(analyzer.IsSilentSuspended);
        Assert.Contains(activeBands, value => value > 0.1f);

        var silence = new float[512];
        analyzer.ProcessSamples(silence, sensitivity: 35.0, attackFactor: 0.85, decayFactor: 0.5, idleSuspendMs: 1000, nowUtc: start.AddMilliseconds(100));
        Assert.False(analyzer.IsSilentSuspended);

        var suspendedBands = analyzer.ProcessSamples(silence, sensitivity: 35.0, attackFactor: 0.85, decayFactor: 0.5, idleSuspendMs: 1000, nowUtc: start.AddMilliseconds(1200));
        Assert.True(analyzer.IsSilentSuspended);
        Assert.All(suspendedBands, value => Assert.Equal(0f, value));
    }

    [Fact]
    public void ByteRateFormatterAndHardwareSnapshot_FormatAllMetricsCleanly()
    {
        Assert.Contains("KB/s", ByteRateFormatter.Format(184.1 * 1024));
        Assert.Contains("MB/s", ByteRateFormatter.Format(12.5 * 1024 * 1024));

        var snapshot = new HardwareSnapshot
        {
            UploadBytesPerSec = 184.1 * 1024,
            DownloadBytesPerSec = 182.9 * 1024,
            CpuUsagePercent = 4,
            GpuUsagePercent = 3,
            CpuTemperatureC = 33,
            GpuTemperatureC = 51,
            MemoryUsagePercent = 25,
            DiskUsagePercent = 0,
            MotherboardTemperatureC = 23,
            DiskTemperatureC = 37,
            CpuFrequencyGHz = 1.01,
        };

        Assert.Equal("33 °C", snapshot.FormatMetric(MetricKind.CpuTemperature).Text);
        Assert.Equal("1.01 GHz", snapshot.FormatMetric(MetricKind.CpuFrequency).Text);
        Assert.Equal("25 %", snapshot.FormatMetric(MetricKind.MemoryUsage).Text.Trim());
    }

    [Fact]
    public void HardwareSnapshot_UsesStableSamplesAndSupportsOriginalMetrics()
    {
        var settings = new TaskbarMonitorBarSettings
        {
            MemoryDisplay = MemoryDisplayMode.Used,
            SpeedDigits = 5,
            HideSpeedUnit = true,
            SpeedScale = SpeedUnitScale.FixedKB,
        };
        var first = new HardwareSnapshot
        {
            UploadBytesPerSec = 1024,
            DownloadBytesPerSec = 2048,
            TotalMemoryBytes = 16.0 * 1024 * 1024 * 1024,
            MemoryUsedBytes = 8.0 * 1024 * 1024 * 1024,
            MemoryUsagePercent = 50,
            TodayUploadBytes = 512 * 1024 * 1024,
            TodayDownloadBytes = 512 * 1024 * 1024,
        };
        var second = first with { UploadBytesPerSec = 100 * 1024 * 1024, CpuUsagePercent = 1 };

        Assert.Equal(first.GetMetricSampleText(MetricKind.NetworkUpload, settings), second.GetMetricSampleText(MetricKind.NetworkUpload, settings));
        Assert.Equal(first.GetMetricSampleText(MetricKind.CpuUsage, settings), second.GetMetricSampleText(MetricKind.CpuUsage, settings));
        Assert.Equal("3.00", first.FormatMetric(MetricKind.NetworkTotal, settings).Text);
        Assert.Equal("8.00 GB", first.FormatMetric(MetricKind.MemoryUsage, settings).Text);
        Assert.Equal("1.00 GB", first.FormatMetric(MetricKind.TodayTraffic, settings).Text);
        Assert.Equal("1.00", ByteRateFormatter.Format(1024, scale: SpeedUnitScale.FixedKB, hideUnit: true));
    }

    [Fact]
    public void PortableDefaults_KeepDynamicTaskbarClearAndSpectrumLowLatency()
    {
        var defaults = PortableSettingsSnapshot.CreateDefault();

        Assert.Equal(2, defaults.CompatibilityRevision);
        Assert.Equal(TaskbarAccentMode.Clear, defaults.TaskbarAppearance.MaximizedWindow.Mode);
        Assert.Equal(TaskbarAccentMode.Clear, defaults.TaskbarAppearance.StartMenuOpen.Mode);
        Assert.Equal(TaskbarAccentMode.Clear, defaults.TaskbarAppearance.SearchOpen.Mode);
        Assert.Equal(TaskbarAccentMode.Clear, defaults.TaskbarAppearance.TaskViewOpen.Mode);
        Assert.Equal(2048, defaults.AudioSpectrum.FftSize);
        Assert.True(defaults.AudioSpectrum.ShowIdleBars);
        Assert.Equal(0, defaults.AudioSpectrum.AverageSize);
        Assert.Equal(0, defaults.AudioSpectrum.AttackMs);
        Assert.Equal(62.5, defaults.AudioSpectrum.DecayMs);
    }

    [Fact]
    public void LegacyPortableSnapshotWithoutRevision_IsDetectedForMigration()
    {
        var legacy = System.Text.Json.JsonSerializer.Deserialize<PortableSettingsSnapshot>(
            "{}",
            SettingsTransferDocument.SerializerOptions);

        Assert.NotNull(legacy);
        Assert.Equal(0, legacy.CompatibilityRevision);
    }
}
