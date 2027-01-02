using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private string? _selectedBrightnessMonitorKey;
    private bool _brightnessVcpListExpanded;

    private UIElement BuildBrightnessPage()
    {
        var page = CreatePage();

        // 1. 基础开关、实时显示器调节与快捷入口
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var detectButton = CreateButton("重新检测显示器", async (_, _) =>
        {
            await _brightnessService.RefreshDisplaysAsync(readCapabilities: true);
            RenderBrightnessDynamicSections();
        }, primary: true);
        detectButton.Margin = new Thickness(0, 0, 8, 4);
        var openFlyoutButton = CreateButton("打开亮度快捷面板", (_, _) => _toggleBrightnessFlyout());
        openFlyoutButton.Margin = new Thickness(0, 0, 8, 4);
        var turnOffButton = CreateButton("立即熄屏", (_, _) =>
            _brightnessService.TurnOffDisplays(_store.Portable.DisplayBrightness.PowerOffBehavior));
        turnOffButton.Margin = new Thickness(0, 0, 0, 4);
        toolbar.Children.Add(detectButton);
        toolbar.Children.Add(openFlyoutButton);
        toolbar.Children.Add(turnOffButton);

        page.Children.Add(CreateCard(
            CreateToggleRow("brightness.enabled", "启用显示器亮度控制", "通过原生 DDC/CI 控制外接显示器硬件背光（如 AOC），无需单独安装 Twinkle Tray。", (_, _) => ApplyBrightnessSettings()),
            CreateDivider(),
            toolbar,
            Register("brightness.live.host", new StackPanel { Margin = new Thickness(0, 0, 0, 10) }),
            CreateToggleRow("brightness.syncall", "同步调节所有显示器", "拖动任意一台显示器亮度时，同时将其他可见显示器同步到相同亮度。", (_, _) => ApplyBrightnessSettings()),
            CreateDivider(),
            CreateToggleRow("brightness.tray.dedicated", "显示独立亮度托盘图标", "在系统托盘增加独立太阳图标（左键弹出亮度滑块、右键打开本页）；不开启也可在「通用设置」把主托盘右键设为打开亮度面板。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.tray.wheel", "托盘图标鼠标滚轮调亮", "鼠标悬停在任务栏托盘区滚动滚轮时直接增减亮度。", (_, _) => ApplyBrightnessSettings()),
            CreateSliderRow("brightness.tray.wheelstep", "滚轮单次调节幅度", "每次滚轮增减的亮度百分比（1%–20%，默认 2%）。", 1, 20, 1, (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.tray.wheelinvert", "反转滚轮方向", "向上滚动降低亮度、向下滚动提高亮度。", (_, _) => ApplyBrightnessSettings())));

        // 2. 快捷键与原生键盘亮度键
        var hotkeyToolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var addHotkeyButton = CreateButton("+ 添加快捷键", (_, _) => AddBrightnessHotkeyRule(), primary: true);
        addHotkeyButton.Margin = new Thickness(0, 0, 8, 4);
        var resetHotkeysButton = CreateButton("恢复默认快捷键", (_, _) =>
        {
            _store.UpdatePortable(current => current with
            {
                DisplayBrightness = current.DisplayBrightness with { Hotkeys = DisplayBrightnessSettings.CreateDefaultHotkeys() },
            });
            RenderBrightnessHotkeys();
        });
        resetHotkeysButton.Margin = new Thickness(0, 0, 8, 4);
        var checkConflictsButton = CreateButton("检测全局快捷键冲突", (_, _) => RunGlobalHotkeyConflictCheckDialog());
        checkConflictsButton.Margin = new Thickness(0, 0, 0, 4);
        hotkeyToolbar.Children.Add(addHotkeyButton);
        hotkeyToolbar.Children.Add(resetHotkeysButton);
        hotkeyToolbar.Children.Add(checkConflictsButton);

        page.Children.Add(CreateCard(
            CreateNote("快捷键配置：BrightnessDown / BrightnessUp 对应所有品牌键盘的 USB HID 标准亮度键（换键盘也通用，按需在列表中启用或删除即可，无需单独开关）；点击「录制按键」可直接录入键盘亮度键或任意组合键，并自动进行全局冲突检测（冲突时自动标红提示）。"),
            CreateToggleRow("brightness.separatehotkeys", "使用快捷键时分开调整各屏亮度", "关闭「同步调节所有显示器」时，允许为每条快捷键单独指定目标显示器。", (_, _) => ApplyBrightnessSettings()),
            CreateComboRow("brightness.osd.mode", "亮度快捷键屏幕提示（OSD）", "按快捷键调亮时在屏幕底部弹出轻量提示条；「最大兼容」会在全屏游戏时自动静默。", [
                ("Disabled", "禁用提示条"),
                ("MaxCompatibility", "最大兼容（推荐）"),
                ("ForceTopMost", "强制置顶显示"),
            ], (_, _) => ApplyBrightnessSettings(), 190),
            CreateComboRow("brightness.power.behavior", "关闭显示器信号方式", "软件信号熄屏后动键鼠即亮；硬件信号会通过 DDC/CI 直接待机或关机（部分显示器响应较慢）。", [
                ("SoftwareSignal", "软件信号（默认）"),
                ("HardwareStandby", "硬件待机（DDC/CI 0x04）"),
                ("HardwarePowerOff", "硬件关机（DDC/CI 0x05）"),
            ], (_, _) => ApplyBrightnessSettings(), 210),
            CreateDivider(),
            hotkeyToolbar,
            Register("brightness.hotkeys.host", new StackPanel())));

        // 3. DDC/CI 硬件功能（逐显示器）
        page.Children.Add(CreateCard(
            CreateNote("DDC/CI 硬件功能：可按每台显示器独立开启对比度、显示器音量、输入源切换、电源控制与自定义 VCP 代码，并支持与亮度联动。"),
            CreateToggleRow("brightness.checkonopen", "打开亮度面板时回读当前值", "每次弹出亮度浮层时重新向显示器查询最新亮度，适合经常按显示器实体按键调光的场景。", (_, _) => ApplyBrightnessSettings()),
            CreateDivider(),
            Register("brightness.ddc.host", new StackPanel())));

        // 4. 定时调亮与闲置自动降亮
        var scheduleToolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var addScheduleButton = CreateButton("+ 添加时间点", (_, _) => AddBrightnessScheduleEntry(), primary: true);
        addScheduleButton.Margin = new Thickness(0, 0, 8, 4);
        scheduleToolbar.Children.Add(addScheduleButton);

        page.Children.Add(CreateCard(
            CreateNote("定时调亮与闲置降亮：日出 / 日落时间点自动复用「自动暗模式」里已配置的城市经纬度坐标。"),
            CreateToggleRow("brightness.schedule.enabled", "启用按时间自动调亮", "按下方时间点列表自动切换显示器亮度。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.schedule.startup", "应用启动时匹配当前时段亮度", "启动后自动应用最近一个已过时间点的亮度设置。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.schedule.smooth", "启用时间点间平滑过渡", "在相邻两个时间点之间连续插值渐变亮度；开启后会周期发送 DDC/CI 指令并覆盖手动调节。", (_, _) => ApplyBrightnessSettings(), perfHint: "略耗 CPU"),
            CreateComboRow("brightness.schedule.speed", "定时亮度调整速度", "触发定时切换时的过渡节奏。", [
                ("Instant", "立即"),
                ("Fast", "较快"),
                ("Normal", "正常"),
                ("Slow", "柔和"),
            ], (_, _) => ApplyBrightnessSettings(), 140),
            scheduleToolbar,
            Register("brightness.schedule.host", new StackPanel()),
            CreateDivider(),
            CreateToggleRow("brightness.idle.enabled", "启用闲置自动降亮", "无键鼠输入达到设定时长后自动压低亮度，有操作立即恢复原亮度。", (_, _) => ApplyBrightnessSettings()),
            CreateSliderRow("brightness.idle.minutes", "闲置时间（分钟）", "0–120 分钟，默认 5 分钟。", 0, 120, 1, (_, _) => ApplyBrightnessSettings()),
            CreateSliderRow("brightness.idle.seconds", "闲置时间（秒）", "额外秒数（0–59 秒）。", 0, 59, 1, (_, _) => ApplyBrightnessSettings()),
            CreateSliderRow("brightness.idle.level", "闲置时降至亮度", "闲置期间目标亮度百分比（0%–100%）。", 0, 100, 1, (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.idle.nofullscreen", "全屏模式下禁用闲置检测", "全屏游戏或演示期间不自动降亮。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.idle.nomedia", "媒体播放时禁用闲置检测", "检测到音频/视频正在播放时不自动降亮。", (_, _) => ApplyBrightnessSettings())));

        // 5. 显示器检测与硬件事件
        page.Children.Add(CreateCard(
            CreateNote("检测模式与硬件同步：默认过滤 UU 远程等虚拟显示器，避免虚拟屏抢占亮度控制。"),
            CreateToggleRow("brightness.ignore.virtual", "自动忽略虚拟显示器（推荐）", "过滤 GameViewer / Parsec / IddSample 等无实体背光的虚拟显示适配器。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.detect.ddc", "启用 DDC/CI 外接显示器检测", "通过 Win32 dxva2 接口识别 DP / HDMI 外接显示器。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.detect.internal", "启用内置显示器背光检测", "支持笔记本电脑或平板的内置屏幕背光接口。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.detect.legacy", "使用兼容 DDC/CI 检测方式", "仅当标准高亮接口无法识别某些老款显示器时开启，直接通过底层 VCP 0x10 探测。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.autoapply", "唤醒或重新连接显示器后自动恢复亮度", "显示器断电重连或系统休眠唤醒后重新应用上次亮度（可在上方逐显示器跳过）。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.powerdetect", "监听系统电源唤醒事件", "在系统休眠/待机恢复后触发显示器重检与亮度恢复。", (_, _) => ApplyBrightnessSettings())));

        return page;
    }

    private void SyncBrightnessControls()
    {
        var settings = _store.Portable.DisplayBrightness;
        SetToggle("brightness.enabled", settings.Enabled);
        SetToggle("brightness.syncall", settings.SyncAllMonitors);
        SetToggle("brightness.tray.dedicated", settings.ShowDedicatedTrayIcon);
        SetToggle("brightness.tray.wheel", settings.TrayWheelEnabled);
        SetSlider("brightness.tray.wheelstep", settings.TrayWheelStep, $"{settings.TrayWheelStep}%");
        SetToggle("brightness.tray.wheelinvert", settings.TrayWheelInvert);
        SetToggle("brightness.separatehotkeys", settings.SeparateHotkeyMonitorControl);
        SetCombo("brightness.osd.mode", settings.OsdMode.ToString());
        SetCombo("brightness.power.behavior", settings.PowerOffBehavior.ToString());
        SetToggle("brightness.checkonopen", settings.CheckCurrentValueOnOpen);
        SetToggle("brightness.schedule.enabled", settings.ScheduleEnabled);
        SetToggle("brightness.schedule.startup", settings.ApplyScheduleOnStartup);
        SetToggle("brightness.schedule.smooth", settings.ScheduleSmoothTransition);
        SetCombo("brightness.schedule.speed", settings.ScheduleTransitionSpeed.ToString());
        SetToggle("brightness.idle.enabled", settings.IdleDimEnabled);
        SetSlider("brightness.idle.minutes", settings.IdleMinutes, $"{settings.IdleMinutes}分");
        SetSlider("brightness.idle.seconds", settings.IdleSeconds, $"{settings.IdleSeconds}秒");
        SetSlider("brightness.idle.level", settings.IdleDimBrightnessPercent, $"{settings.IdleDimBrightnessPercent}%");
        SetToggle("brightness.idle.nofullscreen", settings.DisableIdleDimInFullscreen);
        SetToggle("brightness.idle.nomedia", settings.DisableIdleDimDuringMedia);
        SetToggle("brightness.ignore.virtual", settings.IgnoreVirtualDisplays);
        SetToggle("brightness.detect.ddc", settings.EnableDdcCiDisplays);
        SetToggle("brightness.detect.internal", settings.EnableWmiInternalDisplays);
        SetToggle("brightness.detect.legacy", settings.UseLegacyDdcDetection);
        SetToggle("brightness.autoapply", settings.AutoApplyBrightnessOnHardwareChange);
        SetToggle("brightness.powerdetect", settings.MonitorPowerStateDetection);
        UpdateBrightnessDependentControlStates();
        RenderBrightnessDynamicSections();
    }

    private void ApplyBrightnessSettings()
    {
        if (_isInitializing)
        {
            return;
        }

        var current = _store.Portable.DisplayBrightness;
        Control<TextBlock>("brightness.tray.wheelstep.text").Text = $"{(int)GetSlider("brightness.tray.wheelstep")}%";
        Control<TextBlock>("brightness.idle.minutes.text").Text = $"{(int)GetSlider("brightness.idle.minutes")}分";
        Control<TextBlock>("brightness.idle.seconds.text").Text = $"{(int)GetSlider("brightness.idle.seconds")}秒";
        Control<TextBlock>("brightness.idle.level.text").Text = $"{(int)GetSlider("brightness.idle.level")}%";

        _store.UpdatePortable(snapshot => snapshot with
        {
            DisplayBrightness = current with
            {
                Enabled = GetToggle("brightness.enabled"),
                SyncAllMonitors = GetToggle("brightness.syncall"),
                ShowDedicatedTrayIcon = GetToggle("brightness.tray.dedicated"),
                TrayWheelEnabled = GetToggle("brightness.tray.wheel"),
                TrayWheelStep = (int)GetSlider("brightness.tray.wheelstep"),
                TrayWheelInvert = GetToggle("brightness.tray.wheelinvert"),
                SeparateHotkeyMonitorControl = GetToggle("brightness.separatehotkeys"),
                OsdMode = Enum.Parse<BrightnessOsdMode>(GetCombo("brightness.osd.mode") ?? current.OsdMode.ToString()),
                PowerOffBehavior = Enum.Parse<DisplayPowerOffBehavior>(GetCombo("brightness.power.behavior") ?? current.PowerOffBehavior.ToString()),
                CheckCurrentValueOnOpen = GetToggle("brightness.checkonopen"),
                ScheduleEnabled = GetToggle("brightness.schedule.enabled"),
                ApplyScheduleOnStartup = GetToggle("brightness.schedule.startup"),
                ScheduleSmoothTransition = GetToggle("brightness.schedule.smooth"),
                ScheduleTransitionSpeed = Enum.Parse<DisplayTransitionSpeed>(GetCombo("brightness.schedule.speed") ?? current.ScheduleTransitionSpeed.ToString()),
                IdleDimEnabled = GetToggle("brightness.idle.enabled"),
                IdleMinutes = (int)GetSlider("brightness.idle.minutes"),
                IdleSeconds = (int)GetSlider("brightness.idle.seconds"),
                IdleDimBrightnessPercent = (int)GetSlider("brightness.idle.level"),
                DisableIdleDimInFullscreen = GetToggle("brightness.idle.nofullscreen"),
                DisableIdleDimDuringMedia = GetToggle("brightness.idle.nomedia"),
                IgnoreVirtualDisplays = GetToggle("brightness.ignore.virtual"),
                EnableDdcCiDisplays = GetToggle("brightness.detect.ddc"),
                EnableWmiInternalDisplays = GetToggle("brightness.detect.internal"),
                UseLegacyDdcDetection = GetToggle("brightness.detect.legacy"),
                AutoApplyBrightnessOnHardwareChange = GetToggle("brightness.autoapply"),
                MonitorPowerStateDetection = GetToggle("brightness.powerdetect"),
            },
        });
        UpdateBrightnessDependentControlStates();
    }

    private void UpdateBrightnessDependentControlStates()
    {
        var trayDedicated = GetToggle("brightness.tray.dedicated");
        Control<CheckBox>("brightness.tray.wheel").IsEnabled = trayDedicated;
        var wheelActive = trayDedicated && GetToggle("brightness.tray.wheel");
        SetSliderRowEnabled("brightness.tray.wheelstep", wheelActive);
        Control<CheckBox>("brightness.tray.wheelinvert").IsEnabled = wheelActive;

        var scheduleOn = GetToggle("brightness.schedule.enabled");
        Control<CheckBox>("brightness.schedule.startup").IsEnabled = scheduleOn;
        Control<CheckBox>("brightness.schedule.smooth").IsEnabled = scheduleOn;
        Control<ComboBox>("brightness.schedule.speed").IsEnabled = scheduleOn;

        var idleOn = GetToggle("brightness.idle.enabled");
        SetSliderRowEnabled("brightness.idle.minutes", idleOn);
        SetSliderRowEnabled("brightness.idle.seconds", idleOn);
        SetSliderRowEnabled("brightness.idle.level", idleOn);
        Control<CheckBox>("brightness.idle.nofullscreen").IsEnabled = idleOn;
        Control<CheckBox>("brightness.idle.nomedia").IsEnabled = idleOn;
    }

    private void RenderBrightnessDynamicSections()
    {
        if (!_controls.ContainsKey("brightness.live.host"))
        {
            return;
        }

        RenderBrightnessLiveMonitors();
        RenderBrightnessHotkeys();
        RenderBrightnessDdcEditor();
        RenderBrightnessScheduleEntries();
    }

    private void RenderBrightnessLiveMonitors()
    {
        var host = Control<StackPanel>("brightness.live.host");
        host.Children.Clear();
        var displays = _brightnessService.GetCachedDisplays(includeHidden: true);
        if (displays.Count == 0)
        {
            host.Children.Add(new TextBlock
            {
                Text = "尚未检测到支持 DDC/CI 或内置背光的实体显示器（点击上方「重新检测显示器」探测）。",
                FontSize = 12,
                Foreground = (Brush)FindResource("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 4),
            });
            return;
        }

        foreach (var display in displays)
        {
            var row = new Border
            {
                Background = (Brush)FindResource("InputBackgroundBrush"),
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 0, 0, 6),
            };
            var dock = new DockPanel();
            var valueLabel = new TextBlock
            {
                Text = $"{_brightnessService.GetCurrentBrightness(display.MonitorKey)}%",
                Width = 42,
                TextAlignment = TextAlignment.Right,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(valueLabel, Dock.Right);

            var slider = new Slider
            {
                Width = 220,
                Minimum = 0,
                Maximum = 100,
                Value = _brightnessService.GetCurrentBrightness(display.MonitorKey),
                TickFrequency = 1,
                SmallChange = 1,
                LargeChange = 5,
                IsSnapToTickEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 8, 0),
            };
            var capturedKey = display.MonitorKey;
            slider.ValueChanged += (_, args) =>
            {
                var level = (int)Math.Round(args.NewValue);
                valueLabel.Text = $"{level}%";
                if (_store.Portable.DisplayBrightness.SyncAllMonitors)
                {
                    foreach (var other in _brightnessService.GetCachedDisplays(includeHidden: false))
                    {
                        _brightnessService.SetBrightness(other.MonitorKey, level, notifyOsd: false);
                    }
                }
                else
                {
                    _brightnessService.SetBrightness(capturedKey, level, notifyOsd: false);
                }
            };
            DockPanel.SetDock(slider, Dock.Right);

            var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            infoStack.Children.Add(new TextBlock
            {
                Text = $"{_brightnessService.ResolveDisplayName(display)}  ({display.CommunicationMethod})",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
            });
            infoStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(display.AdapterDescription) ? display.DeviceName : $"{display.DeviceName} · {display.AdapterDescription}",
                FontSize = 10.5,
                Foreground = (Brush)FindResource("MutedTextBrush"),
            });

            dock.Children.Add(valueLabel);
            dock.Children.Add(slider);
            dock.Children.Add(infoStack);
            row.Child = dock;
            host.Children.Add(row);
        }
    }

    private void RenderBrightnessHotkeys()
    {
        var host = Control<StackPanel>("brightness.hotkeys.host");
        host.Children.Clear();
        var rules = _store.Portable.DisplayBrightness.Hotkeys;
        var displays = _brightnessService.GetCachedDisplays(includeHidden: true);

        if (rules.Count == 0)
        {
            host.Children.Add(CreateNote("暂无快捷键规则，点击「+ 添加快捷键」新建。"));
            return;
        }

        var allBindings = CollectAllAppHotkeyBindings();
        for (var index = 0; index < rules.Count; index++)
        {
            var rule = rules[index];
            var normalized = HotkeyStringParser.Normalize(rule.Hotkey);
            var externalConflict = rule.Enabled && !string.IsNullOrWhiteSpace(normalized)
                ? ProbeExternalHotkeyConflict(normalized)
                : null;
            var conflict = rule.Enabled
                ? HotkeyConflictPolicy.EvaluateCandidate(normalized, rule.RuleId, allBindings, externalConflict, allowNativeBrightnessKey: true)
                : HotkeyConflictResult.Ok;

            var card = new Border
            {
                Background = (Brush)FindResource("InputBackgroundBrush"),
                BorderBrush = conflict.HasIssue
                    ? CreateConflictForegroundBrush(conflict.Severity)
                    : (Brush)FindResource("CardBorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 8),
            };
            var stack = new StackPanel();

            var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var hotkeyBox = new TextBox
            {
                Text = rule.Hotkey,
                ToolTip = "留空则不占用全局快捷键；点击右侧「录制按键」可直接按下键盘亮度键（BrightnessDown / BrightnessUp）或任意组合键，并自动进行全局冲突检查。",
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (conflict.HasIssue)
            {
                hotkeyBox.BorderBrush = CreateConflictForegroundBrush(conflict.Severity);
                hotkeyBox.Foreground = CreateConflictForegroundBrush(conflict.Severity);
            }

            var isCapturing = false;
            hotkeyBox.LostFocus += (_, _) =>
            {
                if (!isCapturing)
                {
                    CommitBrightnessHotkeyChange(rule.RuleId, hotkeyBox.Text);
                }
            };

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            var recordBtn = CreateButton("录制按键", (_, _) =>
            {
                isCapturing = true;
                hotkeyBox.Text = "请按下键盘亮度键或组合键（Esc 取消）...";
                hotkeyBox.Focus();
                KeyEventHandler? captureHandler = null;
                Action<string>? nativeCaptureHandler = null;
                RoutedEventHandler? cancelOnBlur = null;

                void CleanupCapture()
                {
                    isCapturing = false;
                    if (captureHandler is not null) hotkeyBox.PreviewKeyDown -= captureHandler;
                    if (nativeCaptureHandler is not null) _displayHotkeyService.NativeBrightnessKeyCaptured -= nativeCaptureHandler;
                    if (cancelOnBlur is not null) hotkeyBox.LostFocus -= cancelOnBlur;
                    _displayHotkeyService.SetNativeKeyCaptureMode(false);
                }

                nativeCaptureHandler = nativeKey =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        CleanupCapture();
                        CommitBrightnessHotkeyChange(rule.RuleId, nativeKey);
                    });
                };

                cancelOnBlur = (_, _) =>
                {
                    if (isCapturing)
                    {
                        CleanupCapture();
                        hotkeyBox.Text = rule.Hotkey;
                    }
                };

                captureHandler = (_, args) =>
                {
                    var key = args.Key == Key.System ? args.SystemKey : args.Key;
                    if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                    {
                        return;
                    }

                    if (key == Key.Escape)
                    {
                        CleanupCapture();
                        hotkeyBox.Text = rule.Hotkey;
                        args.Handled = true;
                        return;
                    }

                    var parts = new List<string>(4);
                    var mods = Keyboard.Modifiers;
                    if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
                    if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
                    if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
                    if ((mods & ModifierKeys.Windows) != 0) parts.Add("Win");
                    parts.Add(key.ToString());
                    var captured = HotkeyStringParser.Normalize(string.Join("+", parts));
                    CleanupCapture();
                    args.Handled = true;
                    CommitBrightnessHotkeyChange(rule.RuleId, captured);
                };

                _displayHotkeyService.NativeBrightnessKeyCaptured += nativeCaptureHandler;
                _displayHotkeyService.SetNativeKeyCaptureMode(true);
                hotkeyBox.PreviewKeyDown += captureHandler;
                hotkeyBox.LostFocus += cancelOnBlur;
            });
            recordBtn.Padding = new Thickness(8, 3, 8, 3);
            recordBtn.FontSize = 11;
            recordBtn.Margin = new Thickness(6, 0, 4, 0);
            var delBtn = CreateButton("删除", (_, _) => DeleteBrightnessHotkeyRule(rule.RuleId));
            delBtn.Padding = new Thickness(8, 3, 8, 3);
            delBtn.FontSize = 11;
            rightBtns.Children.Add(recordBtn);
            rightBtns.Children.Add(delBtn);
            DockPanel.SetDock(rightBtns, Dock.Right);

            var enabledToggle = new CheckBox
            {
                IsChecked = rule.Enabled,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = "启用或停用此快捷键规则",
            };
            enabledToggle.Click += (_, _) => UpdateBrightnessHotkeyRule(rule.RuleId, r => r with { Enabled = enabledToggle.IsChecked == true });
            DockPanel.SetDock(enabledToggle, Dock.Left);

            topRow.Children.Add(rightBtns);
            topRow.Children.Add(enabledToggle);
            topRow.Children.Add(hotkeyBox);
            stack.Children.Add(topRow);

            var bottomWrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            var targetCombo = new ComboBox { Width = 148, Margin = new Thickness(0, 0, 8, 4) };
            targetCombo.Items.Add(new ComboBoxItem { Tag = "*", Content = "所有显示器" });
            foreach (var d in displays)
            {
                targetCombo.Items.Add(new ComboBoxItem { Tag = d.MonitorKey, Content = _brightnessService.ResolveDisplayName(d) });
            }

            SelectComboByTag(targetCombo, rule.AllMonitors ? "*" : rule.TargetMonitorKey);
            targetCombo.SelectionChanged += (_, _) =>
            {
                var tag = SelectedTag(targetCombo) ?? "*";
                UpdateBrightnessHotkeyRule(rule.RuleId, r => r with
                {
                    AllMonitors = tag == "*",
                    TargetMonitorKey = tag == "*" ? string.Empty : tag,
                });
            };

            var actionCombo = new ComboBox { Width = 112, Margin = new Thickness(0, 0, 8, 4) };
            actionCombo.Items.Add(new ComboBoxItem { Tag = nameof(BrightnessHotkeyActionKind.AdjustValue), Content = "增减数值" });
            actionCombo.Items.Add(new ComboBoxItem { Tag = nameof(BrightnessHotkeyActionKind.SetValue), Content = "设为固定值" });
            actionCombo.Items.Add(new ComboBoxItem { Tag = nameof(BrightnessHotkeyActionKind.TurnOffDisplays), Content = "关闭显示器" });
            actionCombo.Items.Add(new ComboBoxItem { Tag = nameof(BrightnessHotkeyActionKind.SetInputSource), Content = "切换输入源" });
            SelectComboByTag(actionCombo, rule.ActionKind.ToString());
            actionCombo.SelectionChanged += (_, _) =>
            {
                if (Enum.TryParse<BrightnessHotkeyActionKind>(SelectedTag(actionCombo), out var kind))
                {
                    UpdateBrightnessHotkeyRule(rule.RuleId, r => r with { ActionKind = kind });
                }
            };

            var metricCombo = new ComboBox
            {
                Width = 96,
                Margin = new Thickness(0, 0, 8, 4),
                IsEnabled = rule.ActionKind is BrightnessHotkeyActionKind.AdjustValue or BrightnessHotkeyActionKind.SetValue,
            };
            metricCombo.Items.Add(new ComboBoxItem { Tag = nameof(BrightnessHotkeyTargetMetric.Brightness), Content = "亮度" });
            metricCombo.Items.Add(new ComboBoxItem { Tag = nameof(BrightnessHotkeyTargetMetric.Contrast), Content = "对比度" });
            metricCombo.Items.Add(new ComboBoxItem { Tag = nameof(BrightnessHotkeyTargetMetric.Volume), Content = "显示器音量" });
            SelectComboByTag(metricCombo, rule.TargetMetric.ToString());
            metricCombo.SelectionChanged += (_, _) =>
            {
                if (Enum.TryParse<BrightnessHotkeyTargetMetric>(SelectedTag(metricCombo), out var metric))
                {
                    UpdateBrightnessHotkeyRule(rule.RuleId, r => r with { TargetMetric = metric });
                }
            };

            var valueBox = new TextBox
            {
                Width = 64,
                Text = rule.Value.ToString(),
                Margin = new Thickness(0, 0, 8, 4),
                IsEnabled = rule.ActionKind != BrightnessHotkeyActionKind.TurnOffDisplays,
                ToolTip = rule.ActionKind == BrightnessHotkeyActionKind.SetInputSource
                    ? "输入源 VCP 十进制值（如 15=DP-1, 17=HDMI-1, 18=HDMI-2）"
                    : "增减或设定的百分比数值（如 -10 / 10 / 80）",
            };
            valueBox.LostFocus += (_, _) => UpdateBrightnessHotkeyRule(rule.RuleId, r => r with { Value = ParseInt(valueBox.Text, r.Value) });

            bottomWrap.Children.Add(targetCombo);
            bottomWrap.Children.Add(actionCombo);
            bottomWrap.Children.Add(metricCombo);
            bottomWrap.Children.Add(valueBox);
            stack.Children.Add(bottomWrap);
            if (conflict.HasIssue)
            {
                stack.Children.Add(new Border
                {
                    Background = CreateConflictBackgroundBrush(conflict.Severity),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 6, 0, 0),
                    Child = new TextBlock
                    {
                        Text = $"⚠ {conflict.Message}",
                        FontSize = 11.5,
                        Foreground = CreateConflictForegroundBrush(conflict.Severity),
                        TextWrapping = TextWrapping.Wrap,
                    },
                });
            }

            card.Child = stack;
            host.Children.Add(card);
        }
    }

    private void RenderBrightnessDdcEditor()
    {
        var host = Control<StackPanel>("brightness.ddc.host");
        host.Children.Clear();
        var displays = _brightnessService.GetCachedDisplays(includeHidden: true);
        if (displays.Count == 0)
        {
            host.Children.Add(CreateNote("检测到支持 DDC/CI 的实体显示器后，将在此显示该显示器的 VCP 高级控制项。"));
            return;
        }

        if (displays.All(d => !string.Equals(d.MonitorKey, _selectedBrightnessMonitorKey, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedBrightnessMonitorKey = displays[0].MonitorKey;
        }

        var selectedDisplay = displays.First(d => string.Equals(d.MonitorKey, _selectedBrightnessMonitorKey, StringComparison.OrdinalIgnoreCase));
        var cfg = _store.Portable.DisplayBrightness.Monitors
                      .FirstOrDefault(m => string.Equals(m.MonitorKey, selectedDisplay.MonitorKey, StringComparison.OrdinalIgnoreCase))
                  ?? new PerMonitorDdcSettings { MonitorKey = selectedDisplay.MonitorKey };

        var selectorRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var selectorCombo = new ComboBox { Width = 240 };
        foreach (var d in displays)
        {
            selectorCombo.Items.Add(new ComboBoxItem { Tag = d.MonitorKey, Content = $"{_brightnessService.ResolveDisplayName(d)} ({d.CommunicationMethod})" });
        }

        SelectComboByTag(selectorCombo, selectedDisplay.MonitorKey);
        selectorCombo.SelectionChanged += (_, _) =>
        {
            _selectedBrightnessMonitorKey = SelectedTag(selectorCombo);
            RenderBrightnessDdcEditor();
        };
        DockPanel.SetDock(selectorCombo, Dock.Right);
        selectorRow.Children.Add(selectorCombo);
        selectorRow.Children.Add(new TextBlock { Text = "当前配置的显示器", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        host.Children.Add(selectorRow);

        var panel = new StackPanel();
        panel.Children.Add(CreateInlineTextRow("自定义显示名称", cfg.CustomName, "留空则使用显示器出厂型号名。", value =>
            UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { CustomName = value })));
        panel.Children.Add(CreateInlineCheckRow("隐藏此显示器", cfg.Hidden, "隐藏后不会出现在亮度快捷面板及统一调节中。", value =>
            UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { Hidden = value })));
        panel.Children.Add(CreateInlineCheckRow("跳过自动应用亮度", cfg.SkipAutoApply, "唤醒、热插拔和闲置降亮时跳过此显示器。", value =>
            UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { SkipAutoApply = value })));

        if (selectedDisplay.SupportsDdcCi)
        {
            panel.Children.Add(CreateDivider());
            panel.Children.Add(CreateInlineTextRow("亮度 VCP 代码", cfg.BrightnessVcpCodeHex, "默认为 0x10；若显示器使用非标准代码（如 0x13 或 0x6B）可在此覆写。", value =>
                UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { BrightnessVcpCodeHex = string.IsNullOrWhiteSpace(value) ? "0x10" : value })));

            panel.Children.Add(CreateInlineCheckRow("启用对比度调节（VCP 0x12）", cfg.ContrastEnabled, "启用后会在亮度快捷面板展示对比度滑块。", value =>
                UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { ContrastEnabled = value })));
            if (cfg.ContrastEnabled)
            {
                panel.Children.Add(CreateInlineRangeRow("对比度范围（最小 / 最大）", cfg.ContrastMin, cfg.ContrastMax, (min, max) =>
                    UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { ContrastMin = min, ContrastMax = max })));
                panel.Children.Add(CreateInlineCheckRow("对比度与亮度绑定", cfg.ContrastLinkedToBrightness, "调整亮度时按设定上下限同步映射对比度。", value =>
                    UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { ContrastLinkedToBrightness = value })));
            }

            panel.Children.Add(CreateInlineCheckRow("启用显示器音量调节（VCP 0x62）", cfg.VolumeEnabled, "用于控制显示器内置扬声器或音频输出口音量。", value =>
                UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { VolumeEnabled = value })));
            if (cfg.VolumeEnabled)
            {
                panel.Children.Add(CreateInlineRangeRow("音量范围（最小 / 最大）", cfg.VolumeMin, cfg.VolumeMax, (min, max) =>
                    UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { VolumeMin = min, VolumeMax = max })));
                panel.Children.Add(CreateInlineCheckRow("显示器音量与亮度绑定", cfg.VolumeLinkedToBrightness, "调整亮度时同步映射显示器音量。", value =>
                    UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { VolumeLinkedToBrightness = value })));
            }

            panel.Children.Add(CreateInlineCheckRow("启用输入源快速切换（VCP 0x60）", cfg.InputSwitchEnabled, "部分显示器切换输入源可能导致短暂黑屏，请确认支持。", value =>
                UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { InputSwitchEnabled = value })));
            if (cfg.InputSwitchEnabled && selectedDisplay.InputSources.Count > 0)
            {
                var inputBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                foreach (var src in selectedDisplay.InputSources)
                {
                    var btn = CreateButton(src.Label, (_, _) => _brightnessService.SetInputSource(selectedDisplay.MonitorKey, src.VcpValue));
                    btn.Padding = new Thickness(9, 3, 9, 3);
                    btn.FontSize = 11;
                    btn.Margin = new Thickness(0, 0, 6, 4);
                    inputBar.Children.Add(btn);
                }

                panel.Children.Add(inputBar);
            }

            panel.Children.Add(CreateInlineCheckRow("启用电源状态控制（VCP 0xD6）", cfg.PowerStateEnabled, "在亮度面板提供此显示器的独立关机/待机按钮。", value =>
                UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with { PowerStateEnabled = value })));

            var vcpContent = new StackPanel { Margin = new Thickness(0, 6, 0, 4) };
            if (selectedDisplay.SupportedVcpCodes.Count > 0)
            {
                var codesText = string.Join("，", selectedDisplay.SupportedVcpCodes.Select(VcpCapabilitiesParser.ResolveVcpCodeLabel));
                vcpContent.Children.Add(new TextBlock
                {
                    Text = codesText,
                    FontSize = 11.5,
                    Foreground = (Brush)FindResource("SecondaryTextBrush"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 8),
                });
            }
            else
            {
                vcpContent.Children.Add(CreateNote("该显示器未返回能力字符串，仍可手动测试标准 VCP 代码（如 0x10 / 0x12 / 0x60 / 0x62 / 0xD6）。"));
            }

            foreach (var custom in cfg.CustomVcpFeatures)
            {
                var customRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                var removeBtn = CreateButton("删除", (_, _) => UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m =>
                    m with { CustomVcpFeatures = m.CustomVcpFeatures.Where(f => f.FeatureId != custom.FeatureId).ToList() }));
                removeBtn.Padding = new Thickness(7, 2, 7, 2);
                removeBtn.FontSize = 11;
                DockPanel.SetDock(removeBtn, Dock.Right);

                var inputs = new WrapPanel();
                var nameBox = new TextBox { Width = 110, Text = custom.Name, Margin = new Thickness(0, 0, 6, 0), ToolTip = "功能名称" };
                var codeBox = new TextBox { Width = 68, Text = custom.VcpCodeHex, Margin = new Thickness(0, 0, 6, 0), ToolTip = "十六进制 VCP 代码（如 0x14）" };
                var minBox = new TextBox { Width = 52, Text = custom.MinValue.ToString(), Margin = new Thickness(0, 0, 6, 0), ToolTip = "最小值" };
                var maxBox = new TextBox { Width = 52, Text = custom.MaxValue.ToString(), Margin = new Thickness(0, 0, 6, 0), ToolTip = "最大值" };
                void SaveCustom() => UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m => m with
                {
                    CustomVcpFeatures = m.CustomVcpFeatures.Select(f => f.FeatureId == custom.FeatureId
                        ? f with
                        {
                            Name = string.IsNullOrWhiteSpace(nameBox.Text) ? "自定义 VCP" : nameBox.Text.Trim(),
                            VcpCodeHex = string.IsNullOrWhiteSpace(codeBox.Text) ? "0x10" : codeBox.Text.Trim(),
                            MinValue = ParseInt(minBox.Text, f.MinValue),
                            MaxValue = ParseInt(maxBox.Text, f.MaxValue),
                        }
                        : f).ToList(),
                });
                nameBox.LostFocus += (_, _) => SaveCustom();
                codeBox.LostFocus += (_, _) => SaveCustom();
                minBox.LostFocus += (_, _) => SaveCustom();
                maxBox.LostFocus += (_, _) => SaveCustom();
                inputs.Children.Add(nameBox);
                inputs.Children.Add(codeBox);
                inputs.Children.Add(minBox);
                inputs.Children.Add(maxBox);
                customRow.Children.Add(removeBtn);
                customRow.Children.Add(inputs);
                vcpContent.Children.Add(customRow);
            }

            var addCustomBtn = CreateButton("+ 添加自定义 VCP 功能", (_, _) => UpdatePerMonitorDdc(selectedDisplay.MonitorKey, m =>
            {
                var nextList = m.CustomVcpFeatures.ToList();
                nextList.Add(new CustomVcpFeatureConfig { FeatureId = $"vcp-{Guid.NewGuid():N}"[..12], Name = "自定义 VCP", VcpCodeHex = "0x10" });
                return m with { CustomVcpFeatures = nextList };
            }));
            addCustomBtn.HorizontalAlignment = HorizontalAlignment.Left;
            addCustomBtn.Padding = new Thickness(10, 4, 10, 4);
            addCustomBtn.FontSize = 11.5;
            vcpContent.Children.Add(addCustomBtn);

            var vcpExpander = new Expander
            {
                Header = $"该显示器报告的所有 VCP 代码（{selectedDisplay.SupportedVcpCodes.Count} 项）与自定义功能",
                Content = vcpContent,
                IsExpanded = _brightnessVcpListExpanded,
                Margin = new Thickness(0, 4, 0, 2),
            };
            vcpExpander.Expanded += (_, _) => _brightnessVcpListExpanded = true;
            vcpExpander.Collapsed += (_, _) => _brightnessVcpListExpanded = false;
            panel.Children.Add(vcpExpander);
        }

        host.Children.Add(panel);
    }

    private void RenderBrightnessScheduleEntries()
    {
        var host = Control<StackPanel>("brightness.schedule.host");
        host.Children.Clear();
        var entries = _store.Portable.DisplayBrightness.ScheduleEntries;
        if (entries.Count == 0)
        {
            host.Children.Add(CreateNote("暂无定时调亮时间点，点击「+ 添加时间点」创建（支持固定时间、日出、日落）。"));
            return;
        }

        foreach (var entry in entries)
        {
            var row = new Border
            {
                Background = (Brush)FindResource("InputBackgroundBrush"),
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
            };
            var dock = new DockPanel();
            var delBtn = CreateButton("删除", (_, _) => DeleteBrightnessScheduleEntry(entry.EntryId));
            delBtn.Padding = new Thickness(8, 3, 8, 3);
            delBtn.FontSize = 11;
            DockPanel.SetDock(delBtn, Dock.Right);

            var wrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            var enableBox = new CheckBox { IsChecked = entry.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            enableBox.Click += (_, _) => UpdateBrightnessScheduleEntry(entry.EntryId, e => e with { Enabled = enableBox.IsChecked == true });

            var kindCombo = new ComboBox { Width = 104, Margin = new Thickness(0, 0, 8, 0) };
            kindCombo.Items.Add(new ComboBoxItem { Tag = nameof(BrightnessScheduleTriggerKind.FixedTime), Content = "固定时间" });
            kindCombo.Items.Add(new ComboBoxItem { Tag = nameof(BrightnessScheduleTriggerKind.Sunrise), Content = "日出" });
            kindCombo.Items.Add(new ComboBoxItem { Tag = nameof(BrightnessScheduleTriggerKind.Sunset), Content = "日落" });
            SelectComboByTag(kindCombo, entry.TriggerKind.ToString());
            kindCombo.SelectionChanged += (_, _) =>
            {
                if (Enum.TryParse<BrightnessScheduleTriggerKind>(SelectedTag(kindCombo), out var kind))
                {
                    UpdateBrightnessScheduleEntry(entry.EntryId, e => e with { TriggerKind = kind });
                }
            };
            wrap.Children.Add(enableBox);
            wrap.Children.Add(kindCombo);

            if (entry.TriggerKind == BrightnessScheduleTriggerKind.FixedTime)
            {
                var hourBox = new TextBox { Width = 42, Text = entry.Hour.ToString("00"), ToolTip = "小时 (0–23)" };
                var minBox = new TextBox { Width = 42, Text = entry.Minute.ToString("00"), Margin = new Thickness(0, 0, 8, 0), ToolTip = "分钟 (0–59)" };
                hourBox.LostFocus += (_, _) => UpdateBrightnessScheduleEntry(entry.EntryId, e => e with { Hour = Math.Clamp(ParseInt(hourBox.Text, e.Hour), 0, 23) });
                minBox.LostFocus += (_, _) => UpdateBrightnessScheduleEntry(entry.EntryId, e => e with { Minute = Math.Clamp(ParseInt(minBox.Text, e.Minute), 0, 59) });
                wrap.Children.Add(hourBox);
                wrap.Children.Add(new TextBlock { Text = " : ", VerticalAlignment = VerticalAlignment.Center });
                wrap.Children.Add(minBox);
            }
            else
            {
                var offsetBox = new TextBox { Width = 60, Text = entry.OffsetMinutes.ToString(), Margin = new Thickness(0, 0, 8, 0), ToolTip = "相对日出/日落的偏移分钟（正数延后、负数提前）" };
                offsetBox.LostFocus += (_, _) => UpdateBrightnessScheduleEntry(entry.EntryId, e => e with { OffsetMinutes = Math.Clamp(ParseInt(offsetBox.Text, e.OffsetMinutes), -180, 180) });
                wrap.Children.Add(new TextBlock { Text = "偏移(分) ", VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 });
                wrap.Children.Add(offsetBox);
            }

            var levelBox = new TextBox { Width = 52, Text = entry.BrightnessPercent.ToString(), ToolTip = "目标亮度 (0–100%)" };
            levelBox.LostFocus += (_, _) => UpdateBrightnessScheduleEntry(entry.EntryId, e => e with { BrightnessPercent = Math.Clamp(ParseInt(levelBox.Text, e.BrightnessPercent), 0, 100) });
            wrap.Children.Add(new TextBlock { Text = "亮度 ", VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 });
            wrap.Children.Add(levelBox);
            wrap.Children.Add(new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, Margin = new Thickness(2, 0, 0, 0) });

            dock.Children.Add(delBtn);
            dock.Children.Add(wrap);
            row.Child = dock;
            host.Children.Add(row);
        }
    }

    private UIElement CreateInlineTextRow(string title, string value, string tooltip, Action<string> onCommit)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
        var box = new TextBox { Width = 180, Text = value, VerticalAlignment = VerticalAlignment.Center };
        box.LostFocus += (_, _) => onCommit(box.Text.Trim());
        DockPanel.SetDock(box, Dock.Right);
        row.Children.Add(box);
        row.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, ToolTip = tooltip });
        return row;
    }

    private UIElement CreateInlineCheckRow(string title, bool isChecked, string tooltip, Action<bool> onChanged)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
        var toggle = new CheckBox
        {
            Style = (Style)FindResource("AppleToggleSwitchStyle"),
            IsChecked = isChecked,
            VerticalAlignment = VerticalAlignment.Center,
        };
        toggle.Click += (_, _) => onChanged(toggle.IsChecked == true);
        DockPanel.SetDock(toggle, Dock.Right);
        row.Children.Add(toggle);
        row.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, ToolTip = tooltip });
        return row;
    }

    private UIElement CreateInlineRangeRow(string title, int minVal, int maxVal, Action<int, int> onChanged)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
        var host = new StackPanel { Orientation = Orientation.Horizontal };
        var minBox = new TextBox { Width = 54, Text = minVal.ToString(), ToolTip = "最小值 (0–100)" };
        var maxBox = new TextBox { Width = 54, Text = maxVal.ToString(), ToolTip = "最大值 (0–100)" };
        void Commit()
        {
            var lo = Math.Clamp(ParseInt(minBox.Text, minVal), 0, 100);
            var hi = Math.Clamp(ParseInt(maxBox.Text, maxVal), 0, 100);
            onChanged(Math.Min(lo, hi), Math.Max(lo, hi));
        }

        minBox.LostFocus += (_, _) => Commit();
        maxBox.LostFocus += (_, _) => Commit();
        host.Children.Add(minBox);
        host.Children.Add(new TextBlock { Text = "  ~  ", VerticalAlignment = VerticalAlignment.Center });
        host.Children.Add(maxBox);
        DockPanel.SetDock(host, Dock.Right);
        row.Children.Add(host);
        row.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private void AddBrightnessHotkeyRule()
    {
        _store.UpdatePortable(current =>
        {
            var list = current.DisplayBrightness.Hotkeys.ToList();
            list.Add(new BrightnessHotkeyRule
            {
                RuleId = $"hk-{Guid.NewGuid():N}"[..12],
                Enabled = true,
                Hotkey = string.Empty,
                AllMonitors = true,
                ActionKind = BrightnessHotkeyActionKind.AdjustValue,
                TargetMetric = BrightnessHotkeyTargetMetric.Brightness,
                Value = 10,
            });
            return current with { DisplayBrightness = current.DisplayBrightness with { Hotkeys = list } };
        });
        RenderBrightnessHotkeys();
    }

    private void CommitBrightnessHotkeyChange(string ruleId, string? rawInput)
    {
        var normalized = HotkeyStringParser.Normalize(rawInput);
        var existingRule = _store.Portable.DisplayBrightness.Hotkeys.FirstOrDefault(r => r.RuleId == ruleId);
        if (existingRule is null)
        {
            return;
        }

        if (string.Equals(HotkeyStringParser.Normalize(existingRule.Hotkey), normalized, StringComparison.OrdinalIgnoreCase))
        {
            RenderBrightnessHotkeys();
            return;
        }

        if (!string.IsNullOrWhiteSpace(normalized))
        {
            var externalConflict = ProbeExternalHotkeyConflict(normalized);
            var result = HotkeyConflictPolicy.EvaluateCandidate(normalized, ruleId, CollectAllAppHotkeyBindings(), externalConflict, allowNativeBrightnessKey: true);
            if (result.HasIssue)
            {
                var choice = MessageBox.Show(
                    $"检测到快捷键「{normalized}」存在冲突或风险：\n\n{result.Message}\n\n是否取消本次设置并重新录制？\n（点击「是」取消更改；点击「否」强制保存）",
                    "全局快捷键冲突检查",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (choice == MessageBoxResult.Yes)
                {
                    RenderBrightnessHotkeys();
                    return;
                }
            }
        }

        UpdateBrightnessHotkeyRule(ruleId, r => r with { Hotkey = normalized });
    }

    private void UpdateBrightnessHotkeyRule(string ruleId, Func<BrightnessHotkeyRule, BrightnessHotkeyRule> mutator)
    {
        _store.UpdatePortable(current =>
        {
            var list = current.DisplayBrightness.Hotkeys.Select(r => r.RuleId == ruleId ? mutator(r) : r).ToList();
            return current with { DisplayBrightness = current.DisplayBrightness with { Hotkeys = list } };
        });
        RenderBrightnessHotkeys();
    }

    private void DeleteBrightnessHotkeyRule(string ruleId)
    {
        _store.UpdatePortable(current =>
        {
            var list = current.DisplayBrightness.Hotkeys.Where(r => r.RuleId != ruleId).ToList();
            return current with { DisplayBrightness = current.DisplayBrightness with { Hotkeys = list } };
        });
        RenderBrightnessHotkeys();
    }

    private void UpdatePerMonitorDdc(string monitorKey, Func<PerMonitorDdcSettings, PerMonitorDdcSettings> mutator)
    {
        _store.UpdatePortable(current =>
        {
            var list = current.DisplayBrightness.Monitors.ToList();
            var idx = list.FindIndex(m => string.Equals(m.MonitorKey, monitorKey, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                list[idx] = mutator(list[idx]);
            }
            else
            {
                list.Add(mutator(new PerMonitorDdcSettings { MonitorKey = monitorKey }));
            }

            return current with { DisplayBrightness = current.DisplayBrightness with { Monitors = list } };
        });
        RenderBrightnessDynamicSections();
    }

    private void AddBrightnessScheduleEntry()
    {
        _store.UpdatePortable(current =>
        {
            var list = current.DisplayBrightness.ScheduleEntries.ToList();
            list.Add(new BrightnessScheduleEntry
            {
                EntryId = $"sch-{Guid.NewGuid():N}"[..12],
                Enabled = true,
                TriggerKind = list.Count == 0 ? BrightnessScheduleTriggerKind.FixedTime : BrightnessScheduleTriggerKind.Sunset,
                Hour = 8,
                Minute = 0,
                BrightnessPercent = list.Count == 0 ? 90 : 40,
            });
            return current with { DisplayBrightness = current.DisplayBrightness with { ScheduleEntries = list } };
        });
        RenderBrightnessScheduleEntries();
    }

    private void UpdateBrightnessScheduleEntry(string entryId, Func<BrightnessScheduleEntry, BrightnessScheduleEntry> mutator)
    {
        _store.UpdatePortable(current =>
        {
            var list = current.DisplayBrightness.ScheduleEntries.Select(e => e.EntryId == entryId ? mutator(e) : e).ToList();
            return current with { DisplayBrightness = current.DisplayBrightness with { ScheduleEntries = list } };
        });
        RenderBrightnessScheduleEntries();
    }

    private void DeleteBrightnessScheduleEntry(string entryId)
    {
        _store.UpdatePortable(current =>
        {
            var list = current.DisplayBrightness.ScheduleEntries.Where(e => e.EntryId != entryId).ToList();
            return current with { DisplayBrightness = current.DisplayBrightness with { ScheduleEntries = list } };
        });
        RenderBrightnessScheduleEntries();
    }
}
