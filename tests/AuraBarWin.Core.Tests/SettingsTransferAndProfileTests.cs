using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Optimization;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Translation;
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
            SystemOptimization = new SystemOptimizationSettings
            {
                EnabledTweakIds = ["show-file-extensions", "disable-start-bing-search"],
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
        Assert.Equal(["show-file-extensions", "disable-start-bing-search"], imported.Preferences.SystemOptimization.EnabledTweakIds);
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

        Assert.False(library.DeleteProfile(second.Id));
        Assert.Equal(first.Id, library.ActiveProfileId);
        Assert.True(library.DeleteProfile(first.Id));
        Assert.Null(library.ActiveProfileId);
        Assert.Empty(library.Profiles);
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

    [Fact]
    public void ShouldPromptSecretChoice_OnlyWhenCurrentHasSecretsAndDiffersFromTarget()
    {
        var emptySnapshot = PortableSettingsSnapshot.CreateDefault();
        var withSecrets = CreateSnapshotWithSecrets("youdao-key", "youdao-secret", "ocr-key", "ocr-secret");
        var sanitized = SettingsTransferDocument.SanitizeSecrets(withSecrets);
        var sameSecretsDifferentAppearance = withSecrets with
        {
            TaskbarAppearance = new TaskbarAppearanceSettings { NormalState = TaskbarAccentMode.Blur },
        };
        var differentSecrets = CreateSnapshotWithSecrets("other-key", "other-secret", "ocr-key", "ocr-secret");

        Assert.False(SettingsTransferDocument.ShouldPromptSecretChoice(emptySnapshot, withSecrets));
        Assert.False(SettingsTransferDocument.ShouldPromptSecretChoice(emptySnapshot, sanitized));
        Assert.False(SettingsTransferDocument.ShouldPromptSecretChoice(withSecrets, sameSecretsDifferentAppearance));
        Assert.True(SettingsTransferDocument.ShouldPromptSecretChoice(withSecrets, sanitized));
        Assert.True(SettingsTransferDocument.ShouldPromptSecretChoice(withSecrets, differentSecrets));
    }

    [Fact]
    public void PreserveSecretsFrom_RestoresTranslationAndOcrSecretsIntoSanitizedTargetWithoutMutatingTarget()
    {
        var current = CreateSnapshotWithSecrets("my-trans-key", "my-trans-secret", "my-ocr-key", "my-ocr-secret");
        var sanitizedTarget = SettingsTransferDocument.SanitizeSecrets(current) with
        {
            Language = AppLanguage.English,
            AudioSpectrum = new AudioSpectrumSettings { BarCount = 72 },
        };

        var merged = SettingsTransferDocument.PreserveSecretsFrom(sanitizedTarget, current);

        Assert.Equal(AppLanguage.English, merged.Language);
        Assert.Equal(72, merged.AudioSpectrum.BarCount);
        var mergedTrans = Assert.Single(merged.Translation.Services, svc => svc.Id == "svc-youdao-api");
        Assert.Equal("my-trans-key", mergedTrans.ApiKey);
        Assert.Equal("my-trans-secret", mergedTrans.ApiSecret);
        var mergedOcr = Assert.Single(merged.Translation.OcrServices, svc => svc.Id == "ocr-baidu");
        Assert.Equal("my-ocr-key", mergedOcr.ApiKey);
        Assert.Equal("my-ocr-secret", mergedOcr.ApiSecret);

        Assert.False(SettingsTransferDocument.ContainsSecrets(sanitizedTarget));
    }

    [Fact]
    public void PreserveSecretsFrom_FallsBackToUniqueKindAndEndpointWhenIdDiffersAndSkipsAmbiguousMatches()
    {
        var current = PortableSettingsSnapshot.CreateDefault() with
        {
            Translation = new TranslationSettings
            {
                Services =
                [
                    new TranslationServiceConfig
                    {
                        Id = "local-openai-1",
                        Name = "DeepSeek",
                        Kind = TranslationProviderKind.OpenAiCompatible,
                        EndpointUrl = "https://api.deepseek.com/v1/chat/completions/",
                        ApiKey = "sk-deepseek-local",
                    },
                    new TranslationServiceConfig
                    {
                        Id = "ambig-1",
                        Name = "OpenAI A",
                        Kind = TranslationProviderKind.OpenAiCompatible,
                        EndpointUrl = "https://api.openai.com/v1/chat/completions",
                        ApiKey = "sk-a",
                    },
                    new TranslationServiceConfig
                    {
                        Id = "ambig-2",
                        Name = "OpenAI B",
                        Kind = TranslationProviderKind.OpenAiCompatible,
                        EndpointUrl = "https://api.openai.com/v1/chat/completions",
                        ApiKey = "sk-b",
                    },
                ],
                OcrServices =
                [
                    new OcrServiceConfig
                    {
                        Id = "local-vision-1",
                        Name = "Vision",
                        Kind = OcrProviderKind.OpenAiVisionOcr,
                        EndpointUrl = "https://api.openai.com/v1/chat/completions",
                        ApiKey = "sk-vision-local",
                    },
                ],
            },
        };

        var target = PortableSettingsSnapshot.CreateDefault() with
        {
            Translation = new TranslationSettings
            {
                Services =
                [
                    new TranslationServiceConfig
                    {
                        Id = "imported-openai-new-id",
                        Name = "DeepSeek Imported",
                        Kind = TranslationProviderKind.OpenAiCompatible,
                        EndpointUrl = "https://api.deepseek.com/v1/chat/completions",
                        ApiKey = string.Empty,
                    },
                    new TranslationServiceConfig
                    {
                        Id = "imported-ambig-new-id",
                        Name = "OpenAI Imported",
                        Kind = TranslationProviderKind.OpenAiCompatible,
                        EndpointUrl = "https://api.openai.com/v1/chat/completions",
                        ApiKey = string.Empty,
                    },
                ],
                OcrServices =
                [
                    new OcrServiceConfig
                    {
                        Id = "imported-vision-new-id",
                        Name = "Vision Imported",
                        Kind = OcrProviderKind.OpenAiVisionOcr,
                        EndpointUrl = "https://api.openai.com/v1/chat/completions/",
                        ApiKey = string.Empty,
                    },
                ],
            },
        };

        var merged = SettingsTransferDocument.PreserveSecretsFrom(target, current);

        var deepseek = Assert.Single(merged.Translation.Services, svc => svc.Id == "imported-openai-new-id");
        Assert.Equal("sk-deepseek-local", deepseek.ApiKey);

        var ambiguous = Assert.Single(merged.Translation.Services, svc => svc.Id == "imported-ambig-new-id");
        Assert.Equal(string.Empty, ambiguous.ApiKey);

        var vision = Assert.Single(merged.Translation.OcrServices, svc => svc.Id == "imported-vision-new-id");
        Assert.Equal("sk-vision-local", vision.ApiKey);
    }

    private static PortableSettingsSnapshot CreateSnapshotWithSecrets(
        string transApiKey,
        string transApiSecret,
        string ocrApiKey,
        string ocrApiSecret)
    {
        var defaults = PortableSettingsSnapshot.CreateDefault();
        var services = defaults.Translation.Services
            .Select(svc => svc.Id == "svc-youdao-api"
                ? svc with { ApiKey = transApiKey, ApiSecret = transApiSecret, Enabled = true }
                : svc)
            .ToList();
        var ocrServices = defaults.Translation.OcrServices
            .Select(svc => svc.Id == "ocr-baidu"
                ? svc with { ApiKey = ocrApiKey, ApiSecret = ocrApiSecret, Enabled = true }
                : svc)
            .ToList();

        return defaults with
        {
            Translation = defaults.Translation with
            {
                Services = services,
                OcrServices = ocrServices,
            },
        };
    }
}
