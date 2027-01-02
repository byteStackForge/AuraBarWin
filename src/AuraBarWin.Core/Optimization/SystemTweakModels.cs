namespace AuraBarWin.Core.Optimization;

public enum TweakCategory
{
    PerformanceAndSsd,
    ServicesAndNetwork,
    SystemAndStartup,
    ExplorerAndDesktop,
    PrivacyAndInterruptions,
}

public sealed record SystemTweakDefinition(
    string Id,
    TweakCategory Category,
    string TitleZh,
    string DescriptionZh,
    bool RequiresAdmin,
    string SystemDetailsZh,
    bool IsRecommended = false,
    bool CautionWarning = false,
    string? MutuallyExclusiveTweakId = null,
    string? CautionMessageZh = null);

public sealed record SystemTweakState(
    SystemTweakDefinition Definition,
    bool IsOptimized,
    string StatusText);

public static class SystemTweakCatalog
{
    public static IReadOnlyList<SystemTweakDefinition> AllTweaks { get; } =
    [
        new(
            "disable-wsearch",
            TweakCategory.PerformanceAndSsd,
            "关闭文件搜索索引（减少后台磁盘占用）",
            "原帖 #04 / SSD #4：开启后禁用 Windows Search，减少后台索引对 CPU 和磁盘的占用。代价是开始菜单和资源管理器的文件搜索会变慢或不可用；经常搜索文件时不建议开启。关闭开关可恢复服务。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：控制面板 → 索引选项；服务管理器 → Windows Search（服务名 WSearch）。
            等效命令（管理员 CMD）：
            开启：sc.exe config WSearch start= disabled
                  sc.exe stop WSearch
            恢复：sc.exe config WSearch start= delayed-auto
                  sc.exe start WSearch
            """),
        new(
            "disable-sysmain",
            TweakCategory.PerformanceAndSsd,
            "关闭 SysMain 和程序预取（减少后台读写）",
            "原帖 #05 / SSD #7-#8：SysMain（原 Superfetch）和 Prefetch 会预先加载常用程序。开启后禁用这些机制，部分程序首次启动可能变慢；机械硬盘或内存较小的电脑不建议开启。修改后建议重启电脑。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：服务管理器 → SysMain。
            注册表：HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters
            等效命令（管理员 CMD）：
            开启：sc.exe config SysMain start= disabled
                  sc.exe stop SysMain
                  reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters" /v EnablePrefetcher /t REG_DWORD /d 0 /f
                  reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters" /v EnableSuperfetch /t REG_DWORD /d 0 /f
            恢复：将服务启动类型改为 auto 并启动服务，再把上述两个 DWORD 值改为 3。
            """),
        new(
            "disable-defrag-task",
            TweakCategory.PerformanceAndSsd,
            "关闭磁盘定期优化和碎片整理计划",
            "原帖 #02 / SSD #5：开启后禁用 ScheduledDefrag 计划任务，避免系统自动进行磁盘整理。机械硬盘不建议长期关闭；SSD 的定期维护包含有用的 TRIM，关闭后请自行留意磁盘维护。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：任务计划程序 → 任务计划程序库 → Microsoft → Windows → Defrag → ScheduledDefrag。
            等效命令（管理员 CMD）：
            开启：schtasks /Change /TN "\Microsoft\Windows\Defrag\ScheduledDefrag" /DISABLE
            恢复：schtasks /Change /TN "\Microsoft\Windows\Defrag\ScheduledDefrag" /ENABLE
            """,
            IsRecommended: true),
        new(
            "enable-ssd-trim",
            TweakCategory.PerformanceAndSsd,
            "开启 SSD TRIM（维持固态硬盘回收机制）",
            "原帖 SSD #3：TRIM 会让系统通知 SSD 哪些数据块已经不用，有助于维持长期写入性能。开启开关表示启用 TRIM，通常建议保持开启；关闭开关会禁用 TRIM，一般不建议这样做。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：没有独立的常用设置页，通常使用 fsutil 查询和修改。
            查询命令：fsutil behavior query DisableDeleteNotify
            等效命令（管理员 CMD）：
            开启：fsutil behavior set DisableDeleteNotify 0
            关闭：fsutil behavior set DisableDeleteNotify 1
            DisableDeleteNotify=0 表示允许删除通知，也就是启用 TRIM。
            """,
            IsRecommended: true),
        new(
            "disable-hibernation",
            TweakCategory.PerformanceAndSsd,
            "关闭休眠并删除休眠文件（释放 C 盘空间）",
            "原帖 #10 / SSD #6：开启后删除 hiberfil.sys，通常可释放数 GB 空间。代价是无法再使用休眠，并会同时影响依赖休眠文件的快速启动；使用笔记本合盖休眠或快速启动时不要开启。关闭开关可重新启用休眠。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：控制面板 → 电源选项 → 选择电源按钮的功能。
            关联文件：C:\hiberfil.sys（由 powercfg 自动删除或重新创建，请勿手动删除）。
            关联注册表：HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power\HibernateEnabled
            等效命令（管理员 CMD）：
            开启：powercfg /h off
            恢复：powercfg /h on
            建议优先使用命令，不要只修改注册表，否则休眠文件状态可能不一致。
            """,
            MutuallyExclusiveTweakId: "enable-fast-startup"),
        new(
            "enable-fast-startup",
            TweakCategory.SystemAndStartup,
            "开启快速启动（缩短关机后的开机时间）",
            "原帖 #10：开启后 Windows 会复用部分内核休眠数据，加快下次开机，但需要保留休眠文件并占用一定 C 盘空间。不要与“关闭休眠”同时开启；双系统或遇到驱动恢复异常时可关闭此功能。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：控制面板 → 硬件和声音 → 电源选项 → 选择电源按钮的功能 → 更改当前不可用的设置 → 启用快速启动。
            注册表：HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Power
            值：HiberbootEnabled（REG_DWORD），1=开启，0=关闭。
            等效命令（管理员 CMD）：
            开启：reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power" /v HiberbootEnabled /t REG_DWORD /d 1 /f
            恢复：把上述命令最后的 /d 1 改为 /d 0。
            """,
            IsRecommended: true,
            MutuallyExclusiveTweakId: "disable-hibernation"),
        new(
            "disable-pcasvc",
            TweakCategory.ServicesAndNetwork,
            "关闭程序兼容性助手（减少后台检测）",
            "原帖 #18：开启后禁用 PcaSvc，减少系统对旧程序的兼容性检测。代价是部分老软件不再显示兼容提示或自动诊断；经常使用旧版行业软件时不建议开启。关闭开关可恢复按需启动。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：服务管理器 → Program Compatibility Assistant Service（程序兼容性助手，服务名 PcaSvc）。
            等效命令（管理员 CMD）：
            开启：sc.exe config PcaSvc start= disabled
                  sc.exe stop PcaSvc
            恢复：sc.exe config PcaSvc start= demand
                  sc.exe start PcaSvc
            """),
        new(
            "disable-proxy-autodetect",
            TweakCategory.ServicesAndNetwork,
            "关闭网络代理自动检测（减少联网等待）",
            "原帖 #19：开启后取消局域网设置中的“自动检测设置”，可减少部分网络下打开网页前的代理探测等待。公司或校园网如果依赖 PAC/WPAD 自动代理，不要开启，否则浏览器和 AuraBarWin 更新都可能无法联网。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            系统位置：控制面板 → Internet 选项 → 连接 → 局域网设置 → 自动检测设置。
            注册表：HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Internet Settings
            值：AutoDetect（REG_DWORD），0=关闭自动检测，1=开启。
            等效命令（当前用户 CMD）：
            开启：reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings" /v AutoDetect /t REG_DWORD /d 0 /f
            恢复：把上述命令最后的 /d 0 改为 /d 1。
            """),
        new(
            "disable-onedrive",
            TweakCategory.ServicesAndNetwork,
            "禁止 OneDrive 文件同步和存储",
            "原帖 #20：开启后通过系统策略禁止使用 OneDrive 保存和同步文件，减少后台上传，但不会删除已有文件。需要 OneDrive 云盘或桌面/文档云备份时不要开启；关闭开关可恢复策略。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：gpedit.msc → 计算机配置 → 管理模板 → Windows 组件 → OneDrive → 禁止使用 OneDrive 进行文件存储。
            注册表：HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\OneDrive
            值：DisableFileSyncNGSC（REG_DWORD），1=禁止同步，0=恢复。
            等效命令（管理员 CMD）：
            开启：reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\OneDrive" /v DisableFileSyncNGSC /t REG_DWORD /d 1 /f
            恢复：把上述命令最后的 /d 1 改为 /d 0。
            家庭版没有 gpedit.msc 时可直接使用注册表命令。
            """,
            IsRecommended: true),
        new(
            "fast-shutdown",
            TweakCategory.SystemAndStartup,
            "关机时自动结束未响应的应用",
            "原帖 #15：开启后减少 Windows 等待程序响应的时间，避免关机长时间卡住。代价是未保存的文档可能被直接关闭，存在丢失未保存内容的风险；重要工作机请谨慎使用。关闭开关可恢复系统默认行为。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            系统位置：此项目前通过当前用户注册表修改，没有独立的常用设置页。
            注册表：HKEY_CURRENT_USER\Control Panel\Desktop
            值：AutoEndTasks（REG_SZ 字符串），"1"=自动结束，"0"=系统默认行为。
            等效命令（当前用户 CMD）：
            开启：reg add "HKCU\Control Panel\Desktop" /v AutoEndTasks /t REG_SZ /d 1 /f
            恢复：reg add "HKCU\Control Panel\Desktop" /v AutoEndTasks /t REG_SZ /d 0 /f
            修改后可注销并重新登录，确保所有程序读取到新值。
            """,
            IsRecommended: true),
        new(
            "disable-fade-effects",
            TweakCategory.SystemAndStartup,
            "关闭菜单和窗口淡入淡出动画",
            "原帖 #11：开启后减少视觉动画，老电脑上的菜单和窗口切换可能显得更利落。只改变视觉效果，不影响程序功能；关闭开关即可恢复淡入淡出动画。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            系统位置：系统属性 → 高级 → 性能“设置” → 视觉效果。
            当前实现对应的注册表：HKEY_CURRENT_USER\Control Panel\Desktop\WindowMetrics
            值：MinAnimate（REG_SZ 字符串），"0"=关闭窗口最小化/还原动画，"1"=开启。
            等效命令（当前用户 CMD）：
            开启：reg add "HKCU\Control Panel\Desktop\WindowMetrics" /v MinAnimate /t REG_SZ /d 0 /f
            恢复：reg add "HKCU\Control Panel\Desktop\WindowMetrics" /v MinAnimate /t REG_SZ /d 1 /f
            修改后注销并重新登录可确保完整生效。
            """),
        new(
            "show-taskbar-seconds",
            TweakCategory.SystemAndStartup,
            "任务栏时钟显示秒",
            "让右下角任务栏时钟显示时、分、秒，无需管理员权限。部分设备需要重启资源管理器才能看到变化；关闭开关可恢复只显示时和分。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            注册表：HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced
            使用 regedit 进入上述目录；没有 ShowSecondsInSystemClock 时，新建 DWORD（32 位）值。
            值：ShowSecondsInSystemClock，1=显示秒，0=不显示秒。
            等效命令（当前用户 CMD）：
            开启：reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" /v ShowSecondsInSystemClock /t REG_DWORD /d 1 /f
            恢复：把上述命令最后的 /d 1 改为 /d 0。
            修改后使用上方“重启资源管理器”按钮即可刷新任务栏。
            """,
            IsRecommended: true),
        new(
            "unlock-netplwiz-autologon",
            TweakCategory.SystemAndStartup,
            "恢复自动登录向导中的密码选项",
            "原帖 #08：部分 Windows 10 版本会隐藏 netplwiz 中“要使用本计算机，用户必须输入用户名和密码”选项。开启此开关只恢复该入口，不会立即启用自动登录；随后可使用上方的自动登录向导完成设置。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：Win+R 运行 netplwiz → 用户账户 → “要使用本计算机，用户必须输入用户名和密码”。
            注册表：HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device
            值：DevicePasswordLessBuildVersion（REG_DWORD），0=恢复密码选项，2=恢复系统默认的无密码设备策略。
            等效命令（管理员 CMD）：
            开启：reg add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device" /v DevicePasswordLessBuildVersion /t REG_DWORD /d 0 /f
            恢复：把上述命令最后的 /d 0 改为 /d 2。
            修改后重新打开 netplwiz。
            """,
            IsRecommended: true),
        new(
            "disable-windows-update",
            TweakCategory.ServicesAndNetwork,
            "关闭 Windows 更新（高风险）",
            "开启后禁用 Windows Update 服务，并通过策略关闭自动更新，可减少后台下载和自动重启。代价是无法及时获得安全补丁、驱动和部分 Defender 更新，长期使用会明显增加安全风险；需要更新系统时请关闭此开关恢复。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：设置 → 更新和安全 → Windows 更新；服务管理器 → Windows Update（服务名 wuauserv）。
            策略注册表：HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU
            值：NoAutoUpdate（REG_DWORD），1=关闭自动更新，0=恢复自动更新。
            等效命令（管理员 CMD）：
            开启：sc.exe config wuauserv start= disabled
                  sc.exe stop wuauserv
                  reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v NoAutoUpdate /t REG_DWORD /d 1 /f
            恢复：sc.exe config wuauserv start= demand
                  sc.exe start wuauserv
                  reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" /v NoAutoUpdate /t REG_DWORD /d 0 /f
            Windows 的自我保护可能在系统维护后恢复部分组件，因此本开关会同时设置服务与策略。
            """,
            CautionWarning: true,
            CautionMessageZh: "关闭 Windows 更新会停止安全补丁、驱动与部分 Defender 更新。确定要继续吗？"),
        new(
            "disable-firewall-profiles",
            TweakCategory.ServicesAndNetwork,
            "关闭 Windows 防火墙（高风险）",
            "原帖 #06：开启后关闭域、专用和公用防火墙配置文件，但保留底层服务。这样会明显降低入站网络防护，只建议在已有可靠第三方防火墙且明确需要时短期使用；公用网络环境下不要开启。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：Windows 安全中心 → 防火墙和网络保护 → 域网络/专用网络/公用网络。
            等效命令（管理员 CMD）：
            开启：netsh advfirewall set allprofiles state off
            恢复：netsh advfirewall set allprofiles state on
            该命令会同时修改三个防火墙配置文件；只关闭其中一个配置文件时，本开关不会显示为已开启。
            """,
            CautionWarning: true,
            CautionMessageZh: "关闭 Windows 防火墙会明显降低入站网络防护能力。确定要继续吗？"),
        new(
            "show-file-extensions",
            TweakCategory.ExplorerAndDesktop,
            "显示文件扩展名",
            "在资源管理器中显示 .exe、.zip、.docx 等完整扩展名，便于识别文件类型并降低误开伪装文件的风险。关闭开关可恢复系统默认的隐藏已知扩展名。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            系统位置：文件资源管理器 → 查看 → 显示 → 文件扩展名。
            注册表：HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced
            值：HideFileExt（REG_DWORD），0=显示，1=隐藏。
            """,
            IsRecommended: true),
        new(
            "show-hidden-files",
            TweakCategory.ExplorerAndDesktop,
            "显示隐藏文件",
            "显示带有隐藏属性的文件和文件夹，但不显示受保护的操作系统文件。排查配置目录或迁移数据时很方便；日常担心误删系统文件时可保持关闭。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            系统位置：文件资源管理器 → 查看 → 显示 → 隐藏的项目。
            注册表：HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced
            值：Hidden（REG_DWORD），1=显示，2=不显示。
            """),
        new(
            "explorer-open-this-pc",
            TweakCategory.ExplorerAndDesktop,
            "资源管理器默认打开此电脑",
            "打开文件资源管理器时直接进入磁盘与设备列表，而不是快速访问或主文件夹，方便新电脑查看分区和剩余空间。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            系统位置：文件资源管理器 → 选项 → 常规 → 打开文件资源管理器时打开。
            注册表：HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced
            值：LaunchTo（REG_DWORD），1=此电脑，0=系统默认页面。
            """,
            IsRecommended: true),
        new(
            "show-desktop-system-icons",
            TweakCategory.ExplorerAndDesktop,
            "桌面显示此电脑、回收站和控制面板",
            "一次性恢复三个常用系统图标。关闭开关会隐藏这三个图标，不影响用户自行放置的其他桌面图标。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            系统位置：设置 → 个性化 → 主题 → 桌面图标设置。
            注册表：HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel
            对应 CLSID 的 DWORD 值为 0 时显示，为 1 时隐藏。
            """),
        new(
            "restore-classic-context-menu",
            TweakCategory.ExplorerAndDesktop,
            "恢复 Windows 11 经典右键菜单",
            "在 Windows 11 中直接显示完整右键菜单，不再先点“显示更多选项”。仅适用于 Windows 11，修改后重启资源管理器生效；关闭开关可恢复新版菜单。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            注册表：HKEY_CURRENT_USER\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32
            创建该路径并将默认值留空可恢复经典菜单，删除该路径可恢复 Windows 11 默认菜单。
            """),
        new(
            "remove-shortcut-arrows",
            TweakCategory.ExplorerAndDesktop,
            "去除快捷方式小箭头",
            "使用本程序生成的透明图标覆盖快捷方式箭头。仅改变显示效果，重启资源管理器后生效；关闭开关会删除覆盖配置并恢复系统默认箭头。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            注册表：HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons
            值：29（REG_SZ），指向 AuraBarWin 在 ProgramData 下生成的透明图标。
            """),
        new(
            "disable-shortcut-suffix",
            TweakCategory.ExplorerAndDesktop,
            "新建快捷方式不添加“- 快捷方式”后缀",
            "新建快捷方式时保留原程序或文件名称，不再自动追加“- 快捷方式”。已存在的快捷方式不会被重命名。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            注册表：HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer
            值：link（REG_BINARY），全 0 时不添加后缀；恢复时使用 Windows 常见默认值 1e 00 00 00。
            """),
        new(
            "disable-start-bing-search",
            TweakCategory.PrivacyAndInterruptions,
            "开始菜单仅搜索本地内容",
            "关闭开始菜单搜索中的 Bing 网页结果与联网建议，搜索软件、设置和本地文件时更干净。不会卸载 Edge，也不影响浏览器主动访问搜索引擎。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            注册表：HKEY_CURRENT_USER\Software\Policies\Microsoft\Windows\Explorer
            值：DisableSearchBoxSuggestions（REG_DWORD），1=关闭联网搜索建议，0=恢复。
            同时写入 HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Search 的 BingSearchEnabled。
            """,
            IsRecommended: true),
        new(
            "disable-windows-ads",
            TweakCategory.PrivacyAndInterruptions,
            "关闭开始菜单、锁屏和资源管理器推荐",
            "关闭建议应用、自动安装推荐应用、锁屏推广内容以及资源管理器同步提供程序通知，减少新系统中的推广与打扰。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            注册表：HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager
            同时设置 SystemPaneSuggestionsEnabled、SilentInstalledAppsEnabled、RotatingLockScreenEnabled 与 RotatingLockScreenOverlayEnabled。
            另将 Explorer\Advanced 的 ShowSyncProviderNotifications 设为 0。
            """,
            IsRecommended: true),
        new(
            "disable-taskbar-widgets",
            TweakCategory.PrivacyAndInterruptions,
            "关闭任务栏小组件 / 新闻和兴趣",
            "Windows 11 下隐藏小组件入口，Windows 10 下关闭新闻和兴趣资讯流。只影响当前用户，不卸载系统组件；关闭开关可恢复入口。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            Windows 11：Explorer\Advanced 的 TaskbarDa，0=隐藏，1=显示。
            Windows 10：CurrentVersion\Feeds 的 ShellFeedsTaskbarViewMode，2=关闭，0=恢复显示。
            """),
        new(
            "disable-sticky-keys-prompt",
            TweakCategory.PrivacyAndInterruptions,
            "关闭连按五次 Shift 的粘滞键提示",
            "保留粘滞键功能本身，但不再因连续按五次 Shift 弹出启用提示，适合游戏、设计软件和频繁使用 Shift 的场景。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            系统位置：设置 → 辅助功能 → 键盘 → 粘滞键。
            注册表：HKEY_CURRENT_USER\Control Panel\Accessibility\StickyKeys
            值：Flags（REG_SZ），移除快捷键标志位但保留其他功能位。
            """,
            IsRecommended: true),
        new(
            "disable-mouse-acceleration",
            TweakCategory.SystemAndStartup,
            "关闭鼠标加速",
            "关闭“提高指针精确度”，让鼠标移动距离与指针位移保持固定关系，适合游戏和大屏精确操作。不会修改当前 DPI 或指针速度档位。",
            RequiresAdmin: false,
            SystemDetailsZh: """
            系统位置：控制面板 → 鼠标 → 指针选项 → 提高指针精确度。
            注册表：HKEY_CURRENT_USER\Control Panel\Mouse
            值：MouseSpeed、MouseThreshold1、MouseThreshold2 均设为 0。
            """),
        new(
            "enable-long-paths",
            TweakCategory.SystemAndStartup,
            "解除传统 260 字符路径长度限制",
            "启用 Win32 长路径支持，减少开发目录、Node.js 依赖和深层备份路径过长的问题。应用程序自身也需声明支持长路径，旧软件可能不受影响。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            注册表：HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\FileSystem
            值：LongPathsEnabled（REG_DWORD），1=启用，0=恢复默认。
            """,
            IsRecommended: true),
        new(
            "disable-update-auto-restart",
            TweakCategory.ServicesAndNetwork,
            "禁止 Windows 更新在有用户登录时自动重启",
            "保留 Windows 更新与安全补丁，只阻止系统在用户登录时因更新自动重启。比彻底关闭 Windows 更新更温和，仍建议定期手动重启完成安装。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            系统位置：组策略 → 计算机配置 → 管理模板 → Windows 组件 → Windows 更新。
            注册表：HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU
            值：NoAutoRebootWithLoggedOnUsers（REG_DWORD），1=禁止自动重启，0=恢复默认。
            """,
            IsRecommended: true),
        new(
            "enable-ultimate-performance",
            TweakCategory.PerformanceAndSsd,
            "启用卓越性能电源计划",
            "创建并切换到 Windows 卓越性能电源计划，减少台式机的节能限制。笔记本使用电池时可能明显增加功耗和发热；关闭开关会切回“平衡”计划，不删除已创建的计划。",
            RequiresAdmin: true,
            SystemDetailsZh: """
            等效命令（管理员 CMD）：
            创建：powercfg -duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61
            查询：powercfg /list
            启用：powercfg /setactive <卓越性能 GUID>
            恢复：powercfg /setactive 381b4222-f694-41f0-9685-ff5bb260df2e
            """),
    ];
}
