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
    public double TotalMemoryBytes { get; init; }
    public double MemoryUsedBytes { get; init; }
    public double MemoryAvailableBytes { get; init; }
    public double? DiskUsagePercent { get; init; }
    public double? MotherboardTemperatureC { get; init; }
    public double? DiskTemperatureC { get; init; }
    public double? CpuFrequencyGHz { get; init; }
    public double? BatteryPercent { get; init; }
    public double? SystemVolumePercent { get; init; }
    public bool SystemVolumeMuted { get; init; }
    public IReadOnlyList<BluetoothBatterySample> BluetoothDevices { get; init; } = [];
    public double TodayUploadBytes { get; init; }
    public double TodayDownloadBytes { get; init; }
    public string LocalIpAddress { get; init; } = "--";
    public bool SensorDriverActive { get; init; }
    public string SensorStatusMessage { get; init; } = string.Empty;
    public IReadOnlyList<TopProcessSample> TopProcesses { get; init; } = [];
    public IReadOnlyList<string> AvailableDisks { get; init; } = [];
    public IReadOnlyList<string> AvailableCpuTempSensors { get; init; } = [];
    public IReadOnlyList<string> AvailableNetworkInterfaces { get; init; } = [];

    public (string Text, double? NumericValue) FormatMetric(MetricKind kind, TaskbarMonitorBarSettings? settings = null)
    {
        return FormatMetric(kind, settings, deviceId: null);
    }

    public (string Text, double? NumericValue) FormatMetric(MonitorCellConfig cell, TaskbarMonitorBarSettings? settings = null)
    {
        return FormatMetric(cell.Kind, settings, cell.DeviceId);
    }

    private (string Text, double? NumericValue) FormatMetric(MetricKind kind, TaskbarMonitorBarSettings? settings, string? deviceId)
    {
        settings ??= new TaskbarMonitorBarSettings();
        var unitSpace = settings.SeparateValueAndUnitWithSpace ? " " : string.Empty;
        var percentSuffix = settings.HidePercentSign ? string.Empty : $"{unitSpace}%";
        var totalSpeed = UploadBytesPerSec + DownloadBytesPerSec;

        return kind switch
        {
            MetricKind.NetworkUpload => (FormatSpeed(UploadBytesPerSec, settings), UploadBytesPerSec),
            MetricKind.NetworkDownload => (FormatSpeed(DownloadBytesPerSec, settings), DownloadBytesPerSec),
            MetricKind.NetworkTotal => (FormatSpeed(totalSpeed, settings), totalSpeed),
            MetricKind.CpuUsage => (FormatUsage(CpuUsagePercent, percentSuffix), CpuUsagePercent),
            MetricKind.GpuUsage => (FormatNullableUsage(GpuUsagePercent, percentSuffix), GpuUsagePercent),
            MetricKind.CpuTemperature => (FormatTemperature(CpuTemperatureC, unitSpace), CpuTemperatureC),
            MetricKind.GpuTemperature => (FormatTemperature(GpuTemperatureC, unitSpace), GpuTemperatureC),
            MetricKind.MemoryUsage => FormatMemory(settings, percentSuffix),
            MetricKind.DiskUsage => (FormatNullableUsage(DiskUsagePercent, percentSuffix), DiskUsagePercent),
            MetricKind.MotherboardTemperature => (FormatTemperature(MotherboardTemperatureC, unitSpace), MotherboardTemperatureC),
            MetricKind.DiskTemperature => (FormatTemperature(DiskTemperatureC, unitSpace), DiskTemperatureC),
            MetricKind.CpuFrequency => (FormatFrequency(CpuFrequencyGHz, unitSpace), CpuFrequencyGHz),
            MetricKind.TodayTraffic => (ByteRateFormatter.FormatDataSize(TodayUploadBytes + TodayDownloadBytes, unitSpace), TodayUploadBytes + TodayDownloadBytes),
            MetricKind.BatteryPercentage => BatteryPercent.HasValue ? (FormatUsage(BatteryPercent.Value, percentSuffix), BatteryPercent) : ("AC", null),
            MetricKind.SystemVolume => FormatSystemVolume(percentSuffix),
            MetricKind.BluetoothBattery => FormatBluetoothBattery(deviceId, percentSuffix),
            _ => ("--", null),
        };
    }

    public string GetMetricSampleText(MetricKind kind, TaskbarMonitorBarSettings settings)
    {
        var unitSpace = settings.SeparateValueAndUnitWithSpace ? " " : string.Empty;
        var percentSuffix = settings.HidePercentSign ? string.Empty : $"{unitSpace}%";
        if (kind is MetricKind.NetworkUpload or MetricKind.NetworkDownload or MetricKind.NetworkTotal)
        {
            var digits = new string('8', Math.Clamp(settings.SpeedDigits, 1, 10));
            var hideUnit = settings.HideSpeedUnit && settings.SpeedScale != SpeedUnitScale.Auto;
            var sample = settings.SpeedShortMode
                ? hideUnit ? $"{digits}." : $"{digits}.M/s"
                : hideUnit ? $"{digits}.8" : $"{digits}.8MB/s";
            if (!hideUnit && settings.SeparateValueAndUnitWithSpace)
            {
                sample = sample.Insert(sample.IndexOf('M'), " ");
            }

            if (settings.SpeedShortMode && settings.SpeedUnit == SpeedUnitKind.BitsPerSecond && !hideUnit)
            {
                sample += "b";
            }

            return sample;
        }

        return kind switch
        {
            MetricKind.MemoryUsage when settings.MemoryDisplay == MemoryDisplayMode.Used =>
                ByteRateFormatter.FormatDataSize(TotalMemoryBytes > 0 ? TotalMemoryBytes : 16.0 * 1024 * 1024 * 1024, unitSpace),
            MetricKind.MemoryUsage when settings.MemoryDisplay == MemoryDisplayMode.Available =>
                ByteRateFormatter.FormatDataSize(TotalMemoryBytes > 0 ? TotalMemoryBytes : 16.0 * 1024 * 1024 * 1024, unitSpace),
            MetricKind.CpuUsage or MetricKind.GpuUsage or MetricKind.MemoryUsage or MetricKind.DiskUsage or MetricKind.BatteryPercentage or MetricKind.SystemVolume or MetricKind.BluetoothBattery => $"100{percentSuffix}",
            MetricKind.CpuTemperature or MetricKind.GpuTemperature or MetricKind.MotherboardTemperature or MetricKind.DiskTemperature => $"99{unitSpace}°C",
            MetricKind.CpuFrequency => $"9.99{unitSpace}GHz",
            MetricKind.TodayTraffic => $"999.99{unitSpace}MB",
            _ => "----",
        };
    }

    public double? GetGraphPercent(MetricKind kind, TaskbarMonitorBarSettings settings)
    {
        return GetGraphPercent(kind, settings, deviceId: null);
    }

    public double? GetGraphPercent(MonitorCellConfig cell, TaskbarMonitorBarSettings settings)
    {
        return GetGraphPercent(cell.Kind, settings, cell.DeviceId);
    }

    private double? GetGraphPercent(MetricKind kind, TaskbarMonitorBarSettings settings, string? deviceId)
    {
        if (kind is MetricKind.NetworkUpload or MetricKind.NetworkDownload or MetricKind.NetworkTotal)
        {
            var maxBytes = Math.Max(1, settings.NetworkGraphMaxValue) *
                           (settings.NetworkGraphMaxValueInMb ? 1024.0 * 1024.0 : 1024.0);
            var value = kind switch
            {
                MetricKind.NetworkUpload => UploadBytesPerSec,
                MetricKind.NetworkDownload => DownloadBytesPerSec,
                _ => UploadBytesPerSec + DownloadBytesPerSec,
            };
            return Math.Clamp(value * 100.0 / maxBytes, 0, 100);
        }

        var valuePercent = kind switch
        {
            MetricKind.CpuUsage => CpuUsagePercent,
            MetricKind.GpuUsage => GpuUsagePercent,
            MetricKind.MemoryUsage => MemoryUsagePercent,
            MetricKind.DiskUsage => DiskUsagePercent,
            MetricKind.CpuTemperature => CpuTemperatureC,
            MetricKind.GpuTemperature => GpuTemperatureC,
            MetricKind.MotherboardTemperature => MotherboardTemperatureC,
            MetricKind.DiskTemperature => DiskTemperatureC,
            MetricKind.BatteryPercentage => BatteryPercent,
            MetricKind.SystemVolume => SystemVolumeMuted ? 0 : SystemVolumePercent,
            MetricKind.BluetoothBattery => ResolveBluetoothBattery(deviceId),
            _ => null,
        };
        return valuePercent.HasValue ? Math.Clamp(valuePercent.Value, 0, 100) : null;
    }

    private (string Text, double? NumericValue) FormatSystemVolume(string percentSuffix)
    {
        if (SystemVolumeMuted)
        {
            return ("静音", 0);
        }

        return SystemVolumePercent.HasValue
            ? (FormatUsage(SystemVolumePercent.Value, percentSuffix), SystemVolumePercent)
            : ($"--{percentSuffix}", null);
    }

    private (string Text, double? NumericValue) FormatBluetoothBattery(string? deviceId, string percentSuffix)
    {
        var percent = ResolveBluetoothBattery(deviceId);
        return percent.HasValue
            ? (FormatUsage(percent.Value, percentSuffix), percent)
            : ($"--{percentSuffix}", null);
    }

    private double? ResolveBluetoothBattery(string? deviceId)
    {
        if (BluetoothDevices.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            var exact = BluetoothDevices.FirstOrDefault(device =>
                string.Equals(device.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
            return exact?.BatteryPercent;
        }

        return BluetoothDevices[0].BatteryPercent;
    }

    public (string Text, double? NumericValue) FormatMetric(MetricKind kind) => FormatMetric(kind, null);

    private (string Text, double? NumericValue) FormatMemory(TaskbarMonitorBarSettings settings, string percentSuffix)
    {
        var unitSpace = settings.SeparateValueAndUnitWithSpace ? " " : string.Empty;
        return settings.MemoryDisplay switch
        {
            MemoryDisplayMode.Used => (ByteRateFormatter.FormatDataSize(MemoryUsedBytes, unitSpace), MemoryUsagePercent),
            MemoryDisplayMode.Available => (ByteRateFormatter.FormatDataSize(MemoryAvailableBytes, unitSpace), MemoryUsagePercent),
            _ => (FormatUsage(MemoryUsagePercent, percentSuffix), MemoryUsagePercent),
        };
    }

    private static string FormatSpeed(double bytesPerSecond, TaskbarMonitorBarSettings settings) =>
        ByteRateFormatter.Format(
            bytesPerSecond,
            settings.SpeedUnit,
            settings.SpeedScale,
            settings.SeparateValueAndUnitWithSpace ? " " : string.Empty,
            settings.SpeedShortMode,
            settings.HideSpeedUnit);

    private static string FormatUsage(double value, string suffix) => $"{Math.Round(value):0}{suffix}";

    private static string FormatNullableUsage(double? value, string suffix) =>
        value.HasValue ? FormatUsage(value.Value, suffix) : $"--{suffix}";

    private static string FormatTemperature(double? value, string unitSpace) =>
        value.HasValue && value.Value > 0 ? $"{Math.Round(value.Value):0}{unitSpace}°C" : $"--{unitSpace}°C";

    private static string FormatFrequency(double? value, string unitSpace) =>
        value.HasValue && value.Value >= 0 ? $"{value.Value:0.00}{unitSpace}GHz" : $"--{unitSpace}GHz";
}

public static class ByteRateFormatter
{
    public static string Format(
        double bytesPerSecond,
        SpeedUnitKind unitKind = SpeedUnitKind.BytesPerSecond,
        SpeedUnitScale scale = SpeedUnitScale.Auto,
        string space = " ",
        bool shortMode = false,
        bool hideUnit = false)
    {
        var isBits = unitKind == SpeedUnitKind.BitsPerSecond;
        var value = Math.Max(0, bytesPerSecond) * (isBits ? 8.0 : 1.0);
        string valueText;
        string unitText;

        if (scale == SpeedUnitScale.FixedKB)
        {
            var kilobytes = value / 1024.0;
            valueText = shortMode
                ? kilobytes < 10 ? $"{kilobytes:0.0}" : $"{kilobytes:0}"
                : kilobytes < 10 ? $"{kilobytes:0.00}" : $"{kilobytes:0.0}";
            unitText = shortMode ? "K" : "KB";
        }
        else if (scale == SpeedUnitScale.FixedMB)
        {
            var megabytes = value / (1024.0 * 1024.0);
            valueText = shortMode ? $"{megabytes:0.0}" : $"{megabytes:0.00}";
            unitText = shortMode ? "M" : "MB";
        }
        else
        {
            hideUnit = false;
            if (value < 1024 * 10)
            {
                valueText = shortMode ? $"{value / 1024.0:0.0}" : $"{value / 1024.0:0.00}";
                unitText = shortMode ? "K" : "KB";
            }
            else if (value < 1024 * 1000)
            {
                valueText = shortMode ? $"{value / 1024.0:0}" : $"{value / 1024.0:0.0}";
                unitText = shortMode ? "K" : "KB";
            }
            else if (value < 1024.0 * 1024.0 * 1000.0)
            {
                valueText = shortMode ? $"{value / (1024.0 * 1024.0):0.0}" : $"{value / (1024.0 * 1024.0):0.00}";
                unitText = shortMode ? "M" : "MB";
            }
            else
            {
                valueText = $"{value / (1024.0 * 1024.0 * 1024.0):0.00}";
                unitText = shortMode ? "G" : "GB";
            }
        }

        if (hideUnit)
        {
            return valueText;
        }

        if (isBits)
        {
            unitText = shortMode ? unitText + "b" : unitText.Replace("B", "b", StringComparison.Ordinal);
        }

        return $"{valueText}{space}{unitText}/s";
    }

    public static string FormatDataSize(double bytes, string space = " ")
    {
        var value = Math.Max(0, bytes);
        const double kilobyte = 1024.0;
        const double megabyte = kilobyte * 1024.0;
        const double gigabyte = megabyte * 1024.0;
        const double terabyte = gigabyte * 1024.0;
        if (value < kilobyte * 10)
        {
            return $"{value / kilobyte:0.00}{space}KB";
        }

        if (value < megabyte)
        {
            return $"{value / kilobyte:0.0}{space}KB";
        }

        if (value < gigabyte)
        {
            return $"{value / megabyte:0.00}{space}MB";
        }

        if (value < terabyte)
        {
            return $"{value / gigabyte:0.00}{space}GB";
        }

        return $"{value / terabyte:0.00}{space}TB";
    }
}
