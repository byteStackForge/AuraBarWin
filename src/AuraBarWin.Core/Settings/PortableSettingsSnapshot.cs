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

public enum AeroPeekButtonMode
{
    Always = 0,
    Dynamic = 1,
    Never = 2,
}

public enum TrayRightClickAction
{
    ShowContextMenu = 0,
    OpenSettings = 1,
    ToggleSpectrum = 2,
    ToggleDarkMode = 3,
}

public enum MonitorBarClickAction
{
    None = 0,
    OpenSettings = 1,
    OpenBrightnessPopup = 2,
}

public enum SpectrumAlignment
{
    TaskbarLeftIdleArea = 0,
    TaskbarCenter = 1,
    CustomOffset = 2,
}

public enum SpectrumRatePreset
{
    Fast = 0,
    Medium = 1,
    Slow = 2,
}

public enum SpeedUnitKind
{
    BytesPerSecond = 0,
    BitsPerSecond = 1,
}

public enum SpeedUnitScale
{
    Auto = 0,
    FixedKB = 1,
    FixedMB = 2,
}

public enum ThemeScheduleSource
{
    CustomTime = 0,
    GeoCoordinates = 1,
    FollowWindowsNightLight = 2,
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

public sealed record DynamicTaskbarRule
{
    public bool Enabled { get; init; } = true;
    public TaskbarAccentMode Mode { get; init; } = TaskbarAccentMode.Clear;
    public string ColorHex { get; init; } = "#000000";
    public int Opacity { get; init; } = 0;
}

public sealed record TaskbarAppearanceSettings
{
    public bool Enabled { get; init; } = true;
    public TaskbarAccentMode NormalState { get; init; } = TaskbarAccentMode.Clear;
    public string NormalColorHex { get; init; } = "#000000";
    public int NormalOpacity { get; init; } = 0;

    public DynamicTaskbarRule MaximizedWindow { get; init; } = new() { Enabled = true, Mode = TaskbarAccentMode.Blur, ColorHex = "#000000", Opacity = 170 };
    public bool RegularOnAeroPeek { get; init; } = true;
    public DynamicTaskbarRule StartMenuOpen { get; init; } = new() { Enabled = true, Mode = TaskbarAccentMode.Normal, ColorHex = "#000000", Opacity = 0 };
    public DynamicTaskbarRule SearchOpen { get; init; } = new() { Enabled = true, Mode = TaskbarAccentMode.Normal, ColorHex = "#000000", Opacity = 0 };
    public DynamicTaskbarRule TaskViewOpen { get; init; } = new() { Enabled = true, Mode = TaskbarAccentMode.Normal, ColorHex = "#000000", Opacity = 0 };

    public AeroPeekButtonMode PeekButtonMode { get; init; } = AeroPeekButtonMode.Always;
    public bool PeekOnlyMainMonitor { get; init; } = true;
    public bool ApplyToSecondaryMonitors { get; init; } = true;
}

public sealed record ThemeSwitchSettings
{
    public bool Enabled { get; init; } = true;
    public ThemeScheduleSource ScheduleSource { get; init; } = ThemeScheduleSource.CustomTime;
    public ThemeModePolicy WindowsMode { get; init; } = ThemeModePolicy.AlwaysDark;
    public AppThemeModePolicy AppMode { get; init; } = AppThemeModePolicy.FollowWindows;
    public int LightStartHour { get; init; } = 7;
    public int LightStartMinute { get; init; } = 0;
    public int DarkStartHour { get; init; } = 20;
    public int DarkStartMinute { get; init; } = 0;
    public double Latitude { get; init; } = 39.9042;
    public double Longitude { get; init; } = 116.4074;
    public bool AccentColorOnTitleBars { get; init; } = false;
    public bool AccentColorOnTaskbarInDarkMode { get; init; } = false;
    public bool ColorFilterEnabled { get; init; } = false;
    public string LightWallpaperPath { get; init; } = string.Empty;
    public string DarkWallpaperPath { get; init; } = string.Empty;
    public bool SkipWhenGamingFullscreen { get; init; } = true;
    public string BlockedProcessNames { get; init; } = string.Empty;
    public bool NotifyOnSwitch { get; init; } = false;
}

public sealed record AudioSpectrumSettings
{
    public bool Enabled { get; init; } = true;
    public SpectrumAlignment Alignment { get; init; } = SpectrumAlignment.CustomOffset;
    public double CustomOffsetX { get; init; } = 150.0;
    public int BarCount { get; init; } = 120;
    public double BarWidth { get; init; } = 4.0;
    public double BarGap { get; init; } = 1.0;
    public double BarCornerRadius { get; init; } = 1.0;
    public double MaxHeight { get; init; } = 28.0;
    public double OpacityPercent { get; init; } = 80.0;
    public double Sensitivity { get; init; } = 1.1;
    public SpectrumRatePreset AttackRate { get; init; } = SpectrumRatePreset.Fast;
    public SpectrumRatePreset DecayRate { get; init; } = SpectrumRatePreset.Fast;
    public string PrimaryColorHex { get; init; } = "#FFFFFFFF";
    public string SecondaryColorHex { get; init; } = "#9966D9FF";
    public bool UseGradient { get; init; } = false;
    public bool Mirror { get; init; } = false;
    public bool InvertVertical { get; init; } = false;
    public bool FadeOutOnIdle { get; init; } = true;
    public int IdleSuspendMs { get; init; } = 1500;
    public bool PauseInFullscreen { get; init; } = true;
}

public sealed record TaskbarMonitorBarSettings
{
    public bool Enabled { get; init; } = true;
    public MonitorBarClickAction ClickAction { get; init; } = MonitorBarClickAction.None;
    public bool AlignLeft { get; init; } = false;
    public string FontFamily { get; init; } = "Microsoft YaHei UI";
    public double FontSize { get; init; } = 10.5;
    public string TextColorHex { get; init; } = "#FFFFFF";
    public double ItemSpacing { get; init; } = 8.0;
    public double VerticalSpacing { get; init; } = 0.0;
    public bool RightAlignValues { get; init; } = true;
    public bool SeparateValueAndUnitWithSpace { get; init; } = true;
    public bool HidePercentSign { get; init; } = false;
    public SpeedUnitKind SpeedUnit { get; init; } = SpeedUnitKind.BytesPerSecond;
    public SpeedUnitScale SpeedScale { get; init; } = SpeedUnitScale.Auto;
    public bool ShowUsageGraph { get; init; } = false;
    public bool ShowMouseTooltip { get; init; } = true;
    public bool MonitorCpu { get; init; } = true;
    public bool MonitorGpu { get; init; } = true;
    public bool MonitorStorage { get; init; } = true;
    public bool MonitorMotherboard { get; init; } = true;
    public string PreferredDiskName { get; init; } = string.Empty;
    public string PreferredCpuTempSensor { get; init; } = "Core Average";
    public int SamplingIntervalMs { get; init; } = 1000;
    public bool ThrottleInFullscreen { get; init; } = true;
    public bool EnableTempAlert { get; init; } = false;
    public int CpuTempAlertThreshold { get; init; } = 80;
    public int GpuTempAlertThreshold { get; init; } = 80;
    public int MemoryAlertThreshold { get; init; } = 85;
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

public sealed record DisplayBrightnessSettings
{
    public bool Enabled { get; init; } = true;
    public int UpdateSpeedMs { get; init; } = 250;
    public bool SyncAllDisplays { get; init; } = false;
    public bool RestoreOnStartup { get; init; } = false;
    public bool DisableWhenLocked { get; init; } = false;
    public bool ScheduleEnabled { get; init; } = false;
    public int DayStartHour { get; init; } = 8;
    public int DayBrightness { get; init; } = 80;
    public int NightStartHour { get; init; } = 22;
    public int NightBrightness { get; init; } = 35;
    public Dictionary<string, string> CustomMonitorNames { get; init; } = [];
    public List<string> HiddenMonitorIds { get; init; } = [];
    public Dictionary<string, int> LastSavedBrightness { get; init; } = [];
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
    public DisplayBrightnessSettings DisplayBrightness { get; init; } = new();

    public static PortableSettingsSnapshot CreateDefault() => new();
}
