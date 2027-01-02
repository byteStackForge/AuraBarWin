using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.Core.Diagnostics;

public enum ResourceImpactLevel
{
    Low = 0,
    Medium = 1,
    High = 2,
}

public sealed record ResourceCostItem(
    string ModuleId,
    string ModuleName,
    string FeatureTitle,
    string ResourceType,
    ResourceImpactLevel Level,
    string Explanation,
    string Suggestion,
    string? TargetControlKey = null);

public sealed record ModuleCostShare(
    string ModuleId,
    string ModuleName,
    int Weight,
    double Percentage,
    string Summary);

public sealed record ConfigResourceReport(
    ResourceImpactLevel OverallLevel,
    string OverallHeadline,
    string OverallSummary,
    IReadOnlyList<ResourceCostItem> CostItems,
    IReadOnlyList<ModuleCostShare> ModuleShares);

public sealed record AppResourceSample(
    DateTimeOffset CapturedAtUtc,
    double AppCpuPercent,
    double WorkingSetMb,
    double PrivateMemoryMb,
    double ManagedHeapMb,
    int ThreadCount,
    int HandleCount,
    int GdiObjectCount,
    int UserObjectCount,
    int LogicalProcessorCount,
    double TotalSystemMemoryGb,
    double SystemMemoryUsedPercent);

public static class ConfigResourceAdvisor
{
    public static ConfigResourceReport Analyze(
        PortableSettingsSnapshot snapshot,
        int? liveSpectrumBarCount = null,
        double? measuredCpuPercent = null,
        double? measuredMemoryMb = null)
    {
        var items = new List<ResourceCostItem>();
        var spectrumWeight = 0;
        var monitorWeight = 0;
        var taskbarWeight = 0;
        var iconsWeight = 0;
        var brightnessWeight = 0;
        var themeWeight = 0;
        const int baseFrameworkWeight = 15;

        var spectrum = snapshot.AudioSpectrum;
        if (spectrum.Enabled)
        {
            var effectiveBars = Math.Clamp(liveSpectrumBarCount ?? spectrum.BarCount, 2, 480);
            spectrumWeight += 30;

            if (!spectrum.FadeOutOnIdle)
            {
                spectrumWeight += 25;
                items.Add(new ResourceCostItem(
                    "Spectrum",
                    "音频频谱",
                    "未开启「静音时淡出并休眠」",
                    "CPU",
                    ResourceImpactLevel.High,
                    "即使电脑没有播放声音，频谱也会持续以 60fps 进行 FFT 运算与画面重绘。",
                    "强烈建议开启「静音时淡出并休眠」，无声音 1.5 秒后自动休眠降载。",
                    TargetControlKey: "spectrum.fade.idle"));
            }

            if (effectiveBars > 180)
            {
                spectrumWeight += 22;
                items.Add(new ResourceCostItem(
                    "Spectrum",
                    "音频频谱",
                    $"频谱柱数量较高（当前 {effectiveBars} 根）",
                    "CPU / 绘制",
                    ResourceImpactLevel.High,
                    "每帧需要更新与布局大量矩形柱体元素，柱数超过 180 根后 WPF 绘制开销明显上升。",
                    "日常使用推荐 80–120 根，或在「任务栏图标」中按实际宽度适度控制柱数。",
                    TargetControlKey: "spectrum.count"));
            }
            else
            {
                items.Add(new ResourceCostItem(
                    "Spectrum",
                    "音频频谱",
                    $"实时音频采集与 60fps 绘制（{effectiveBars} 根）",
                    "CPU",
                    ResourceImpactLevel.Medium,
                    "播放声音时以 60fps 进行 WASAPI 回环采集、FFT 分析与任务栏渲染，是本应用主要动态 CPU 来源。",
                    "已开启静音休眠与全屏暂停时，无声或游戏场景几乎零占用。",
                    TargetControlKey: "spectrum.fade.idle"));
            }

            if (spectrum.FftBufferSize >= 16384)
            {
                spectrumWeight += 18;
                items.Add(new ResourceCostItem(
                    "Spectrum",
                    "音频频谱",
                    $"FFT 频谱分辨率偏高（{spectrum.FftBufferSize}）",
                    "CPU / 内存",
                    ResourceImpactLevel.High,
                    "16384 / 32768 点零填充会显著增加单次傅里叶变换计算量与缓冲区内存。",
                    "常规任务栏尺寸下 8192 已足够精细，可降至 8192 降低 CPU 负载。",
                    TargetControlKey: "spectrum.fft.buffer"));
            }

            if (spectrum.ShowPeakCaps)
            {
                spectrumWeight += 8;
                items.Add(new ResourceCostItem(
                    "Spectrum",
                    "音频频谱",
                    "已开启「峰值帽（峰值下落线）」",
                    "CPU / 绘制",
                    ResourceImpactLevel.Low,
                    "每根柱体额外叠加一个峰值帽元素，渲染对象数量翻倍，略微增加每帧绘制耗时。",
                    "低配机器或柱数较多时可按需关闭。",
                    TargetControlKey: "spectrum.peakcap.enabled"));
            }
        }

        var monitor = snapshot.MonitorBar;
        if (monitor.Enabled)
        {
            monitorWeight += 20;
            if (monitor.SamplingIntervalMs < 500)
            {
                monitorWeight += 25;
                items.Add(new ResourceCostItem(
                    "Monitor",
                    "任务栏监控",
                    $"监控采样间隔过短（{monitor.SamplingIntervalMs}ms）",
                    "CPU",
                    ResourceImpactLevel.High,
                    "低于 500ms 会高频轮询硬件传感器、网卡计数器和系统内存，显著抬高后台 CPU 占用。",
                    "建议设为 1000ms（1 秒），兼顾实时性与低功耗。",
                    TargetControlKey: "monitor.interval"));
            }

            var sensorCount =
                (monitor.MonitorCpu ? 1 : 0) +
                (monitor.MonitorGpu ? 1 : 0) +
                (monitor.MonitorStorage ? 1 : 0) +
                (monitor.MonitorMotherboard ? 1 : 0);
            if (sensorCount > 0)
            {
                monitorWeight += sensorCount * 7;
                var level = sensorCount >= 3 ? ResourceImpactLevel.Medium : ResourceImpactLevel.Low;
                items.Add(new ResourceCostItem(
                    "Monitor",
                    "任务栏监控",
                    $"底层硬件传感器监控（已启用 {sensorCount} 项）",
                    "内存 / CPU",
                    level,
                    "启用 CPU/显卡/硬盘/主板传感器后会加载 LibreHardwareMonitor 驱动并周期采样，通常占约 20–45MB 内存。",
                    "不需要展示温度或频率的硬件分类可直接关闭，以减少驱动轮询和内存占用。",
                    TargetControlKey: "monitor.cpu"));
            }

            if (monitor.GraphType == MonitorGraphType.Scrolling &&
                (monitor.ShowUsageGraph || monitor.ShowNetworkGraph))
            {
                monitorWeight += 14;
                items.Add(new ResourceCostItem(
                    "Monitor",
                    "任务栏监控",
                    "占用图模式为「横向滚动图」",
                    "CPU / 内存",
                    ResourceImpactLevel.Medium,
                    "横向滚动图每次采样都需要重建并绘制历史曲线线段，对象分配比填充柱状图更多。",
                    "切回「填充柱状图」可降低 GC 与界面重绘开销。",
                    TargetControlKey: "monitor.graph.type"));
            }

            var hasBluetooth = monitor.Columns.Any(col =>
                (col.TopRow.Visible && col.TopRow.Kind == MetricKind.BluetoothBattery) ||
                (col.BottomRow.Visible && col.BottomRow.Kind == MetricKind.BluetoothBattery));
            if (hasBluetooth)
            {
                monitorWeight += 5;
                items.Add(new ResourceCostItem(
                    "Monitor",
                    "任务栏监控",
                    "显示列包含「蓝牙设备电量」",
                    "CPU",
                    ResourceImpactLevel.Low,
                    "会按低频间隔查询 Windows PnP 蓝牙设备电量属性，开销很小。",
                    "仅在无蓝牙外设时移除该列即可。",
                    TargetControlKey: "monitor.columns.host"));
            }
        }

        var taskbar = snapshot.TaskbarAppearance;
        if (taskbar.Enabled)
        {
            taskbarWeight += 8;
            var usesBlurOrAcrylic =
                IsHeavyAccent(taskbar.NormalState) ||
                (taskbar.MaximizedWindow.Enabled && IsHeavyAccent(taskbar.MaximizedWindow.Mode)) ||
                (taskbar.StartMenuOpen.Enabled && IsHeavyAccent(taskbar.StartMenuOpen.Mode)) ||
                (taskbar.SearchOpen.Enabled && IsHeavyAccent(taskbar.SearchOpen.Mode)) ||
                (taskbar.TaskViewOpen.Enabled && IsHeavyAccent(taskbar.TaskViewOpen.Mode));
            if (usesBlurOrAcrylic)
            {
                taskbarWeight += 10;
                items.Add(new ResourceCostItem(
                    "Taskbar",
                    "透明任务栏",
                    "包含「模糊」或「亚克力」任务栏样式",
                    "GPU 合成",
                    ResourceImpactLevel.Low,
                    "系统 DWM 需实时对任务栏背景执行高斯模糊合成，会轻微增加显卡合成开销。",
                    "保持纯「透明」模式几乎不消耗额外显卡资源。",
                    TargetControlKey: "taskbar.normal.mode"));
            }
        }

        if (snapshot.TaskbarIcons.DynamicCentering)
        {
            iconsWeight += snapshot.TaskbarIcons.KeepVisualCenter ? 10 : 6;
            items.Add(new ResourceCostItem(
                "Icons",
                "任务栏图标",
                snapshot.TaskbarIcons.KeepVisualCenter ? "动态居中 + 保持视野居中" : "任务栏图标动态居中",
                "CPU",
                ResourceImpactLevel.Low,
                "每 50ms 监测任务栏图标宽度与托盘区变化并做缓动避让，常规 CPU 占用通常低于 0.2%。",
                "日常可放心常开；如关闭「启用平滑动画」可进一步减少过渡帧。",
                TargetControlKey: "icons.animation"));
        }

        if (snapshot.ThemeSwitch.Enabled)
        {
            themeWeight += 4;
        }

        var brightness = snapshot.DisplayBrightness;
        if (brightness.Enabled)
        {
            brightnessWeight += 5;
            if (brightness.ScheduleEnabled && brightness.ScheduleSmoothTransition)
            {
                brightnessWeight += 8;
                items.Add(new ResourceCostItem(
                    "Brightness",
                    "显示器亮度",
                    "已开启定时调亮「平滑过渡」",
                    "CPU / I2C",
                    ResourceImpactLevel.Low,
                    "会在相邻时间点之间周期计算插值并发送 DDC/CI 指令，略微增加后台唤醒与显示器 I2C 通信。",
                    "如无需连续渐变，关闭「平滑过渡」即可仅在到达时间点时调整一次。",
                    TargetControlKey: "brightness.schedule.smooth"));
            }

            if (brightness.ShowDedicatedTrayIcon && brightness.TrayWheelEnabled)
            {
                brightnessWeight += 4;
                items.Add(new ResourceCostItem(
                    "Brightness",
                    "显示器亮度",
                    "已开启「托盘图标鼠标滚轮调亮」",
                    "CPU",
                    ResourceImpactLevel.Low,
                    "需轻量监听系统鼠标滚轮以判断指针是否悬停在亮度托盘图标上，开销极低。",
                    "仅使用快捷键或弹窗调亮时，可关闭此项完全释放滚轮监听。",
                    TargetControlKey: "brightness.tray.wheel"));
            }
        }

        var rawShares = new List<(string Id, string Name, int Weight, string Summary)>
        {
            ("Spectrum", "音频频谱", spectrumWeight, spectrum.Enabled ? "WASAPI 音频采样 + 60fps 绘制" : "未启用"),
            ("Monitor", "任务栏监控", monitorWeight, monitor.Enabled ? $"每 {monitor.SamplingIntervalMs}ms 硬件/网速采样与绘制" : "未启用"),
            ("Taskbar", "透明任务栏", taskbarWeight, taskbar.Enabled ? "任务栏状态监听与 DWM 样式同步" : "未启用"),
            ("Icons", "任务栏图标", iconsWeight, snapshot.TaskbarIcons.DynamicCentering ? "图标居中避让与布局检测" : "未启用"),
            ("Brightness", "显示器亮度", brightnessWeight, brightness.Enabled ? "DDC/CI 按需写入与原生亮度键 Raw Input 监听" : "未启用"),
            ("Theme", "自动暗模式", themeWeight, snapshot.ThemeSwitch.Enabled ? "分钟级计划与条件检测" : "未启用"),
            ("AppSettings", "基础框架与托盘", baseFrameworkWeight, ".NET / WPF 运行时、设置与托盘常驻"),
        };

        var totalWeight = Math.Max(1, rawShares.Sum(item => item.Weight));
        var shares = rawShares
            .Where(item => item.Weight > 0)
            .OrderByDescending(item => item.Weight)
            .Select(item => new ModuleCostShare(
                item.Id,
                item.Name,
                item.Weight,
                Math.Round(item.Weight * 100.0 / totalWeight, 1),
                item.Summary))
            .ToList();

        var sortedItems = items
            .OrderByDescending(item => item.Level)
            .ThenBy(item => item.ModuleName, StringComparer.Ordinal)
            .ToList();

        var highCount = sortedItems.Count(item => item.Level == ResourceImpactLevel.High);
        var overallLevel = ResolveOverallLevel(highCount, totalWeight, measuredCpuPercent, measuredMemoryMb);
        var (headline, summary) = overallLevel switch
        {
            ResourceImpactLevel.High => (
                "当前配置开销偏高",
                BuildSummary(
                    "存在高消耗配置项或实测占用偏高，老旧电脑或玩大型游戏时建议参考下方建议做针对性精简。",
                    measuredCpuPercent,
                    measuredMemoryMb)),
            ResourceImpactLevel.Medium => (
                "当前配置开销适中",
                BuildSummary(
                    "功能与性能较均衡，主流电脑日常可流畅常驻；若希望更省电，可关闭下方标注中/高开销的非必需项。",
                    measuredCpuPercent,
                    measuredMemoryMb)),
            _ => (
                "当前配置非常轻量",
                BuildSummary(
                    "资源占用低，相比同时运行 4–5 个独立桌面工具明显更省内存，可放心长期后台常驻。",
                    measuredCpuPercent,
                    measuredMemoryMb)),
        };

        return new ConfigResourceReport(overallLevel, headline, summary, sortedItems, shares);
    }

    private static ResourceImpactLevel ResolveOverallLevel(
        int highCount,
        int totalWeight,
        double? measuredCpuPercent,
        double? measuredMemoryMb)
    {
        if (highCount >= 1 || measuredCpuPercent is >= 4.0 || measuredMemoryMb is >= 240.0 || totalWeight >= 110)
        {
            return ResourceImpactLevel.High;
        }

        if (totalWeight >= 60 || measuredCpuPercent is >= 1.5 || measuredMemoryMb is >= 140.0)
        {
            return ResourceImpactLevel.Medium;
        }

        return ResourceImpactLevel.Low;
    }

    private static string BuildSummary(string baseText, double? cpu, double? memoryMb)
    {
        if (!cpu.HasValue && !memoryMb.HasValue)
        {
            return baseText;
        }

        var parts = new List<string>(2);
        if (cpu.HasValue)
        {
            parts.Add($"实测平均 CPU {cpu.Value:0.00}%");
        }

        if (memoryMb.HasValue)
        {
            parts.Add($"工作集内存 {memoryMb.Value:0.0} MB");
        }

        return $"{string.Join("，", parts)}。{baseText}";
    }

    private static bool IsHeavyAccent(TaskbarAccentMode mode) =>
        mode is TaskbarAccentMode.Blur or TaskbarAccentMode.Acrylic;
}
