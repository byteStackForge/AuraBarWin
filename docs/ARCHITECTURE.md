# AuraBarWin 架构设计文档

> **1.1.0 实现范围更新**：当前版本以 TranslucentTB、Fountain of Colors、TrafficMonitor、Auto Dark Mode 和 Twinkle Tray 的原版功能为复刻目标，已取消独立状态面板、EarTrumpet 音频混音和无关的视觉增强项。设置中心改为无搜索的分组分类；保留下文所述的跨平台 Core、Windows Native、WPF App 分层、配置方案、JSON 迁移和 Gitee 优先应用内更新机制。

> **目标**：为 Windows 10（并兼容 Windows 11）打造一款单进程、低内存、可高度自定义且配置高度集中的任务栏增强与系统控制中心，以 1 个原生应用替代 `TrafficMonitor` + `Twinkle Tray` + `EarTrumpet` + `Rainmeter 频谱` + `TranslucentTB` 五件套，并继承 macOS 端 `StatusTrio` 的视觉质感与设置体验。

---

## 1. 设计目标与约束

### 1.1 资源与体验指标
- **目标系统**：Windows 10 19041+ 优先（稳定适配 `Shell_TrayWnd` / `ReBarWindow32` / `MSTaskSwWClass`），后续兼容 Windows 11。
- **单进程常驻内存**：面板收起态目标 **35–60 MB**（对比现有 5 件套合计 250–450 MB，预计降低 75%+）。
- **静默零开销**：
  - 音频静音 / 无输出持续超过阈值（默认 1.5s）后，自动挂起 WASAPI Loopback FFT 与频谱渲染线程（0% CPU）。
  - 悬浮状态面板关闭时，停止采集 Top 进程、历史曲线、蓝牙详情与 DDC 亮度回读（按需采样）。
  - 检测到全屏游戏 / 视频时自动延迟更新弹窗、按策略挂起频谱与降频硬件采样。
- **配置洁净度**：消灭 `.ini` 手改与碎片弹窗；所有能力通过 Schema 化配置模型统一驱动，支持多 Profile 方案与单文件 JSON 便携迁移。

### 1.2 从 StatusTrio 继承的核心体验
1. **通用体验**：语言即时切换（跟随系统 / 简体中文 / English）、开机自启动（注册表 / 任务计划，支持按需提权启动硬件传感器）、每天自动检查更新且全屏专注时自动延后提醒。
2. **集中式现代设置中心**：
   - 左侧带实时「搜索设置」输入框 + 分组导航（外观、系统与设备、监控与数据、状态面板、应用设置、关于 + 当前版本号）。
   - 「应用设置」内置窗口尺寸重置、全局快捷键录制、托盘右键动作、**配置方案（保存/切换/重命名/删除/JSON 导入导出）**。
   - 明确区分**可迁移便携配置**与**本机专属配置**（开机自启、硬件驱动授权、全局快捷键、已保存方案库不随 JSON 迁移，并在界面显式提示）。
3. **精致「关于」页**：图标 + 版本号 + `Acrylic` / `LiquidGlass` 徽章 + 简介；快捷按钮（检查更新、在 GitHub 上标星、Gitee 镜像、Releases）；版本说明亮点列表；核心功能 2×2 卡片区。
4. **高自由度与易用性平衡**：常用功能提供开箱预设；单指标阈值变色、网格拖拽编排、频谱形态参数、多显示器联动规则全部支持细粒度可视化定制并实时预览。

---

## 2. 分层架构与工程划分

采用 `.NET 8 + WPF` 三层解耦架构，`Core` 层不依赖任何 Windows API，可在 macOS / Linux / Windows 任意环境编译并运行单元测试：

```text
AuraBarWin/
├── AuraBarWin.sln
├── Directory.Build.props
├── docs/
│   └── ARCHITECTURE.md              # 本架构设计文档
├── .github/workflows/
│   └── build-windows.yml            # GitHub Actions (windows-latest) 自动测试、构建与便携包打包
├── src/
│   ├── AuraBarWin.Core/             # [net8.0] 纯跨平台核心领域层（配置内核/Profile/导入导出/元数据/更新策略/模块契约）
│   │   ├── Localization/            # 语言偏好与运行时切换契约
│   │   ├── Settings/                # Schema 配置文档、白名单传输器、Profile 方案库、搜索索引
│   │   ├── Monitoring/              # 硬件监控网格模型、单指标阈值变色、按需采样状态机
│   │   ├── Modules/                 # 5 大原生模块抽象接口（透明任务栏/频谱/监控条/音频/亮度）
│   │   └── Updates/                 # GitHub + Gitee 双通道更新检查、版本比较、全屏延后策略
│   ├── AuraBarWin.Native/           # [net8.0-windows10.0.19041.0] Win32/COM/WASAPI/DDC/硬件采集适配层
│   │   ├── Win32/                   # Shell_TrayWnd、SetWindowCompositionAttribute、全屏检测、开机自启
│   │   └── Services/                # 各原生模块的实现骨架（后续按 Phase 1-3 逐项填实）
│   └── AuraBarWin.App/              # [net8.0-windows10.0.19041.0 + WPF] 桌面宿主与现代 UI 层
│       ├── Localization/            # 动态 ResourceDictionary（zh-CN / en-US 即时切换）
│       ├── Themes/                  # LiquidGlass / Acrylic 颜色、卡片、Switch 控件样式
│       ├── Services/                # 托盘控制器、窗口管理、本地存储服务
│       └── Views/
│           ├── SettingsWindow.xaml  # 仿 StatusTrio 左侧分组+搜索设置中心
│           ├── Pages/               # 应用设置（配置方案）、关于、通用、外观、系统与设备、监控与数据、状态面板
│           └── Popover/             # 6pt 紧凑悬浮分块玻璃状态面板
└── tests/
    └── AuraBarWin.Core.Tests/       # [net8.0 + xUnit] 配置 Schema、导入导出、Profile、更新延后与搜索单元测试
```

---

## 3. 核心子系统技术方案（对标五件套源码）

### 3.1 任务栏外观引擎（替代 TranslucentTB）
- **实现机制**：枚举主屏 `Shell_TrayWnd` 与副屏 `Shell_SecondaryTrayWnd`，调用未公开但 Win10 长期稳定的 `user32.dll!SetWindowCompositionAttribute(WCA_ACCENT_POLICY)`，切换 `ACCENT_ENABLE_TRANSPARENTGRADIENT` / `ACCENT_ENABLE_BLURBEHIND` / `ACCENT_ENABLE_ACRYLICBLURBEHIND`。
- **动态规则**：通过 `SetWinEventHook(EVENT_SYSTEM_FOREGROUND / EVENT_OBJECT_LOCATIONCHANGE)` 监听前台最大化、全屏、开始菜单展开等状态，自动切换对应样式。
- **安全退场**：应用退出或开关关闭时，统一恢复 `ACCENT_NORMAL` 并广播 `WM_DWMCOMPOSITIONCHANGED`。

### 3.2 任务栏音频频谱（替代 Rainmeter + AudioLevel）
- **采集链路**：`WASAPI Loopback`（`IAudioClient::Initialize(..., AUDCLNT_STREAMFLAGS_LOOPBACK)` + `IAudioCaptureClient`）采集默认输出端音频流；响应默认音频设备切换通知自动重连。
- **信号处理**：汉宁窗 + 1024/2048 点实数 FFT → 对数频率映射（低频细腻、高频平滑）→ 上升/下落时间常数平滑包络。
- **渲染与定位**：创建 `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW` 叠加层，按任务栏左下空闲区间动态计算宽度（自动避让固定图标）；后续引入 `SkiaSharp` 进行硬件加速绘制。
- **省电休眠**：连续静音超过 `IdleSuspendMs`（默认 1500ms）后进入零渲染待机，仅保留轻量静音监听；全屏独占应用运行时自动暂停。

### 3.3 任务栏双行监控条与硬件监控（替代 TrafficMonitor）
- **原生嵌入**：复刻 `TrafficMonitor/ClassicalTaskbarDlg` 思路——定位 `Shell_TrayWnd → ReBarWindow32 → MSTaskSwWClass`，将双行监控子窗口 `SetParent` 嵌入 `ReBarWindow32` 右侧，并精确收缩 `MSTaskSwWClass` 宽度；退出时严格恢复原宽度。
- **双行网格模型**：
  - 默认即还原用户当前 2 行 × 6 列布局：`↑/↓ 网速`、`CPU/显卡占用`、`CPU/显卡温度`、`内存/硬盘占用`、`主板/硬盘温度`、`CPU 频率`。
  - 支持在设置页可视化增删、拖拽排序、独立配置字体/字重/单位格式与**单指标阈值变色**（正常 / 警告 / 危急三段色）。
- **分级采集策略**：
  - **零驱动基础层**：网速（`iphlpapi!GetIfTable2`）、CPU/内存/磁盘（PDH / `GlobalMemoryStatusEx`）、GPU 占用（PDH GPU Engine）——无需管理员权限。
  - **可选硬件传感器层**：引入 `LibreHardwareMonitorLib`，且仅按勾选指标启用对应硬件分组（CPU / GPU / Motherboard / Storage），关闭未用传感器轮询。

### 3.4 音频控制与分应用混音（替代 EarTrumpet）
- **设备与主音量**：`IMMDeviceEnumerator` + `IAudioEndpointVolume` 获取默认输出/输入设备、列表与实时音量变化回调。
- **一键切换默认设备**：调用 `IPolicyConfig` / `IAudioPolicyConfigFactory` 实现面板内点击秒切输出设备。
- **分应用混音**：通过 `IAudioSessionManager2` 枚举活跃音频会话，解析进程名与图标，提供独立滑块与静音按钮。

### 3.5 多屏亮度控制（替代 Twinkle Tray）
- **外接显示器**：`EnumDisplayMonitors` + `dxva2.dll!GetPhysicalMonitorsFromHMONITOR` + `GetVCPFeatureAndVCPFeatureReply(0x10)` / `SetVCPFeature(0x10)`。
- **笔记本内屏**：WMI `root\WMI` 下的 `WmiMonitorBrightness` / `WmiMonitorBrightnessMethods`。
- **顺滑防抖**：UI 滑块实时更新，底层 DDC/CI 写入走按显示器隔离的 **50ms 合并节流异步队列**，彻底避免外接屏响应慢拖卡 UI。

---

## 4. 统一配置内核设计（对标 StatusTrio Settings）

### 4.1 数据边界：便携配置 vs 本机专属配置
- **便携配置（`PortableSettingsSnapshot`，随 JSON 导入导出 & 存入 Profile）**：
  - 语言偏好、自动检查更新开关
  - 任务栏外观规则、频谱样式与休眠参数
  - 监控条双行网格列定义、字体/字重、单位格式、单指标阈值颜色、采样间隔
  - 音频/亮度界面偏好（滚轮触发模式、亮度联动开关、定时亮度规则）
  - 悬浮状态面板卡片顺序、6pt 分块样式、亚克力模糊度
- **本机专属状态（`LocalMachineSettings`，仅存于 `%AppData%\AuraBarWin\local-state.json`，绝不随 JSON 导出）**：
  - 开机自启动状态（注册表 / 任务计划）
  - 硬件温度驱动授权开关
  - 全局快捷键绑定
  - 已保存的配置方案库（`profiles.json`）
  - 自动更新跳过版本号与上次检查时间

### 4.2 便携传输协议（`SettingsTransferDocument`）
- 明确带 `schemaVersion`、`exportedAt`、`appVersion`、`preferences` 白名单字典与 `unknownFields` 透传容错。
- 导入前校验文件大小上限（2 MB）与 Schema 版本；导入后自动以指定名称写入 `SettingsProfileLibrary` 并切为「最近使用」方案，同时保留撤销回滚快照。

### 4.3 更新机制（GitHub + Gitee 双源 + 全屏延后）
- 沿用 `byteStackForge` 系列应用的发布约定：默认请求 GitHub Releases API，超时/受限时自动回退 Gitee Releases API。
- 启动延迟 20 秒触发首次静默检查，此后按 24 小时周期轮询；若检测到前台存在全屏应用（`SHQueryUserNotificationState` 非 `QUNS_ACCEPTS_NOTIFICATIONS` 或全屏窗口命中），延迟提醒至退出全屏后弹出，支持「下载更新 / 跳过此版本 / 稍后提醒」。

---

## 5. 分阶段实施路线

| 阶段 | 目标与交付物 | 可卸载的旧软件 |
| --- | --- | --- |
| **Phase 0（已完成骨架）** | 解决方案搭建、架构文档、Schema 配置内核 + Profile 方案库 + JSON 导入导出 + 设置搜索 + 更新策略、仿 StatusTrio 设置中心与关于页 WPF 壳、GitHub Actions Win10 自动编译 | — |
| **Phase 1（音频 + 亮度 + 悬浮面板）** | 接入 `WASAPI` 主音量/设备切换/分应用混音、`dxva2` DDC/CI + WMI 多屏亮度、托盘动态图标与滚轮防误触调节、6pt 分块毛玻璃状态面板 | **Twinkle Tray + EarTrumpet** |
| **Phase 2（透明任务栏 + 音频频谱）** | 接入 `SetWindowCompositionAttribute` 动态规则、WASAPI Loopback + FFT + SkiaSharp 任务栏频谱与静音 0% CPU 休眠 | **TranslucentTB + Rainmeter** |
| **Phase 3（嵌入式监控条 + 硬件温度）** | 接入 `ReBarWindow32` 嵌入式双行 6 列监控条、可视化网格拖拽编排器、零驱动基础采集 + 可选 `LibreHardwareMonitorLib` 温度/频率 + 阈值变色 | **TrafficMonitor** |
