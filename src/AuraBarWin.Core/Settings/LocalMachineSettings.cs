namespace AuraBarWin.Core.Settings;

public sealed record LocalMachineSettings
{
    public bool LaunchAtLogin { get; init; } = false;
    public bool RunAsAdministratorByDefault { get; init; } = false;
    public bool HardwareSensorDriverEnabled { get; init; } = false;
    public string GlobalTogglePanelHotkey { get; init; } = string.Empty;
    public string? SkippedUpdateVersion { get; init; }
    public DateTimeOffset? LastAutomaticUpdateCheckUtc { get; init; }
    public double SettingsWindowWidth { get; init; } = 980;
    public double SettingsWindowHeight { get; init; } = 680;
    public bool ShareAnonymousUsageData { get; init; } = false;
    public string TrafficDay { get; init; } = string.Empty;
    public double TodayUploadBytes { get; init; }
    public double TodayDownloadBytes { get; init; }
    public bool TrayContextMenuDefaultMigrated { get; init; } = false;
    public bool BrightnessLegacyComboHotkeysCleaned { get; init; } = false;
}
