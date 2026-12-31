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
    private WasapiAudioControlService? _audioService;
    private WindowsDisplayBrightnessService? _brightnessService;
    private WindowsHardwareMonitorService? _hardwareService;
    private GitHubGiteeReleaseChecker? _releaseChecker;
    private InAppWindowsUpdater? _inAppUpdater;
    private TaskbarSpectrumWindow? _spectrumWindow;
    private TaskbarMonitorBarWindow? _monitorBarWindow;
    private StatusPanelWindow? _statusPanelWindow;
    private SettingsWindow? _settingsWindow;
    private UpdateWindow? _updateWindow;
    private DispatcherTimer? _samplingTimer;
    private DispatcherTimer? _autoUpdateTimer;
    private readonly OnDemandSamplingCoordinator _samplingCoordinator = new();
    private readonly UpdateCheckPolicy _updatePolicy = new();
    private HardwareSnapshot _latestSnapshot = new();
    private bool _isPanelExpanded;
    private int _tickCounter;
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
            _themeSwitchService = new WindowsThemeSwitchService();
            _optimizerService = new Win10SystemOptimizerService();
            _spectrumService = new WasapiLoopbackSpectrumService(_fullscreenDetector);
            _audioService = new WasapiAudioControlService();
            _brightnessService = new WindowsDisplayBrightnessService();
            _hardwareService = new WindowsHardwareMonitorService();
            _releaseChecker = new GitHubGiteeReleaseChecker();
            _inAppUpdater = new InAppWindowsUpdater();

            _spectrumWindow = new TaskbarSpectrumWindow();
            _monitorBarWindow = new TaskbarMonitorBarWindow();
            _statusPanelWindow = new StatusPanelWindow(_settingsStore, _audioService, _brightnessService, ShowSettingsWindow);

            _monitorBarWindow.Clicked += HandleMonitorBarClicked;
            _monitorBarWindow.WheelScrolled += HandleMonitorWheelScroll;
            _statusPanelWindow.PanelVisibilityChanged += expanded =>
            {
                _isPanelExpanded = expanded;
                if (expanded)
                {
                    SampleHardwareTick();
                }
            };

            _spectrumService.BandsUpdated += bands =>
                Dispatcher.BeginInvoke(() => _spectrumWindow?.UpdateBands(bands));
            _spectrumService.SilenceStateChanged += suspended =>
                Dispatcher.BeginInvoke(() => _spectrumWindow?.SetSilenceSuspended(suspended));

            ApplyAllSettings();
            StartSamplingLoop();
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

        if (prevPortable is null || prevPortable.AudioBrightness.DdcDebounceMs != nextPortable.AudioBrightness.DdcDebounceMs)
        {
            _brightnessService?.SetDebounceMs(nextPortable.AudioBrightness.DdcDebounceMs);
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
            case MonitorBarClickAction.OpenStatusPanel:
                ToggleStatusPanel();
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
            _isPanelExpanded,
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

        var includeDetails = _samplingCoordinator.ShouldSamplePanelDetails(tier);
        _latestSnapshot = _hardwareService.Sample(includeDetails);
        _monitorBarWindow?.UpdateSnapshot(_latestSnapshot);
        if (!_fullscreenDetector.IsFullscreenAppActive())
        {
            _monitorBarWindow?.KeepOnTopOfTaskbar();
            _spectrumWindow?.KeepOnTopOfTaskbar();
        }
        if (_isPanelExpanded)
        {
            _statusPanelWindow?.UpdateHardwareSnapshot(_latestSnapshot);
        }
    }

    private void HandleMonitorWheelScroll(int stepSign, bool shiftHeld)
    {
        if (_settingsStore is null)
        {
            return;
        }

        var audioSettings = _settingsStore.Portable.AudioBrightness;
        var shouldAdjustBrightness =
            (audioSettings.BrightnessScrollMode == ScrollWheelTriggerMode.HoldShiftToAdjust && shiftHeld) ||
            (audioSettings.BrightnessScrollMode == ScrollWheelTriggerMode.DirectHover && !shiftHeld && audioSettings.VolumeScrollMode != ScrollWheelTriggerMode.DirectHover);

        if (shouldAdjustBrightness && _brightnessService is not null)
        {
            _ = _brightnessService.AdjustAllDisplaysAsync(stepSign * audioSettings.BrightnessStepPercent);
            return;
        }

        var shouldAdjustVolume =
            (audioSettings.VolumeScrollMode == ScrollWheelTriggerMode.DirectHover && !shiftHeld) ||
            (audioSettings.VolumeScrollMode == ScrollWheelTriggerMode.HoldShiftToAdjust && shiftHeld);

        if (shouldAdjustVolume && _audioService is not null)
        {
            _audioService.AdjustMasterVolume(stepSign * audioSettings.VolumeStepPercent);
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

    private void ToggleStatusPanel()
    {
        _statusPanelWindow?.TogglePanel(_latestSnapshot);
    }

    private void InitializeTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开状态面板 / Status Panel", null, (_, _) => ToggleStatusPanel());
        menu.Items.Add("打开设置中心 / Settings", null, (_, _) => ShowSettingsWindow());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 / Exit", null, (_, _) => Shutdown());

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = LoadAppTrayIcon(),
            Text = $"{AppMetadata.AppName} v{AppMetadata.Version}",
            Visible = true,
            ContextMenuStrip = menu,
        };

        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
            {
                ToggleStatusPanel();
            }
        };
        _trayIcon.DoubleClick += (_, _) => ShowSettingsWindow();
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
        if (_settingsStore is null || _fullscreenDetector is null || _releaseChecker is null || _optimizerService is null)
        {
            return;
        }

        if (_settingsWindow is null || !_settingsWindow.IsLoaded)
        {
            _settingsWindow = new SettingsWindow(_settingsStore, _fullscreenDetector, _releaseChecker, _optimizerService);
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
        _spectrumWindow?.Close();
        _monitorBarWindow?.Close();
        _statusPanelWindow?.Close();
        _spectrumService?.Dispose();
        _audioService?.Dispose();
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
