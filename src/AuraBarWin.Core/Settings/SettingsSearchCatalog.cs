namespace AuraBarWin.Core.Settings;

public sealed record SettingsSearchItem(
    string PageId,
    string GroupKey,
    string TitleZh,
    string TitleEn,
    IReadOnlyList<string> Keywords);

public static class SettingsSearchCatalog
{
    public static IReadOnlyList<SettingsSearchItem> AllItems { get; } =
    [
        new("Appearance.Taskbar", "Nav.Appearance", "任务栏透明与磨砂", "Taskbar Appearance", ["translucenttb", "透明", "磨砂", "acrylic", "blur", "任务栏"]),
        new("Appearance.Theme", "Nav.Appearance", "系统深浅主题切换", "Auto Dark Mode & Theme", ["auto dark mode", "深色", "浅色", "主题", "强调色", "颜色滤镜", "定时切换"]),
        new("Appearance.Spectrum", "Nav.Appearance", "音频频谱", "Audio Spectrum", ["rainmeter", "雨滴", "频谱", "fft", "静音休眠", "visualizer"]),
        new("Appearance.MonitorLayout", "Nav.Appearance", "监控条布局与颜色", "Monitor Bar Layout", ["trafficmonitor", "双行", "网格", "阈值变色", "字体", "加粗"]),
        new("System.Audio", "Nav.SystemDevices", "音频与分应用混音", "Audio & Per-App Mixer", ["eartrumpet", "音量", "设备切换", "滚轮", "wasapi"]),
        new("System.Brightness", "Nav.SystemDevices", "显示器亮度", "Display Brightness", ["twinkle tray", "ddc", "亮度", "外接屏", "同步"]),
        new("System.Network", "Nav.SystemDevices", "网络与网速", "Network & Speed", ["wifi", "以太网", "网速", "ip"]),
        new("System.Optimization", "Nav.SystemDevices", "装机优化与系统工具", "Win10 Optimizer & Tweaks", ["优化", "ssd", "trim", "休眠", "superfetch", "search", "自动登录", "netplwiz", "激活", "slmgr", "onedrive", "防火墙"]),
        new("Monitoring.Sensors", "Nav.Monitoring", "系统监控与传感器", "System Monitoring", ["cpu", "gpu", "显卡", "温度", "主板", "硬盘", "频率"]),
        new("Monitoring.Cadence", "Nav.Monitoring", "采集频率与按需监测", "Sampling Cadence", ["按需", "全屏", "频率", "省电"]),
        new("StatusPanel", "Nav.StatusPanel", "状态面板", "Status Panel", ["悬浮分块", "液态玻璃", "6pt", "卡片排序"]),
        new("AppSettings", "Nav.AppSettings", "应用设置与配置方案", "App Settings & Profiles", ["语言", "开机自启", "自动更新", "配置方案", "profile", "导入", "导出", "json", "快捷键", "右键"]),
        new("About", "Nav.About", "关于 AuraBarWin", "About AuraBarWin", ["版本", "检查更新", "github", "gitee", "release"]),
    ];

    public static IReadOnlyList<SettingsSearchItem> Search(string query)
    {
        var trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return AllItems;
        }

        return AllItems
            .Where(item =>
                item.TitleZh.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                item.TitleEn.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                item.Keywords.Any(keyword => keyword.Contains(trimmed, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }
}
