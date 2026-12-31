# AuraBarWin

一款面向 **Windows 10**（兼容 Windows 11）的单进程任务栏增强与系统控制中心，以 1 个原生低内存应用整合：

- **任务栏透明/亚克力外观**（替代 `TranslucentTB`）
- **任务栏音频频谱**（替代 `Rainmeter + AudioLevel`）
- **任务栏嵌入式双行硬件监控**（替代 `TrafficMonitor`）
- **自动深浅主题与条件切换**（替代 `Auto Dark Mode`）
- **多显示器 DDC/CI 与内屏亮度调节**（替代 `Twinkle Tray`）
- **Win10 装机与 SSD 优化工具**

设置中心按桌面增强、系统工具和应用通用设置分类，支持多套配置方案（Profile）、单文件 JSON 便携导入导出、即时语言切换、全屏延后自动更新与 Gitee 优先的应用内升级。

## 项目结构

- `docs/ARCHITECTURE.md`：完整架构设计、Win10 原生模块实现方案与分阶段路线图
- `src/AuraBarWin.Core`：跨平台核心库（`net8.0`）— 配置 Schema、Profile 方案库、JSON 便携导入导出、设置搜索、更新策略、1024 点 FFT 频谱引擎、监控网格模型
- `src/AuraBarWin.Native`：Windows 原生适配层（`net8.0-windows10.0.19041.0`）— Win10 透明/亚克力任务栏、WASAPI 音频/设备切换/分应用混音、WMI + DDC/CI 多屏亮度、WASAPI Loopback 频谱采集、零驱动/LibreHardwareMonitor 硬件监控、全屏检测、开机自启、GitHub/Gitee 双源更新
- `src/AuraBarWin.App`：WPF 桌面端（`net8.0-windows10.0.19041.0`）— 托盘入口、任务栏左侧点击穿透频谱层、任务栏右侧双行 6 列监控条（含滚轮调音/调光）、6pt 悬浮分块玻璃状态面板、仿 StatusTrio 集中式设置中心与关于页
- `tests/AuraBarWin.Core.Tests`：核心领域单元测试（`xUnit`，覆盖配置传输、Profile、更新全屏延后、阈值变色、FFT 与静音休眠）

## 构建与测试

在 Windows 10/11（安装 .NET 8 SDK）下执行：

```powershell
dotnet test tests/AuraBarWin.Core.Tests/AuraBarWin.Core.Tests.csproj
dotnet build AuraBarWin.sln -c Release
```

在 macOS / Linux 下（安装 .NET 8 SDK 后）可直接运行核心层测试：

```bash
dotnet test tests/AuraBarWin.Core.Tests/AuraBarWin.Core.Tests.csproj
```

推送至 GitHub 后，`.github/workflows/build-windows.yml` 会自动在 `windows-latest` 上执行单元测试并产出便携版 `.zip` 构件。
