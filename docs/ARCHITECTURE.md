# AuraBarWin 架构设计

## 1. 范围与分层

AuraBarWin 保留透明任务栏、音频频谱、系统信息、自动主题和装机优化。显示器亮度模块已完整移除，不再枚举显示器亮度，也不再调用 WMI 或 DDC/CI 写入。

```text
WPF App
├─ 设置中心 / Profile / JSON 迁移 / 更新弹窗
├─ TaskbarSpectrumWindow（点击穿透、60fps 固定柱体）
└─ TaskbarMonitorBarWindow（固定单元格、双行或水平布局）
        │
        ▼
Native Services
├─ Win10TaskbarAppearanceService
├─ TaskbarIconCenteringService（Win10 原生图标区动态居中）
├─ WasapiLoopbackSpectrumService
├─ WindowsHardwareMonitorService（LibreHardwareMonitor + PDH）
├─ WindowsThemeSwitchService
└─ 更新、启动项与系统优化适配
        │
        ▼
Core
├─ SpectrumAnalyzer
├─ TaskbarIconCenteringPolicy / TaskbarOverlayLayoutPolicy
├─ HardwareSnapshot / ByteRateFormatter
├─ ThemeScheduleResolver
└─ 配置、Profile、阈值与更新策略
```

## 2. 频谱链路

1. `WasapiLoopbackCapture` 只负责把所选声道写入环形缓冲区。
2. 独立计时器每 16ms 读取最新采样，避免采集回调频率决定动画帧率。
3. 采样窗口支持零填充到更大的 2 次幂 FFT，提高低频分辨率。
4. Hann 窗后执行 FFT；在功率域使用 AudioLevel 的 Attack/Decay 系数。
5. 按 `FreqMin`/`FreqMax` 的对数边界积分频段，使用 `10 / Sensitivity * log10(x) + 1` 映射。
6. 可对当前值及最多 6 个延迟值取平均；WPF 只更新现有柱体的高度和位置。

## 3. 系统信息链路

- 传感器按监控配置自动初始化；CPU 频率优先使用 `% Processor Performance × MaxMHz`，失败时回退到电源信息或 LibreHardwareMonitor。
- CPU 占用支持性能计数器、系统时间和硬件监控；硬盘活动带 PDH 回退。
- 网络支持全部连接或指定连接；今日流量在本机状态每分钟持久化。
- 设置或显示项目变化时，用标签文本和最大样本值测量一次固定宽度。数据刷新只改文本和图形，不重新计算窗口宽度。
- 标签区域左对齐，数值区域可独立左/右对齐；占用图支持填充、滚动、虚线外框、网速量程和逐项覆盖。
- 采集在后台线程执行，UI 只接收完成后的快照。

## 4. 自动主题

- 固定、定时、经纬度日出日落、跟随 Windows 夜间模式。
- 日出和日落分别支持分钟偏移。
- 支持独立 Windows/应用模式、图片/纯色壁纸、填充方式、DWM/Explorer 主题色、光标方案与颜色滤镜。
- 可通过 `IThemeManager2.AddAndSelectTheme` 静默应用用户选择的浅色/深色 `.theme` 文件。
- 全屏游戏、指定进程、用户推迟和系统空闲条件可延后切换。
- 电池放电或节能模式可优先请求深色；状态恢复后重新解析计划。

## 5. 任务栏布局协调

- `TaskbarIconCenteringService` 定位主任务栏的 `ReBarWindow32 / MSTaskSwWClass / MSTaskListWClass`，保留 Windows 原生图标交互。
- 通过 MSAA 读取可见图标的真实总宽度，直接移动 `MSTaskListWClass`；资源管理器重启后重新获取句柄并延迟恢复任务栏样式和覆盖层。
- 通过 `WM_SETREDRAW` 抑制 `ReBarWindow32` 托盘变化时的回弹重绘，并使用独立高精度计时动画线程驱动 `MSTaskListWClass` 缓动，消除闪烁和卡顿。
- `TaskbarMonitorBarWindow` 以 50ms 级检测托盘宽度变化并平滑滑移，不再等待 1 秒硬件采样周期。
- 开启“保持视野居中”时，`TaskbarVisualBalancePolicy` 按右侧监控条与托盘总宽度动态调整左侧音频频谱柱数，同时将图标锚定在屏幕正中。
- 频谱和监控条都选择左侧时，`TaskbarOverlayLayoutPolicy` 先把监控条移到频谱右侧；空间不足时回退右侧。
- 图标区域过宽、任务栏变为纵向或原生窗口暂不可用时回退原始位置；关闭功能或退出应用时恢复布局。

## 6. 配置与发布

- 可迁移配置与本机授权/流量状态分开保存。
- 旧版本配置中的已移除亮度字段会被忽略，旧监控列保留并补齐新增列。
- 便携版与安装版共用 Gitee 优先、GitHub 兜底的应用内更新流程。
- 标签构建同时生成 ZIP、EXE 和 SHA-256 文件，再同步 Gitee Release。
