using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class DisplayBrightnessTests
{
    [Fact]
    public void VcpCapabilitiesParser_ExtractsVcpCodesAndInputSources()
    {
        const string sample = "(prot(monitor)type(lcd)model(Q27G2G3R4B)cmds(01 02 03)vcp(02 04 10 12 14(05 06) 60(0F 11 12) 62 D6(01 04 05)))";

        var parsed = VcpCapabilitiesParser.Parse(sample);

        Assert.Contains((byte)0x10, parsed.SupportedVcpCodes);
        Assert.Contains((byte)0x12, parsed.SupportedVcpCodes);
        Assert.Contains((byte)0x60, parsed.SupportedVcpCodes);
        Assert.Contains((byte)0x62, parsed.SupportedVcpCodes);
        Assert.Contains((byte)0xD6, parsed.SupportedVcpCodes);
        Assert.Equal(3, parsed.InputSources.Count);
        Assert.Equal("DisplayPort-1", parsed.InputSources[0].Label);
        Assert.Equal("HDMI-1", parsed.InputSources[1].Label);
        Assert.Equal("HDMI-2", parsed.InputSources[2].Label);
    }

    [Fact]
    public void VirtualDisplayFilter_IdentifiesGameViewerAndAllowsPhysicalAoc()
    {
        Assert.True(VirtualDisplayFilter.IsLikelyVirtualDisplay("Generic PnP Monitor", "GameViewer Virtual Display Adapter"));
        Assert.True(VirtualDisplayFilter.IsLikelyVirtualDisplay("Parsec Virtual Display", "Parsec"));
        Assert.False(VirtualDisplayFilter.IsLikelyVirtualDisplay("Q27G2G3R4B", "NVIDIA GeForce RTX 3060"));
    }

    [Fact]
    public void HotkeyStringParser_NormalizesNativeAndComboHotkeys()
    {
        Assert.True(HotkeyStringParser.IsNativeBrightnessKey("BrightnessDown"));
        Assert.True(HotkeyStringParser.IsNativeBrightnessKey("brightnessup"));
        Assert.Equal("BrightnessUp", HotkeyStringParser.Normalize("brightnessup"));
        Assert.Equal("Ctrl+Alt+PageDown", HotkeyStringParser.Normalize("Control + Alt + PageDown"));
        Assert.True(HotkeyStringParser.TryParseCombo("Ctrl+Alt+PageUp", out var mods, out var vk));
        Assert.Equal(HotkeyStringParser.ModControl | HotkeyStringParser.ModAlt, mods);
        Assert.Equal(0x21u, vk);
    }

    [Fact]
    public void DisplayBrightnessDefaults_OnlyIncludeNativeBrightnessKeysAndKeepOsdUnsuppressed()
    {
        var defaults = PortableSettingsSnapshot.CreateDefault();
        Assert.Equal(2, defaults.DisplayBrightness.Hotkeys.Count);
        Assert.All(defaults.DisplayBrightness.Hotkeys, rule => Assert.True(HotkeyStringParser.IsNativeBrightnessKey(rule.Hotkey)));
        Assert.False(defaults.DisplayBrightness.SuppressNativeBrightnessOsd);
    }

    [Fact]
    public void HotkeyConflictPolicy_DetectsCrossModuleDuplicateExternalReservedAndBareKeyConflicts()
    {
        var existing = new List<HotkeyBindingDescriptor>
        {
            new("r1", "显示器亮度 · 第 1 条规则", "Ctrl+Alt+F9", true),
            new("clipboard.hotkey.panel", "历史剪贴板 · 面板快捷键", "Ctrl+Shift+V", true),
            new("r2", "显示器亮度 · 第 2 条规则", "BrightnessUp", true),
        };

        var crossModuleDup = HotkeyConflictPolicy.EvaluateCandidate("Ctrl+Shift+V", "trans.hk.selection", existing, null, allowNativeBrightnessKey: false);
        Assert.Equal(HotkeyConflictSeverity.Conflict, crossModuleDup.Severity);
        Assert.Contains("历史剪贴板", crossModuleDup.Message);

        var external = HotkeyConflictPolicy.EvaluateCandidate("Alt+D", "trans.hk.selection", existing, "全局冲突：已被其他程序占用", allowNativeBrightnessKey: false);
        Assert.Equal(HotkeyConflictSeverity.Conflict, external.Severity);
        Assert.Contains("全局冲突", external.Message);

        var bareKey = HotkeyConflictPolicy.EvaluateCandidate("A", "r3", existing, null);
        Assert.Equal(HotkeyConflictSeverity.Conflict, bareKey.Severity);

        var reserved = HotkeyConflictPolicy.EvaluateCandidate("Ctrl+C", "r3", existing, null);
        Assert.Equal(HotkeyConflictSeverity.Warning, reserved.Severity);

        var clean = HotkeyConflictPolicy.EvaluateCandidate("Alt+D", "trans.hk.selection", existing, null, allowNativeBrightnessKey: false);
        Assert.Equal(HotkeyConflictSeverity.None, clean.Severity);
    }

    [Fact]
    public void BrightnessValueMapper_ParsesVcpHexAndMapsRange()
    {
        Assert.Equal((byte)0x10, BrightnessValueMapper.ParseVcpCodeOrDefault("0x10"));
        Assert.Equal((byte)0x6B, BrightnessValueMapper.ParseVcpCodeOrDefault("6b"));
        Assert.Equal((byte)0x10, BrightnessValueMapper.ParseVcpCodeOrDefault("invalid"));
        Assert.Equal(20, BrightnessValueMapper.MapBrightnessToRange(0, 20, 80));
        Assert.Equal(50, BrightnessValueMapper.MapBrightnessToRange(50, 20, 80));
        Assert.Equal(80, BrightnessValueMapper.MapBrightnessToRange(100, 20, 80));
    }

    [Fact]
    public void BrightnessSchedulePolicy_ResolvesStepAndSmoothInterpolation()
    {
        var theme = new ThemeSwitchSettings { ScheduleSource = ThemeScheduleSource.CustomTime, LightStartHour = 7, DarkStartHour = 19 };
        var settings = new DisplayBrightnessSettings
        {
            ScheduleEnabled = true,
            ScheduleSmoothTransition = false,
            ScheduleEntries =
            [
                new BrightnessScheduleEntry { EntryId = "morning", Enabled = true, TriggerKind = BrightnessScheduleTriggerKind.FixedTime, Hour = 8, Minute = 0, BrightnessPercent = 100 },
                new BrightnessScheduleEntry { EntryId = "night", Enabled = true, TriggerKind = BrightnessScheduleTriggerKind.FixedTime, Hour = 20, Minute = 0, BrightnessPercent = 20 },
            ],
        };

        Assert.Equal(100, BrightnessSchedulePolicy.ResolveTargetBrightness(settings, theme, new DateTime(2027, 1, 2, 14, 0, 0)));
        Assert.Equal(20, BrightnessSchedulePolicy.ResolveTargetBrightness(settings, theme, new DateTime(2027, 1, 2, 23, 0, 0)));

        var smoothSettings = settings with { ScheduleSmoothTransition = true };
        Assert.Equal(60, BrightnessSchedulePolicy.ResolveTargetBrightness(smoothSettings, theme, new DateTime(2027, 1, 2, 14, 0, 0)));
    }

    [Fact]
    public void DesktopModuleResetPolicy_ResetsAndRestoresBrightnessModule()
    {
        var customized = PortableSettingsSnapshot.CreateDefault() with
        {
            DisplayBrightness = new DisplayBrightnessSettings { Enabled = false, SyncAllMonitors = true, TrayWheelStep = 7 },
            SliderSteps = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                ["brightness.tray.wheelstep"] = 2,
                ["monitor.fontsize"] = 1,
            },
        };

        var reset = DesktopModuleResetPolicy.Reset(customized, "Brightness");
        Assert.True(reset.DisplayBrightness.Enabled);
        Assert.False(reset.DisplayBrightness.SyncAllMonitors);
        Assert.False(reset.SliderSteps.ContainsKey("brightness.tray.wheelstep"));
        Assert.True(reset.SliderSteps.ContainsKey("monitor.fontsize"));

        var restored = DesktopModuleResetPolicy.RestoreModule(reset, customized, "Brightness");
        Assert.False(restored.DisplayBrightness.Enabled);
        Assert.True(restored.DisplayBrightness.SyncAllMonitors);
        Assert.Equal(2, restored.SliderSteps["brightness.tray.wheelstep"]);
    }
}
