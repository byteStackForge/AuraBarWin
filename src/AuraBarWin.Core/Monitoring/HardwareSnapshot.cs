using AuraBarWin.Core.Settings;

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
    public IReadOnlyList<string> AvailableDisks { get; init; } = [];
    public IReadOnlyList<string> AvailableCpuTempSensors { get; init; } = [];

    public (string Text, double? NumericValue) FormatMetric(MetricKind kind, TaskbarMonitorBarSettings? settings = null)
    {
        var unitSpace = settings?.SeparateValueAndUnitWithSpace ?? true ? " " : string.Empty;
        var pctSuffix = settings?.HidePercentSign == true ? string.Empty : $"{unitSpace}%";
        var speedUnit = settings?.SpeedUnit ?? SpeedUnitKind.BytesPerSecond;
        var speedScale = settings?.SpeedScale ?? SpeedUnitScale.Auto;

        return kind switch
        {
            MetricKind.NetworkUpload => (ByteRateFormatter.Format(UploadBytesPerSec, speedUnit, speedScale, unitSpace), UploadBytesPerSec),
            MetricKind.NetworkDownload => (ByteRateFormatter.Format(DownloadBytesPerSec, speedUnit, speedScale, unitSpace), DownloadBytesPerSec),
            MetricKind.CpuUsage => ($"{Math.Round(CpuUsagePercent),2:0}{pctSuffix}", CpuUsagePercent),
            MetricKind.GpuUsage => GpuUsagePercent.HasValue ? ($"{Math.Round(GpuUsagePercent.Value),2:0}{pctSuffix}", GpuUsagePercent) : ($"--{pctSuffix}", null),
            MetricKind.CpuTemperature => CpuTemperatureC.HasValue ? ($"{Math.Round(CpuTemperatureC.Value):0}{unitSpace}°C", CpuTemperatureC) : ($"--{unitSpace}°C", null),
            MetricKind.GpuTemperature => GpuTemperatureC.HasValue ? ($"{Math.Round(GpuTemperatureC.Value):0}{unitSpace}°C", GpuTemperatureC) : ($"--{unitSpace}°C", null),
            MetricKind.MemoryUsage => ($"{Math.Round(MemoryUsagePercent),2:0}{pctSuffix}", MemoryUsagePercent),
            MetricKind.DiskUsage => DiskUsagePercent.HasValue ? ($"{Math.Round(DiskUsagePercent.Value),2:0}{pctSuffix}", DiskUsagePercent) : ($"0{pctSuffix}", 0),
            MetricKind.MotherboardTemperature => MotherboardTemperatureC.HasValue ? ($"{Math.Round(MotherboardTemperatureC.Value):0}{unitSpace}°C", MotherboardTemperatureC) : ($"--{unitSpace}°C", null),
            MetricKind.DiskTemperature => DiskTemperatureC.HasValue ? ($"{Math.Round(DiskTemperatureC.Value):0}{unitSpace}°C", DiskTemperatureC) : ($"--{unitSpace}°C", null),
            MetricKind.CpuFrequency => CpuFrequencyGHz.HasValue ? ($"{CpuFrequencyGHz.Value:0.00}{unitSpace}GHz", CpuFrequencyGHz) : ($"--{unitSpace}GHz", null),
            MetricKind.BatteryPercentage => BatteryPercent.HasValue ? ($"{Math.Round(BatteryPercent.Value):0}{pctSuffix}", BatteryPercent) : ("AC", null),
            _ => ("--", null),
        };
    }

    public (string Text, double? NumericValue) FormatMetric(MetricKind kind) => FormatMetric(kind, null);
}

public static class ByteRateFormatter
{
    public static string Format(
        double bytesPerSecond,
        SpeedUnitKind unitKind = SpeedUnitKind.BytesPerSecond,
        SpeedUnitScale scale = SpeedUnitScale.Auto,
        string space = " ")
    {
        var isBits = unitKind == SpeedUnitKind.BitsPerSecond;
        var suffixChar = isBits ? "b" : "B";
        var value = Math.Max(0, bytesPerSecond) * (isBits ? 8.0 : 1.0);

        if (scale == SpeedUnitScale.FixedKB)
        {
            return $"{value / 1024.0,5:0.0}{space}K{suffixChar}/s";
        }

        if (scale == SpeedUnitScale.FixedMB)
        {
            return $"{value / (1024.0 * 1024.0),5:0.00}{space}M{suffixChar}/s";
        }

        if (value < 1024)
        {
            return $"{value,5:0.0}{space}{suffixChar}/s";
        }

        var kb = value / 1024.0;
        if (kb < 1024)
        {
            return $"{kb,5:0.0}{space}K{suffixChar}/s";
        }

        var mb = kb / 1024.0;
        if (mb < 1024)
        {
            return $"{mb,5:0.0}{space}M{suffixChar}/s";
        }

        var gb = mb / 1024.0;
        return $"{gb,5:0.00}{space}G{suffixChar}/s";
    }
}
