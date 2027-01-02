namespace AuraBarWin.Core.Brightness;

public enum BrightnessOsdMode
{
    Disabled = 0,
    MaxCompatibility = 1,
    ForceTopMost = 2,
}

public enum DisplayPowerOffBehavior
{
    SoftwareSignal = 0,
    HardwareStandby = 1,
    HardwarePowerOff = 2,
}

public enum DisplayTransitionSpeed
{
    Instant = 0,
    Fast = 1,
    Normal = 2,
    Slow = 3,
}

public enum BrightnessHotkeyActionKind
{
    AdjustValue = 0,
    SetValue = 1,
    TurnOffDisplays = 2,
    SetInputSource = 3,
}

public enum BrightnessHotkeyTargetMetric
{
    Brightness = 0,
    Contrast = 1,
    Volume = 2,
}

public enum BrightnessScheduleTriggerKind
{
    FixedTime = 0,
    Sunrise = 1,
    Sunset = 2,
}

public sealed record CustomVcpFeatureConfig
{
    public string FeatureId { get; init; } = string.Empty;
    public string Name { get; init; } = "自定义 VCP";
    public string VcpCodeHex { get; init; } = "0x10";
    public int MinValue { get; init; } = 0;
    public int MaxValue { get; init; } = 100;
    public bool Enabled { get; init; } = true;
}

public sealed record PerMonitorDdcSettings
{
    public string MonitorKey { get; init; } = string.Empty;
    public string CustomName { get; init; } = string.Empty;
    public bool Hidden { get; init; } = false;
    public bool SkipAutoApply { get; init; } = false;
    public int OrderIndex { get; init; } = 0;
    public int LastKnownBrightness { get; init; } = 100;

    public string BrightnessVcpCodeHex { get; init; } = "0x10";

    public bool ContrastEnabled { get; init; } = false;
    public int ContrastMin { get; init; } = 0;
    public int ContrastMax { get; init; } = 100;
    public bool ContrastLinkedToBrightness { get; init; } = false;

    public bool VolumeEnabled { get; init; } = false;
    public int VolumeMin { get; init; } = 0;
    public int VolumeMax { get; init; } = 100;
    public bool VolumeLinkedToBrightness { get; init; } = false;

    public bool InputSwitchEnabled { get; init; } = false;
    public bool PowerStateEnabled { get; init; } = false;
    public List<CustomVcpFeatureConfig> CustomVcpFeatures { get; init; } = [];
}

public sealed record BrightnessHotkeyRule
{
    public string RuleId { get; init; } = string.Empty;
    public bool Enabled { get; init; } = true;
    public string Hotkey { get; init; } = string.Empty;
    public bool AllMonitors { get; init; } = true;
    public string TargetMonitorKey { get; init; } = string.Empty;
    public BrightnessHotkeyActionKind ActionKind { get; init; } = BrightnessHotkeyActionKind.AdjustValue;
    public BrightnessHotkeyTargetMetric TargetMetric { get; init; } = BrightnessHotkeyTargetMetric.Brightness;
    public int Value { get; init; } = 10;
}

public sealed record BrightnessScheduleEntry
{
    public string EntryId { get; init; } = string.Empty;
    public bool Enabled { get; init; } = true;
    public BrightnessScheduleTriggerKind TriggerKind { get; init; } = BrightnessScheduleTriggerKind.FixedTime;
    public int Hour { get; init; } = 8;
    public int Minute { get; init; } = 0;
    public int OffsetMinutes { get; init; } = 0;
    public int BrightnessPercent { get; init; } = 80;
    public Dictionary<string, int> PerMonitorBrightness { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed record DisplayBrightnessSettings
{
    public bool Enabled { get; init; } = true;
    public bool InterceptNativeBrightnessKeys { get; init; } = true;
    public bool SuppressNativeBrightnessOsd { get; init; } = true;
    public bool SeparateHotkeyMonitorControl { get; init; } = true;
    public bool SyncAllMonitors { get; init; } = false;
    public bool IgnoreVirtualDisplays { get; init; } = true;
    public bool EnableWmiInternalDisplays { get; init; } = true;
    public bool EnableDdcCiDisplays { get; init; } = true;
    public bool UseLegacyDdcDetection { get; init; } = false;
    public bool CheckCurrentValueOnOpen { get; init; } = false;
    public bool AutoApplyBrightnessOnHardwareChange { get; init; } = true;
    public bool MonitorPowerStateDetection { get; init; } = true;

    public BrightnessOsdMode OsdMode { get; init; } = BrightnessOsdMode.MaxCompatibility;
    public DisplayPowerOffBehavior PowerOffBehavior { get; init; } = DisplayPowerOffBehavior.SoftwareSignal;

    public bool ShowDedicatedTrayIcon { get; init; } = false;
    public bool TrayWheelEnabled { get; init; } = true;
    public int TrayWheelStep { get; init; } = 2;
    public bool TrayWheelInvert { get; init; } = false;

    public bool ScheduleEnabled { get; init; } = false;
    public bool SchedulePerMonitor { get; init; } = false;
    public bool ScheduleSmoothTransition { get; init; } = false;
    public DisplayTransitionSpeed ScheduleTransitionSpeed { get; init; } = DisplayTransitionSpeed.Normal;
    public bool ApplyScheduleOnStartup { get; init; } = true;
    public List<BrightnessScheduleEntry> ScheduleEntries { get; init; } = [];

    public bool IdleDimEnabled { get; init; } = false;
    public int IdleMinutes { get; init; } = 5;
    public int IdleSeconds { get; init; } = 0;
    public int IdleDimBrightnessPercent { get; init; } = 15;
    public bool DisableIdleDimInFullscreen { get; init; } = true;
    public bool DisableIdleDimDuringMedia { get; init; } = true;

    public List<BrightnessHotkeyRule> Hotkeys { get; init; } = CreateDefaultHotkeys();
    public List<PerMonitorDdcSettings> Monitors { get; init; } = [];

    public static List<BrightnessHotkeyRule> CreateDefaultHotkeys() =>
    [
        new BrightnessHotkeyRule
        {
            RuleId = "hk-native-down",
            Enabled = true,
            Hotkey = "BrightnessDown",
            AllMonitors = true,
            ActionKind = BrightnessHotkeyActionKind.AdjustValue,
            TargetMetric = BrightnessHotkeyTargetMetric.Brightness,
            Value = -10,
        },
        new BrightnessHotkeyRule
        {
            RuleId = "hk-native-up",
            Enabled = true,
            Hotkey = "BrightnessUp",
            AllMonitors = true,
            ActionKind = BrightnessHotkeyActionKind.AdjustValue,
            TargetMetric = BrightnessHotkeyTargetMetric.Brightness,
            Value = 10,
        },
        new BrightnessHotkeyRule
        {
            RuleId = "hk-combo-down",
            Enabled = true,
            Hotkey = "Ctrl+Alt+PageDown",
            AllMonitors = true,
            ActionKind = BrightnessHotkeyActionKind.AdjustValue,
            TargetMetric = BrightnessHotkeyTargetMetric.Brightness,
            Value = -10,
        },
        new BrightnessHotkeyRule
        {
            RuleId = "hk-combo-up",
            Enabled = true,
            Hotkey = "Ctrl+Alt+PageUp",
            AllMonitors = true,
            ActionKind = BrightnessHotkeyActionKind.AdjustValue,
            TargetMetric = BrightnessHotkeyTargetMetric.Brightness,
            Value = 10,
        },
    ];
}

public sealed record DisplayInputSourceOption(byte VcpValue, string Label);

public sealed record DisplayMonitorInfo
{
    public string MonitorKey { get; init; } = string.Empty;
    public string FriendlyName { get; init; } = string.Empty;
    public string DeviceName { get; init; } = string.Empty;
    public string AdapterDescription { get; init; } = string.Empty;
    public bool IsInternalPanel { get; init; }
    public bool IsVirtual { get; init; }
    public bool SupportsDdcCi { get; init; }
    public string CommunicationMethod { get; init; } = "DDC/CI";
    public int BrightnessPercent { get; init; } = 100;
    public int? ContrastPercent { get; init; }
    public int? VolumePercent { get; init; }
    public byte? CurrentInputSource { get; init; }
    public IReadOnlyList<DisplayInputSourceOption> InputSources { get; init; } = [];
    public IReadOnlyList<byte> SupportedVcpCodes { get; init; } = [];
    public string RawCapabilities { get; init; } = string.Empty;
}
