using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using AuraBarWin.App.Services;
using AuraBarWin.App.Views;
using AuraBarWin.App.Views.Overlays;
using AuraBarWin.App.Views.Popover;
using AuraBarWin.Core;
using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Updates;
using AuraBarWin.Native.Services;
using Forms = System.Windows.Forms;

namespace AuraBarWin.App;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private Forms.NotifyIcon? _trayIcon;
    private AppSettingsStore? _settingsStore;
    private Win10TaskbarAppearanceService? _taskbarService;
    private WindowsThemeSwitchService? _themeSwitchService;
    private Win10SystemOptimizerService? _optimizerService;
    private Win32FullscreenDetector? _fullscreenDetector;
    private WasapiLoopbackSpectrumService? _spectrumService;
    private WindowsDisplayBrightnessService? _brightnessService;
    private WindowsHardwareMonitorService? _hardwareService;
    private GitHubGiteeReleaseChecker? _releaseChecker;
    private InAppWindowsUpdater? _inAppUpdater;
    private TaskbarSpectrumWindow? _spectrumWindow;
    private TaskbarMonitorBarWindow? _monitorBarWindow;
    private BrightnessPopupWindow? _brightnessPopupWindow;
    private SettingsWindow? _settingsWindow;
    private UpdateWindow? _updateWindow;
    private Forms.ContextMenuStrip? _trayMenu;
    private DispatcherTimer? _samplingTimer;
    private DispatcherTimer? _autoUpdateTimer;
    private DispatcherTimer? _brightnessScheduleTimer;
    private readonly OnDemandSamplingCoordinator _samplingCoordinator = new();
    private readonly UpdateCheckPolicy _updatePolicy = new();
    private HardwareSnapshot _latestSnapshot = new();
    private int _tickCounter;
    private DateTimeOffset _lastAlertUtc = DateTimeOffset.MinValue;
    private PortableSettingsSnapshot? _appliedPortable;
    private LocalMachineSettings? _appliedLocal;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;

        _singleInstanceMutex = new Mutex(true, "AuraBarWin_SingleInstance_Mutex", out var isNewInstance);
        if (!isNewInstance)
        {
            Shutdown();
            return;
        }

        try
        {
            var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
            var startupService = new RegistryStartupService(AppMetadata.AppName, exePath);
            _settingsStore = new AppSettingsStore(startupService);
            _fullscreenDetector = new Win32FullscreenDetector();
            _taskbarService = new Win10TaskbarAppearanceService();
            _themeSwitchService = new WindowsThemeSwitchService(_fullscreenDetector);
            _optimizerService = new Win10SystemOptimizerService();
            _spectrumService = new WasapiLoopbackSpectrumService(_fullscreenDetector);
            _brightnessService = new WindowsDisplayBrightnessService();
            _hardwareService = new WindowsHardwareMonitorService();
            _releaseChecker = new GitHubGiteeReleaseChecker();
            _inAppUpdater = new InAppWindowsUpdater();

            _spectrumWindow = new TaskbarSpectrumWindow();
            _monitorBarWindow = new TaskbarMonitorBarWindow();
            _brightnessPopupWindow = new BrightnessPopupWindow(_settingsStore, _brightnessService, ShowSettingsWindow);

            _monitorBarWindow.Clicked += HandleMonitorBarClicked;
            _themeSwitchService.ThemeSwitched += isLight =>
                Dispatcher.BeginInvoke(() => ShowBalloon("自动暗模式", isLight ? "已自动切换至浅色主题。" : "已自动切换至深色主题。"));

            _spectrumService.BandsUpdated += bands =>
                Dispatcher.BeginInvoke(() => _spectrumWindow?.UpdateBands(bands));
            _spectrumService.SilenceStateChanged += suspended =>
                Dispatcher.BeginInvoke(() => _spectrumWindow?.SetSilenceSuspended(suspended));

            ApplyAllSettings();
            RestoreStartupBrightnessIfConfigured();
            StartSamplingLoop();
            StartBrightnessScheduleLoop();
            StartAutomaticUpdateLoop();

            _settingsStore.SettingsChanged += OnSettingsChanged;
            InitializeTrayIcon();
            ShowSettingsWindow();
        }
        catch (Exception ex)
        {
            WriteCrashLog("Startup", ex);
            System.Windows.MessageBox.Show($"AuraBarWin 启动异常：{ex.Message}\n\n详细日志已写入 %AppData%\\AuraBarWin\\crash.log", AppMetadata.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    public void ApplyLanguage(AppLanguage language)
    {
        var culture = AppLanguageResolver.ResolveCultureCode(language);
        var dictionaryUri = new Uri($"pack://application:,,,/Localization/Strings.{culture}.xaml", UriKind.Absolute);
        var newDictionary = new ResourceDictionary { Source = dictionaryUri };

        var merged = Resources.MergedDictionaries;
        var existing = merged.FirstOrDefault(dict =>
            dict.Source is not null &&
            dict.Source.OriginalString.Contains("Localization/Strings.", StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            merged.Remove(existing);
        }

        merged.Add(newDictionary);
    }

    private void OnSettingsChanged()
    {
        ApplyAllSettings();
    }

    private void ApplyAllSettings()
    {
        if (_settingsStore is null)
        {
            return;
        }

        var nextPortable = _settingsStore.Portable;
        var nextLocal = _settingsStore.Local;
        var prevPortable = _appliedPortable;
        var prevLocal = _appliedLocal;

        if (prevPortable is null || prevPortable.Language != nextPortable.Language)
        {
            ApplyLanguage(nextPortable.Language);
        }

        if (prevPortable is null || prevPortable.TaskbarAppearance != nextPortable.TaskbarAppearance)
        {
            _taskbarService?.Apply(nextPortable.TaskbarAppearance);
        }

        if (prevPortable is null || prevPortable.ThemeSwitch != nextPortable.ThemeSwitch)
        {
            _themeSwitchService?.Apply(nextPortable.ThemeSwitch, forceApply: prevPortable is not null);
        }

        if (prevPortable is null || prevPortable.DisplayBrightness != nextPortable.DisplayBrightness)
        {
            _brightnessService?.Configure(nextPortable.DisplayBrightness);
        }

        if (_trayIcon is not null)
        {
            _trayIcon.ContextMenuStrip = nextPortable.TrayRightClickAction == TrayRightClickAction.ShowContextMenu ? _trayMenu : null;
        }

        if (prevLocal is null || prevLocal.HardwareSensorDriverEnabled != nextLocal.HardwareSensorDriverEnabled)
        {
            var enableSensors = nextLocal.HardwareSensorDriverEnabled;
            _ = Task.Run(() => _hardwareService?.SetSensorDriverEnabled(enableSensors));
        }

        if (prevPortable is null || prevPortable.AudioSpectrum != nextPortable.AudioSpectrum)
        {
            _spectrumWindow?.ApplySettings(nextPortable.AudioSpectrum);
            _spectrumService?.Configure(nextPortable.AudioSpectrum);
        }

        if (prevPortable is null || prevPortable.MonitorBar != nextPortable.MonitorBar)
        {
            _hardwareService?.Configure(nextPortable.MonitorBar);
            _monitorBarWindow?.ApplySettings(nextPortable.MonitorBar);
            if (_samplingTimer is not null)
            {
                _samplingTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(nextPortable.MonitorBar.SamplingIntervalMs, 500, 5000));
            }
        }

        _appliedPortable = nextPortable;
        _appliedLocal = nextLocal;
    }

    private void HandleMonitorBarClicked()
    {
        if (_settingsStore is null)
        {
            return;
        }

        switch (_settingsStore.Portable.MonitorBar.ClickAction)
        {
            case MonitorBarClickAction.OpenBrightnessPopup:
                ToggleBrightnessPopup();
                break;
            case MonitorBarClickAction.OpenSettings:
                ShowSettingsWindow();
                break;
            case MonitorBarClickAction.None:
                break;
        }
    }

    private void StartSamplingLoop()
    {
        var intervalMs = Math.Clamp(_settingsStore?.Portable.MonitorBar.SamplingIntervalMs ?? 1000, 500, 5000);
        _samplingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(intervalMs) };
        _samplingTimer.Tick += (_, _) => SampleHardwareTick();
        _samplingTimer.Start();
        SampleHardwareTick();
    }

    private void SampleHardwareTick()
    {
        if (_settingsStore is null || _hardwareService is null || _fullscreenDetector is null)
        {
            return;
        }

        _tickCounter++;
        var tier = _samplingCoordinator.ResolveTier(
            _settingsStore.Portable.MonitorBar.Enabled,
            false,
            _fullscreenDetector.IsFullscreenAppActive(),
            _settingsStore.Portable.MonitorBar.ThrottleInFullscreen);

        if (tier == SamplingTier.Suspended)
        {
            return;
        }

        if (tier == SamplingTier.FullscreenThrottled && _tickCounter % 3 != 0)
        {
            return;
        }

        _latestSnapshot = _hardwareService.Sample(includePanelDetails: false);
        _monitorBarWindow?.UpdateSnapshot(_latestSnapshot);
        CheckThresholdAlerts(_latestSnapshot);
        if (!_fullscreenDetector.IsFullscreenAppActive())
        {
            _monitorBarWindow?.KeepOnTopOfTaskbar();
            _spectrumWindow?.KeepOnTopOfTaskbar();
        }
    }

    private void CheckThresholdAlerts(HardwareSnapshot snapshot)
    {
        if (_settingsStore is null || !_settingsStore.Portable.MonitorBar.EnableTempAlert)
        {
            return;
        }

        if ((DateTimeOffset.UtcNow - _lastAlertUtc).TotalMinutes < 5)
        {
            return;
        }

        var cfg = _settingsStore.Portable.MonitorBar;
        if (snapshot.CpuTemperatureC.HasValue && snapshot.CpuTemperatureC.Value >= cfg.CpuTempAlertThreshold)
        {
            _lastAlertUtc = DateTimeOffset.UtcNow;
            ShowBalloon("硬件温度提醒", $"CPU 当前温度 {snapshot.CpuTemperatureC.Value:0}°C，已超过阈值 {cfg.CpuTempAlertThreshold}°C。");
            return;
        }

        if (snapshot.GpuTemperatureC.HasValue && snapshot.GpuTemperatureC.Value >= cfg.GpuTempAlertThreshold)
        {
            _lastAlertUtc = DateTimeOffset.UtcNow;
            ShowBalloon("硬件温度提醒", $"显卡当前温度 {snapshot.GpuTemperatureC.Value:0}°C，已超过阈值 {cfg.GpuTempAlertThreshold}°C。");
            return;
        }

        if (snapshot.MemoryUsagePercent >= cfg.MemoryAlertThreshold)
        {
            _lastAlertUtc = DateTimeOffset.UtcNow;
            ShowBalloon("内存占用提醒", $"当前内存占用 {snapshot.MemoryUsagePercent:0}%，已超过阈值 {cfg.MemoryAlertThreshold}%。");
        }
    }

    private void RestoreStartupBrightnessIfConfigured()
    {
        if (_settingsStore is null || _brightnessService is null || !_settingsStore.Portable.DisplayBrightness.RestoreOnStartup)
        {
            return;
        }

        foreach (var (deviceId, level) in _settingsStore.Portable.DisplayBrightness.LastSavedBrightness)
        {
            _ = _brightnessService.SetBrightnessAsync(deviceId, level);
        }
    }

    private void StartBrightnessScheduleLoop()
    {
        _brightnessScheduleTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _brightnessScheduleTimer.Tick += (_, _) =>
        {
            if (_settingsStore is null || _brightnessService is null || !_settingsStore.Portable.DisplayBrightness.ScheduleEnabled)
            {
                return;
            }

            var cfg = _settingsStore.Portable.DisplayBrightness;
            var now = DateTime.Now;
            if (now.Minute != 0)
            {
                return;
            }

            int? targetLevel = now.Hour == cfg.DayStartHour ? cfg.DayBrightness
                : now.Hour == cfg.NightStartHour ? cfg.NightBrightness
                : null;
            if (targetLevel.HasValue)
            {
                foreach (var display in _brightnessService.GetDisplays().Where(d => d.IsSupported))
                {
                    _ = _brightnessService.SetBrightnessAsync(display.DeviceId, targetLevel.Value);
                }
            }
        };
        _brightnessScheduleTimer.Start();
    }

    private void ShowBalloon(string title, string text)
    {
        try
        {
            _trayIcon?.ShowBalloonTip(3000, title, text, Forms.ToolTipIcon.Info);
        }
        catch
        {
        }
    }

    private void StartAutomaticUpdateLoop()
    {
        _autoUpdateTimer = new DispatcherTimer { Interval = UpdateCheckPolicy.StartupCheckDelay };
        _autoUpdateTimer.Tick += async (_, _) =>
        {
            _autoUpdateTimer.Interval = TimeSpan.FromHours(1);
            await RunAutomaticUpdateCheckAsync();
        };
        _autoUpdateTimer.Start();
    }

    private async Task RunAutomaticUpdateCheckAsync()
    {
        if (_settingsStore is null || _releaseChecker is null || _fullscreenDetector is null)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (!_updatePolicy.ShouldRunAutomaticCheck(
                _settingsStore.Portable.AutoCheckForUpdates,
                _settingsStore.Local.LastAutomaticUpdateCheckUtc,
                now))
        {
            return;
        }

        var release = await _releaseChecker.FetchLatestReleaseAsync();
        if (release is null)
        {
            return;
        }

        var decision = _updatePolicy.EvaluateRelease(
            AppMetadata.Version,
            release,
            _settingsStore.Local.SkippedUpdateVersion,
            _fullscreenDetector.IsFullscreenAppActive(),
            _settingsStore.Portable.DeferUpdatesDuringFullscreen,
            isManualCheck: false);

        if (decision == UpdateDecision.DeferredDueToFullscreen)
        {
            return;
        }

        _settingsStore.UpdateLocal(c => c with { LastAutomaticUpdateCheckUtc = now });
        if (decision == UpdateDecision.PromptUser)
        {
            ShowUpdatePromptWindow(release, isAutomatic: true);
        }
    }

    public void ShowUpdatePromptWindow(UpdateReleaseInfo release, bool isAutomatic)
    {
        var window = EnsureUpdateWindow();
        if (window is null)
        {
            return;
        }

        window.ShowUpdateAvailable(release, isAutomatic);
        window.Show();
        window.Activate();
    }

    public async Task RunManualUpdateCheckAsync()
    {
        if (_releaseChecker is null || _settingsStore is null || _fullscreenDetector is null)
        {
            return;
        }

        var window = EnsureUpdateWindow();
        if (window is null)
        {
            return;
        }

        using var cts = new CancellationTokenSource();
        window.ShowChecking(cts);
        window.Show();
        window.Activate();

        try
        {
            var release = await _releaseChecker.FetchLatestReleaseAsync(cts.Token);
            if (!window.IsLoaded)
            {
                return;
            }

            if (release is null)
            {
                window.ShowFailed("检查更新失败", "无法连接到 Gitee 镜像或 GitHub，请检查网络或手动访问发布页。", allowRetry: false);
                return;
            }

            var decision = _updatePolicy.EvaluateRelease(
                AppMetadata.Version,
                release,
                _settingsStore.Local.SkippedUpdateVersion,
                _fullscreenDetector.IsFullscreenAppActive(),
                _settingsStore.Portable.DeferUpdatesDuringFullscreen,
                isManualCheck: true);

            if (decision == UpdateDecision.PromptUser)
            {
                window.ShowUpdateAvailable(release, isAutomatic: false);
            }
            else
            {
                window.ShowUpToDate(release);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private UpdateWindow? EnsureUpdateWindow()
    {
        if (_settingsStore is null || _inAppUpdater is null)
        {
            return null;
        }

        if (_updateWindow is not null && _updateWindow.IsLoaded)
        {
            return _updateWindow;
        }

        _updateWindow = new UpdateWindow(
            _inAppUpdater,
            onSkipVersion: skipped => _settingsStore.UpdateLocal(c => c with { SkippedUpdateVersion = skipped }),
            onRequestShutdownForRestart: () => Dispatcher.Invoke(Shutdown));
        _updateWindow.Closed += (_, _) => _updateWindow = null;
        return _updateWindow;
    }

    private void ToggleBrightnessPopup()
    {
        _brightnessPopupWindow?.TogglePopup();
    }

    private void InitializeTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        _trayMenu = menu;
        menu.Items.Add("调整显示器亮度 / Brightness", null, (_, _) => ToggleBrightnessPopup());
        menu.Items.Add("打开设置中心 / Settings", null, (_, _) => ShowSettingsWindow());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 / Exit", null, (_, _) => Shutdown());

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = LoadAppTrayIcon(),
            Text = $"{AppMetadata.AppName} v{AppMetadata.Version}",
            Visible = true,
            ContextMenuStrip = _settingsStore?.Portable.TrayRightClickAction == TrayRightClickAction.ShowContextMenu ? menu : null,
        };

        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
            {
                ToggleBrightnessPopup();
            }
            else if (args.Button == Forms.MouseButtons.Right)
            {
                HandleTrayRightClickAction();
            }
        };
        _trayIcon.DoubleClick += (_, _) => ShowSettingsWindow();
    }

    private void HandleTrayRightClickAction()
    {
        if (_settingsStore is null)
        {
            return;
        }

        switch (_settingsStore.Portable.TrayRightClickAction)
        {
            case TrayRightClickAction.OpenSettings:
                ShowSettingsWindow();
                break;
            case TrayRightClickAction.ToggleSpectrum:
                _settingsStore.UpdatePortable(current => current with
                {
                    AudioSpectrum = current.AudioSpectrum with { Enabled = !current.AudioSpectrum.Enabled },
                });
                break;
            case TrayRightClickAction.ToggleDarkMode:
                _settingsStore.UpdatePortable(current => current with
                {
                    ThemeSwitch = current.ThemeSwitch with
                    {
                        Enabled = true,
                        WindowsMode = current.ThemeSwitch.WindowsMode == ThemeModePolicy.AlwaysLight
                            ? ThemeModePolicy.AlwaysDark
                            : ThemeModePolicy.AlwaysLight,
                    },
                });
                break;
        }
    }

    private static Icon LoadAppTrayIcon()
    {
        try
        {
            var streamInfo = GetResourceStream(new Uri("pack://application:,,,/Assets/AuraBarWin.ico", UriKind.Absolute));
            if (streamInfo?.Stream is not null)
            {
                return new Icon(streamInfo.Stream);
            }
        }
        catch
        {
        }

        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                var extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted is not null)
                {
                    return extracted;
                }
            }
        }
        catch
        {
        }

        return SystemIcons.Application;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog("Dispatcher", e.Exception);
        e.Handled = true;
    }

    private static void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            WriteCrashLog("AppDomain", ex);
        }
    }

    private static void WriteCrashLog(string source, Exception ex)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppMetadata.AppName);
            Directory.CreateDirectory(dir);
            var line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] [{source}] {ex}\n\n";
            File.AppendAllText(Path.Combine(dir, "crash.log"), line);
        }
        catch
        {
        }
    }

    private void ShowSettingsWindow()
    {
        if (_settingsStore is null || _fullscreenDetector is null || _releaseChecker is null || _optimizerService is null || _brightnessService is null || _themeSwitchService is null)
        {
            return;
        }

        if (_settingsWindow is null || !_settingsWindow.IsLoaded)
        {
            _settingsWindow = new SettingsWindow(
                _settingsStore,
                _fullscreenDetector,
                _releaseChecker,
                _optimizerService,
                _brightnessService,
                _themeSwitchService,
                () => _latestSnapshot);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            return;
        }

        _settingsWindow.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _samplingTimer?.Stop();
        _autoUpdateTimer?.Stop();
        _brightnessScheduleTimer?.Stop();
        _spectrumWindow?.Close();
        _monitorBarWindow?.Close();
        _brightnessPopupWindow?.Close();
        _spectrumService?.Dispose();
        _brightnessService?.Dispose();
        _hardwareService?.Dispose();
        _themeSwitchService?.Dispose();
        _taskbarService?.Dispose();
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }

        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
