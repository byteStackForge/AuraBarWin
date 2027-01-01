# AuraBarWin

一款面向 **Windows 10**（兼容 Windows 11）的单进程任务栏增强工具，集中提供：

- **透明任务栏**：TranslucentTB 风格的常规、最大化、开始菜单、搜索、任务视图动态规则，支持颜色、透明度、Aero Peek 和副屏。
- **任务栏图标**：Win10 原生图标列表动态居中和平滑动画，自动避让频谱、监控条与系统托盘，保留原生图标交互。
- **任务栏音频频谱**：WASAPI Loopback 采集，60fps 绘制；采用 Rainmeter AudioLevel 的 Hann 窗、功率域 Attack/Decay、对数频段积分与 dB 灵敏度映射。
- **任务栏系统信息**：TrafficMonitor 风格固定宽度双行布局，标签与数值独立对齐，支持逐项颜色、资源占用图、网络选择、硬件传感器和阈值通知。
- **自动深浅主题**：定时、日出日落、Windows 夜间模式、图片/纯色壁纸、主题色、光标方案、`.theme` 文件、全屏/进程/空闲条件、电池与节能模式优先策略。
- **Win10 装机优化**：可逆系统开关、自动登录、激活检查和磁盘清理。

不包含显示器亮度控制，不读取或写入 WMI/DDC 亮度，避免干扰 Windows 原生亮度快捷键。

设置中心支持多套配置方案、JSON 导入导出、即时语言切换、全屏延后更新，以及 Gitee 优先、GitHub 兜底的便携版/安装版应用内升级。

## 项目结构

- `src/AuraBarWin.Core`：跨平台配置、Profile、频谱算法、格式化、主题计划与更新策略。
- `src/AuraBarWin.Native`：Win32 任务栏与图标居中、WASAPI、LibreHardwareMonitor、PDH/电源状态与注册表适配。
- `src/AuraBarWin.App`：WPF 设置中心、任务栏频谱层、固定宽度监控条、托盘与更新交互。
- `tests/AuraBarWin.Core.Tests`：配置迁移、频谱、格式化、主题和更新策略单元测试。

## 构建与测试

Windows 10/11 安装 .NET 8 SDK 后：

```powershell
dotnet test tests/AuraBarWin.Core.Tests/AuraBarWin.Core.Tests.csproj
dotnet build AuraBarWin.sln -c Release
```

macOS / Linux 可运行 Core 测试；跨平台编译 Windows 项目时使用：

```bash
dotnet build AuraBarWin.sln -c Release -p:EnableWindowsTargeting=true
```

推送版本标签后，`.github/workflows/build-windows.yml` 会在 Windows runner 上测试、编译并生成便携版 ZIP 和中文安装程序 EXE。正式发布统一使用以下命令，先上传 Gitee Release，再创建 GitHub Release：

```bash
bash scripts/publish-gitee-first-release.sh <version> [run-id] [notes-file]
```

每次同步 Gitee 正式版后，运行以下命令可预览或清理双平台最老的一个带二进制附件的历史版本；只删除 ZIP、EXE 和 SHA-256，保留 Release、标签与源码：

```bash
python3 scripts/prune-oldest-release-assets.py <version>
python3 scripts/prune-oldest-release-assets.py <version> --apply
```

## 实现参考

- [TranslucentTB](https://github.com/TranslucentTB/TranslucentTB)
- [TrafficMonitor](https://github.com/zhongyang219/TrafficMonitor)
- [Rainmeter AudioLevel](https://github.com/rainmeter/rainmeter)
- [Fountain of Colors](https://github.com/alatsombath/Fountain-of-Colors)
- [Auto Dark Mode](https://github.com/AutoDarkMode/Windows-Auto-Night-Mode)
