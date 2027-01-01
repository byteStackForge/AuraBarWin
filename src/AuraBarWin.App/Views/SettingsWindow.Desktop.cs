using System.Windows;
using System.Windows.Controls;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private static readonly (string Tag, string Text)[] AccentModeOptions =
    [
        ("Normal", "正常"),
        ("Clear", "透明"),
        ("Opaque", "不透明"),
        ("Blur", "模糊"),
        ("Acrylic", "亚克力"),
    ];

    private void SetToggle(string key, bool value) => Control<System.Windows.Controls.CheckBox>(key).IsChecked = value;
    private bool GetToggle(string key) => Control<System.Windows.Controls.CheckBox>(key).IsChecked == true;
    private void SetText(string key, string? value) => Control<TextBox>(key).Text = value ?? string.Empty;
    private string GetText(string key) => Control<TextBox>(key).Text.Trim();
    private void SetCombo(string key, string? tag) => SelectComboByTag(Control<ComboBox>(key), tag);
    private string? GetCombo(string key) => SelectedTag(Control<ComboBox>(key));

    private void SetSlider(string key, double value, string display)
    {
        var slider = Control<Slider>(key);
        if (slider.Tag is SliderAdjustmentOptions options)
        {
            var stepBox = _controls.TryGetValue($"{key}.step", out var control) ? control as TextBox : null;
            ApplySliderStep(slider, stepBox, ResolveSliderStep(options, slider.Minimum, slider.Maximum));
        }

        slider.Value = value;
        Control<TextBlock>($"{key}.text").Text = display;
    }

    private double GetSlider(string key) => Control<Slider>(key).Value;

    private UIElement BuildTaskbarPage()
    {
        var page = CreatePage();
        page.Children.Add(CreateCard(
            CreateToggleRow("taskbar.enabled", "启用透明任务栏", "完全复刻 TranslucentTB 的动态状态、颜色和透明度。", (_, _) => ApplyTaskbarSettings()),
            CreateDivider(),
            CreateComboRow("taskbar.normal.mode", "常规状态样式", "桌面没有最大化窗口、开始菜单或搜索界面时生效。", AccentModeOptions, (_, _) => ApplyTaskbarSettings()),
            CreateColorRow("taskbar.normal.color", "常规状态颜色", "点击选择颜色，高级用户也可直接输入 RGB 代码。", (_, _) => ApplyTaskbarSettings()),
            CreateSliderRow("taskbar.normal.opacity", "常规状态不透明度", "0 为完全透明，255 为完全不透明。", 0, 255, 1, (_, _) => ApplyTaskbarSettings())));

        page.Children.Add(CreateDynamicRuleCard("start", "打开开始菜单", "开始菜单打开时应用独立样式，默认保持透明。", "dynamic-start"));
        page.Children.Add(CreateDynamicRuleCard("search", "打开小娜 / 搜索", "Windows 搜索界面打开时应用独立样式。", "dynamic-cortana"));
        var maximizedCard = CreateDynamicRuleCard("maximized", "窗口最大化", "窗口最大化时切换样式；默认保持透明，并支持 Aero Peek 时恢复常规。", "dynamic-ws");
        ((StackPanel)maximizedCard.Child).Children.Add(CreateToggleRow("taskbar.maximized.regularpeek", "Aero Peek 时恢复常规样式", "鼠标停留在显示桌面预览按钮时，临时按常规状态渲染。", (_, _) => ApplyTaskbarSettings()));
        page.Children.Add(maximizedCard);
        page.Children.Add(CreateDynamicRuleCard("taskview", "打开时间轴 / 任务视图", "任务视图打开时应用独立样式。", "dynamic-timeline"));
        page.Children.Add(CreateCard(
            CreateNote("高级任务栏选项：控制显示桌面按钮和副显示器。"),
            CreateComboRow("taskbar.peek.mode", "显示桌面预览按钮", "控制任务栏最右侧「显示桌面」按钮。", [
                ("Always", "总是显示"),
                ("Dynamic", "动态（透明时隐藏）"),
                ("Never", "从不显示"),
            ], (_, _) => ApplyTaskbarSettings()),
            CreateToggleRow("taskbar.peek.onlymain", "仅考虑主显示器", "动态显示桌面预览按钮时仅参考主屏状态。", (_, _) => ApplyTaskbarSettings()),
            CreateToggleRow("taskbar.secondary", "同步副显示器任务栏", "将当前样式同步到所有副屏任务栏。", (_, _) => ApplyTaskbarSettings())));
        return page;
    }

    private Border CreateDynamicRuleCard(string id, string title, string description, string sourceName)
    {
        return CreateCard(
            CreateNote($"{title}（对应 TranslucentTB {sourceName}）：{description}"),
            CreateToggleRow($"rule.{id}.enabled", $"启用{title}动态规则", string.Empty, (_, _) => ApplyTaskbarSettings()),
            CreateComboRow($"rule.{id}.mode", "任务栏样式", string.Empty, AccentModeOptions, (_, _) => ApplyTaskbarSettings()),
            CreateColorRow($"rule.{id}.color", "颜色", "点击选择颜色，高级用户也可直接输入 RGB 代码。", (_, _) => ApplyTaskbarSettings()),
            CreateSliderRow($"rule.{id}.opacity", "不透明度", "0–255。", 0, 255, 1, (_, _) => ApplyTaskbarSettings()));
    }

    private void SyncTaskbarControls()
    {
        var settings = _store.Portable.TaskbarAppearance;
        SetToggle("taskbar.enabled", settings.Enabled);
        SetCombo("taskbar.normal.mode", settings.NormalState.ToString());
        SetText("taskbar.normal.color", settings.NormalColorHex);
        SetSlider("taskbar.normal.opacity", settings.NormalOpacity, settings.NormalOpacity.ToString());
        SetCombo("taskbar.peek.mode", settings.PeekButtonMode.ToString());
        SetToggle("taskbar.peek.onlymain", settings.PeekOnlyMainMonitor);
        SetToggle("taskbar.secondary", settings.ApplyToSecondaryMonitors);
        SetToggle("taskbar.maximized.regularpeek", settings.RegularOnAeroPeek);
        SyncDynamicRule("maximized", settings.MaximizedWindow);
        SyncDynamicRule("start", settings.StartMenuOpen);
        SyncDynamicRule("search", settings.SearchOpen);
        SyncDynamicRule("taskview", settings.TaskViewOpen);
    }

    private void SyncDynamicRule(string id, DynamicTaskbarRule rule)
    {
        SetToggle($"rule.{id}.enabled", rule.Enabled);
        SetCombo($"rule.{id}.mode", rule.Mode.ToString());
        SetText($"rule.{id}.color", rule.ColorHex);
        SetSlider($"rule.{id}.opacity", rule.Opacity, rule.Opacity.ToString());
    }

    private DynamicTaskbarRule ReadDynamicRule(string id, DynamicTaskbarRule fallback)
    {
        return fallback with
        {
            Enabled = GetToggle($"rule.{id}.enabled"),
            Mode = Enum.Parse<TaskbarAccentMode>(GetCombo($"rule.{id}.mode") ?? fallback.Mode.ToString()),
            ColorHex = GetText($"rule.{id}.color"),
            Opacity = (int)GetSlider($"rule.{id}.opacity"),
        };
    }

    private void ApplyTaskbarSettings()
    {
        if (_isInitializing)
        {
            return;
        }

        var current = _store.Portable.TaskbarAppearance;
        Control<TextBlock>("taskbar.normal.opacity.text").Text = ((int)GetSlider("taskbar.normal.opacity")).ToString();
        foreach (var id in new[] { "maximized", "start", "search", "taskview" })
        {
            Control<TextBlock>($"rule.{id}.opacity.text").Text = ((int)GetSlider($"rule.{id}.opacity")).ToString();
        }

        _store.UpdatePortable(snapshot => snapshot with
        {
            TaskbarAppearance = current with
            {
                Enabled = GetToggle("taskbar.enabled"),
                NormalState = Enum.Parse<TaskbarAccentMode>(GetCombo("taskbar.normal.mode") ?? current.NormalState.ToString()),
                NormalColorHex = GetText("taskbar.normal.color"),
                NormalOpacity = (int)GetSlider("taskbar.normal.opacity"),
                PeekButtonMode = Enum.Parse<AeroPeekButtonMode>(GetCombo("taskbar.peek.mode") ?? current.PeekButtonMode.ToString()),
                PeekOnlyMainMonitor = GetToggle("taskbar.peek.onlymain"),
                ApplyToSecondaryMonitors = GetToggle("taskbar.secondary"),
                RegularOnAeroPeek = GetToggle("taskbar.maximized.regularpeek"),
                MaximizedWindow = ReadDynamicRule("maximized", current.MaximizedWindow),
                StartMenuOpen = ReadDynamicRule("start", current.StartMenuOpen),
                SearchOpen = ReadDynamicRule("search", current.SearchOpen),
                TaskViewOpen = ReadDynamicRule("taskview", current.TaskViewOpen),
            },
        });
    }

    private UIElement BuildSpectrumPage()
    {
        var page = CreatePage();
        page.Children.Add(CreateCard(
            CreateToggleRow("spectrum.enabled", "启用音频频谱", "替代 Rainmeter + Fountain of Colors，默认 120 根频谱柱。", (_, _) => ApplySpectrumSettings()),
            CreateDivider(),
            CreateSliderRow("spectrum.opacity", "整体透明度", "与 Fountain of Colors 透明度设置对应。", 20, 100, 5, (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.pause.fullscreen", "全屏游戏时自动暂停", "避免频谱覆盖游戏画面。", (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.fade.idle", "静音时淡出并休眠", "静音持续 1.5 秒后停止 FFT 与绘制，降低 CPU 占用。", (_, _) => ApplySpectrumSettings())));

        page.Children.Add(CreateCard(
            CreateNote("位置与柱体：先选择定位方式，再调整柱体布局和生长方向。"),
            CreateComboRow("spectrum.alignment", "频谱位置", "自定义坐标采用任务栏左侧为起点的 DIP 偏移。", [
                ("CustomOffset", "自定义偏移"),
                ("TaskbarLeftIdleArea", "任务栏左侧空闲区"),
                ("TaskbarCenter", "任务栏居中"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.offset", "自定义 X 坐标", "仅自定义偏移模式生效；以任务栏左侧为起点，最大 10000 DIP，允许超出屏幕。其他定位模式下不可编辑并保留原值。", 0, 10000, 5, (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.offset.y", "自定义 Y 坐标", "相对任务栏顶部的偏移。", -20, 20, 1, (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.count", "频谱柱数量", "推荐 80–120，最多 480。", 2, 480, 1, (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.width", "柱体厚度", "每根频谱柱宽度（DIP）。", 1, 12, 0.5, (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.gap", "柱体间距", "相邻频谱柱之间的空隙。", 0, 8, 0.5, (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.idle.visible", "静音时显示底部基线（Idle）", "对应原插件的 Idle 显示设置；关闭后，无信号的能量柱高度为 0，不再显示一条线。", (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.height.min", "底部基线高度", "开启 Idle 基线后生效，支持 0–8 像素。", 0, 8, 0.5, (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.height", "峰值最大高度", "能量达到满量程时允许的最高柱体高度，并非所有柱子的固定高度；支持 12–120 像素，超出任务栏的部分向上延伸。调节时频谱区域会显示虚线高度标尺。", 12, 120, 1, (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.mirror", "Mirror（左右镜像）", "反转频段从左到右的排列顺序。", (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.invert", "Invert（上下翻转）", "让频谱柱从任务栏顶部向下生长。", (_, _) => ApplySpectrumSettings())));

        page.Children.Add(CreateCard(
            CreateNote("音频分析：调整采样、平滑和频率范围，高级参数保持与原 Fountain of Colors 对应。"),
            CreateSliderRow("spectrum.sensitivity", "灵敏度（dB）", "与 AudioLevel 的 Sensitivity 一致，默认 35 dB。", 10, 60, 1, (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.average", "Filters", "对当前值与延迟帧取平均，减少跳动。", [
                ("0", "Real-time"),
                ("1", "+1 delayed values"),
                ("2", "+2 delayed values"),
                ("3", "+3 delayed values"),
                ("4", "+4 delayed values"),
                ("5", "+5 delayed values"),
                ("6", "+6 delayed values"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.attack", "Attack rate", "功率域上升平滑时间。", [
                ("0", "Real-time"),
                ("62.5", "Very fast · 62.5ms"),
                ("125", "Fast · 125ms"),
                ("250", "Delayed · 250ms"),
                ("500", "Slow · 500ms"),
                ("1000", "Very slow · 1000ms"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.decay", "Decay rate", "功率域回落平滑时间。", [
                ("0", "Real-time"),
                ("62.5", "Very fast · 62.5ms"),
                ("125", "Fast · 125ms"),
                ("250", "Delayed · 250ms"),
                ("500", "Slow · 500ms"),
                ("1000", "Very slow · 1000ms"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.fft.window", "采样窗口", "默认 2048 降低延迟；更大的窗口会保留更多历史声音。", [
                ("1024", "1024 samples"),
                ("2048", "2048 samples"),
                ("3000", "3000 samples"),
                ("4000", "4000 samples"),
                ("4096", "4096 samples"),
                ("8192", "8192 samples"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.fft.buffer", "插值 FFT 大小", "较大的 FFT 可提升低频分辨率。", [
                ("2048", "2048"),
                ("4096", "4096"),
                ("8192", "8192"),
                ("16384", "16384"),
                ("32768", "32768"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateTextRow("spectrum.freq.min", "最低频率（Hz）", "A#0 = 29.135 Hz。", (_, _) => ApplySpectrumSettings(), 140),
            CreateTextRow("spectrum.freq.max", "最高频率（Hz）", "D10 约 18799 Hz；不超过输出设备 Nyquist 频率。", (_, _) => ApplySpectrumSettings(), 140),
            CreateComboRow("spectrum.channel", "音频声道", "Sum 为左右声道平均，也可只监听指定声道。", [
                ("Sum", "Sum"),
                ("FrontLeft", "FL"),
                ("FrontRight", "FR"),
                ("Center", "C"),
                ("LowFrequency", "LFE"),
                ("BackLeft", "BL"),
                ("BackRight", "BR"),
                ("SideLeft", "SL"),
                ("SideRight", "SR"),
            ], (_, _) => ApplySpectrumSettings())));

        page.Children.Add(CreateCard(
            CreateNote("颜色与渐变"),
            CreateColorRow("spectrum.color.primary", "主颜色", "点击选择颜色；已有 ARGB 颜色会保留透明度。", (_, _) => ApplySpectrumSettings()),
            CreateColorRow("spectrum.color.secondary", "渐变第二颜色", "启用渐变时生效；已有 ARGB 颜色会保留透明度。", (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.gradient", "启用双色渐变", "使用主颜色与第二颜色绘制纵向渐变。", (_, _) => ApplySpectrumSettings())));
        return page;
    }

    private void SyncSpectrumControls()
    {
        var settings = _store.Portable.AudioSpectrum;
        SetToggle("spectrum.enabled", settings.Enabled);
        SetCombo("spectrum.alignment", settings.Alignment.ToString());
        UpdateSpectrumOffsetEditingState();
        SetSlider("spectrum.offset", settings.CustomOffsetX, $"{settings.CustomOffsetX:0}");
        SetSlider("spectrum.offset.y", settings.CustomOffsetY, $"{settings.CustomOffsetY:0}");
        SetSlider("spectrum.opacity", settings.OpacityPercent, $"{settings.OpacityPercent:0}%");
        SetToggle("spectrum.pause.fullscreen", settings.PauseInFullscreen);
        SetToggle("spectrum.fade.idle", settings.FadeOutOnIdle);
        SetToggle("spectrum.idle.visible", settings.ShowIdleBars);
        SetSlider("spectrum.count", settings.BarCount, settings.BarCount.ToString());
        SetSlider("spectrum.width", settings.BarWidth, $"{settings.BarWidth:0.##}");
        SetSlider("spectrum.gap", settings.BarGap, $"{settings.BarGap:0.##}");
        SetSlider("spectrum.height.min", settings.MinHeight, $"{settings.MinHeight:0.##}px");
        SetSlider("spectrum.height", settings.MaxHeight, $"{settings.MaxHeight:0}px");
        SetSlider("spectrum.sensitivity", settings.SensitivityDb, $"{settings.SensitivityDb:0} dB");
        SetCombo("spectrum.average", settings.AverageSize.ToString());
        SetCombo("spectrum.attack", settings.AttackMs.ToString("0.#"));
        SetCombo("spectrum.decay", settings.DecayMs.ToString("0.#"));
        SetCombo("spectrum.fft.window", settings.FftSize.ToString());
        SetCombo("spectrum.fft.buffer", settings.FftBufferSize.ToString());
        SetText("spectrum.freq.min", settings.MinFrequency.ToString("0.###"));
        SetText("spectrum.freq.max", settings.MaxFrequency.ToString("0.###"));
        SetCombo("spectrum.channel", settings.Channel.ToString());
        SetText("spectrum.color.primary", settings.PrimaryColorHex);
        SetText("spectrum.color.secondary", settings.SecondaryColorHex);
        SetToggle("spectrum.gradient", settings.UseGradient);
        SetToggle("spectrum.mirror", settings.Mirror);
        SetToggle("spectrum.invert", settings.InvertVertical);
    }

    private void ApplySpectrumSettings()
    {
        if (_isInitializing)
        {
            return;
        }

        var current = _store.Portable.AudioSpectrum;
        UpdateSpectrumOffsetEditingState();
        Control<TextBlock>("spectrum.offset.text").Text = $"{GetSlider("spectrum.offset"):0}";
        Control<TextBlock>("spectrum.offset.y.text").Text = $"{GetSlider("spectrum.offset.y"):0}";
        Control<TextBlock>("spectrum.opacity.text").Text = $"{GetSlider("spectrum.opacity"):0}%";
        Control<TextBlock>("spectrum.count.text").Text = $"{(int)GetSlider("spectrum.count")}";
        Control<TextBlock>("spectrum.width.text").Text = $"{GetSlider("spectrum.width"):0.##}";
        Control<TextBlock>("spectrum.gap.text").Text = $"{GetSlider("spectrum.gap"):0.##}";
        Control<TextBlock>("spectrum.height.min.text").Text = $"{GetSlider("spectrum.height.min"):0.##}px";
        Control<TextBlock>("spectrum.height.text").Text = $"{GetSlider("spectrum.height"):0}px";
        Control<TextBlock>("spectrum.sensitivity.text").Text = $"{GetSlider("spectrum.sensitivity"):0} dB";

        _store.UpdatePortable(snapshot => snapshot with
        {
            AudioSpectrum = current with
            {
                Enabled = GetToggle("spectrum.enabled"),
                Alignment = Enum.Parse<SpectrumAlignment>(GetCombo("spectrum.alignment") ?? current.Alignment.ToString()),
                CustomOffsetX = GetSlider("spectrum.offset"),
                CustomOffsetY = GetSlider("spectrum.offset.y"),
                OpacityPercent = GetSlider("spectrum.opacity"),
                PauseInFullscreen = GetToggle("spectrum.pause.fullscreen"),
                FadeOutOnIdle = GetToggle("spectrum.fade.idle"),
                ShowIdleBars = GetToggle("spectrum.idle.visible"),
                BarCount = (int)GetSlider("spectrum.count"),
                BarWidth = GetSlider("spectrum.width"),
                BarGap = GetSlider("spectrum.gap"),
                MinHeight = GetSlider("spectrum.height.min"),
                MaxHeight = GetSlider("spectrum.height"),
                SensitivityDb = GetSlider("spectrum.sensitivity"),
                AverageSize = ParseInt(GetCombo("spectrum.average") ?? "0", current.AverageSize),
                AttackMs = ParseDouble(GetCombo("spectrum.attack") ?? "125", current.AttackMs),
                DecayMs = ParseDouble(GetCombo("spectrum.decay") ?? "125", current.DecayMs),
                FftSize = ParseInt(GetCombo("spectrum.fft.window") ?? "4096", current.FftSize),
                FftBufferSize = ParseInt(GetCombo("spectrum.fft.buffer") ?? "8192", current.FftBufferSize),
                MinFrequency = ParseDouble(GetText("spectrum.freq.min"), current.MinFrequency),
                MaxFrequency = ParseDouble(GetText("spectrum.freq.max"), current.MaxFrequency),
                Channel = Enum.Parse<SpectrumChannel>(GetCombo("spectrum.channel") ?? current.Channel.ToString()),
                PrimaryColorHex = GetText("spectrum.color.primary"),
                SecondaryColorHex = GetText("spectrum.color.secondary"),
                UseGradient = GetToggle("spectrum.gradient"),
                Mirror = GetToggle("spectrum.mirror"),
                InvertVertical = GetToggle("spectrum.invert"),
            },
        });
    }

    private void UpdateSpectrumOffsetEditingState()
    {
        var isCustomOffset = GetCombo("spectrum.alignment") == SpectrumAlignment.CustomOffset.ToString();
        Control<Slider>("spectrum.offset").IsEnabled = isCustomOffset;
        Control<TextBlock>("spectrum.offset.text").IsEnabled = isCustomOffset;
        if (_controls.TryGetValue("spectrum.offset.step", out var stepControl))
        {
            stepControl.IsEnabled = isCustomOffset;
        }
    }
}
