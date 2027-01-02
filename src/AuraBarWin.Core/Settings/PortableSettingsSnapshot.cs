using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Clipboard;
using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Optimization;
using AuraBarWin.Core.Translation;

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
    OpenBrightnessFlyout = 4,
    OpenClipboardPanel = 5,
    OpenTranslateWindow = 6,
}

public enum MonitorBarClickAction
{
    None = 0,
    OpenSettings = 1,
    OpenBrightnessPopup = 2,
    ShowContextMenu = 3,
    OpenClipboardPanel = 4,
    OpenTranslateWindow = 5,
    SnipTranslate = 6,
    SnipOcr = 7,
    ToggleSpectrum = 8,
    ToggleDarkMode = 9,
    OpenTaskManager = 10,
    OpenMonitorSettings = 11,
}

public enum SpectrumAlignment
{
    TaskbarLeftIdleArea = 0,
    TaskbarCenter = 1,
    CustomOffset = 2,
}

public enum SpectrumChannel
{
    Sum = 0,
    FrontLeft = 1,
    FrontRight = 2,
    Center = 3,
    LowFrequency = 4,
    BackLeft = 5,
    BackRight = 6,
    SideLeft = 7,
    SideRight = 8,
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

public enum MemoryDisplayMode
{
    UsagePercentage = 0,
    Used = 1,
    Available = 2,
}

public enum MonitorGraphType
{
    Bar = 0,
    Scrolling = 1,
}

public enum MonitorFontWeight
{
    Light = 0,
    Normal = 1,
    Medium = 2,
    SemiBold = 3,
    Bold = 4,
}

public enum MonitorThemeFollowMode
{
    Disabled = 0,
    FollowWindowsMode = 1,
    FollowAppMode = 2,
}

public enum MonitorDoubleClickAction
{
    None = 0,
    OpenSettings = 1,
    OpenNetworkConnections = 2,
    OpenTaskManager = 3,
    OpenCustomApplication = 4,
}

public enum CpuUsageAcquireMethod
{
    PerformanceCounter = 0,
    SystemTimes = 1,
    HardwareMonitor = 2,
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

public enum ThemeWallpaperMode
{
    Image = 0,
    SolidColor = 1,
}

public enum WallpaperPositionMode
{
    Fill = 0,
    Fit = 1,
    Stretch = 2,
    Tile = 3,
    Center = 4,
    Span = 5,
}

public sealed record DynamicTaskbarRule
{
    public bool Enabled { get; init; } = true;
    public TaskbarAccentMode Mode { get; init; } = TaskbarAccentMode.Clear;
    public string ColorHex { get; init; } = "#000000";
    public int Opacity { get; init; } = 0;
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
    public int SunriseOffsetMinutes { get; init; } = 0;
    public int SunsetOffsetMinutes { get; init; } = 0;
    public bool AccentColorOnTitleBars { get; init; } = false;
    public bool AccentColorOnTaskbarInDarkMode { get; init; } = false;
    public bool ColorFilterEnabled { get; init; } = false;
    public string LightWallpaperPath { get; init; } = string.Empty;
    public string DarkWallpaperPath { get; init; } = string.Empty;
    public ThemeWallpaperMode WallpaperMode { get; init; } = ThemeWallpaperMode.Image;
    public WallpaperPositionMode WallpaperPosition { get; init; } = WallpaperPositionMode.Fill;
    public string LightWallpaperSolidColorHex { get; init; } = "#FFFFFF";
    public string DarkWallpaperSolidColorHex { get; init; } = "#000000";
    public bool ThemeColorEnabled { get; init; } = false;
    public string LightAccentColorHex { get; init; } = "#FF0078D4";
    public string DarkAccentColorHex { get; init; } = "#FF0078D4";
    public bool CursorSwitchEnabled { get; init; } = false;
    public string LightCursorScheme { get; init; } = string.Empty;
    public string DarkCursorScheme { get; init; } = string.Empty;
    public bool UseWindowsThemeFiles { get; init; } = false;
    public string LightThemePath { get; init; } = string.Empty;
    public string DarkThemePath { get; init; } = string.Empty;
    public bool SkipWhenGamingFullscreen { get; init; } = true;
    public string BlockedProcessNames { get; init; } = string.Empty;
    public bool DarkThemeOnBattery { get; init; } = false;
    public bool DarkThemeOnEnergySaver { get; init; } = false;
    public bool IdleSwitchEnabled { get; init; } = false;
    public int IdleThresholdMinutes { get; init; } = 5;
    public bool NotifyOnSwitch { get; init; } = false;
}

public sealed record TaskbarAppearanceSettings
{
    public bool Enabled { get; init; } = true;
    public TaskbarAccentMode NormalState { get; init; } = TaskbarAccentMode.Clear;
    public string NormalColorHex { get; init; } = "#000000";
    public int NormalOpacity { get; init; } = 0;

    public DynamicTaskbarRule MaximizedWindow { get; init; } = new() { Enabled = true, Mode = TaskbarAccentMode.Clear, ColorHex = "#000000", Opacity = 0 };
    public bool RegularOnAeroPeek { get; init; } = true;
    public DynamicTaskbarRule StartMenuOpen { get; init; } = new() { Enabled = true, Mode = TaskbarAccentMode.Clear, ColorHex = "#000000", Opacity = 0 };
    public DynamicTaskbarRule SearchOpen { get; init; } = new() { Enabled = true, Mode = TaskbarAccentMode.Clear, ColorHex = "#000000", Opacity = 0 };
    public DynamicTaskbarRule TaskViewOpen { get; init; } = new() { Enabled = true, Mode = TaskbarAccentMode.Clear, ColorHex = "#000000", Opacity = 0 };

    public AeroPeekButtonMode PeekButtonMode { get; init; } = AeroPeekButtonMode.Always;
    public bool PeekOnlyMainMonitor { get; init; } = true;
    public bool ApplyToSecondaryMonitors { get; init; } = true;
}

public sealed record AudioSpectrumSettings
{
    public bool Enabled { get; init; } = true;
    public SpectrumAlignment Alignment { get; init; } = SpectrumAlignment.CustomOffset;
    public double CustomOffsetX { get; init; } = 150.0;
    public double CustomOffsetY { get; init; } = 0.0;
    public int BarCount { get; init; } = 120;
    public double BarWidth { get; init; } = 4.0;
    public double BarGap { get; init; } = 1.0;
    public double BarCornerRadius { get; init; } = 1.0;
    public double MinHeight { get; init; } = 1.0;
    public bool ShowIdleBars { get; init; } = true;
    public bool IdleBarUseCustomColor { get; init; } = false;
    public string IdleBarColorHex { get; init; } = "#FFFFFFFF";
    public int IdleBarOpacityPercent { get; init; } = 100;
    public double MaxHeight { get; init; } = 28.0;
    public bool ShowPeakCaps { get; init; } = false;
    public double PeakCapHeight { get; init; } = 2.0;
    public double PeakCapFallMs { get; init; } = 800.0;
    public bool PeakCapUseCustomColor { get; init; } = false;
    public string PeakCapColorHex { get; init; } = "#FFFFFFFF";
    public int PeakCapOpacityPercent { get; init; } = 100;
    public double OpacityPercent { get; init; } = 80.0;
    public bool LinkWithSystemVolume { get; init; } = true;
    public double Sensitivity { get; init; } = 1.1;
    public double SensitivityDb { get; init; } = 35.0;
    public int FftSize { get; init; } = 2048;
    public int FftBufferSize { get; init; } = 8192;
    public double MinFrequency { get; init; } = 29.135235;
    public double MaxFrequency { get; init; } = 18799.0;
    public int AverageSize { get; init; } = 0;
    public double AttackMs { get; init; } = 0.0;
    public double DecayMs { get; init; } = 62.5;
    public SpectrumChannel Channel { get; init; } = SpectrumChannel.Sum;
    public string PrimaryColorHex { get; init; } = "#FFFFFFFF";
    public int PrimaryOpacityPercent { get; init; } = 100;
    public string SecondaryColorHex { get; init; } = "#9966D9FF";
    public int SecondaryOpacityPercent { get; init; } = 60;
    public MonitorThemeFollowMode ThemeFollowMode { get; init; } = MonitorThemeFollowMode.Disabled;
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
    public MonitorDoubleClickAction DoubleClickAction { get; init; } = MonitorDoubleClickAction.OpenNetworkConnections;
    public string DoubleClickCustomPath { get; init; } = string.Empty;
    public bool RightClickOpensSettings { get; init; } = false;
    public MonitorBarClickAction? RightClickAction { get; init; }
    public bool AlignLeft { get; init; } = false;
    public string TargetMonitorDeviceName { get; init; } = string.Empty;
    public bool HorizontalArrangement { get; init; } = false;
    public bool WrapSingleItemInColumn { get; init; } = false;
    public double ColumnWidthAdjustment { get; init; } = 0.0;
    public string FontFamily { get; init; } = "Microsoft YaHei UI";
    public double FontSize { get; init; } = 10.5;
    public MonitorFontWeight FontWeight { get; init; } = MonitorFontWeight.Normal;
    public string TextColorHex { get; init; } = "#FFFFFF";
    public string LightTextColorHex { get; init; } = "#1F1F1F";
    public int TextOpacityPercent { get; init; } = 100;
    public string BackgroundColorHex { get; init; } = "#000000";
    public string LightBackgroundColorHex { get; init; } = "#FFFFFF";
    public int BackgroundOpacityPercent { get; init; } = 100;
    public bool BackgroundTransparent { get; init; } = true;
    public bool AutoSetBackgroundFromTaskbar { get; init; } = false;
    public MonitorThemeFollowMode? BackgroundThemeFollowMode { get; init; }
    public bool AutoAdaptWindowsTheme { get; init; } = true;
    public MonitorThemeFollowMode? ThemeFollowMode { get; init; }
    public bool SpecifyEachItemColor { get; init; } = false;

    public MonitorThemeFollowMode ResolveThemeFollowMode() =>
        ThemeFollowMode ?? (AutoAdaptWindowsTheme ? MonitorThemeFollowMode.FollowWindowsMode : MonitorThemeFollowMode.Disabled);

    public MonitorThemeFollowMode ResolveBackgroundThemeFollowMode() =>
        BackgroundThemeFollowMode ?? (AutoSetBackgroundFromTaskbar ? MonitorThemeFollowMode.FollowWindowsMode : MonitorThemeFollowMode.Disabled);

    public MonitorThemeFollowMode ResolveGraphThemeFollowMode() =>
        GraphThemeFollowMode ?? (GraphFollowSystemAccent ? MonitorThemeFollowMode.FollowWindowsMode : MonitorThemeFollowMode.Disabled);
    public double ItemSpacing { get; init; } = 8.0;
    public double VerticalSpacing { get; init; } = 0.0;
    public double WindowOffsetLeft { get; init; } = 0.0;
    public double WindowOffsetTop { get; init; } = 0.0;
    public bool RightAlignValues { get; init; } = true;
    public int SpeedDigits { get; init; } = 4;
    public bool SpeedShortMode { get; init; } = false;
    public bool HideSpeedUnit { get; init; } = false;
    public bool SeparateValueAndUnitWithSpace { get; init; } = true;
    public bool HidePercentSign { get; init; } = false;
    public SpeedUnitKind SpeedUnit { get; init; } = SpeedUnitKind.BytesPerSecond;
    public SpeedUnitScale SpeedScale { get; init; } = SpeedUnitScale.Auto;
    public MemoryDisplayMode MemoryDisplay { get; init; } = MemoryDisplayMode.UsagePercentage;
    public bool ShowUsageGraph { get; init; } = true;
    public bool ShowNetworkGraph { get; init; } = false;
    public bool ShowGraphBorder { get; init; } = true;
    public bool GraphBorderUseCustomColor { get; init; } = false;
    public string GraphBorderColorHex { get; init; } = "#FFFFFF";
    public int GraphBorderOpacityPercent { get; init; } = 45;
    public int NetworkGraphMaxValue { get; init; } = 512;
    public bool NetworkGraphMaxValueInMb { get; init; } = false;
    public string GraphColorHex { get; init; } = "#665A5A5A";
    public int GraphOpacityPercent { get; init; } = 40;
    public bool GraphThresholdColorEnabled { get; init; } = false;
    public double GraphWarningThreshold { get; init; } = 60.0;
    public double GraphCriticalThreshold { get; init; } = 85.0;
    public string GraphWarningColorHex { get; init; } = "#F59E0B";
    public string GraphCriticalColorHex { get; init; } = "#EF4444";
    public bool GraphFollowSystemAccent { get; init; } = false;
    public MonitorThemeFollowMode? GraphThemeFollowMode { get; init; }
    public MonitorGraphType GraphType { get; init; } = MonitorGraphType.Bar;
    public bool ShowMouseTooltip { get; init; } = true;
    public bool MonitorCpu { get; init; } = true;
    public bool MonitorGpu { get; init; } = true;
    public bool MonitorStorage { get; init; } = true;
    public bool MonitorMotherboard { get; init; } = true;
    public string PreferredDiskName { get; init; } = string.Empty;
    public string PreferredCpuTempSensor { get; init; } = "Core Average";
    public CpuUsageAcquireMethod CpuUsageMethod { get; init; } = CpuUsageAcquireMethod.PerformanceCounter;
    public bool MonitorAllNetworkInterfaces { get; init; } = true;
    public List<string> SelectedNetworkInterfaceNames { get; init; } = [];
    public int SamplingIntervalMs { get; init; } = 1000;
    public bool ThrottleInFullscreen { get; init; } = true;
    public bool TodayTrafficAlertEnabled { get; init; } = false;
    public int TodayTrafficAlertThresholdMb { get; init; } = 200;
    public bool MemoryAlertEnabled { get; init; } = false;
    public bool CpuTempAlertEnabled { get; init; } = false;
    public bool GpuTempAlertEnabled { get; init; } = false;
    public bool DiskTempAlertEnabled { get; init; } = false;
    public bool MotherboardTempAlertEnabled { get; init; } = false;
    public int CpuTempAlertThreshold { get; init; } = 80;
    public int GpuTempAlertThreshold { get; init; } = 80;
    public int DiskTempAlertThreshold { get; init; } = 80;
    public int MotherboardTempAlertThreshold { get; init; } = 80;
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
        new()
        {
            ColumnId = "traffic",
            TopRow = new() { Kind = MetricKind.NetworkTotal, Label = "↑↓:", Visible = false },
            BottomRow = new() { Kind = MetricKind.TodayTraffic, Label = "今日流量:", Visible = false },
        },
    ];

    public MonitorBarClickAction ResolveRightClickAction() =>
        RightClickAction ?? (RightClickOpensSettings ? MonitorBarClickAction.OpenSettings : MonitorBarClickAction.None);

    public bool HasAnyClickAction() =>
        ClickAction != MonitorBarClickAction.None || ResolveRightClickAction() != MonitorBarClickAction.None;
}

public sealed record TaskbarIconSettings
{
    public bool DynamicCentering { get; init; } = false;
    public bool KeepVisualCenter { get; init; } = false;
    public bool SmoothAnimation { get; init; } = true;
    public double AnimationDurationMs { get; init; } = 180;
    public double HorizontalOffset { get; init; } = 0;
}

public sealed record PortableSettingsSnapshot
{
    public int CompatibilityRevision { get; init; }
    public AppLanguage Language { get; init; } = AppLanguage.FollowSystem;
    public MonitorThemeFollowMode UiThemeFollowMode { get; init; } = MonitorThemeFollowMode.FollowAppMode;
    public bool AutoCheckForUpdates { get; init; } = true;
    public bool DeferUpdatesDuringFullscreen { get; init; } = true;
    public TrayRightClickAction TrayRightClickAction { get; init; } = TrayRightClickAction.ShowContextMenu;
    public Dictionary<string, double> SliderSteps { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public TaskbarAppearanceSettings TaskbarAppearance { get; init; } = new();
    public ThemeSwitchSettings ThemeSwitch { get; init; } = new();
    public AudioSpectrumSettings AudioSpectrum { get; init; } = new();
    public TaskbarIconSettings TaskbarIcons { get; init; } = new();
    public TaskbarMonitorBarSettings MonitorBar { get; init; } = new();
    public DisplayBrightnessSettings DisplayBrightness { get; init; } = new();
    public ClipboardSettings Clipboard { get; init; } = new();
    public TranslationSettings Translation { get; init; } = new();
    public SystemOptimizationSettings SystemOptimization { get; init; } = new();

    public static PortableSettingsSnapshot CreateDefault() => new() { CompatibilityRevision = 2 };
}
