namespace AuraBarWin.Core.Optimization;

public enum TweakCategory
{
    PerformanceAndSsd,
    ServicesAndNetwork,
    SystemAndStartup,
}

public sealed record SystemTweakDefinition(
    string Id,
    TweakCategory Category,
    string TitleZh,
    string DescriptionZh,
    bool RequiresAdmin,
    bool CautionWarning = false);

public sealed record SystemTweakState(
    SystemTweakDefinition Definition,
    bool IsOptimized,
    string StatusText);

public static class SystemTweakCatalog
{
    public static IReadOnlyList<SystemTweakDefinition> AllTweaks { get; } =
    [
        new("disable-wsearch", TweakCategory.PerformanceAndSsd, "关闭 Windows Search 索引服务", "禁用 WSearch 服务，减少 SSD 无谓读写与后台磁盘占用（对应远景优化 #04 / SSD #4）。", RequiresAdmin: true),
        new("disable-sysmain", TweakCategory.PerformanceAndSsd, "关闭 Superfetch / SysMain 与预取", "禁用 SysMain 服务并将注册表 EnablePrefetcher/EnableSuperfetch 设为 0，适合 SSD（对应 #05 / SSD #7-#8）。", RequiresAdmin: true),
        new("disable-defrag-task", TweakCategory.PerformanceAndSsd, "关闭磁盘碎片整理计划任务", "禁用 ScheduledDefrag 定时计划任务，避免频繁整理影响 SSD 寿命（对应 #02 / SSD #5）。", RequiresAdmin: true),
        new("enable-ssd-trim", TweakCategory.PerformanceAndSsd, "确保开启 SSD TRIM 支持", "检测并设置 fsutil DisableDeleteNotify = 0，维持固态硬盘长期写入性能（对应 SSD #3）。", RequiresAdmin: true),
        new("disable-hibernation", TweakCategory.PerformanceAndSsd, "关闭系统休眠（释放 C 盘数 GB）", "执行 powercfg -h off 移除 hiberfil.sys；需要快速启动时可随时重新开启（对应 #10 / SSD #6）。", RequiresAdmin: true),
        new("enable-fast-startup", TweakCategory.SystemAndStartup, "开启 Windows 快速启动", "将 HiberbootEnabled 设为 1 加快冷启动速度（需保留休眠文件，对应 #10）。", RequiresAdmin: true),
        new("disable-pcasvc", TweakCategory.ServicesAndNetwork, "关闭程序兼容助手服务 (PcaSvc)", "禁用 Program Compatibility Assistant Service 减少后台开销（对应 #18）。", RequiresAdmin: true),
        new("disable-proxy-autodetect", TweakCategory.ServicesAndNetwork, "关闭自动检测代理设置", "取消 IE/系统局域网「自动检测设置」，加快首次网页连接速度（对应 #19）。", RequiresAdmin: false),
        new("disable-onedrive", TweakCategory.ServicesAndNetwork, "禁用 OneDrive 文件同步存储", "通过组策略注册表 DisableFileSyncNGSC=1 关闭 OneDrive 后台上传（对应 #20）。", RequiresAdmin: true),
        new("fast-shutdown", TweakCategory.SystemAndStartup, "加速关机（自动终止卡住的应用）", "设置 AutoEndTasks=1，关机时不再长时间卡在等待后台程序界面（对应 #15）。", RequiresAdmin: false),
        new("disable-fade-effects", TweakCategory.SystemAndStartup, "关闭窗口淡入淡出视觉特效", "简化菜单与窗口动画以提升老设备响应速度（对应 #11）。", RequiresAdmin: false),
        new("unlock-netplwiz-autologon", TweakCategory.SystemAndStartup, "解锁自动登录选项 (netplwiz)", "将 DevicePasswordLessBuildVersion 设为 0，使 netplwiz 显示「取消输入密码」选项（对应 #08）。", RequiresAdmin: true),
        new("disable-firewall-profiles", TweakCategory.ServicesAndNetwork, "关闭 Windows 防火墙配置（谨慎）", "关闭域/专用/公用防火墙配置文件而不禁用底层服务（对应 #06；无第三方防护时不建议开启）。", RequiresAdmin: true, CautionWarning: true),
    ];
}
