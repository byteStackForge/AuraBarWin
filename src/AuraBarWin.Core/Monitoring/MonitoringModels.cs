namespace AuraBarWin.Core.Monitoring;

public enum MetricKind
{
    NetworkUpload,
    NetworkDownload,
    NetworkTotal,
    CpuUsage,
    GpuUsage,
    CpuTemperature,
    GpuTemperature,
    MemoryUsage,
    DiskUsage,
    MotherboardTemperature,
    DiskTemperature,
    CpuFrequency,
    TodayTraffic,
    BatteryPercentage,
    SystemVolume,
    BluetoothBattery,
}

public sealed record BluetoothBatterySample(string DeviceId, string Name, int BatteryPercent);

public enum ThresholdSeverity
{
    Normal = 0,
    Warning = 1,
    Critical = 2,
}

public sealed record ThresholdRule
{
    public bool Enabled { get; init; }
    public double WarningThreshold { get; init; } = 75.0;
    public double CriticalThreshold { get; init; } = 85.0;
    public string NormalHex { get; init; } = "#FFFFFF";
    public string WarningHex { get; init; } = "#FF9F0A";
    public string CriticalHex { get; init; } = "#FF453A";

    public ThresholdSeverity Evaluate(double value)
    {
        if (!Enabled)
        {
            return ThresholdSeverity.Normal;
        }

        if (value >= CriticalThreshold)
        {
            return ThresholdSeverity.Critical;
        }

        if (value >= WarningThreshold)
        {
            return ThresholdSeverity.Warning;
        }

        return ThresholdSeverity.Normal;
    }
}

public sealed record MonitorCellConfig
{
    public MetricKind Kind { get; init; }
    public string Label { get; init; } = string.Empty;
    public bool Visible { get; init; } = true;
    public string UnitOverride { get; init; } = string.Empty;
    public string DeviceId { get; init; } = string.Empty;
    public string LabelColorHex { get; init; } = string.Empty;
    public string ValueColorHex { get; init; } = string.Empty;
    public bool? ShowGraph { get; init; }
    public bool? ShowGraphBorder { get; init; }
    public ThresholdRule Threshold { get; init; } = new();
}

public sealed record MonitorColumnConfig
{
    public string ColumnId { get; init; } = string.Empty;
    public double? CustomWidth { get; init; }
    public MonitorCellConfig TopRow { get; init; } = new();
    public MonitorCellConfig BottomRow { get; init; } = new();
}

public enum SamplingTier
{
    Suspended = 0,
    FullscreenThrottled = 1,
    TaskbarOnly = 2,
    PanelExpanded = 3,
}

public sealed class OnDemandSamplingCoordinator
{
    public SamplingTier ResolveTier(bool monitorBarEnabled, bool isPanelExpanded, bool isFullscreenActive, bool throttleInFullscreen)
    {
        if (isPanelExpanded)
        {
            return SamplingTier.PanelExpanded;
        }

        if (!monitorBarEnabled)
        {
            return SamplingTier.Suspended;
        }

        if (isFullscreenActive && throttleInFullscreen)
        {
            return SamplingTier.FullscreenThrottled;
        }

        return SamplingTier.TaskbarOnly;
    }

    public bool ShouldSamplePanelDetails(SamplingTier tier) => tier == SamplingTier.PanelExpanded;
}
