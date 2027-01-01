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
        new("disable-wsearch", TweakCategory.PerformanceAndSsd, "关闭文件搜索索引（减少后台磁盘占用）", "原帖 #04 / SSD #4：开启后禁用 Windows Search，减少后台索引对 CPU 和磁盘的占用。代价是开始菜单和资源管理器的文件搜索会变慢或不可用；经常搜索文件时不建议开启。关闭开关可恢复服务。", RequiresAdmin: true),
        new("disable-sysmain", TweakCategory.PerformanceAndSsd, "关闭 SysMain 和程序预取（减少后台读写）", "原帖 #05 / SSD #7-#8：SysMain（原 Superfetch）和 Prefetch 会预先加载常用程序。开启后禁用这些机制，部分程序首次启动可能变慢；机械硬盘或内存较小的电脑不建议开启。修改后建议重启电脑。", RequiresAdmin: true),
        new("disable-defrag-task", TweakCategory.PerformanceAndSsd, "关闭磁盘定期优化和碎片整理计划", "原帖 #02 / SSD #5：开启后禁用 ScheduledDefrag 计划任务，避免系统自动进行磁盘整理。机械硬盘不建议长期关闭；SSD 的定期维护包含有用的 TRIM，关闭后请自行留意磁盘维护。", RequiresAdmin: true),
        new("enable-ssd-trim", TweakCategory.PerformanceAndSsd, "开启 SSD TRIM（维持固态硬盘回收机制）", "原帖 SSD #3：TRIM 会让系统通知 SSD 哪些数据块已经不用，有助于维持长期写入性能。开启开关表示启用 TRIM，通常建议保持开启；关闭开关会禁用 TRIM，一般不建议这样做。", RequiresAdmin: true),
        new("disable-hibernation", TweakCategory.PerformanceAndSsd, "关闭休眠并删除休眠文件（释放 C 盘空间）", "原帖 #10 / SSD #6：开启后删除 hiberfil.sys，通常可释放数 GB 空间。代价是无法再使用休眠，并会同时影响依赖休眠文件的快速启动；使用笔记本合盖休眠或快速启动时不要开启。关闭开关可重新启用休眠。", RequiresAdmin: true),
        new("enable-fast-startup", TweakCategory.SystemAndStartup, "开启快速启动（缩短关机后的开机时间）", "原帖 #10：开启后 Windows 会复用部分内核休眠数据，加快下次开机，但需要保留休眠文件并占用一定 C 盘空间。不要与“关闭休眠”同时开启；双系统或遇到驱动恢复异常时可关闭此功能。", RequiresAdmin: true),
        new("disable-pcasvc", TweakCategory.ServicesAndNetwork, "关闭程序兼容性助手（减少后台检测）", "原帖 #18：开启后禁用 PcaSvc，减少系统对旧程序的兼容性检测。代价是部分老软件不再显示兼容提示或自动诊断；经常使用旧版行业软件时不建议开启。关闭开关可恢复按需启动。", RequiresAdmin: true),
        new("disable-proxy-autodetect", TweakCategory.ServicesAndNetwork, "关闭网络代理自动检测（减少联网等待）", "原帖 #19：开启后取消局域网设置中的“自动检测设置”，可减少部分网络下打开网页前的代理探测等待。公司或校园网如果依赖 PAC/WPAD 自动代理，不要开启，否则浏览器和 AuraBarWin 更新都可能无法联网。", RequiresAdmin: false),
        new("disable-onedrive", TweakCategory.ServicesAndNetwork, "禁止 OneDrive 文件同步和存储", "原帖 #20：开启后通过系统策略禁止使用 OneDrive 保存和同步文件，减少后台上传，但不会删除已有文件。需要 OneDrive 云盘或桌面/文档云备份时不要开启；关闭开关可恢复策略。", RequiresAdmin: true),
        new("fast-shutdown", TweakCategory.SystemAndStartup, "关机时自动结束未响应的应用", "原帖 #15：开启后减少 Windows 等待程序响应的时间，避免关机长时间卡住。代价是未保存的文档可能被直接关闭，存在丢失未保存内容的风险；重要工作机请谨慎使用。关闭开关可恢复系统默认行为。", RequiresAdmin: false),
        new("disable-fade-effects", TweakCategory.SystemAndStartup, "关闭菜单和窗口淡入淡出动画", "原帖 #11：开启后减少视觉动画，老电脑上的菜单和窗口切换可能显得更利落。只改变视觉效果，不影响程序功能；关闭开关即可恢复淡入淡出动画。", RequiresAdmin: false),
        new("show-taskbar-seconds", TweakCategory.SystemAndStartup, "任务栏时钟显示秒", "让右下角任务栏时钟显示时、分、秒，无需管理员权限。部分设备需要重启资源管理器才能看到变化；关闭开关可恢复只显示时和分。", RequiresAdmin: false),
        new("unlock-netplwiz-autologon", TweakCategory.SystemAndStartup, "恢复自动登录向导中的密码选项", "原帖 #08：部分 Windows 10 版本会隐藏 netplwiz 中“要使用本计算机，用户必须输入用户名和密码”选项。开启此开关只恢复该入口，不会立即启用自动登录；随后可使用上方的自动登录向导完成设置。", RequiresAdmin: true),
        new("disable-firewall-profiles", TweakCategory.ServicesAndNetwork, "关闭 Windows 防火墙（高风险）", "原帖 #06：开启后关闭域、专用和公用防火墙配置文件，但保留底层服务。这样会明显降低入站网络防护，只建议在已有可靠第三方防火墙且明确需要时短期使用；公用网络环境下不要开启。", RequiresAdmin: true, CautionWarning: true),
    ];
}
