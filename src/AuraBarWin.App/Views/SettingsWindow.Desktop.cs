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
            CreateComboRow("taskbar.normal.mode", "常规状态样式", "桌面没有最大化窗口、开始菜单或搜索界面时生效。选择「模糊」或「亚克力」时由系统合成高斯模糊，会轻微增加显卡合成开销。", AccentModeOptions, (_, _) => ApplyTaskbarSettings()),
            CreateColorRow("taskbar.normal.color", "常规状态颜色", "点击选择颜色，高级用户也可直接输入 RGB 代码。", (_, _) => ApplyTaskbarSettings()),
            CreateSliderRow("taskbar.normal.opacity", "常规状态不透明度", "0 为完全透明，255 为完全不透明。", 0, 255, 1, (_, _) => ApplyTaskbarSettings())));

        var maximizedCard = CreateDynamicRuleCard("maximized", "窗口最大化", "窗口最大化时切换样式；默认保持透明，并支持悬停显示桌面时恢复常规。");
        ((StackPanel)maximizedCard.Child).Children.Add(CreateToggleRow("taskbar.maximized.regularpeek", "悬停显示桌面时恢复常规样式", "鼠标停留在任务栏最右侧「显示桌面」按钮触发桌面预览（Aero Peek）时，临时按常规状态渲染。", (_, _) => ApplyTaskbarSettings()));
        page.Children.Add(maximizedCard);
        page.Children.Add(CreateDynamicRuleCard("start", "打开开始菜单", "开始菜单打开时应用独立样式，默认保持透明。"));
        page.Children.Add(CreateDynamicRuleCard("search", "打开小娜 / 搜索", "Windows 搜索界面打开时应用独立样式。"));
        page.Children.Add(CreateDynamicRuleCard("taskview", "打开时间轴 / 任务视图", "任务视图打开时应用独立样式。"));
        page.Children.Add(CreateCard(
            CreateNote("高级任务栏选项：控制显示桌面按钮和副显示器。"),
            CreateToggleRow("taskbar.secondary", "同步副显示器任务栏", "将当前样式同步到所有副屏任务栏。", (_, _) => ApplyTaskbarSettings()),
            CreateComboRow("taskbar.peek.mode", "显示桌面预览按钮", "控制任务栏最右侧「显示桌面」按钮。", [
                ("Always", "总是显示"),
                ("Dynamic", "动态（透明时隐藏）"),
                ("Never", "从不显示"),
            ], (_, _) => ApplyTaskbarSettings()),
            CreateToggleRow("taskbar.peek.onlymain", "仅考虑主显示器", "动态显示桌面预览按钮时仅参考主屏状态。", (_, _) => ApplyTaskbarSettings())));
        return page;
    }

    private Border CreateDynamicRuleCard(string id, string title, string description)
    {
        return CreateCard(
            CreateNote($"{title}：{description}"),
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

        // 1. 基础开关与运行策略
        page.Children.Add(CreateCard(
            CreateToggleRow("spectrum.enabled", "启用音频频谱", "实时采集系统播放音频并以 60fps 在任务栏绘制频谱柱，默认 120 根。持续运行会占用一定 CPU，建议保持开启「静音时淡出并休眠」。", (_, _) => ApplySpectrumSettings(), perfHint: "60fps 绘制"),
            CreateDivider(),
            CreateToggleRow("spectrum.volume.link", "能量柱与系统音量联动", "开启后频谱幅度随 Windows 主音量同步缩放，系统静音时能量柱完全静止并进入休眠；关闭后始终按原始播放电平显示。", (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.fade.idle", "静音时淡出并休眠", "强烈建议开启：静音持续 1.5 秒后自动停止频谱 FFT 计算与 60fps 绘制；关闭后即使无声音也会持续消耗 CPU。", (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.pause.fullscreen", "全屏游戏时自动暂停", "避免频谱覆盖游戏画面。", (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.opacity", "整体不透明度", "控制频谱柱和峰值帽的整体不透明度，范围 20%–100%。", 20, 100, 1, (_, _) => ApplySpectrumSettings())));

        var visualCenterNotice = Register("spectrum.visualcenter.notice", new TextBlock
        {
            Text = "当前已开启「任务栏图标 → 保持视野居中」，频谱已自动锁定在任务栏左侧空闲区，频谱柱数量由系统按右侧任务栏宽度动态对称计算，暂不可手动编辑；如需手动调整，请先在「任务栏图标」中关闭该开关。",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11.5,
            Foreground = (System.Windows.Media.Brush)FindResource("AccentBlueBrush"),
            Margin = new Thickness(0, 0, 0, 10),
            Visibility = Visibility.Collapsed,
        });

        // 2. 位置与柱体形态
        page.Children.Add(CreateCard(
            CreateNote("位置与柱体：先选择定位方式，再调整柱体布局和生长方向。"),
            visualCenterNotice,
            CreateComboRow("spectrum.alignment", "频谱位置", "自定义坐标采用任务栏左侧为起点的 DIP 偏移。", [
                ("CustomOffset", "自定义偏移"),
                ("TaskbarLeftIdleArea", "任务栏左侧空闲区"),
                ("TaskbarCenter", "任务栏居中"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.offset", "自定义 X 坐标", "仅自定义偏移模式生效；以任务栏左侧为起点，最大 10000 DIP，允许超出屏幕。其他定位模式下不可编辑并保留原值。", 0, 10000, 1, (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.offset.y", "自定义 Y 坐标", "相对任务栏顶部的偏移。", -20, 20, 1, (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.count", "频谱柱数量", "推荐 80–120，最多 480。柱数超过 180 根后每帧绘制开销明显上升，会增加 CPU 占用；开启「任务栏图标 → 保持视野居中」后由系统自动对称调整并锁定编辑。", 2, 480, 1, (_, _) => ApplySpectrumSettings(), perfHint: "过高耗 CPU"),
            CreateSliderRow("spectrum.width", "柱体厚度", "每根频谱柱宽度（DIP）。", 1, 12, 0.5, (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.gap", "柱体间距", "相邻频谱柱之间的空隙。", 0, 8, 0.5, (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.height", "峰值最大高度", "能量达到满量程时允许的最高柱体高度，并非所有柱子的固定高度；支持 12–120 像素，超出任务栏的部分向上延伸。调节时频谱区域会显示虚线高度标尺。", 12, 120, 1, (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.mirror", "左右镜像", "反转频段从左到右的排列顺序，让低频和高频位置互换。", (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.invert", "上下翻转", "让频谱柱和峰值帽从任务栏顶部向下生长。", (_, _) => ApplySpectrumSettings())));

        // 3. 底部基线与峰值帽
        page.Children.Add(CreateCard(
            CreateNote("底部基线与峰值帽：可分别开关静音底部基线与顶部峰值保持下落线，并独立定制颜色和透明度。"),
            CreateToggleRow("spectrum.idle.visible", "静音时显示底部基线", "无声音时在每根能量柱底部保留一条细线（对应原插件 Idle 显示）；关闭后无信号柱体高度为 0。", (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.height.min", "底部基线高度", "开启底部基线后生效，支持 0–8 像素。", 0, 8, 0.5, (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.idle.customcolor", "底部基线使用自定义颜色", "关闭时自动跟随频谱主颜色；开启后可为静音底部基线单独设置颜色。", (_, _) => ApplySpectrumSettings()),
            CreateColorRow("spectrum.idle.color", "底部基线颜色", "点击选择底部基线颜色；不透明度由下方滑块控制。", (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.idle.opacity", "底部基线不透明度", "控制静音底部基线的独立不透明度（0%–100%）。", 0, 100, 1, (_, _) => ApplySpectrumSettings()),
            CreateDivider(),
            CreateToggleRow("spectrum.peakcap.enabled", "显示峰值帽（峰值下落线）", "能量柱冲高回落后，在顶部保留一条短横线（经典频谱分析仪的峰值保持帽），短暂停留后按设定速度缓慢下落。会额外绘制一倍峰值线元素，略微增加绘制开销。", (_, _) => ApplySpectrumSettings(), perfHint: "略增绘制"),
            CreateSliderRow("spectrum.peakcap.height", "峰值帽厚度", "顶部峰值保持线的高度，支持 1–6 像素，默认 2 像素。", 1, 6, 0.5, (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.peakcap.fall", "峰值帽下落速度", "控制峰值帽从满格落回底部所需的总时间，数值越大下落越缓慢柔和。", [
                ("250", "极快 · 250ms"),
                ("500", "较快 · 500ms"),
                ("800", "适中 · 800ms"),
                ("1200", "较慢 · 1200ms"),
                ("1800", "很慢 · 1800ms"),
                ("2600", "极慢 · 2600ms"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.peakcap.customcolor", "峰值帽使用自定义颜色", "关闭时自动跟随频谱主颜色；开启后可为顶部峰值帽单独设置高亮颜色。", (_, _) => ApplySpectrumSettings()),
            CreateColorRow("spectrum.peakcap.color", "峰值帽颜色", "点击选择颜色，也支持输入 RGB 或 ARGB 十六进制代码。", (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.peakcap.opacity", "峰值帽不透明度", "控制峰值帽的独立不透明度（0%–100%，默认 100%）。", 0, 100, 1, (_, _) => ApplySpectrumSettings())));

        // 4. 颜色与渐变
        page.Children.Add(CreateCard(
            CreateNote("颜色与渐变：支持按深浅主题自动切换高对比度配色，或自定义主色与纵向双色渐变。"),
            CreateComboRow("spectrum.themefollow", "颜色主题跟随方式", "与「自动暗模式」保持对应：可选择关闭（使用下方自定义颜色）、跟随 Windows 模式或跟随应用模式自动在深浅任务栏切换高对比度配色。", ThemeFollowOptions, (_, _) => ApplySpectrumSettings(), 200),
            CreateColorRow("spectrum.color.primary", "主颜色", "点击选择颜色；不透明度由下方滑块控制。", (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.color.primary.opacity", "主颜色不透明度", "控制频谱柱主颜色的不透明度（0%–100%，默认 100%）。", 0, 100, 1, (_, _) => ApplySpectrumSettings()),
            CreateToggleRow("spectrum.gradient", "启用双色渐变", "使用主颜色与第二颜色绘制纵向渐变。", (_, _) => ApplySpectrumSettings()),
            CreateColorRow("spectrum.color.secondary", "渐变第二颜色", "启用渐变时生效；不透明度由下方滑块控制。", (_, _) => ApplySpectrumSettings()),
            CreateSliderRow("spectrum.color.secondary.opacity", "第二颜色不透明度", "启用双色渐变后生效，控制渐变第二颜色的不透明度（0%–100%）。", 0, 100, 1, (_, _) => ApplySpectrumSettings())));

        // 5. 音频分析与进阶参数
        page.Children.Add(CreateCard(
            CreateNote("音频分析：调整灵敏度、平滑滤波、响应速度与频段范围，悬停各选项可查看详细说明。"),
            CreateSliderRow("spectrum.sensitivity", "灵敏度（分贝 dB）", "控制微弱声音的可见程度（对应原插件 Sensitivity），默认 35 dB；数值越大越容易达到高能量。", 10, 60, 1, (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.attack", "上升响应速度", "音量突然增强时频谱柱向上冲起的平滑时间（对应原插件 Attack rate）；时间越短越跟手。", [
                ("0", "即时响应 · 0ms"),
                ("62.5", "极快 · 62.5ms"),
                ("125", "较快 · 125ms"),
                ("250", "适中 · 250ms"),
                ("500", "较慢 · 500ms"),
                ("1000", "很慢 · 1000ms"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.decay", "回落衰减速度", "声音减弱或停止时频谱柱向下回落的平滑时间（对应原插件 Decay rate）；时间越长回落越柔和。", [
                ("0", "即时回落 · 0ms"),
                ("62.5", "极快 · 62.5ms"),
                ("125", "较快 · 125ms"),
                ("250", "适中 · 250ms"),
                ("500", "较慢 · 500ms"),
                ("1000", "很慢 · 1000ms"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.average", "帧间平滑滤波", "对当前帧与前几帧的频谱能量取平均，抑制画面抖动（对应原插件 Filters）；实时模式响应最快。", [
                ("0", "实时（不平滑）"),
                ("1", "轻度平滑（+1 帧）"),
                ("2", "较轻平滑（+2 帧）"),
                ("3", "中度平滑（+3 帧）"),
                ("4", "较强平滑（+4 帧）"),
                ("5", "强平滑（+5 帧）"),
                ("6", "极强平滑（+6 帧）"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateTextRow("spectrum.freq.min", "最低频率（Hz）", "频谱最左侧对应的起始频率，默认约 29.135 Hz（覆盖深沉低音）。", (_, _) => ApplySpectrumSettings(), 140),
            CreateTextRow("spectrum.freq.max", "最高频率（Hz）", "频谱最右侧对应的最高频率，默认 18799 Hz；请勿超过音频设备采样率的一半。", (_, _) => ApplySpectrumSettings(), 140),
            CreateComboRow("spectrum.channel", "监听音频声道", "默认混合左右声道平均值，也可单独监听某一特定声道。", [
                ("Sum", "混合（左右平均）"),
                ("FrontLeft", "左声道（FL）"),
                ("FrontRight", "右声道（FR）"),
                ("Center", "中置声道（C）"),
                ("LowFrequency", "低音炮（LFE）"),
                ("BackLeft", "左后环绕（BL）"),
                ("BackRight", "右后环绕（BR）"),
                ("SideLeft", "左侧环绕（SL）"),
                ("SideRight", "右侧环绕（SR）"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.fft.window", "采样窗口大小", "每次频谱分析读取的音频样本数；默认 2048 兼顾低延迟，窗口越大低频越稳但延迟略增。", [
                ("1024", "1024 采样点（最低延迟）"),
                ("2048", "2048 采样点（推荐）"),
                ("3000", "3000 采样点"),
                ("4000", "4000 采样点"),
                ("4096", "4096 采样点"),
                ("8192", "8192 采样点（最平滑）"),
            ], (_, _) => ApplySpectrumSettings()),
            CreateComboRow("spectrum.fft.buffer", "频谱分辨率（FFT）", "通过零填充提升频率分辨精度，推荐 8192；16384 及以上会增加每次 FFT 运算的 CPU 与内存开销。", [
                ("2048", "2048"),
                ("4096", "4096"),
                ("8192", "8192"),
                ("16384", "16384"),
                ("32768", "32768"),
            ], (_, _) => ApplySpectrumSettings(), perfHint: "高档耗 CPU/内存")));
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
        SetToggle("spectrum.volume.link", settings.LinkWithSystemVolume);
        SetToggle("spectrum.pause.fullscreen", settings.PauseInFullscreen);
        SetToggle("spectrum.fade.idle", settings.FadeOutOnIdle);
        SetToggle("spectrum.idle.visible", settings.ShowIdleBars);
        SetToggle("spectrum.idle.customcolor", settings.IdleBarUseCustomColor);
        SetText("spectrum.idle.color", settings.IdleBarColorHex);
        SetSlider("spectrum.idle.opacity", settings.IdleBarOpacityPercent, $"{settings.IdleBarOpacityPercent}%");
        SetSlider("spectrum.count", settings.BarCount, settings.BarCount.ToString());
        SetSlider("spectrum.width", settings.BarWidth, $"{settings.BarWidth:0.##}");
        SetSlider("spectrum.gap", settings.BarGap, $"{settings.BarGap:0.##}");
        SetSlider("spectrum.height.min", settings.MinHeight, $"{settings.MinHeight:0.##}px");
        SetSlider("spectrum.height", settings.MaxHeight, $"{settings.MaxHeight:0}px");
        SetToggle("spectrum.peakcap.enabled", settings.ShowPeakCaps);
        SetSlider("spectrum.peakcap.height", settings.PeakCapHeight, $"{settings.PeakCapHeight:0.##}px");
        SetCombo("spectrum.peakcap.fall", settings.PeakCapFallMs.ToString("0"));
        SetToggle("spectrum.peakcap.customcolor", settings.PeakCapUseCustomColor);
        SetText("spectrum.peakcap.color", settings.PeakCapColorHex);
        SetSlider("spectrum.peakcap.opacity", settings.PeakCapOpacityPercent, $"{settings.PeakCapOpacityPercent}%");
        SetSlider("spectrum.sensitivity", settings.SensitivityDb, $"{settings.SensitivityDb:0} dB");
        SetCombo("spectrum.average", settings.AverageSize.ToString());
        SetCombo("spectrum.attack", settings.AttackMs.ToString("0.#"));
        SetCombo("spectrum.decay", settings.DecayMs.ToString("0.#"));
        SetCombo("spectrum.fft.window", settings.FftSize.ToString());
        SetCombo("spectrum.fft.buffer", settings.FftBufferSize.ToString());
        SetText("spectrum.freq.min", settings.MinFrequency.ToString("0.###"));
        SetText("spectrum.freq.max", settings.MaxFrequency.ToString("0.###"));
        SetCombo("spectrum.channel", settings.Channel.ToString());
        SetCombo("spectrum.themefollow", settings.ThemeFollowMode.ToString());
        SetText("spectrum.color.primary", settings.PrimaryColorHex);
        SetSlider("spectrum.color.primary.opacity", settings.PrimaryOpacityPercent, $"{settings.PrimaryOpacityPercent}%");
        SetText("spectrum.color.secondary", settings.SecondaryColorHex);
        SetSlider("spectrum.color.secondary.opacity", settings.SecondaryOpacityPercent, $"{settings.SecondaryOpacityPercent}%");
        SetToggle("spectrum.gradient", settings.UseGradient);
        SetToggle("spectrum.mirror", settings.Mirror);
        SetToggle("spectrum.invert", settings.InvertVertical);
        UpdateSpectrumVisualCenterLockState();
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
        Control<TextBlock>("spectrum.idle.opacity.text").Text = $"{(int)GetSlider("spectrum.idle.opacity")}%";
        Control<TextBlock>("spectrum.count.text").Text = $"{(int)GetSlider("spectrum.count")}";
        Control<TextBlock>("spectrum.width.text").Text = $"{GetSlider("spectrum.width"):0.##}";
        Control<TextBlock>("spectrum.gap.text").Text = $"{GetSlider("spectrum.gap"):0.##}";
        Control<TextBlock>("spectrum.height.min.text").Text = $"{GetSlider("spectrum.height.min"):0.##}px";
        Control<TextBlock>("spectrum.height.text").Text = $"{GetSlider("spectrum.height"):0}px";
        Control<TextBlock>("spectrum.peakcap.height.text").Text = $"{GetSlider("spectrum.peakcap.height"):0.##}px";
        Control<TextBlock>("spectrum.peakcap.opacity.text").Text = $"{(int)GetSlider("spectrum.peakcap.opacity")}%";
        Control<TextBlock>("spectrum.sensitivity.text").Text = $"{GetSlider("spectrum.sensitivity"):0} dB";
        Control<TextBlock>("spectrum.color.primary.opacity.text").Text = $"{(int)GetSlider("spectrum.color.primary.opacity")}%";
        Control<TextBlock>("spectrum.color.secondary.opacity.text").Text = $"{(int)GetSlider("spectrum.color.secondary.opacity")}%";

        _store.UpdatePortable(snapshot => snapshot with
        {
            AudioSpectrum = current with
            {
                Enabled = GetToggle("spectrum.enabled"),
                Alignment = Enum.Parse<SpectrumAlignment>(GetCombo("spectrum.alignment") ?? current.Alignment.ToString()),
                CustomOffsetX = GetSlider("spectrum.offset"),
                CustomOffsetY = GetSlider("spectrum.offset.y"),
                OpacityPercent = GetSlider("spectrum.opacity"),
                LinkWithSystemVolume = GetToggle("spectrum.volume.link"),
                PauseInFullscreen = GetToggle("spectrum.pause.fullscreen"),
                FadeOutOnIdle = GetToggle("spectrum.fade.idle"),
                ShowIdleBars = GetToggle("spectrum.idle.visible"),
                IdleBarUseCustomColor = GetToggle("spectrum.idle.customcolor"),
                IdleBarColorHex = GetText("spectrum.idle.color"),
                IdleBarOpacityPercent = (int)GetSlider("spectrum.idle.opacity"),
                BarCount = (int)GetSlider("spectrum.count"),
                BarWidth = GetSlider("spectrum.width"),
                BarGap = GetSlider("spectrum.gap"),
                MinHeight = GetSlider("spectrum.height.min"),
                MaxHeight = GetSlider("spectrum.height"),
                ShowPeakCaps = GetToggle("spectrum.peakcap.enabled"),
                PeakCapHeight = GetSlider("spectrum.peakcap.height"),
                PeakCapFallMs = ParseDouble(GetCombo("spectrum.peakcap.fall") ?? "800", current.PeakCapFallMs),
                PeakCapUseCustomColor = GetToggle("spectrum.peakcap.customcolor"),
                PeakCapColorHex = GetText("spectrum.peakcap.color"),
                PeakCapOpacityPercent = (int)GetSlider("spectrum.peakcap.opacity"),
                SensitivityDb = GetSlider("spectrum.sensitivity"),
                AverageSize = ParseInt(GetCombo("spectrum.average") ?? "0", current.AverageSize),
                AttackMs = ParseDouble(GetCombo("spectrum.attack") ?? "125", current.AttackMs),
                DecayMs = ParseDouble(GetCombo("spectrum.decay") ?? "125", current.DecayMs),
                FftSize = ParseInt(GetCombo("spectrum.fft.window") ?? "4096", current.FftSize),
                FftBufferSize = ParseInt(GetCombo("spectrum.fft.buffer") ?? "8192", current.FftBufferSize),
                MinFrequency = ParseDouble(GetText("spectrum.freq.min"), current.MinFrequency),
                MaxFrequency = ParseDouble(GetText("spectrum.freq.max"), current.MaxFrequency),
                Channel = Enum.Parse<SpectrumChannel>(GetCombo("spectrum.channel") ?? current.Channel.ToString()),
                ThemeFollowMode = Enum.Parse<MonitorThemeFollowMode>(GetCombo("spectrum.themefollow") ?? current.ThemeFollowMode.ToString()),
                PrimaryColorHex = GetText("spectrum.color.primary"),
                PrimaryOpacityPercent = (int)GetSlider("spectrum.color.primary.opacity"),
                SecondaryColorHex = GetText("spectrum.color.secondary"),
                SecondaryOpacityPercent = (int)GetSlider("spectrum.color.secondary.opacity"),
                UseGradient = GetToggle("spectrum.gradient"),
                Mirror = GetToggle("spectrum.mirror"),
                InvertVertical = GetToggle("spectrum.invert"),
            },
        });
        UpdateSpectrumVisualCenterLockState();
    }

    private void UpdateSpectrumOffsetEditingState()
    {
        var visualCenterLocked = IsVisualCenterLockActive();
        var isCustomOffset = !visualCenterLocked && GetCombo("spectrum.alignment") == SpectrumAlignment.CustomOffset.ToString();
        Control<Slider>("spectrum.offset").IsEnabled = isCustomOffset;
        Control<TextBlock>("spectrum.offset.text").IsEnabled = isCustomOffset;
        if (_controls.TryGetValue("spectrum.offset.step", out var stepControl))
        {
            stepControl.IsEnabled = isCustomOffset;
        }
    }

    private bool IsVisualCenterLockActive()
    {
        var iconSettings = _store.Portable.TaskbarIcons;
        return iconSettings.DynamicCentering && iconSettings.KeepVisualCenter;
    }

    private void UpdateSpectrumVisualCenterLockState()
    {
        var locked = IsVisualCenterLockActive();
        const string lockReason = "已开启「任务栏图标 → 保持视野居中」，当前由系统自动锁定在左侧空闲区并按右侧任务栏宽度动态调整频谱柱数；关闭“保持视野居中”后可恢复手动编辑。";

        Control<TextBlock>("spectrum.visualcenter.notice").Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        var alignmentCombo = Control<ComboBox>("spectrum.alignment");
        alignmentCombo.IsEnabled = !locked;
        alignmentCombo.ToolTip = locked ? lockReason : null;

        var countSlider = Control<Slider>("spectrum.count");
        var countText = Control<TextBlock>("spectrum.count.text");
        countSlider.IsEnabled = !locked;
        countText.IsEnabled = !locked;
        if (locked)
        {
            var liveCount = _spectrumLiveBarCountProvider();
            countText.Text = liveCount.HasValue ? $"自动({liveCount.Value})" : "自动";
            countSlider.ToolTip = lockReason;
            countText.ToolTip = lockReason;
        }
        else
        {
            countText.Text = $"{(int)countSlider.Value}";
            countText.ToolTip = null;
        }

        if (_controls.TryGetValue("spectrum.count.step", out var countStep))
        {
            countStep.IsEnabled = !locked;
            countStep.ToolTip = locked ? lockReason : "自定义方向键和滚轮每次调节的数值；按 Enter 或移开焦点生效。";
        }

        var idleBarsEnabled = GetToggle("spectrum.idle.visible");
        SetSliderRowEnabled("spectrum.height.min", idleBarsEnabled);
        Control<CheckBox>("spectrum.idle.customcolor").IsEnabled = idleBarsEnabled;
        SetColorRowEnabled("spectrum.idle.color", idleBarsEnabled && GetToggle("spectrum.idle.customcolor"));
        SetSliderRowEnabled("spectrum.idle.opacity", idleBarsEnabled);

        var peakCapsEnabled = GetToggle("spectrum.peakcap.enabled");
        SetSliderRowEnabled("spectrum.peakcap.height", peakCapsEnabled);
        Control<ComboBox>("spectrum.peakcap.fall").IsEnabled = peakCapsEnabled;
        var peakCustomColorToggle = Control<CheckBox>("spectrum.peakcap.customcolor");
        peakCustomColorToggle.IsEnabled = peakCapsEnabled;
        SetColorRowEnabled("spectrum.peakcap.color", peakCapsEnabled && GetToggle("spectrum.peakcap.customcolor"));
        SetSliderRowEnabled("spectrum.peakcap.opacity", peakCapsEnabled);

        var customSpectrumColors = GetCombo("spectrum.themefollow") == MonitorThemeFollowMode.Disabled.ToString();
        var useGradient = GetToggle("spectrum.gradient");
        SetColorRowEnabled("spectrum.color.primary", customSpectrumColors);
        SetColorRowEnabled("spectrum.color.secondary", customSpectrumColors && useGradient);
        SetSliderRowEnabled("spectrum.color.secondary.opacity", useGradient);

        UpdateSpectrumOffsetEditingState();
    }
}
