using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using Forms = System.Windows.Forms;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private static readonly (string Tag, string Text)[] MetricOptions =
    [
        ("NetworkUpload", "上传速度"),
        ("NetworkDownload", "下载速度"),
        ("NetworkTotal", "总网速"),
        ("CpuUsage", "CPU 利用率"),
        ("MemoryUsage", "内存"),
        ("GpuUsage", "显卡利用率"),
        ("CpuTemperature", "CPU 温度"),
        ("GpuTemperature", "显卡温度"),
        ("DiskTemperature", "硬盘温度"),
        ("MotherboardTemperature", "主板温度"),
        ("DiskUsage", "硬盘利用率"),
        ("CpuFrequency", "CPU 频率"),
        ("TodayTraffic", "今日已用流量"),
        ("BatteryPercentage", "电池电量"),
        ("SystemVolume", "系统音量"),
        ("BluetoothBattery", "蓝牙设备电量"),
    ];

    private static readonly (string Tag, string Text)[] GraphOverrideOptions =
    [
        ("", "跟随全局"),
        ("true", "显示"),
        ("false", "隐藏"),
    ];

    private string? _diskSensorChoicesSignature;
    private string? _cpuSensorChoicesSignature;
    private string? _networkChoicesSignature;
    private string? _bluetoothChoicesSignature;
    private string? _selectedMonitorColumnId;
    private bool _selectedMonitorCellTopRow = true;

    private UIElement BuildMonitorPage()
    {
        var page = CreatePage();
        page.Children.Add(CreateCard(
            CreateToggleRow("monitor.enabled", "启用任务栏监控条", "按 TrafficMonitor 的固定样本宽度、双行布局和逐项绘制方式显示。", (_, _) => ApplyMonitorSettings()),
            CreateDivider(),
            CreateComboRow("monitor.targetdisplay", "显示任务栏窗口的显示器", "按 Windows 显示器设备名选择。", BuildMonitorOptions(), (_, _) => ApplyMonitorSettings(), 230),
            CreateToggleRow("monitor.alignleft", "任务栏窗口显示在左侧", "关闭时贴齐通知区域左侧。", (_, _) => ApplyMonitorSettings()),
            CreateSliderRow("monitor.offset.left", "窗口左侧偏移", "相对自动位置的 DIP 偏移。", -300, 300, 1, (_, _) => ApplyMonitorSettings()),
            CreateSliderRow("monitor.offset.top", "窗口顶部偏移", "相对任务栏顶部的 DIP 偏移。", -20, 20, 1, (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.horizontal", "水平排列", "开启后每项单行横排；关闭后按列双行排列。", (_, _) => ApplyMonitorSettings()),
            CreateSliderRow("monitor.interval", "监控时间间隔", "200–30000 毫秒，默认 1000 毫秒。低于 500 毫秒会高频轮询底层硬件传感器，显著增加 CPU 占用。", 200, 30000, 100, (_, _) => ApplyMonitorSettings(), perfHint: "过短耗 CPU")));

        page.Children.Add(CreateCard(
            CreateNote("颜色和字体：标签与数值分开绘制，数据刷新不会改变区域宽度。"),
            CreateFontRow("monitor.fontfamily", "字体", "从系统已安装字体中选择，也可手动填写字体名称。", (_, _) => ApplyMonitorSettings()),
            CreateSliderRow("monitor.fontsize", "字体大小", "6–32。", 6, 32, 0.5, (_, _) => ApplyMonitorSettings()),
            CreateComboRow("monitor.fontweight", "字体粗细", "调整任务栏监控文字的字重（如常规、半粗、粗体），自动重新测量列宽避免文字裁切。", [
                ("Light", "细体"),
                ("Normal", "常规"),
                ("Medium", "中等"),
                ("SemiBold", "半粗"),
                ("Bold", "粗体"),
            ], (_, _) => ApplyMonitorSettings()),
            CreateColorRow("monitor.textcolor", "深色主题文本颜色", "点击选择颜色，左侧色块显示当前预览。", (_, _) => ApplyMonitorSettings()),
            CreateColorRow("monitor.textcolor.light", "浅色主题文本颜色", "自动适应 Windows 主题时使用。", (_, _) => ApplyMonitorSettings()),
            CreateColorRow("monitor.background", "深色主题背景颜色", "关闭背景透明时生效。", (_, _) => ApplyMonitorSettings()),
            CreateColorRow("monitor.background.light", "浅色主题背景颜色", "自动适应 Windows 主题时使用。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.background.transparent", "背景透明", "推荐在透明任务栏上开启。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.background.taskbar", "根据任务栏颜色自动设置背景色", "优先于手动背景颜色。", (_, _) => ApplyMonitorSettings()),
            CreateComboRow("monitor.themefollow", "深浅主题跟随方式", "与「自动暗模式」保持对应：可选择关闭（固定使用深色主题配色）、跟随 Windows 模式（任务栏/开始菜单）或跟随应用模式（应用窗口）。", [
                ("Disabled", "关闭（固定深色配色）"),
                ("FollowWindowsMode", "跟随 Windows 模式"),
                ("FollowAppMode", "跟随应用模式"),
            ], (_, _) => ApplyMonitorSettings(), 200),
            CreateToggleRow("monitor.itemcolors", "指定每个项目的颜色", "在下方显示项目中分别设置标签和数值颜色。", (_, _) => { ApplyMonitorSettings(); RenderMonitorColumns(); }),
            CreateSliderRow("monitor.itemspacing", "项目间距", "列与列之间的像素间距。", 0, 100, 1, (_, _) => ApplyMonitorSettings()),
            CreateSliderRow("monitor.verticalspacing", "垂直间距", "双行之间的额外像素间距。", 0, 30, 0.5, (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.rightalign", "数值右对齐", "标签始终左对齐，数值只在固定区域内对齐。", (_, _) => ApplyMonitorSettings())));

        page.Children.Add(CreateCard(
            CreateNote("显示与单位：包含 TrafficMonitor 的简洁模式、数据位数、内存显示和隐藏单位选项。"),
            CreateToggleRow("monitor.speedshort", "网速显示简洁模式", "减少小数位，单位不显示 B。", (_, _) => ApplyMonitorSettings()),
            CreateSliderRow("monitor.speeddigits", "网速数据宽度", "用于固定数值区域的字符位数。", 1, 10, 1, (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.unitspace", "数值和单位用空格分隔", "例如 25 %、33 °C。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.hideunit", "不显示网速单位", "固定 KB/MB 时生效；自动单位仍显示。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.hidepercent", "不显示百分号", "仅隐藏 % 符号，不改变数值。", (_, _) => ApplyMonitorSettings()),
            CreateComboRow("monitor.speedunit", "网速单位", string.Empty, [
                ("BytesPerSecond", "B（字节）"),
                ("BitsPerSecond", "b（比特）"),
            ], (_, _) => ApplyMonitorSettings()),
            CreateComboRow("monitor.speedscale", "单位选择", string.Empty, [
                ("Auto", "自动"),
                ("FixedKB", "固定 KB / Kb"),
                ("FixedMB", "固定 MB / Mb"),
            ], (_, _) => ApplyMonitorSettings()),
            CreateComboRow("monitor.memorydisplay", "内存显示方式", string.Empty, [
                ("UsagePercentage", "已使用百分比"),
                ("Used", "已使用内存"),
                ("Available", "可用内存"),
            ], (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.tooltip", "显示鼠标提示", "悬停查看实时网速、硬件状态、今日流量与本机 IP。", (_, _) => ApplyMonitorSettings())));

        page.Children.Add(CreateCard(
            CreateNote("资源占用图：与原版一致支持填充柱状图、横向滚动图、虚线框和独立网速量程。"),
            CreateToggleRow("monitor.graph", "显示资源占用图", "用于占用率和温度项目。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.graph.network", "显示网速占用图", "用于上传、下载和总网速。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.graph.border", "显示虚线框", "可在每个显示项目中单独覆盖。", (_, _) => ApplyMonitorSettings()),
            CreateTextRow("monitor.graph.network.max", "网速占用图最大值", "默认 512 KB。", (_, _) => ApplyMonitorSettings(), 100),
            CreateComboRow("monitor.graph.network.unit", "网速量程单位", string.Empty, [
                ("false", "KB"),
                ("true", "MB"),
            ], (_, _) => ApplyMonitorSettings(), 100),
            CreateColorRow("monitor.graph.color", "占用图默认颜色", "常规负载下的柱状或曲线填充颜色；透明度由下方「占用图不透明度」统一控制。", (_, _) => ApplyMonitorSettings()),
            CreateSliderRow("monitor.graph.opacity", "占用图不透明度", "控制资源占用图填充颜色的不透明度（0%–100%，默认 40%）。", 0, 100, 5, (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.graph.accent", "跟随 Windows 主题颜色", "使用系统强调色绘制占用图。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.graph.threshold.enabled", "启用占用图阈值变色", "开启后，当某项占用百分比达到警告或高负载阈值时，该项占用图自动切换对应颜色。", (_, _) => ApplyMonitorSettings()),
            CreateSliderRow("monitor.graph.threshold.warning", "警告阈值（%）", "达到此占比时占用图切换为警告颜色，默认 60%。", 10, 99, 5, (_, _) => ApplyMonitorSettings()),
            CreateColorRow("monitor.graph.threshold.warningcolor", "警告区间颜色", "占比介于警告阈值与高负载阈值之间时使用的填充颜色。", (_, _) => ApplyMonitorSettings()),
            CreateSliderRow("monitor.graph.threshold.critical", "高负载阈值（%）", "达到此占比时占用图切换为高负载颜色，默认 85%。", 15, 100, 5, (_, _) => ApplyMonitorSettings()),
            CreateColorRow("monitor.graph.threshold.criticalcolor", "高负载区间颜色", "占比达到高负载阈值及以上时使用的填充颜色。", (_, _) => ApplyMonitorSettings()),
            CreateComboRow("monitor.graph.type", "占用图类型", "填充柱状图占用最低；横向滚动图会逐帧重绘历史曲线，略微增加 CPU 与内存开销。", [
                ("Bar", "填充柱状图"),
                ("Scrolling", "横向滚动图"),
            ], (_, _) => ApplyMonitorSettings(), perfHint: "滚动图略耗性能")));

        var sensorRestartButton = CreateButton("以管理员权限重启并读取温度", (_, _) => RestartAsAdministrator(), primary: true);
        sensorRestartButton.HorizontalAlignment = HorizontalAlignment.Left;
        sensorRestartButton.Margin = new Thickness(0, 0, 0, 12);
        page.Children.Add(CreateCard(
            CreateNote("硬件监控自动启动。温度来源取决于主板和传感器驱动；部分设备需要管理员权限。"),
            Register("monitor.sensor.status", CreateNote("正在等待硬件传感器采样...")),
            Register("monitor.sensor.restart", sensorRestartButton),
            CreateToggleRow("monitor.cpu", "监控 CPU", "CPU 占用、温度和频率；启用底层硬件传感器轮询会带来一定内存与采样开销。", (_, _) => ApplyMonitorSettings(), perfHint: "传感器轮询"),
            CreateToggleRow("monitor.gpu", "监控显卡", "显卡占用和温度；不需要显卡温度时关闭可降低采样开销。", (_, _) => ApplyMonitorSettings(), perfHint: "传感器轮询"),
            CreateToggleRow("monitor.storage", "监控硬盘", "硬盘活动和温度；不需要硬盘温度时关闭可降低采样开销。", (_, _) => ApplyMonitorSettings(), perfHint: "传感器轮询"),
            CreateToggleRow("monitor.motherboard", "监控主板", "主板和超级 IO 温度；不需要主板温度时关闭可降低采样开销。", (_, _) => ApplyMonitorSettings(), perfHint: "传感器轮询"),
            CreateComboRow("monitor.disk", "选择监控的硬盘", "传感器列表在采样后自动刷新。", [("", "自动选择")], (_, _) => ApplyMonitorSettings(), 250),
            CreateComboRow("monitor.cputemp", "选择 CPU 温度", "支持核心平均温度、封装温度和独立核心传感器。", [("Core Average", "自动（核心平均）")], (_, _) => ApplyMonitorSettings(), 250),
            CreateComboRow("monitor.cpumethod", "CPU 使用率获取方式", "性能计数器不可用时自动回退到 CPU 时间。", [
                ("PerformanceCounter", "使用性能计数器"),
                ("SystemTimes", "基于 CPU 使用时间"),
                ("HardwareMonitor", "使用硬件监控"),
            ], (_, _) => ApplyMonitorSettings(), 220),
            CreateToggleRow("monitor.network.all", "统计所有网络连接", "关闭后可只统计下方勾选的连接。", (_, _) => ApplyMonitorSettings())));
        var networkCard = (StackPanel)((Border)page.Children[^1]).Child;
        networkCard.Children.Add(Register("monitor.network.host", new StackPanel()));

        page.Children.Add(CreateCard(
            CreateNote("通知消息：每项独立启用，五分钟内不重复提醒。"),
            CreateToggleRow("monitor.alert.traffic", "今日已使用流量达到阈值时通知", string.Empty, (_, _) => ApplyMonitorSettings()),
            CreateTextRow("monitor.alert.traffic.value", "今日流量阈值（MB）", "默认 200 MB。", (_, _) => ApplyMonitorSettings(), 100),
            CreateToggleRow("monitor.alert.mem", "内存利用率达到阈值时通知", string.Empty, (_, _) => ApplyMonitorSettings()),
            CreateTextRow("monitor.alert.mem.value", "内存阈值（%）", string.Empty, (_, _) => ApplyMonitorSettings(), 100),
            CreateToggleRow("monitor.alert.cpu", "CPU 温度达到阈值时通知", string.Empty, (_, _) => ApplyMonitorSettings()),
            CreateTextRow("monitor.alert.cpu.value", "CPU 温度阈值（°C）", string.Empty, (_, _) => ApplyMonitorSettings(), 100),
            CreateToggleRow("monitor.alert.gpu", "显卡温度达到阈值时通知", string.Empty, (_, _) => ApplyMonitorSettings()),
            CreateTextRow("monitor.alert.gpu.value", "显卡温度阈值（°C）", string.Empty, (_, _) => ApplyMonitorSettings(), 100),
            CreateToggleRow("monitor.alert.disk", "硬盘温度达到阈值时通知", string.Empty, (_, _) => ApplyMonitorSettings()),
            CreateTextRow("monitor.alert.disk.value", "硬盘温度阈值（°C）", string.Empty, (_, _) => ApplyMonitorSettings(), 100),
            CreateToggleRow("monitor.alert.motherboard", "主板温度达到阈值时通知", string.Empty, (_, _) => ApplyMonitorSettings()),
            CreateTextRow("monitor.alert.motherboard.value", "主板温度阈值（°C）", string.Empty, (_, _) => ApplyMonitorSettings(), 100)));

        var columnsCard = CreateCard(CreateNote("显示项目：点击一列进行编辑，支持添加/删除自定义列（含系统音量与蓝牙设备电量）；右侧按钮调整顺序或删除。"));
        var columnsStack = (StackPanel)columnsCard.Child;
        var columnToolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var addColumnButton = CreateButton("+ 添加自定义列", (_, _) => AddCustomMonitorColumn(), primary: true);
        addColumnButton.Margin = new Thickness(0, 0, 8, 4);
        var resetButton = CreateButton("恢复默认显示项目", (_, _) =>
        {
            _store.UpdatePortable(current => current with
            {
                MonitorBar = current.MonitorBar with { Columns = TaskbarMonitorBarSettings.CreateDefaultColumns() },
            });
            RenderMonitorColumns();
        });
        resetButton.Margin = new Thickness(0, 0, 0, 4);
        columnToolbar.Children.Add(addColumnButton);
        columnToolbar.Children.Add(resetButton);
        columnsStack.Children.Add(columnToolbar);
        columnsStack.Children.Add(Register("monitor.columns.host", new StackPanel()));
        page.Children.Insert(1, columnsCard);
        return page;
    }

    private void SyncMonitorControls()
    {
        var settings = _store.Portable.MonitorBar;
        SetToggle("monitor.enabled", settings.Enabled);
        SetToggle("monitor.alignleft", settings.AlignLeft);
        SetCombo("monitor.targetdisplay", settings.TargetMonitorDeviceName);
        SetToggle("monitor.horizontal", settings.HorizontalArrangement);
        SetSlider("monitor.interval", settings.SamplingIntervalMs, $"{settings.SamplingIntervalMs}ms");
        SetText("monitor.fontfamily", settings.FontFamily);
        SetSlider("monitor.fontsize", settings.FontSize, $"{settings.FontSize:0.##}");
        SetCombo("monitor.fontweight", settings.FontWeight.ToString());
        SetText("monitor.textcolor", settings.TextColorHex);
        SetText("monitor.textcolor.light", settings.LightTextColorHex);
        SetText("monitor.background", settings.BackgroundColorHex);
        SetText("monitor.background.light", settings.LightBackgroundColorHex);
        SetToggle("monitor.background.transparent", settings.BackgroundTransparent);
        SetToggle("monitor.background.taskbar", settings.AutoSetBackgroundFromTaskbar);
        SetCombo("monitor.themefollow", settings.ResolveThemeFollowMode().ToString());
        SetToggle("monitor.itemcolors", settings.SpecifyEachItemColor);
        SetSlider("monitor.itemspacing", settings.ItemSpacing, $"{settings.ItemSpacing:0}px");
        SetSlider("monitor.verticalspacing", settings.VerticalSpacing, $"{settings.VerticalSpacing:0.##}px");
        SetSlider("monitor.offset.left", settings.WindowOffsetLeft, $"{settings.WindowOffsetLeft:0}px");
        SetSlider("monitor.offset.top", settings.WindowOffsetTop, $"{settings.WindowOffsetTop:0}px");
        SetToggle("monitor.rightalign", settings.RightAlignValues);
        SetToggle("monitor.speedshort", settings.SpeedShortMode);
        SetSlider("monitor.speeddigits", settings.SpeedDigits, settings.SpeedDigits.ToString());
        SetToggle("monitor.unitspace", settings.SeparateValueAndUnitWithSpace);
        SetToggle("monitor.hideunit", settings.HideSpeedUnit);
        SetToggle("monitor.hidepercent", settings.HidePercentSign);
        SetCombo("monitor.speedunit", settings.SpeedUnit.ToString());
        SetCombo("monitor.speedscale", settings.SpeedScale.ToString());
        SetCombo("monitor.memorydisplay", settings.MemoryDisplay.ToString());
        SetToggle("monitor.tooltip", settings.ShowMouseTooltip);
        SetToggle("monitor.graph", settings.ShowUsageGraph);
        SetToggle("monitor.graph.network", settings.ShowNetworkGraph);
        SetToggle("monitor.graph.border", settings.ShowGraphBorder);
        SetText("monitor.graph.network.max", settings.NetworkGraphMaxValue.ToString());
        SetCombo("monitor.graph.network.unit", settings.NetworkGraphMaxValueInMb.ToString().ToLowerInvariant());
        SetText("monitor.graph.color", settings.GraphColorHex);
        SetSlider("monitor.graph.opacity", settings.GraphOpacityPercent, $"{settings.GraphOpacityPercent}%");
        SetToggle("monitor.graph.accent", settings.GraphFollowSystemAccent);
        SetToggle("monitor.graph.threshold.enabled", settings.GraphThresholdColorEnabled);
        SetSlider("monitor.graph.threshold.warning", settings.GraphWarningThreshold, $"{settings.GraphWarningThreshold:0}%");
        SetText("monitor.graph.threshold.warningcolor", settings.GraphWarningColorHex);
        SetSlider("monitor.graph.threshold.critical", settings.GraphCriticalThreshold, $"{settings.GraphCriticalThreshold:0}%");
        SetText("monitor.graph.threshold.criticalcolor", settings.GraphCriticalColorHex);
        SetCombo("monitor.graph.type", settings.GraphType.ToString());
        UpdateMonitorGraphThresholdState();
        SetToggle("monitor.cpu", settings.MonitorCpu);
        SetToggle("monitor.gpu", settings.MonitorGpu);
        SetToggle("monitor.storage", settings.MonitorStorage);
        SetToggle("monitor.motherboard", settings.MonitorMotherboard);
        SetCombo("monitor.cpumethod", settings.CpuUsageMethod.ToString());
        SetToggle("monitor.network.all", settings.MonitorAllNetworkInterfaces);
        SetToggle("monitor.alert.traffic", settings.TodayTrafficAlertEnabled);
        SetText("monitor.alert.traffic.value", settings.TodayTrafficAlertThresholdMb.ToString());
        SetToggle("monitor.alert.mem", settings.MemoryAlertEnabled);
        SetText("monitor.alert.mem.value", settings.MemoryAlertThreshold.ToString());
        SetToggle("monitor.alert.cpu", settings.CpuTempAlertEnabled);
        SetText("monitor.alert.cpu.value", settings.CpuTempAlertThreshold.ToString());
        SetToggle("monitor.alert.gpu", settings.GpuTempAlertEnabled);
        SetText("monitor.alert.gpu.value", settings.GpuTempAlertThreshold.ToString());
        SetToggle("monitor.alert.disk", settings.DiskTempAlertEnabled);
        SetText("monitor.alert.disk.value", settings.DiskTempAlertThreshold.ToString());
        SetToggle("monitor.alert.motherboard", settings.MotherboardTempAlertEnabled);
        SetText("monitor.alert.motherboard.value", settings.MotherboardTempAlertThreshold.ToString());
        RenderMonitorColumns();
    }

    private void ApplyMonitorSettings()
    {
        if (_isInitializing)
        {
            return;
        }

        var current = _store.Portable.MonitorBar;
        var themeFollowMode = Enum.Parse<MonitorThemeFollowMode>(GetCombo("monitor.themefollow") ?? current.ResolveThemeFollowMode().ToString());
        Control<TextBlock>("monitor.interval.text").Text = $"{(int)GetSlider("monitor.interval")}ms";
        Control<TextBlock>("monitor.fontsize.text").Text = $"{GetSlider("monitor.fontsize"):0.##}";
        Control<TextBlock>("monitor.graph.opacity.text").Text = $"{(int)GetSlider("monitor.graph.opacity")}%";
        Control<TextBlock>("monitor.graph.threshold.warning.text").Text = $"{GetSlider("monitor.graph.threshold.warning"):0}%";
        Control<TextBlock>("monitor.graph.threshold.critical.text").Text = $"{GetSlider("monitor.graph.threshold.critical"):0}%";
        Control<TextBlock>("monitor.itemspacing.text").Text = $"{GetSlider("monitor.itemspacing"):0}px";
        Control<TextBlock>("monitor.verticalspacing.text").Text = $"{GetSlider("monitor.verticalspacing"):0.##}px";
        Control<TextBlock>("monitor.offset.left.text").Text = $"{GetSlider("monitor.offset.left"):0}px";
        Control<TextBlock>("monitor.offset.top.text").Text = $"{GetSlider("monitor.offset.top"):0}px";
        Control<TextBlock>("monitor.speeddigits.text").Text = ((int)GetSlider("monitor.speeddigits")).ToString();

        _store.UpdatePortable(snapshot => snapshot with
        {
            MonitorBar = current with
            {
                Enabled = GetToggle("monitor.enabled"),
                ClickAction = MonitorBarClickAction.None,
                DoubleClickAction = MonitorDoubleClickAction.None,
                AlignLeft = GetToggle("monitor.alignleft"),
                TargetMonitorDeviceName = GetCombo("monitor.targetdisplay") ?? string.Empty,
                HorizontalArrangement = GetToggle("monitor.horizontal"),
                SamplingIntervalMs = (int)GetSlider("monitor.interval"),
                FontFamily = GetText("monitor.fontfamily"),
                FontSize = GetSlider("monitor.fontsize"),
                FontWeight = Enum.Parse<MonitorFontWeight>(GetCombo("monitor.fontweight") ?? current.FontWeight.ToString()),
                TextColorHex = GetText("monitor.textcolor"),
                LightTextColorHex = GetText("monitor.textcolor.light"),
                BackgroundColorHex = GetText("monitor.background"),
                LightBackgroundColorHex = GetText("monitor.background.light"),
                BackgroundTransparent = GetToggle("monitor.background.transparent"),
                AutoSetBackgroundFromTaskbar = GetToggle("monitor.background.taskbar"),
                AutoAdaptWindowsTheme = themeFollowMode != MonitorThemeFollowMode.Disabled,
                ThemeFollowMode = themeFollowMode,
                SpecifyEachItemColor = GetToggle("monitor.itemcolors"),
                ItemSpacing = GetSlider("monitor.itemspacing"),
                VerticalSpacing = GetSlider("monitor.verticalspacing"),
                WindowOffsetLeft = GetSlider("monitor.offset.left"),
                WindowOffsetTop = GetSlider("monitor.offset.top"),
                RightAlignValues = GetToggle("monitor.rightalign"),
                SpeedShortMode = GetToggle("monitor.speedshort"),
                SpeedDigits = (int)GetSlider("monitor.speeddigits"),
                SeparateValueAndUnitWithSpace = GetToggle("monitor.unitspace"),
                HideSpeedUnit = GetToggle("monitor.hideunit"),
                HidePercentSign = GetToggle("monitor.hidepercent"),
                SpeedUnit = Enum.Parse<SpeedUnitKind>(GetCombo("monitor.speedunit") ?? current.SpeedUnit.ToString()),
                SpeedScale = Enum.Parse<SpeedUnitScale>(GetCombo("monitor.speedscale") ?? current.SpeedScale.ToString()),
                MemoryDisplay = Enum.Parse<MemoryDisplayMode>(GetCombo("monitor.memorydisplay") ?? current.MemoryDisplay.ToString()),
                ShowMouseTooltip = GetToggle("monitor.tooltip"),
                ShowUsageGraph = GetToggle("monitor.graph"),
                ShowNetworkGraph = GetToggle("monitor.graph.network"),
                ShowGraphBorder = GetToggle("monitor.graph.border"),
                NetworkGraphMaxValue = Math.Max(1, ParseInt(GetText("monitor.graph.network.max"), current.NetworkGraphMaxValue)),
                NetworkGraphMaxValueInMb = GetCombo("monitor.graph.network.unit") == "true",
                GraphColorHex = GetText("monitor.graph.color"),
                GraphOpacityPercent = (int)GetSlider("monitor.graph.opacity"),
                GraphFollowSystemAccent = GetToggle("monitor.graph.accent"),
                GraphThresholdColorEnabled = GetToggle("monitor.graph.threshold.enabled"),
                GraphWarningThreshold = GetSlider("monitor.graph.threshold.warning"),
                GraphWarningColorHex = GetText("monitor.graph.threshold.warningcolor"),
                GraphCriticalThreshold = GetSlider("monitor.graph.threshold.critical"),
                GraphCriticalColorHex = GetText("monitor.graph.threshold.criticalcolor"),
                GraphType = Enum.Parse<MonitorGraphType>(GetCombo("monitor.graph.type") ?? current.GraphType.ToString()),
                MonitorCpu = GetToggle("monitor.cpu"),
                MonitorGpu = GetToggle("monitor.gpu"),
                MonitorStorage = GetToggle("monitor.storage"),
                MonitorMotherboard = GetToggle("monitor.motherboard"),
                PreferredDiskName = GetCombo("monitor.disk") ?? string.Empty,
                PreferredCpuTempSensor = GetCombo("monitor.cputemp") ?? string.Empty,
                CpuUsageMethod = Enum.Parse<CpuUsageAcquireMethod>(GetCombo("monitor.cpumethod") ?? current.CpuUsageMethod.ToString()),
                MonitorAllNetworkInterfaces = GetToggle("monitor.network.all"),
                TodayTrafficAlertEnabled = GetToggle("monitor.alert.traffic"),
                TodayTrafficAlertThresholdMb = Math.Max(1, ParseInt(GetText("monitor.alert.traffic.value"), current.TodayTrafficAlertThresholdMb)),
                MemoryAlertEnabled = GetToggle("monitor.alert.mem"),
                MemoryAlertThreshold = ParseInt(GetText("monitor.alert.mem.value"), current.MemoryAlertThreshold),
                CpuTempAlertEnabled = GetToggle("monitor.alert.cpu"),
                CpuTempAlertThreshold = ParseInt(GetText("monitor.alert.cpu.value"), current.CpuTempAlertThreshold),
                GpuTempAlertEnabled = GetToggle("monitor.alert.gpu"),
                GpuTempAlertThreshold = ParseInt(GetText("monitor.alert.gpu.value"), current.GpuTempAlertThreshold),
                DiskTempAlertEnabled = GetToggle("monitor.alert.disk"),
                DiskTempAlertThreshold = ParseInt(GetText("monitor.alert.disk.value"), current.DiskTempAlertThreshold),
                MotherboardTempAlertEnabled = GetToggle("monitor.alert.motherboard"),
                MotherboardTempAlertThreshold = ParseInt(GetText("monitor.alert.motherboard.value"), current.MotherboardTempAlertThreshold),
            },
        });
        UpdateMonitorGraphThresholdState();
    }

    private void UpdateMonitorGraphThresholdState()
    {
        var enabled = GetToggle("monitor.graph.threshold.enabled");
        foreach (var sliderKey in new[] { "monitor.graph.threshold.warning", "monitor.graph.threshold.critical" })
        {
            Control<Slider>(sliderKey).IsEnabled = enabled;
            Control<TextBlock>($"{sliderKey}.text").IsEnabled = enabled;
            if (_controls.TryGetValue($"{sliderKey}.step", out var stepBox))
            {
                stepBox.IsEnabled = enabled;
            }
        }

        foreach (var colorKey in new[] { "monitor.graph.threshold.warningcolor", "monitor.graph.threshold.criticalcolor" })
        {
            var colorBox = Control<TextBox>(colorKey);
            colorBox.IsEnabled = enabled;
            if (colorBox.Parent is FrameworkElement colorHost)
            {
                colorHost.IsEnabled = enabled;
                colorHost.Opacity = enabled ? 1.0 : 0.45;
            }
        }
    }

    private void RefreshSensorChoices(HardwareSnapshot? snapshot = null)
    {
        snapshot ??= _snapshotProvider();
        var settings = _store.Portable.MonitorBar;
        var diskSignature = CreateSensorChoicesSignature(settings.PreferredDiskName, snapshot.AvailableDisks);
        var cpuSignature = CreateSensorChoicesSignature(settings.PreferredCpuTempSensor, snapshot.AvailableCpuTempSensors);
        _isInitializing = true;
        try
        {
            if (diskSignature != _diskSensorChoicesSignature)
            {
                RefreshSensorCombo(Control<ComboBox>("monitor.disk"), snapshot.AvailableDisks, settings.PreferredDiskName, "自动选择");
                _diskSensorChoicesSignature = diskSignature;
            }

            if (cpuSignature != _cpuSensorChoicesSignature)
            {
                RefreshSensorCombo(Control<ComboBox>("monitor.cputemp"), snapshot.AvailableCpuTempSensors, settings.PreferredCpuTempSensor, "自动（核心平均）");
                _cpuSensorChoicesSignature = cpuSignature;
            }
        }
        finally
        {
            _isInitializing = false;
        }

        UpdateSensorStatus(snapshot);
        var networkSignature = string.Join("\n", snapshot.AvailableNetworkInterfaces.OrderBy(item => item, StringComparer.OrdinalIgnoreCase));
        if (networkSignature != _networkChoicesSignature)
        {
            RenderNetworkChoices(snapshot.AvailableNetworkInterfaces);
            _networkChoicesSignature = networkSignature;
        }

        var bluetoothSignature = string.Join("\n", snapshot.BluetoothDevices.Select(device => $"{device.DeviceId}|{device.Name}"));
        if (bluetoothSignature != _bluetoothChoicesSignature)
        {
            _bluetoothChoicesSignature = bluetoothSignature;
            if (_store.Portable.MonitorBar.Columns.Any(column =>
                    column.TopRow.Kind == MetricKind.BluetoothBattery || column.BottomRow.Kind == MetricKind.BluetoothBattery))
            {
                RenderMonitorColumns();
            }
        }
    }

    private void UpdateSensorStatus(HardwareSnapshot snapshot)
    {
        var settings = _store.Portable.MonitorBar;
        var isAdministrator = _optimizerService.IsAdministrator();
        var missingTemperature =
            (settings.MonitorCpu && !snapshot.CpuTemperatureC.HasValue) ||
            (settings.MonitorGpu && !snapshot.GpuTemperatureC.HasValue) ||
            (settings.MonitorStorage && !snapshot.DiskTemperatureC.HasValue) ||
            (settings.MonitorMotherboard && !snapshot.MotherboardTemperatureC.HasValue);
        var status = !settings.Enabled
            ? "任务栏监控已停用，硬件传感器不会启动。"
            : string.IsNullOrWhiteSpace(snapshot.SensorStatusMessage)
                ? "正在初始化硬件传感器，首次采样可能需要几秒钟。"
                : snapshot.SensorStatusMessage;
        if (settings.Enabled && !isAdministrator && (!snapshot.SensorDriverActive || missingTemperature))
        {
            status += " 当前为标准用户权限，CPU、主板和硬盘温度通常需要管理员权限。";
        }

        Control<TextBlock>("monitor.sensor.status").Text = status;
        Control<Button>("monitor.sensor.restart").Visibility = settings.Enabled && !isAdministrator && (!snapshot.SensorDriverActive || missingTemperature)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private static string CreateSensorChoicesSignature(string preferred, IReadOnlyList<string> values) =>
        preferred + "\n" + string.Join("\n", values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(item => item, StringComparer.OrdinalIgnoreCase));

    private static void RefreshSensorCombo(ComboBox combo, IReadOnlyList<string> values, string preferred, string automaticLabel)
    {
        combo.Items.Clear();
        combo.Items.Add(new ComboBoxItem { Tag = string.Empty, Content = automaticLabel });
        foreach (var value in values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(item => item))
        {
            combo.Items.Add(new ComboBoxItem { Tag = value, Content = value });
        }

        SelectComboByTag(combo, preferred);
        if (combo.SelectedItem is null)
        {
            combo.SelectedIndex = 0;
        }
    }

    private void RenderNetworkChoices(IReadOnlyList<string> interfaces)
    {
        var host = Control<StackPanel>("monitor.network.host");
        host.Children.Clear();
        if (interfaces.Count == 0)
        {
            host.Children.Add(CreateNote("尚未检测到网络连接。"));
            return;
        }

        foreach (var interfaceName in interfaces)
        {
            var toggle = new CheckBox
            {
                Content = interfaceName,
                IsChecked = _store.Portable.MonitorBar.SelectedNetworkInterfaceNames.Contains(interfaceName),
                Margin = new Thickness(0, 2, 0, 6),
            };
            toggle.Click += (_, _) =>
            {
                var selected = toggle.IsChecked == true;
                _store.UpdatePortable(current =>
                {
                    var names = current.MonitorBar.SelectedNetworkInterfaceNames
                        .Where(name => !string.Equals(name, interfaceName, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    if (selected)
                    {
                        names.Add(interfaceName);
                    }

                    return current with { MonitorBar = current.MonitorBar with { SelectedNetworkInterfaceNames = names } };
                });
            };
            host.Children.Add(toggle);
        }
    }

    private void RenderMonitorColumns()
    {
        if (!_controls.ContainsKey("monitor.columns.host"))
        {
            return;
        }

        var host = Control<StackPanel>("monitor.columns.host");
        host.Children.Clear();
        var columns = _store.Portable.MonitorBar.Columns;
        if (columns.Count == 0)
        {
            return;
        }

        if (columns.All(column => column.ColumnId != _selectedMonitorColumnId))
        {
            _selectedMonitorColumnId = columns[0].ColumnId;
        }

        var list = new StackPanel();
        for (var columnIndex = 0; columnIndex < columns.Count; columnIndex++)
        {
            var column = columns[columnIndex];
            var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var selector = new RadioButton
            {
                Style = (Style)FindResource("SidebarNavButtonStyle"),
                GroupName = "MonitorColumnSelection",
                Content = $"第 {columnIndex + 1} 列：{GetMetricName(column.TopRow.Kind)} / {GetMetricName(column.BottomRow.Kind)}",
                IsChecked = column.ColumnId == _selectedMonitorColumnId,
            };
            selector.Click += (_, _) =>
            {
                _selectedMonitorColumnId = column.ColumnId;
                RenderMonitorColumns();
            };
            row.Children.Add(selector);

            var moveUp = CreateButton("上移", (_, _) => MoveMonitorColumn(column.ColumnId, -1));
            moveUp.Content = "↑";
            moveUp.ToolTip = "上移此列";
            moveUp.Width = 34;
            moveUp.Padding = new Thickness(4, 3, 4, 3);
            moveUp.Margin = new Thickness(4, 5, 4, 5);
            moveUp.IsEnabled = columnIndex > 0;
            Grid.SetColumn(moveUp, 1);
            row.Children.Add(moveUp);

            var moveDown = CreateButton("下移", (_, _) => MoveMonitorColumn(column.ColumnId, 1));
            moveDown.Content = "↓";
            moveDown.ToolTip = "下移此列";
            moveDown.Width = 34;
            moveDown.Padding = new Thickness(4, 3, 4, 3);
            moveDown.Margin = new Thickness(0, 5, 0, 5);
            moveDown.IsEnabled = columnIndex < columns.Count - 1;
            Grid.SetColumn(moveDown, 2);
            row.Children.Add(moveDown);

            var deleteButton = CreateButton("删除", (_, _) => RemoveMonitorColumn(column.ColumnId));
            deleteButton.Content = "×";
            deleteButton.ToolTip = "删除此列";
            deleteButton.Width = 34;
            deleteButton.Padding = new Thickness(4, 3, 4, 3);
            deleteButton.Margin = new Thickness(4, 5, 0, 5);
            deleteButton.IsEnabled = columns.Count > 1;
            Grid.SetColumn(deleteButton, 3);
            row.Children.Add(deleteButton);
            list.Children.Add(row);
        }

        host.Children.Add(list);
        var selectedColumn = columns.First(column => column.ColumnId == _selectedMonitorColumnId);
        var selectedIndex = columns.ToList().IndexOf(selectedColumn);
        var editorHost = new Border
        {
            Background = (Brush)FindResource("InputBackgroundBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 4),
            Margin = new Thickness(0, 10, 0, 0),
        };
        var editorPanel = new StackPanel();
        var editorHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(tabs, Dock.Right);
        tabs.Children.Add(CreateMonitorCellTab("上行项目", true));
        tabs.Children.Add(CreateMonitorCellTab("下行项目", false));
        editorHeader.Children.Add(tabs);
        editorHeader.Children.Add(new TextBlock
        {
            Text = $"当前编辑：第 {selectedIndex + 1} 列",
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });
        editorPanel.Children.Add(editorHeader);
        editorPanel.Children.Add(_selectedMonitorCellTopRow
            ? CreateMonitorCellEditor(selectedColumn.ColumnId, true, selectedColumn.TopRow)
            : CreateMonitorCellEditor(selectedColumn.ColumnId, false, selectedColumn.BottomRow));
        editorHost.Child = editorPanel;
        host.Children.Add(editorHost);
    }

    private RadioButton CreateMonitorCellTab(string title, bool topRow)
    {
        var tab = new RadioButton
        {
            Style = (Style)FindResource("SidebarNavButtonStyle"),
            GroupName = "MonitorCellSelection",
            Content = title,
            IsChecked = _selectedMonitorCellTopRow == topRow,
            Margin = new Thickness(6, 0, 0, 0),
            Padding = new Thickness(8, 3, 8, 3),
        };
        tab.Click += (_, _) =>
        {
            _selectedMonitorCellTopRow = topRow;
            RenderMonitorColumns();
        };
        return tab;
    }

    private UIElement CreateMonitorCellEditor(string columnId, bool topRow, MonitorCellConfig config)
    {
        var border = new Border
        {
            BorderBrush = (System.Windows.Media.Brush)FindResource("DividerBrush"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, 4, 0, 12),
            Padding = new Thickness(0, 0, 0, 8),
        };
        var panel = new StackPanel();
        var firstRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var visible = new CheckBox
        {
            Content = topRow ? "显示上行项目" : "显示下行项目",
            IsChecked = config.Visible,
            VerticalAlignment = VerticalAlignment.Center,
        };
        visible.Click += (_, _) => UpdateMonitorCell(columnId, topRow, cell => cell with { Visible = visible.IsChecked == true });
        DockPanel.SetDock(visible, Dock.Left);
        firstRow.Children.Add(visible);
        var kind = new ComboBox { Width = 180, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        foreach (var option in MetricOptions)
        {
            kind.Items.Add(new ComboBoxItem { Tag = option.Tag, Content = option.Text });
        }

        SelectComboByTag(kind, config.Kind.ToString());
        kind.SelectionChanged += (_, _) => UpdateMonitorCell(columnId, topRow, cell => cell with
        {
            Kind = Enum.Parse<MetricKind>(SelectedTag(kind) ?? cell.Kind.ToString()),
        });
        firstRow.Children.Add(kind);
        panel.Children.Add(firstRow);
        panel.Children.Add(CreateCellTextEditor("显示文本 / 图标标签", config.Label, value => UpdateMonitorCell(columnId, topRow, cell => cell with { Label = value })));

        if (config.Kind == MetricKind.BluetoothBattery)
        {
            panel.Children.Add(CreateBluetoothDeviceSelector(config.DeviceId, value => UpdateMonitorCell(columnId, topRow, cell => cell with { DeviceId = value })));
        }

        var advancedPanel = new StackPanel();
        if (_store.Portable.MonitorBar.SpecifyEachItemColor)
        {
            advancedPanel.Children.Add(CreateCellColorEditor("标签颜色", config.LabelColorHex, value => UpdateMonitorCell(columnId, topRow, cell => cell with { LabelColorHex = value })));
            advancedPanel.Children.Add(CreateCellColorEditor("数值颜色", config.ValueColorHex, value => UpdateMonitorCell(columnId, topRow, cell => cell with { ValueColorHex = value })));
        }

        advancedPanel.Children.Add(CreateCellOverrideEditor("占用图", config.ShowGraph, value => UpdateMonitorCell(columnId, topRow, cell => cell with { ShowGraph = value })));
        advancedPanel.Children.Add(CreateCellOverrideEditor("虚线外框", config.ShowGraphBorder, value => UpdateMonitorCell(columnId, topRow, cell => cell with { ShowGraphBorder = value })));
        panel.Children.Add(new Expander
        {
            Header = "高级样式",
            Content = advancedPanel,
            Margin = new Thickness(0, 2, 0, 4),
        });
        border.Child = panel;
        return border;
    }

    private UIElement CreateCellTextEditor(string title, string value, Action<string> apply)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var box = new TextBox { Width = 190, Text = value, VerticalAlignment = VerticalAlignment.Center };
        box.LostFocus += (_, _) => apply(box.Text.Trim());
        DockPanel.SetDock(box, Dock.Right);
        row.Children.Add(box);
        row.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private UIElement CreateBluetoothDeviceSelector(string selectedDeviceId, Action<string> apply)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var combo = new ComboBox { Width = 220, VerticalAlignment = VerticalAlignment.Center };
        combo.Items.Add(new ComboBoxItem { Tag = string.Empty, Content = "自动选择首个蓝牙设备" });
        var devices = _snapshotProvider().BluetoothDevices;
        foreach (var device in devices)
        {
            combo.Items.Add(new ComboBoxItem { Tag = device.DeviceId, Content = $"{device.Name}（{device.BatteryPercent}%）" });
        }

        if (!string.IsNullOrWhiteSpace(selectedDeviceId) &&
            devices.All(device => !string.Equals(device.DeviceId, selectedDeviceId, StringComparison.OrdinalIgnoreCase)))
        {
            combo.Items.Add(new ComboBoxItem { Tag = selectedDeviceId, Content = "已保存设备（未连接）" });
        }

        SelectComboByTag(combo, selectedDeviceId);
        combo.SelectionChanged += (_, _) => apply(SelectedTag(combo) ?? string.Empty);
        DockPanel.SetDock(combo, Dock.Right);
        row.Children.Add(combo);
        row.Children.Add(new TextBlock
        {
            Text = "蓝牙设备",
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "自动读取 Windows 蓝牙电量接口（经典蓝牙 / 低功耗蓝牙 BLE）；2.4GHz 接收器设备可按具体型号进一步适配。",
        });
        return row;
    }

    private void AddCustomMonitorColumn()
    {
        var newId = $"custom-{Guid.NewGuid():N}"[..15];
        _store.UpdatePortable(current =>
        {
            var columns = current.MonitorBar.Columns.ToList();
            columns.Add(new MonitorColumnConfig
            {
                ColumnId = newId,
                TopRow = new MonitorCellConfig { Kind = MetricKind.BluetoothBattery, Label = "蓝牙:", Visible = true },
                BottomRow = new MonitorCellConfig { Kind = MetricKind.SystemVolume, Label = "音量:", Visible = true },
            });
            return current with { MonitorBar = current.MonitorBar with { Columns = columns } };
        });
        _selectedMonitorColumnId = newId;
        _selectedMonitorCellTopRow = true;
        RenderMonitorColumns();
    }

    private void RemoveMonitorColumn(string columnId)
    {
        _store.UpdatePortable(current =>
        {
            var columns = current.MonitorBar.Columns.ToList();
            if (columns.Count <= 1)
            {
                return current;
            }

            columns.RemoveAll(column => column.ColumnId == columnId);
            return current with { MonitorBar = current.MonitorBar with { Columns = columns } };
        });
        RenderMonitorColumns();
    }

    private UIElement CreateCellColorEditor(string title, string value, Action<string> apply)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var box = new TextBox { Width = 105, Text = value, VerticalAlignment = VerticalAlignment.Center };
        RoutedEventHandler handler = (_, _) => apply(box.Text.Trim());
        box.LostFocus += handler;
        var host = CreateColorEditorHost(box, handler);
        DockPanel.SetDock(host, Dock.Right);
        row.Children.Add(host);
        row.Children.Add(new TextBlock
        {
            Text = title,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "留空表示跟随全局颜色，也可点击选择为此项目单独设置。",
        });
        return row;
    }

    private UIElement CreateCellOverrideEditor(string title, bool? value, Action<bool?> apply)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var combo = new ComboBox { Width = 130 };
        foreach (var option in GraphOverrideOptions)
        {
            combo.Items.Add(new ComboBoxItem { Tag = option.Tag, Content = option.Text });
        }

        SelectComboByTag(combo, value?.ToString().ToLowerInvariant() ?? string.Empty);
        combo.SelectionChanged += (_, _) => apply(SelectedTag(combo) switch
        {
            "true" => true,
            "false" => false,
            _ => null,
        });
        DockPanel.SetDock(combo, Dock.Right);
        row.Children.Add(combo);
        row.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private void UpdateMonitorCell(string columnId, bool topRow, Func<MonitorCellConfig, MonitorCellConfig> mutator)
    {
        if (_isInitializing)
        {
            return;
        }

        _store.UpdatePortable(current => current with
        {
            MonitorBar = current.MonitorBar with
            {
                Columns = current.MonitorBar.Columns.Select(column => column.ColumnId != columnId
                    ? column
                    : topRow
                        ? column with { TopRow = mutator(column.TopRow) }
                        : column with { BottomRow = mutator(column.BottomRow) }).ToList(),
            },
        });
        Dispatcher.BeginInvoke(new Action(RenderMonitorColumns));
    }

    private void MoveMonitorColumn(string columnId, int direction)
    {
        _store.UpdatePortable(current =>
        {
            var columns = current.MonitorBar.Columns.ToList();
            var index = columns.FindIndex(column => column.ColumnId == columnId);
            var target = index + direction;
            if (index < 0 || target < 0 || target >= columns.Count)
            {
                return current;
            }

            (columns[index], columns[target]) = (columns[target], columns[index]);
            return current with { MonitorBar = current.MonitorBar with { Columns = columns } };
        });
        RenderMonitorColumns();
    }

    private static string GetMetricName(MetricKind kind) =>
        MetricOptions.FirstOrDefault(option => option.Tag == kind.ToString()).Text ?? kind.ToString();

    private static IEnumerable<(string Tag, string Text)> BuildMonitorOptions()
    {
        yield return (string.Empty, "主显示器");
        foreach (var screen in Forms.Screen.AllScreens)
        {
            yield return (screen.DeviceName, $"{screen.DeviceName} · {(screen.Primary ? "主显示器" : "副显示器")}");
        }
    }

    private static int ParseInt(string text, int fallback) => int.TryParse(text, out var value) ? value : fallback;
}
