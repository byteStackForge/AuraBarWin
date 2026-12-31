using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Monitoring;

namespace AuraBarWin.Core.Settings;

public enum TaskbarAccentMode
{
    Normal = 0,
    Clear = 1,
    Blur = 2,
    Acrylic = 3,
    Opaque = 4,
}

public enum ScrollWheelTriggerMode
{
    DirectHover = 0,
    HoldShiftToAdjust = 1,
    Disabled = 2,
}

public enum TrayRightClickAction
{
    ShowContextMenu = 0,
    OpenSettings = 1,
    ToggleMute = 2,
    ToggleSpectrum = 3,
}

public enum MonitorBarClickAction
{
    OpenStatusPanel = 0,
    OpenSettings = 1,
    None = 2,
}

public enum SpectrumAlignment
{
    TaskbarLeftIdleArea = 0,
    TaskbarCenter = 1,
    CustomOffset = 2,
}

public enum ThemeModePolicy
{
    AlwaysLight = 0,
    AlwaysDark = 1,
    Scheduled = 2,
}

public enum AppThemeModePolicy
{
    FollowWindows = 0,
    AlwaysLight = 1,
    AlwaysDark = 2,
    Scheduled = 3,
}

public sealed record ThemeSwitchSettings
{
    public bool Enabled { get; init; } = true;
    public ThemeModePolicy WindowsMode { get; init; } = ThemeModePolicy.AlwaysDark;
    public AppThemeModePolicy AppMode { get; init; } = AppThemeModePolicy.FollowWindows;
    public int LightStartHour { get; init; } = 7;
    public int LightStartMinute { get; init; } = 0;
    public int DarkStartHour { get; init; } = 19;
    public int DarkStartMinute { get; init; } = 0;
    public bool AccentColorOnTitleBars { get; init; } = false;
    public bool AccentColorOnTaskbarInDarkMode { get; init; } = false;
    public bool ColorFilterEnabled { get; init; } = false;
}

public sealed record TaskbarAppearanceSettings
{
    public bool Enabled { get; init; } = true;
    public TaskbarAccentMode NormalState { get; init; } = TaskbarAccentMode.Clear;
    public TaskbarAccentMode MaximizedWindowState { get; init; } = TaskbarAccentMode.Acrylic;
    public TaskbarAccentMode StartMenuOpenState { get; init; } = TaskbarAccentMode.Blur;
    public string TintHex { get; init; } = "#22000000";
    public bool ApplyToSecondaryMonitors { get; init; } = true;
}

public sealed record AudioSpectrumSettings
{
    public bool Enabled { get; init; } = true;
    public SpectrumAlignment Alignment { get; init; } = SpectrumAlignment.TaskbarLeftIdleArea;
    public int BarCount { get; init; } = 64;
    public double BarWidth { get; init; } = 3.0;
    public double BarGap { get; init; } = 2.0;
    public double BarCornerRadius { get; init; } = 1.5;
    public double MaxHeight { get; init; } = 28.0;
    public double Sensitivity { get; init; } = 1.0;
    public double SmoothingFactor { get; init; } = 0.65;
    public string PrimaryColorHex { get; init; } = "#E6FFFFFF";
    public string SecondaryColorHex { get; init; } = "#9966D9FF";
    public bool UseGradient { get; init; } = false;
    public int IdleSuspendMs { get; init; } = 1500;
    public bool PauseInFullscreen { get; init; } = true;
    public bool AvoidTaskbarAppIcons { get; init; } = true;
}

public sealed record TaskbarMonitorBarSettings
{
    public bool Enabled { get; init; } = true;
    public MonitorBarClickAction ClickAction { get; init; } = MonitorBarClickAction.OpenStatusPanel;
    public string FontFamily { get; init; } = "Segoe UI";
    public double FontSize { get; init; } = 11.0;
    public bool BoldText { get; init; } = false;
    public int SamplingIntervalMs { get; init; } = 1000;
    public bool ThrottleInFullscreen { get; init; } = true;
    public IReadOnlyList<MonitorColumnConfig> Columns { get; init; } = CreateDefaultColumns();

    public static IReadOnlyList<MonitorColumnConfig> CreateDefaultColumns() =>
    [
        new()
        {
            ColumnId = "network",
            TopRow = new() { Kind = MetricKind.NetworkUpload, Label = "↑:" },
            BottomRow = new() { Kind = MetricKind.NetworkDownload, Label = "↓:" },
        },
        new()
        {
            ColumnId = "usage-compute",
            TopRow = new() { Kind = MetricKind.CpuUsage, Label = "CPU:", Threshold = new() { Enabled = true, WarningThreshold = 80, CriticalThreshold = 95 } },
            BottomRow = new() { Kind = MetricKind.GpuUsage, Label = "显卡:", Threshold = new() { Enabled = true, WarningThreshold = 85, CriticalThreshold = 95 } },
        },
        new()
        {
            ColumnId = "temp-compute",
            TopRow = new() { Kind = MetricKind.CpuTemperature, Label = "CPU:", Threshold = new() { Enabled = true, WarningThreshold = 75, CriticalThreshold = 85 } },
            BottomRow = new() { Kind = MetricKind.GpuTemperature, Label = "显卡:", Threshold = new() { Enabled = true, WarningThreshold = 75, CriticalThreshold = 85 } },
        },
        new()
        {
            ColumnId = "usage-storage",
            TopRow = new() { Kind = MetricKind.MemoryUsage, Label = "内存:", Threshold = new() { Enabled = true, WarningThreshold = 80, CriticalThreshold = 92 } },
            BottomRow = new() { Kind = MetricKind.DiskUsage, Label = "硬盘:" },
        },
        new()
        {
            ColumnId = "temp-system",
            TopRow = new() { Kind = MetricKind.MotherboardTemperature, Label = "主板:", Threshold = new() { Enabled = true, WarningThreshold = 65, CriticalThreshold = 78 } },
            BottomRow = new() { Kind = MetricKind.DiskTemperature, Label = "硬盘:", Threshold = new() { Enabled = true, WarningThreshold = 55, CriticalThreshold = 65 } },
        },
        new()
        {
            ColumnId = "frequency",
            TopRow = new() { Kind = MetricKind.CpuFrequency, Label = "CPU频率:" },
            BottomRow = new() { Kind = MetricKind.BatteryPercentage, Label = "", Visible = false },
        },
    ];
}

public sealed record AudioBrightnessSettings
{
    public ScrollWheelTriggerMode VolumeScrollMode { get; init; } = ScrollWheelTriggerMode.DirectHover;
    public ScrollWheelTriggerMode BrightnessScrollMode { get; init; } = ScrollWheelTriggerMode.HoldShiftToAdjust;
    public int VolumeStepPercent { get; init; } = 2;
    public int BrightnessStepPercent { get; init; } = 5;
    public bool ShowPerAppVolumeMixer { get; init; } = true;
    public bool SyncExternalMonitorBrightness { get; init; } = false;
    public int DdcDebounceMs { get; init; } = 50;
}

public sealed record StatusPanelSettings
{
    public bool FloatingCardStyle { get; init; } = true;
    public double FloatingCardSpacing { get; init; } = 6.0;
    public double CardCornerRadius { get; init; } = 14.0;
    public double AcrylicOpacity { get; init; } = 0.82;
    public IReadOnlyList<string> CardOrder { get; init; } = ["Audio", "Brightness", "Hardware", "TaskbarQuickToggle"];
}

public sealed record PortableSettingsSnapshot
{
    public AppLanguage Language { get; init; } = AppLanguage.FollowSystem;
    public bool AutoCheckForUpdates { get; init; } = true;
    public bool DeferUpdatesDuringFullscreen { get; init; } = true;
    public TrayRightClickAction TrayRightClickAction { get; init; } = TrayRightClickAction.ShowContextMenu;
    public TaskbarAppearanceSettings TaskbarAppearance { get; init; } = new();
    public ThemeSwitchSettings ThemeSwitch { get; init; } = new();
    public AudioSpectrumSettings AudioSpectrum { get; init; } = new();
    public TaskbarMonitorBarSettings MonitorBar { get; init; } = new();
    public AudioBrightnessSettings AudioBrightness { get; init; } = new();
    public StatusPanelSettings StatusPanel { get; init; } = new();

    public static PortableSettingsSnapshot CreateDefault() => new();
}
