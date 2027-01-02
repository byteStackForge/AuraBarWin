using System.IO;
using System.Text.Json;
using AuraBarWin.Core;
using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Clipboard;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Optimization;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Translation;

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

        if (!Local.BrightnessLegacyComboHotkeysCleaned)
        {
            var existingHotkeys = Portable.DisplayBrightness.Hotkeys;
            var filteredHotkeys = existingHotkeys
                .Where(rule => !IsUntouchedLegacyComboRule(rule))
                .ToList();
            if (filteredHotkeys.Count != existingHotkeys.Count || Portable.DisplayBrightness.SuppressNativeBrightnessOsd)
            {
                Portable = Portable with
                {
                    DisplayBrightness = Portable.DisplayBrightness with
                    {
                        Hotkeys = filteredHotkeys,
                        SuppressNativeBrightnessOsd = false,
                    },
                };
                SaveJson(_portableFilePath, Portable);
            }

            Local = Local with { BrightnessLegacyComboHotkeysCleaned = true };
            SaveJson(_localFilePath, Local);
        }

        ProfileLibrary = LoadProfiles();
        if (ProfileLibrary.ActiveProfileId is null)
        {
            ClearOptimizationProfileMarkers();
        }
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

    public void ApplyProfile(Guid profileId, bool preserveCurrentSecrets = false)
    {
        var profile = ProfileLibrary.ActivateProfile(profileId);
        var nextSnapshot = preserveCurrentSecrets
            ? SettingsTransferDocument.PreserveSecretsFrom(profile.Snapshot, Portable)
            : profile.Snapshot;
        Portable = NormalizePortableSettings(nextSnapshot);
        SaveJson(_portableFilePath, Portable);
        SaveProfiles();
        SettingsChanged?.Invoke();
    }

    public void DeleteProfile(Guid profileId)
    {
        var deletedActiveProfile = ProfileLibrary.DeleteProfile(profileId);
        if (deletedActiveProfile)
        {
            ClearOptimizationProfileMarkers();
        }

        SaveProfiles();
        SettingsChanged?.Invoke();
    }

    private void ClearOptimizationProfileMarkers()
    {
        if (Portable.SystemOptimization.EnabledTweakIds.Count == 0)
        {
            return;
        }

        Portable = Portable with
        {
            SystemOptimization = Portable.SystemOptimization with { EnabledTweakIds = [] },
        };
        SaveJson(_portableFilePath, Portable);
    }

    public SettingsProfile RenameProfile(Guid profileId, string newName)
    {
        var renamed = ProfileLibrary.RenameProfile(profileId, newName);
        SaveProfiles();
        SettingsChanged?.Invoke();
        return renamed;
    }

    public void ExportToFile(string filePath, bool includeSecrets = true)
    {
        ExportSnapshotToFile(Portable, filePath, includeSecrets: includeSecrets);
    }

    public void ExportProfileToFile(Guid profileId, string filePath, bool includeSecrets = true)
    {
        var profile = ProfileLibrary.Profiles.FirstOrDefault(item => item.Id == profileId)
            ?? throw new SettingsTransferException(SettingsTransferErrorCode.ProfileNotFound, "Profile not found.");
        ExportSnapshotToFile(profile.Snapshot, filePath, includeSecrets: includeSecrets);
    }

    public static void ExportSnapshotToFile(PortableSettingsSnapshot snapshot, string filePath, bool includeSecrets = true)
    {
        var document = SettingsTransferDocument.CreateFrom(snapshot, includeSecrets: includeSecrets);
        File.WriteAllText(filePath, document.ToJson());
    }

    public SettingsProfile ImportFromFile(string filePath, string profileName, bool preserveCurrentSecrets = false)
    {
        var json = File.ReadAllText(filePath);
        var document = SettingsTransferDocument.FromJson(json);
        return ImportDocument(document, profileName, preserveCurrentSecrets);
    }

    public SettingsProfile ImportDocument(SettingsTransferDocument document, string profileName, bool preserveCurrentSecrets = false)
    {
        var profile = ProfileLibrary.ImportDocumentAsProfile(profileName, document);
        var nextSnapshot = preserveCurrentSecrets
            ? SettingsTransferDocument.PreserveSecretsFrom(profile.Snapshot, Portable)
            : profile.Snapshot;
        Portable = NormalizePortableSettings(nextSnapshot);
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
        var leftClickAction = Enum.IsDefined(snapshot.MonitorBar.ClickAction)
            ? snapshot.MonitorBar.ClickAction
            : MonitorBarClickAction.None;
        var rawRightClickAction = snapshot.MonitorBar.ResolveRightClickAction();
        var rightClickAction = Enum.IsDefined(rawRightClickAction)
            ? rawRightClickAction
            : MonitorBarClickAction.None;
        var brightness = snapshot.DisplayBrightness ?? new DisplayBrightnessSettings();
        var hotkeys = brightness.Hotkeys is not null
            ? brightness.Hotkeys.ToList()
            : DisplayBrightnessSettings.CreateDefaultHotkeys();
        var brightnessMonitors = brightness.Monitors?.ToList() ?? [];
        var brightnessSchedule = brightness.ScheduleEntries?.ToList() ?? [];
        var clipboard = snapshot.Clipboard ?? new ClipboardSettings();
        var translation = snapshot.Translation ?? new TranslationSettings();
        var systemOptimization = snapshot.SystemOptimization ?? new SystemOptimizationSettings();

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
                ClickAction = leftClickAction,
                RightClickAction = rightClickAction,
                RightClickOpensSettings = rightClickAction == MonitorBarClickAction.OpenSettings,
                DoubleClickAction = MonitorDoubleClickAction.None,
            },
            Clipboard = clipboard with
            {
                DiskSpaceLimitMb = Math.Clamp(clipboard.DiskSpaceLimitMb, 64, 16384),
                MaxHistoryCount = Math.Clamp(clipboard.MaxHistoryCount, 50, 20000),
                VerticalPanelWidthPx = Math.Clamp(clipboard.VerticalPanelWidthPx, 300, 720),
                VerticalPanelHeightPx = Math.Clamp(clipboard.VerticalPanelHeightPx, 340, 1080),
                CustomHorizontalHeightPx = Math.Clamp(clipboard.CustomHorizontalHeightPx, 180, 560),
                PanelOpacityPercent = Math.Clamp(clipboard.PanelOpacityPercent, 45, 100),
                PasteRestoreDelayMs = Math.Clamp(clipboard.PasteRestoreDelayMs, 20, 400),
                MaxPreviewLines = Math.Clamp(clipboard.MaxPreviewLines, 1, 12),
                CustomGroups = clipboard.CustomGroups?.ToList() ?? [],
                QuickReplyGroups = clipboard.QuickReplyGroups?.Count > 0 ? clipboard.QuickReplyGroups.ToList() : ClipboardSettings.CreateDefaultQuickReplyGroups(),
                QuickReplyItems = clipboard.QuickReplyItems?.ToList() ?? [],
                CaptureBlacklistProcesses = clipboard.CaptureBlacklistProcesses?.ToList() ?? [],
                HotkeyBlacklistProcesses = clipboard.HotkeyBlacklistProcesses?.ToList() ?? [],
            },
            Translation = translation with
            {
                WindowWidthPx = Math.Clamp(translation.WindowWidthPx, 320, 760),
                MaxScreenHeightPercent = Math.Clamp(translation.MaxScreenHeightPercent, 40, 95),
                InputBoxMaxHeightPx = Math.Clamp(translation.InputBoxMaxHeightPx, 80, 420),
                FontSize = Math.Clamp(translation.FontSize, 11, 22),
                WindowOpacityPercent = Math.Clamp(translation.WindowOpacityPercent, 50, 100),
                HistoryLimit = Math.Clamp(translation.HistoryLimit, 10, 1000),
                OcrWindowWidthPx = Math.Clamp(translation.OcrWindowWidthPx, 420, 1200),
                OcrWindowHeightPx = Math.Clamp(translation.OcrWindowHeightPx, 280, 900),
                Services = translation.Services?.Count > 0 ? translation.Services.ToList() : TranslationSettings.CreateDefaultServices(),
                OcrServices = translation.OcrServices?.Count > 0 ? translation.OcrServices.ToList() : TranslationSettings.CreateDefaultOcrServices(),
                Favorites = translation.Favorites?.ToList() ?? [],
            },
            SystemOptimization = systemOptimization with
            {
                EnabledTweakIds = systemOptimization.EnabledTweakIds?
                    .Where(id => SystemTweakCatalog.AllTweaks.Any(tweak => string.Equals(tweak.Id, id, StringComparison.OrdinalIgnoreCase)))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList() ?? [],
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

    private static bool IsUntouchedLegacyComboRule(BrightnessHotkeyRule rule) =>
        (string.Equals(rule.RuleId, "hk-combo-down", StringComparison.OrdinalIgnoreCase) &&
         string.Equals(HotkeyStringParser.Normalize(rule.Hotkey), "Ctrl+Alt+PageDown", StringComparison.OrdinalIgnoreCase)) ||
        (string.Equals(rule.RuleId, "hk-combo-up", StringComparison.OrdinalIgnoreCase) &&
         string.Equals(HotkeyStringParser.Normalize(rule.Hotkey), "Ctrl+Alt+PageUp", StringComparison.OrdinalIgnoreCase));

    private static void SaveJson<T>(string path, T value)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(value, SettingsTransferDocument.SerializerOptions));
    }
}
