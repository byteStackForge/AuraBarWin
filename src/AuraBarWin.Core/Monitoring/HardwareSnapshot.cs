namespace AuraBarWin.Core.Monitoring;

public sealed record TopProcessSample(int ProcessId, string Name, double CpuPercent, double MemoryMb);

public sealed record HardwareSnapshot
{
    public double UploadBytesPerSec { get; init; }
    public double DownloadBytesPerSec { get; init; }
    public double CpuUsagePercent { get; init; }
    public double? GpuUsagePercent { get; init; }
    public double? CpuTemperatureC { get; init; }
    public double? GpuTemperatureC { get; init; }
    public double MemoryUsagePercent { get; init; }
    public double? DiskUsagePercent { get; init; }
    public double? MotherboardTemperatureC { get; init; }
    public double? DiskTemperatureC { get; init; }
    public double? CpuFrequencyGHz { get; init; }
    public double? BatteryPercent { get; init; }
    public string LocalIpAddress { get; init; } = "--";
    public bool SensorDriverActive { get; init; }
    public IReadOnlyList<TopProcessSample> TopProcesses { get; init; } = [];

    public (string Text, double? NumericValue) FormatMetric(MetricKind kind)
    {
        return kind switch
        {
            MetricKind.NetworkUpload => (ByteRateFormatter.Format(UploadBytesPerSec), UploadBytesPerSec),
            MetricKind.NetworkDownload => (ByteRateFormatter.Format(DownloadBytesPerSec), DownloadBytesPerSec),
            MetricKind.CpuUsage => ($"{Math.Round(CpuUsagePercent),2:0} %", CpuUsagePercent),
            MetricKind.GpuUsage => GpuUsagePercent.HasValue ? ($"{Math.Round(GpuUsagePercent.Value),2:0} %", GpuUsagePercent) : ("-- %", null),
            MetricKind.CpuTemperature => CpuTemperatureC.HasValue ? ($"{Math.Round(CpuTemperatureC.Value):0} °C", CpuTemperatureC) : ("-- °C", null),
            MetricKind.GpuTemperature => GpuTemperatureC.HasValue ? ($"{Math.Round(GpuTemperatureC.Value):0} °C", GpuTemperatureC) : ("-- °C", null),
            MetricKind.MemoryUsage => ($"{Math.Round(MemoryUsagePercent),2:0} %", MemoryUsagePercent),
            MetricKind.DiskUsage => DiskUsagePercent.HasValue ? ($"{Math.Round(DiskUsagePercent.Value),2:0} %", DiskUsagePercent) : ("0 %", 0),
            MetricKind.MotherboardTemperature => MotherboardTemperatureC.HasValue ? ($"{Math.Round(MotherboardTemperatureC.Value):0} °C", MotherboardTemperatureC) : ("-- °C", null),
            MetricKind.DiskTemperature => DiskTemperatureC.HasValue ? ($"{Math.Round(DiskTemperatureC.Value):0} °C", DiskTemperatureC) : ("-- °C", null),
            MetricKind.CpuFrequency => CpuFrequencyGHz.HasValue ? ($"{CpuFrequencyGHz.Value:0.00} GHz", CpuFrequencyGHz) : ("-- GHz", null),
            MetricKind.BatteryPercentage => BatteryPercent.HasValue ? ($"{Math.Round(BatteryPercent.Value):0} %", BatteryPercent) : ("AC", null),
            _ => ("--", null),
        };
    }
}

public static class ByteRateFormatter
{
    public static string Format(double bytesPerSecond)
    {
        var value = Math.Max(0, bytesPerSecond);
        if (value < 1024)
        {
            return $"{value,5:0.0} B/s";
        }

        var kb = value / 1024.0;
        if (kb < 1024)
        {
            return $"{kb,5:0.0} KB/s";
        }

        var mb = kb / 1024.0;
        if (mb < 1024)
        {
            return $"{mb,5:0.0} MB/s";
        }

        var gb = mb / 1024.0;
        return $"{gb,5:0.00} GB/s";
    }
}
