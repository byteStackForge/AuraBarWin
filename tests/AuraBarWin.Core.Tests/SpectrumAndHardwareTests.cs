using AuraBarWin.Core.Audio;
using AuraBarWin.Core.Monitoring;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class SpectrumAndHardwareTests
{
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

        var activeBands = analyzer.ProcessSamples(sine, sensitivity: 1.0, attackFactor: 0.85, decayFactor: 0.5, idleSuspendMs: 1000, nowUtc: start);
        Assert.Equal(32, activeBands.Length);
        Assert.False(analyzer.IsSilentSuspended);
        Assert.Contains(activeBands, value => value > 0.1f);

        var silence = new float[512];
        analyzer.ProcessSamples(silence, sensitivity: 1.0, attackFactor: 0.85, decayFactor: 0.5, idleSuspendMs: 1000, nowUtc: start.AddMilliseconds(100));
        Assert.False(analyzer.IsSilentSuspended);

        var suspendedBands = analyzer.ProcessSamples(silence, sensitivity: 1.0, attackFactor: 0.85, decayFactor: 0.5, idleSuspendMs: 1000, nowUtc: start.AddMilliseconds(1200));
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
}
