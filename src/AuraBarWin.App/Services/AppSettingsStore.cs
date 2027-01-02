using System.IO;
using System.Text.Json;
using AuraBarWin.Core;
using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.App.Services;

public sealed class AppSettingsStore
{
    private readonly string _dataDirectory;
    private readonly string _portableFilePath;
    private readonly string _localFilePath;
    private readonly string _profilesFilePath;
    private readonly IStartupRegistrationService _startupService;

    public PortableSettingsSnapshot Portable { get; private set; }
    public LocalMachineSettings Local { get; private set; }
    public SettingsProfileLibrary ProfileLibrary { get; private set; }

    public event Action? SettingsChanged;

    public AppSettingsStore(IStartupRegistrationService startupService, string? dataDirectory = null)
    {
        _startupService = startupService;
        _dataDirectory = dataDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            AppMetadata.AppName);
        Directory.CreateDirectory(_dataDirectory);

        _portableFilePath = Path.Combine(_dataDirectory, "settings.json");
        _localFilePath = Path.Combine(_dataDirectory, "local-state.json");
        _profilesFilePath = Path.Combine(_dataDirectory, "profiles.json");

        Portable = NormalizePortableSettings(LoadJsonOrDefault(_portableFilePath, PortableSettingsSnapshot.CreateDefault));
        Local = LoadJsonOrDefault(_localFilePath, () => new LocalMachineSettings()) with
        {
            LaunchAtLogin = _startupService.IsEnabled(),
        };
        if (!Local.TrayContextMenuDefaultMigrated)
        {
            if (Portable.TrayRightClickAction == TrayRightClickAction.OpenSettings)
            {
                Portable = Portable with { TrayRightClickAction = TrayRightClickAction.ShowContextMenu };
                SaveJson(_portableFilePath, Portable);
            }

            Local = Local with { TrayContextMenuDefaultMigrated = true };
            SaveJson(_localFilePath, Local);
        }

        ProfileLibrary = LoadProfiles();
    }

    public void UpdatePortable(Func<PortableSettingsSnapshot, PortableSettingsSnapshot> mutator)
    {
        Portable = mutator(Portable);
        SaveJson(_portableFilePath, Portable);
        SettingsChanged?.Invoke();
    }

    public void UpdateLocal(Func<LocalMachineSettings, LocalMachineSettings> mutator)
    {
        var next = mutator(Local);
        if (next.LaunchAtLogin != Local.LaunchAtLogin ||
            next.RunAsAdministratorByDefault != Local.RunAsAdministratorByDefault)
        {
            _startupService.SetEnabled(next.LaunchAtLogin, next.RunAsAdministratorByDefault);
        }

        Local = next;
        SaveJson(_localFilePath, Local);
        SettingsChanged?.Invoke();
    }

    public SettingsProfile SaveCurrentAsProfile(string name)
    {
        var profile = ProfileLibrary.SaveNewProfile(name, Portable);
        SaveProfiles();
        SettingsChanged?.Invoke();
        return profile;
    }

    public void ApplyProfile(Guid profileId)
    {
        var profile = ProfileLibrary.ActivateProfile(profileId);
        Portable = NormalizePortableSettings(profile.Snapshot);
        SaveJson(_portableFilePath, Portable);
        SaveProfiles();
        SettingsChanged?.Invoke();
    }

    public void DeleteProfile(Guid profileId)
    {
        ProfileLibrary.DeleteProfile(profileId);
        SaveProfiles();
        SettingsChanged?.Invoke();
    }

    public void ExportToFile(string filePath)
    {
        var document = SettingsTransferDocument.CreateFrom(Portable);
        File.WriteAllText(filePath, document.ToJson());
    }

    public SettingsProfile ImportFromFile(string filePath, string profileName)
    {
        var json = File.ReadAllText(filePath);
        var document = SettingsTransferDocument.FromJson(json);
        var profile = ProfileLibrary.ImportDocumentAsProfile(profileName, document);
        Portable = NormalizePortableSettings(profile.Snapshot);
        SaveJson(_portableFilePath, Portable);
        SaveProfiles();
        SettingsChanged?.Invoke();
        return profile;
    }

    private SettingsProfileLibrary LoadProfiles()
    {
        if (!File.Exists(_profilesFilePath))
        {
            return new SettingsProfileLibrary();
        }

        try
        {
            return SettingsProfileLibrary.FromJson(File.ReadAllText(_profilesFilePath));
        }
        catch
        {
            return new SettingsProfileLibrary();
        }
    }

    private void SaveProfiles()
    {
        File.WriteAllText(_profilesFilePath, ProfileLibrary.ToJson());
    }

    private static T LoadJsonOrDefault<T>(string path, Func<T> fallback)
    {
        if (!File.Exists(path))
        {
            return fallback();
        }

        try
        {
            var result = JsonSerializer.Deserialize<T>(File.ReadAllText(path), SettingsTransferDocument.SerializerOptions);
            return result is null ? fallback() : result;
        }
        catch
        {
            return fallback();
        }
    }

    private static PortableSettingsSnapshot NormalizePortableSettings(PortableSettingsSnapshot snapshot)
    {
        if (snapshot.CompatibilityRevision < 2)
        {
            var taskbar = snapshot.TaskbarAppearance;
            var spectrum = snapshot.AudioSpectrum;
            snapshot = snapshot with
            {
                TaskbarAppearance = taskbar with
                {
                    MaximizedWindow = MigrateDynamicRule(taskbar.MaximizedWindow, taskbar, TaskbarAccentMode.Blur, 170),
                    StartMenuOpen = MigrateDynamicRule(taskbar.StartMenuOpen, taskbar, TaskbarAccentMode.Normal, 0),
                    SearchOpen = MigrateDynamicRule(taskbar.SearchOpen, taskbar, TaskbarAccentMode.Normal, 0),
                    TaskViewOpen = MigrateDynamicRule(taskbar.TaskViewOpen, taskbar, TaskbarAccentMode.Normal, 0),
                },
                AudioSpectrum = spectrum.FftSize == 4096 && spectrum.AverageSize == 6 && spectrum.AttackMs == 125 && spectrum.DecayMs == 125
                    ? spectrum with { FftSize = 2048, AverageSize = 0, AttackMs = 0, DecayMs = 62.5 }
                    : spectrum,
                CompatibilityRevision = 2,
            };
        }

        var columns = snapshot.MonitorBar.Columns.Count > 0
            ? snapshot.MonitorBar.Columns.ToList()
            : TaskbarMonitorBarSettings.CreateDefaultColumns().ToList();
        var brightness = snapshot.DisplayBrightness ?? new DisplayBrightnessSettings();
        var hotkeys = brightness.Hotkeys is not null
            ? brightness.Hotkeys.ToList()
            : DisplayBrightnessSettings.CreateDefaultHotkeys();
        var brightnessMonitors = brightness.Monitors?.ToList() ?? [];
        var brightnessSchedule = brightness.ScheduleEntries?.ToList() ?? [];

        return snapshot with
        {
            SliderSteps = new Dictionary<string, double>(snapshot.SliderSteps ?? [], StringComparer.OrdinalIgnoreCase),
            DisplayBrightness = brightness with
            {
                TrayWheelStep = Math.Clamp(brightness.TrayWheelStep, 1, 20),
                IdleMinutes = Math.Clamp(brightness.IdleMinutes, 0, 240),
                IdleSeconds = Math.Clamp(brightness.IdleSeconds, 0, 59),
                IdleDimBrightnessPercent = Math.Clamp(brightness.IdleDimBrightnessPercent, 0, 100),
                Hotkeys = hotkeys,
                Monitors = brightnessMonitors,
                ScheduleEntries = brightnessSchedule,
            },
            AudioSpectrum = snapshot.AudioSpectrum with
            {
                Alignment = snapshot.TaskbarIcons.DynamicCentering && snapshot.TaskbarIcons.KeepVisualCenter
                    ? SpectrumAlignment.TaskbarLeftIdleArea
                    : snapshot.AudioSpectrum.Alignment,
                PeakCapHeight = Math.Clamp(snapshot.AudioSpectrum.PeakCapHeight, 1.0, 6.0),
                PeakCapFallMs = Math.Clamp(snapshot.AudioSpectrum.PeakCapFallMs, 100.0, 5000.0),
                PeakCapOpacityPercent = Math.Clamp(snapshot.AudioSpectrum.PeakCapOpacityPercent, 0, 100),
                IdleBarOpacityPercent = Math.Clamp(snapshot.AudioSpectrum.IdleBarOpacityPercent, 0, 100),
                PrimaryOpacityPercent = Math.Clamp(snapshot.AudioSpectrum.PrimaryOpacityPercent, 0, 100),
                SecondaryOpacityPercent = Math.Clamp(snapshot.AudioSpectrum.SecondaryOpacityPercent, 0, 100),
            },
            TaskbarIcons = snapshot.TaskbarIcons with
            {
                AnimationDurationMs = Math.Clamp(snapshot.TaskbarIcons.AnimationDurationMs, 80, 400),
                HorizontalOffset = Math.Clamp(snapshot.TaskbarIcons.HorizontalOffset, -200, 200),
            },
            MonitorBar = snapshot.MonitorBar with
            {
                Columns = columns,
                ColumnWidthAdjustment = Math.Clamp(snapshot.MonitorBar.ColumnWidthAdjustment, -30, 80),
                TextOpacityPercent = Math.Clamp(snapshot.MonitorBar.TextOpacityPercent, 10, 100),
                BackgroundOpacityPercent = Math.Clamp(snapshot.MonitorBar.BackgroundOpacityPercent, 0, 100),
                GraphOpacityPercent = Math.Clamp(snapshot.MonitorBar.GraphOpacityPercent, 0, 100),
                GraphBorderOpacityPercent = Math.Clamp(snapshot.MonitorBar.GraphBorderOpacityPercent, 0, 100),
                GraphWarningThreshold = Math.Clamp(snapshot.MonitorBar.GraphWarningThreshold, 0, 100),
                GraphCriticalThreshold = Math.Clamp(snapshot.MonitorBar.GraphCriticalThreshold, 0, 100),
                ClickAction = MonitorBarClickAction.None,
                DoubleClickAction = MonitorDoubleClickAction.None,
            },
        };
    }

    private static DynamicTaskbarRule MigrateDynamicRule(
        DynamicTaskbarRule rule,
        TaskbarAppearanceSettings settings,
        TaskbarAccentMode legacyMode,
        int legacyOpacity)
    {
        if (rule.Mode != legacyMode || rule.Opacity != legacyOpacity || rule.ColorHex != "#000000")
        {
            return rule;
        }

        return rule with
        {
            Mode = settings.NormalState,
            ColorHex = settings.NormalColorHex,
            Opacity = settings.NormalOpacity,
        };
    }

    private static void SaveJson<T>(string path, T value)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(value, SettingsTransferDocument.SerializerOptions));
    }
}
