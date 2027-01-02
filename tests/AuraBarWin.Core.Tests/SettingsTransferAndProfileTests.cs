using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class SettingsTransferAndProfileTests
{
    [Fact]
    public void RoundTrip_ExportAndImport_PreservesPortablePreferences()
    {
        var original = PortableSettingsSnapshot.CreateDefault() with
        {
            Language = AppLanguage.English,
            UiThemeFollowMode = MonitorThemeFollowMode.FollowWindowsMode,
            AutoCheckForUpdates = false,
            SliderSteps = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["spectrum.width"] = 0.25 },
            TaskbarIcons = new TaskbarIconSettings { DynamicCentering = true, KeepVisualCenter = true, AnimationDurationMs = 220, HorizontalOffset = 12 },
            AudioSpectrum = new AudioSpectrumSettings
            {
                BarCount = 96,
                UseGradient = true,
                LinkWithSystemVolume = false,
                SensitivityDb = 42,
                FftBufferSize = 16384,
                IdleBarUseCustomColor = true,
                IdleBarColorHex = "#FF22AAFF",
                IdleBarOpacityPercent = 45,
                ShowPeakCaps = true,
                PeakCapHeight = 3.0,
                PeakCapFallMs = 1200,
                PeakCapUseCustomColor = true,
                PeakCapColorHex = "#FFFFAA00",
                PeakCapOpacityPercent = 75,
                PrimaryOpacityPercent = 90,
                SecondaryOpacityPercent = 55,
                ThemeFollowMode = MonitorThemeFollowMode.FollowAppMode,
            },
            MonitorBar = new TaskbarMonitorBarSettings
            {
                RightClickOpensSettings = true,
                ShowNetworkGraph = true,
                SpeedDigits = 5,
                WrapSingleItemInColumn = true,
                ColumnWidthAdjustment = -6,
                FontWeight = MonitorFontWeight.SemiBold,
                TextOpacityPercent = 85,
                BackgroundOpacityPercent = 70,
                BackgroundThemeFollowMode = MonitorThemeFollowMode.FollowWindowsMode,
                ThemeFollowMode = MonitorThemeFollowMode.FollowAppMode,
                GraphThemeFollowMode = MonitorThemeFollowMode.FollowAppMode,
                GraphBorderUseCustomColor = true,
                GraphBorderColorHex = "#38BDF8",
                GraphBorderOpacityPercent = 65,
                GraphOpacityPercent = 65,
                GraphThresholdColorEnabled = true,
                GraphWarningThreshold = 55,
                GraphCriticalThreshold = 80,
                Columns =
                [
                    new MonitorColumnConfig
                    {
                        ColumnId = "col-custom-width",
                        CustomWidth = 92,
                        TopRow = new MonitorCellConfig { Kind = MetricKind.CpuFrequency, Label = "CPU频率:", Visible = true },
                        BottomRow = new MonitorCellConfig { Kind = MetricKind.BatteryPercentage, Label = "电池:", Visible = false },
                    },
                ],
            },
            DisplayBrightness = new DisplayBrightnessSettings
            {
                Enabled = true,
                InterceptNativeBrightnessKeys = true,
                SyncAllMonitors = true,
                ShowDedicatedTrayIcon = true,
                TrayWheelStep = 4,
                OsdMode = BrightnessOsdMode.ForceTopMost,
                ScheduleEnabled = true,
                ScheduleSmoothTransition = true,
                IdleDimEnabled = true,
                IdleMinutes = 10,
                IdleDimBrightnessPercent = 20,
            },
        };

        var json = SettingsTransferDocument.CreateFrom(original, "0.1.0").ToJson();
        var imported = SettingsTransferDocument.FromJson(json);

        Assert.Equal(SettingsTransferDocument.CurrentSchemaVersion, imported.SchemaVersion);
        Assert.Equal(AppLanguage.English, imported.Preferences.Language);
        Assert.Equal(MonitorThemeFollowMode.FollowWindowsMode, imported.Preferences.UiThemeFollowMode);
        Assert.False(imported.Preferences.AutoCheckForUpdates);
        Assert.Equal(0.25, imported.Preferences.SliderSteps["spectrum.width"]);
        Assert.Equal(96, imported.Preferences.AudioSpectrum.BarCount);
        Assert.True(imported.Preferences.AudioSpectrum.UseGradient);
        Assert.False(imported.Preferences.AudioSpectrum.LinkWithSystemVolume);
        Assert.Equal(42, imported.Preferences.AudioSpectrum.SensitivityDb);
        Assert.Equal(16384, imported.Preferences.AudioSpectrum.FftBufferSize);
        Assert.True(imported.Preferences.AudioSpectrum.IdleBarUseCustomColor);
        Assert.Equal("#FF22AAFF", imported.Preferences.AudioSpectrum.IdleBarColorHex);
        Assert.Equal(45, imported.Preferences.AudioSpectrum.IdleBarOpacityPercent);
        Assert.True(imported.Preferences.AudioSpectrum.ShowPeakCaps);
        Assert.Equal(3.0, imported.Preferences.AudioSpectrum.PeakCapHeight);
        Assert.Equal(1200, imported.Preferences.AudioSpectrum.PeakCapFallMs);
        Assert.True(imported.Preferences.AudioSpectrum.PeakCapUseCustomColor);
        Assert.Equal("#FFFFAA00", imported.Preferences.AudioSpectrum.PeakCapColorHex);
        Assert.Equal(75, imported.Preferences.AudioSpectrum.PeakCapOpacityPercent);
        Assert.Equal(90, imported.Preferences.AudioSpectrum.PrimaryOpacityPercent);
        Assert.Equal(55, imported.Preferences.AudioSpectrum.SecondaryOpacityPercent);
        Assert.Equal(MonitorThemeFollowMode.FollowAppMode, imported.Preferences.AudioSpectrum.ThemeFollowMode);
        Assert.True(imported.Preferences.TaskbarIcons.DynamicCentering);
        Assert.True(imported.Preferences.TaskbarIcons.KeepVisualCenter);
        Assert.Equal(220, imported.Preferences.TaskbarIcons.AnimationDurationMs);
        Assert.Equal(12, imported.Preferences.TaskbarIcons.HorizontalOffset);
        Assert.True(imported.Preferences.MonitorBar.RightClickOpensSettings);
        Assert.True(imported.Preferences.MonitorBar.ShowNetworkGraph);
        Assert.Equal(5, imported.Preferences.MonitorBar.SpeedDigits);
        Assert.True(imported.Preferences.MonitorBar.WrapSingleItemInColumn);
        Assert.Equal(-6, imported.Preferences.MonitorBar.ColumnWidthAdjustment);
        Assert.Equal(MonitorFontWeight.SemiBold, imported.Preferences.MonitorBar.FontWeight);
        Assert.Equal(85, imported.Preferences.MonitorBar.TextOpacityPercent);
        Assert.Equal(70, imported.Preferences.MonitorBar.BackgroundOpacityPercent);
        Assert.Equal(MonitorThemeFollowMode.FollowWindowsMode, imported.Preferences.MonitorBar.ResolveBackgroundThemeFollowMode());
        Assert.Equal(MonitorThemeFollowMode.FollowAppMode, imported.Preferences.MonitorBar.ResolveThemeFollowMode());
        Assert.Equal(MonitorThemeFollowMode.FollowAppMode, imported.Preferences.MonitorBar.ResolveGraphThemeFollowMode());
        Assert.True(imported.Preferences.MonitorBar.GraphBorderUseCustomColor);
        Assert.Equal("#38BDF8", imported.Preferences.MonitorBar.GraphBorderColorHex);
        Assert.Equal(65, imported.Preferences.MonitorBar.GraphBorderOpacityPercent);
        Assert.Equal(65, imported.Preferences.MonitorBar.GraphOpacityPercent);
        Assert.True(imported.Preferences.MonitorBar.GraphThresholdColorEnabled);
        Assert.Single(imported.Preferences.MonitorBar.Columns);
        Assert.Equal(92, imported.Preferences.MonitorBar.Columns[0].CustomWidth);
        Assert.True(imported.Preferences.DisplayBrightness.Enabled);
        Assert.True(imported.Preferences.DisplayBrightness.InterceptNativeBrightnessKeys);
        Assert.True(imported.Preferences.DisplayBrightness.SyncAllMonitors);
        Assert.True(imported.Preferences.DisplayBrightness.ShowDedicatedTrayIcon);
        Assert.Equal(4, imported.Preferences.DisplayBrightness.TrayWheelStep);
        Assert.Equal(BrightnessOsdMode.ForceTopMost, imported.Preferences.DisplayBrightness.OsdMode);
        Assert.True(imported.Preferences.DisplayBrightness.ScheduleSmoothTransition);
        Assert.Equal(20, imported.Preferences.DisplayBrightness.IdleDimBrightnessPercent);
    }

    [Fact]
    public void FromJson_RejectsFutureSchemaVersion()
    {
        const string futureJson = """
        {
          "schemaVersion": 99,
          "appVersion": "9.0.0",
          "preferences": {}
        }
        """;

        var ex = Assert.Throws<SettingsTransferException>(() => SettingsTransferDocument.FromJson(futureJson));
        Assert.Equal(SettingsTransferErrorCode.UnsupportedSchemaVersion, ex.Code);
    }

    [Fact]
    public void ProfileLibrary_SavesActivatesAndPreventsCaseInsensitiveDuplicates()
    {
        var library = new SettingsProfileLibrary();
        var first = library.SaveNewProfile("我的配置-1", PortableSettingsSnapshot.CreateDefault());

        Assert.Equal(first.Id, library.ActiveProfileId);
        Assert.Single(library.Profiles);

        var dupEx = Assert.Throws<SettingsTransferException>(() =>
            library.SaveNewProfile("  我的配置-1 ", PortableSettingsSnapshot.CreateDefault()));
        Assert.Equal(SettingsTransferErrorCode.DuplicateProfileName, dupEx.Code);

        var second = library.SaveNewProfile("游戏性能", PortableSettingsSnapshot.CreateDefault() with
        {
            AudioSpectrum = new AudioSpectrumSettings { Enabled = false },
        });
        Assert.Equal(second.Id, library.ActiveProfileId);

        library.ActivateProfile(first.Id);
        Assert.Equal(first.Id, library.ActiveProfileId);
    }

    [Fact]
    public void ImportDocumentAsProfile_AutomaticallySavesAndActivatesProfile()
    {
        var library = new SettingsProfileLibrary();
        var doc = SettingsTransferDocument.CreateFrom(PortableSettingsSnapshot.CreateDefault() with
        {
            TaskbarAppearance = new TaskbarAppearanceSettings { NormalState = TaskbarAccentMode.Acrylic },
        });

        var imported = library.ImportDocumentAsProfile("迁移配置", doc);
        Assert.Equal(imported.Id, library.ActiveProfileId);
        Assert.Equal(TaskbarAccentMode.Acrylic, imported.Snapshot.TaskbarAppearance.NormalState);
    }
}
