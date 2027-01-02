using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using AuraBarWin.App.Services;
using AuraBarWin.App.Views;
using AuraBarWin.App.Views.Clipboard;
using AuraBarWin.App.Views.Overlays;
using AuraBarWin.App.Views.Popover;
using AuraBarWin.App.Views.Translation;
using AuraBarWin.Core;
using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Clipboard;
using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Translation;
using AuraBarWin.Core.Updates;
using AuraBarWin.Native.Services;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AuraBarWin.App;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.NotifyIcon? _brightnessTrayIcon;
    private AppSettingsStore? _settingsStore;
    private Win10TaskbarAppearanceService? _taskbarService;
    private WindowsThemeSwitchService? _themeSwitchService;
    private Win10SystemOptimizerService? _optimizerService;
    private Win32FullscreenDetector? _fullscreenDetector;
    private WasapiLoopbackSpectrumService? _spectrumService;
    private WindowsHardwareMonitorService? _hardwareService;
    private TaskbarIconCenteringService? _taskbarIconCenteringService;
    private WindowsDisplayBrightnessService? _brightnessService;
    private DisplayHotkeyService? _displayHotkeyService;
    private TrayIconWheelHook? _trayWheelHook;
    private ClipboardHistoryStore? _clipboardHistoryStore;
    private TranslationHistoryStore? _translationHistoryStore;
    private ClipboardStackManager? _clipboardStackManager;
    private ClipboardNativeService? _clipboardNativeService;
    private ProductivityHotkeyService? _productivityHotkeyService;
    private TranslationEngineHub? _translationEngineHub;
    private WindowsOcrService? _ocrService;
    private TtsAudioPlayer? _ttsPlayer;
    private GitHubGiteeReleaseChecker? _releaseChecker;
    private InAppWindowsUpdater? _inAppUpdater;
    private TaskbarSpectrumWindow? _spectrumWindow;
    private TaskbarMonitorBarWindow? _monitorBarWindow;
    private BrightnessOsdWindow? _brightnessOsdWindow;
    private BrightnessFlyoutWindow? _brightnessFlyoutWindow;
    private ClipboardPanelWindow? _clipboardPanelWindow;
    private ClipboardStackWindow? _clipboardStackWindow;
    private QuickReplyWindow? _quickReplyWindow;
    private TranslatePopupWindow? _translatePopupWindow;
    private OcrResultWindow? _ocrResultWindow;
    private TrayMenuWindow? _trayMenuWindow;
    private SettingsWindow? _settingsWindow;
    private UpdateWindow? _updateWindow;
    private DispatcherTimer? _samplingTimer;
    private DispatcherTimer? _autoUpdateTimer;
    private DispatcherTimer? _iconLayoutTimer;
    private DispatcherTimer? _brightnessAutomationTimer;
    private readonly OnDemandSamplingCoordinator _samplingCoordinator = new();
    private readonly UpdateCheckPolicy _updatePolicy = new();
    private readonly Dictionary<string, int> _preIdleDimBrightness = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _lastScheduledBrightness = new(StringComparer.OrdinalIgnoreCase);
    private bool _isIdleDimmed;
    private HardwareSnapshot _latestSnapshot = new();
    private int _tickCounter;
    private int _samplingInProgress;
    private bool _hasHardwareSample;
    private DateTimeOffset _lastTrafficPersistUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastAlertUtc = DateTimeOffset.MinValue;
    private PortableSettingsSnapshot? _appliedPortable;
    private float[]? _pendingSpectrumBands;
    private int _spectrumRenderQueued;
    private bool? _isLightUiTheme;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;

        var isNewInstance = TryAcquireSingleInstanceMutex(e.Args);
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
            _optimizerService = new Win10SystemOptimizerService();

            var installerPreferAdmin = RegistryStartupService.ReadInstallerPreferAdmin();
            if (installerPreferAdmin == true && !_settingsStore.Local.RunAsAdministratorByDefault)
            {
                _settingsStore.UpdateLocal(current => current with { RunAsAdministratorByDefault = true });
            }

            var isAdmin = _optimizerService.IsAdministrator();
            if (_settingsStore.Local.RunAsAdministratorByDefault &&
                !isAdmin &&
                !HasNoAutoElevateArg(e.Args))
            {
                _singleInstanceMutex?.ReleaseMutex();
                _singleInstanceMutex?.Dispose();
                _singleInstanceMutex = null;

                var forwardedArgs = BuildElevatedLaunchArguments(e.Args);
                if (_optimizerService.RestartAsAdministrator(exePath, forwardedArgs))
                {
                    Shutdown();
                    return;
                }

                _singleInstanceMutex = new Mutex(true, "AuraBarWin_SingleInstance_Mutex", out var reacquired);
                if (!reacquired)
                {
                    Shutdown();
                    return;
                }
            }

            startupService.EnsureAutostartArgument(_settingsStore.Local.RunAsAdministratorByDefault);
            _fullscreenDetector = new Win32FullscreenDetector();
            _taskbarService = new Win10TaskbarAppearanceService();
            _themeSwitchService = new WindowsThemeSwitchService(_fullscreenDetector);
            _spectrumService = new WasapiLoopbackSpectrumService(_fullscreenDetector);
            _hardwareService = new WindowsHardwareMonitorService();
            _taskbarIconCenteringService = new TaskbarIconCenteringService();
            _brightnessService = new WindowsDisplayBrightnessService();
            _displayHotkeyService = new DisplayHotkeyService();
            _trayWheelHook = new TrayIconWheelHook();
            _clipboardHistoryStore = new ClipboardHistoryStore();
            _translationHistoryStore = new TranslationHistoryStore();
            _clipboardStackManager = new ClipboardStackManager
            {
                ReverseOrder = _settingsStore.Portable.Clipboard.StackReverseOrder,
                IsLocked = _settingsStore.Portable.Clipboard.StackLockItems,
            };
            _clipboardNativeService = new ClipboardNativeService(_clipboardHistoryStore.BaseDirectory);
            _productivityHotkeyService = new ProductivityHotkeyService();
            _translationEngineHub = new TranslationEngineHub();
            _ocrService = new WindowsOcrService();
            _ttsPlayer = new TtsAudioPlayer();
            _hardwareService.RestoreTodayTraffic(
                _settingsStore.Local.TrafficDay,
                _settingsStore.Local.TodayUploadBytes,
                _settingsStore.Local.TodayDownloadBytes);
            _releaseChecker = new GitHubGiteeReleaseChecker();
            _inAppUpdater = new InAppWindowsUpdater();

            ApplyCurrentUiTheme();
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplayHardwareChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            _spectrumWindow = new TaskbarSpectrumWindow();
            _monitorBarWindow = new TaskbarMonitorBarWindow();
            _brightnessOsdWindow = new BrightnessOsdWindow();
            _brightnessFlyoutWindow = new BrightnessFlyoutWindow(
                _settingsStore,
                _brightnessService,
                () => ShowSettingsWindow("Brightness"));
            _clipboardPanelWindow = new ClipboardPanelWindow(
                _settingsStore,
                _clipboardHistoryStore,
                _clipboardNativeService,
                _clipboardStackManager,
                () => ShowSettingsWindow("Clipboard"),
                () => _clipboardStackWindow?.ToggleVisibility(),
                () => _quickReplyWindow?.Toggle(ClipboardNativeService.CaptureForegroundWindow()));
            _clipboardStackWindow = new ClipboardStackWindow(
                _settingsStore,
                _clipboardStackManager,
                item => _ = PasteClipboardStackItemAsync(item));
            _quickReplyWindow = new QuickReplyWindow(
                _settingsStore,
                _clipboardNativeService,
                () => ShowSettingsWindow("Clipboard"));
            _translatePopupWindow = new TranslatePopupWindow(
                _settingsStore,
                _translationEngineHub,
                _translationHistoryStore,
                _clipboardNativeService,
                _ttsPlayer,
                subTab => ShowSettingsWindow("Translation", subTab),
                () => _ = RunSnipTranslateAsync());
            _ocrResultWindow = new OcrResultWindow(
                _settingsStore,
                _clipboardNativeService,
                text => _translatePopupWindow?.OpenAndTranslate(text, TranslateTriggerSource.Snip),
                () => _ = RunSnipOcrAsync(silent: false));
            _trayMenuWindow = new TrayMenuWindow();

            _brightnessService.BrightnessChanged += (_, displayName, level) =>
                Dispatcher.BeginInvoke(() =>
                {
                    if (_settingsStore is not null && _fullscreenDetector is not null)
                    {
                        _brightnessOsdWindow?.ShowLevel(
                            displayName,
                            level,
                            _settingsStore.Portable.DisplayBrightness.OsdMode,
                            _fullscreenDetector.IsFullscreenAppActive());
                    }

                    _brightnessFlyoutWindow?.RefreshIfVisible();
                    _settingsWindow?.RefreshBrightnessMonitors();
                });
            _brightnessService.DisplaysUpdated += _ =>
                Dispatcher.BeginInvoke(() =>
                {
                    _brightnessFlyoutWindow?.RefreshIfVisible();
                    _settingsWindow?.RefreshBrightnessMonitors();
                });
            _displayHotkeyService.HotkeyTriggered += normalizedKey =>
                Dispatcher.BeginInvoke(() => HandleDisplayHotkeyTriggered(normalizedKey));
            _trayWheelHook.WheelScrolled += direction =>
                Dispatcher.BeginInvoke(() => HandleBrightnessTrayWheel(direction));
            _clipboardNativeService.ClipboardCaptured += captured =>
                Dispatcher.BeginInvoke(() => HandleClipboardCaptured(captured));
            _productivityHotkeyService.ActionTriggered += action =>
                Dispatcher.BeginInvoke(() => HandleProductivityAction(action));

            _monitorBarWindow.LeftNeighborBoundsProvider = () => _spectrumWindow?.GetLeftTaskbarOccupiedBounds();
            _monitorBarWindow.ClickActionRequested += action =>
                Dispatcher.BeginInvoke(() => HandleMonitorBarClickAction(action));
            _themeSwitchService.ThemeSwitched += isLight =>
                Dispatcher.BeginInvoke(() => ShowBalloon("自动暗模式", isLight ? "已自动切换至浅色主题。" : "已自动切换至深色主题。"));

            _spectrumService.BandsUpdated += QueueSpectrumBands;
            _spectrumService.SilenceStateChanged += suspended =>
                Dispatcher.BeginInvoke(() => _spectrumWindow?.SetSilenceSuspended(suspended));

            ApplyAllSettings();
            StartTaskbarIconCenteringLoop();
            StartSamplingLoop();
            StartBrightnessAutomationLoop();
            StartAutomaticUpdateLoop();

            _settingsStore.SettingsChanged += OnSettingsChanged;
            InitializeTrayIcon();
            SyncBrightnessTrayIcon();
            if (_settingsStore.Portable.DisplayBrightness.Enabled)
            {
                _ = InitializeDisplaysOnStartupAsync();
            }

            if (!IsSilentAutostart(e.Args))
            {
                ShowSettingsWindow();
            }

            Dispatcher.BeginInvoke(() =>
            {
                _appliedPortable = null;
                ApplyAllSettings();
            }, DispatcherPriority.Loaded);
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

    private void ApplyCurrentUiTheme()
    {
        if (_themeSwitchService is null)
        {
            return;
        }

        var systemState = _themeSwitchService.ReadCurrentSystemState();
        var followMode = _settingsStore?.Portable.UiThemeFollowMode ?? MonitorThemeFollowMode.FollowAppMode;
        var isLight = followMode switch
        {
            MonitorThemeFollowMode.FollowWindowsMode => systemState.SystemUsesLightTheme,
            MonitorThemeFollowMode.FollowAppMode => systemState.AppsUseLightTheme,
            _ => false,
        };
        if (_isLightUiTheme == isLight)
        {
            return;
        }

        _isLightUiTheme = isLight;
        UiThemeManager.Apply(Resources, isLight);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            ApplyCurrentUiTheme();
            _monitorBarWindow?.RefreshTheme();
            _spectrumWindow?.RefreshTheme();
        }));
    }

    private static bool IsSilentAutostart(string[]? args) =>
        args is not null && args.Any(arg =>
            string.Equals(arg, RegistryStartupService.AutostartArgument, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(arg, "/autostart", StringComparison.OrdinalIgnoreCase));

    private static bool HasNoAutoElevateArg(string[]? args) =>
        args is not null && args.Any(arg =>
            string.Equals(arg, "--no-auto-elevate", StringComparison.OrdinalIgnoreCase));

    private static string BuildElevatedLaunchArguments(string[]? args)
    {
        var parts = new List<string>(3);
        if (IsSilentAutostart(args))
        {
            parts.Add(RegistryStartupService.AutostartArgument);
        }

        parts.Add("--no-auto-elevate");
        parts.Add("--elevated-restart");
        return string.Join(" ", parts);
    }

    private bool TryAcquireSingleInstanceMutex(string[]? args)
    {
        var waitForPrevious = args is not null && args.Any(arg =>
            string.Equals(arg, "--elevated-restart", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(arg, "--restart", StringComparison.OrdinalIgnoreCase));
        var attempts = waitForPrevious ? 25 : 1;
        for (var i = 0; i < attempts; i++)
        {
            var mutex = new Mutex(true, "AuraBarWin_SingleInstance_Mutex", out var isNewInstance);
            if (isNewInstance)
            {
                _singleInstanceMutex = mutex;
                return true;
            }

            mutex.Dispose();
            if (i < attempts - 1)
            {
                Thread.Sleep(150);
            }
        }

        return false;
    }

    private void QueueSpectrumBands(float[] bands)
    {
        Interlocked.Exchange(ref _pendingSpectrumBands, bands);
        if (Interlocked.Exchange(ref _spectrumRenderQueued, 1) == 0)
        {
            _ = Dispatcher.BeginInvoke(new Action(FlushSpectrumBands), DispatcherPriority.Normal);
        }
    }

    private void FlushSpectrumBands()
    {
        Interlocked.Exchange(ref _spectrumRenderQueued, 0);
        var bands = Interlocked.Exchange(ref _pendingSpectrumBands, null);
        if (bands is not null)
        {
            _spectrumWindow?.UpdateBands(bands);
        }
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
        var prevPortable = _appliedPortable;

        if (prevPortable is null || prevPortable.Language != nextPortable.Language)
        {
            ApplyLanguage(nextPortable.Language);
        }

        if (prevPortable is null || prevPortable.UiThemeFollowMode != nextPortable.UiThemeFollowMode)
        {
            ApplyCurrentUiTheme();
        }

        if (prevPortable is null || prevPortable.TaskbarAppearance != nextPortable.TaskbarAppearance)
        {
            _taskbarService?.Apply(nextPortable.TaskbarAppearance);
        }

        if (prevPortable is null || prevPortable.ThemeSwitch != nextPortable.ThemeSwitch)
        {
            _themeSwitchService?.Apply(nextPortable.ThemeSwitch, forceApply: prevPortable is not null);
        }

        if (prevPortable is null || prevPortable.AudioSpectrum != nextPortable.AudioSpectrum)
        {
            var showPeakHeightGuide = prevPortable is not null &&
                                      Math.Abs(prevPortable.AudioSpectrum.MaxHeight - nextPortable.AudioSpectrum.MaxHeight) >= 0.01;
            _spectrumWindow?.ApplySettings(nextPortable.AudioSpectrum);
            if (showPeakHeightGuide)
            {
                _spectrumWindow?.ShowPeakHeightGuide();
            }

            _spectrumService?.Configure(nextPortable.AudioSpectrum);
            _monitorBarWindow?.RepositionOnTaskbar();
        }

        if (prevPortable is null || prevPortable.TaskbarIcons != nextPortable.TaskbarIcons)
        {
            _taskbarIconCenteringService?.Apply(nextPortable.TaskbarIcons);
        }

        if (prevPortable is null || prevPortable.Clipboard != nextPortable.Clipboard || prevPortable.Translation != nextPortable.Translation)
        {
            _clipboardNativeService?.Configure(nextPortable.Clipboard);
            _productivityHotkeyService?.ApplySettings(nextPortable.Clipboard, nextPortable.Translation);
            if (_clipboardStackManager is not null && (prevPortable is null || prevPortable.Clipboard.StackReverseOrder != nextPortable.Clipboard.StackReverseOrder || prevPortable.Clipboard.StackLockItems != nextPortable.Clipboard.StackLockItems))
            {
                _clipboardStackManager.ReverseOrder = nextPortable.Clipboard.StackReverseOrder;
                _clipboardStackManager.IsLocked = nextPortable.Clipboard.StackLockItems;
                _clipboardStackWindow?.RefreshView();
            }

            if (prevPortable is not null &&
                (prevPortable.Clipboard.RetentionPeriod != nextPortable.Clipboard.RetentionPeriod ||
                 prevPortable.Clipboard.DiskSpaceLimitMb != nextPortable.Clipboard.DiskSpaceLimitMb ||
                 prevPortable.Clipboard.MaxHistoryCount != nextPortable.Clipboard.MaxHistoryCount))
            {
                _clipboardHistoryStore?.ApplyRetentionPolicy(nextPortable.Clipboard);
            }

            _clipboardPanelWindow?.RefreshIfVisible();
        }

        if (prevPortable is null || prevPortable.DisplayBrightness != nextPortable.DisplayBrightness)
        {
            _brightnessService?.Configure(nextPortable.DisplayBrightness);
            _displayHotkeyService?.ApplySettings(nextPortable.DisplayBrightness);
            SyncBrightnessTrayIcon();
            if (prevPortable is not null &&
                (prevPortable.DisplayBrightness.Enabled != nextPortable.DisplayBrightness.Enabled ||
                 prevPortable.DisplayBrightness.IgnoreVirtualDisplays != nextPortable.DisplayBrightness.IgnoreVirtualDisplays ||
                 prevPortable.DisplayBrightness.EnableDdcCiDisplays != nextPortable.DisplayBrightness.EnableDdcCiDisplays ||
                 prevPortable.DisplayBrightness.EnableWmiInternalDisplays != nextPortable.DisplayBrightness.EnableWmiInternalDisplays ||
                 prevPortable.DisplayBrightness.UseLegacyDdcDetection != nextPortable.DisplayBrightness.UseLegacyDdcDetection) &&
                nextPortable.DisplayBrightness.Enabled)
            {
                _ = _brightnessService?.RefreshDisplaysAsync(readCapabilities: true);
            }
        }

        if (prevPortable is null || prevPortable.MonitorBar != nextPortable.MonitorBar)
        {
            var monitorSettings = nextPortable.MonitorBar;
            _ = Task.Run(() =>
            {
                _hardwareService?.Configure(monitorSettings);
                var sensorsNeeded = monitorSettings.Enabled &&
                                    (monitorSettings.MonitorCpu || monitorSettings.MonitorGpu || monitorSettings.MonitorStorage || monitorSettings.MonitorMotherboard);
                _hardwareService?.SetSensorDriverEnabled(sensorsNeeded);
            });
            _monitorBarWindow?.ApplySettings(nextPortable.MonitorBar);
            if (_samplingTimer is not null)
            {
                _samplingTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(nextPortable.MonitorBar.SamplingIntervalMs, 200, 30000));
            }
        }

        _appliedPortable = nextPortable;
        RefreshTaskbarIcons();
    }

    private void StartTaskbarIconCenteringLoop()
    {
        _iconLayoutTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _iconLayoutTimer.Tick += (_, _) => SyncTaskbarLayout(animateMonitorBar: true);
        _iconLayoutTimer.Start();
        SyncTaskbarLayout(animateMonitorBar: false);
    }

    private void RefreshTaskbarIcons() => SyncTaskbarLayout(animateMonitorBar: false);

    private void SyncTaskbarLayout(bool animateMonitorBar)
    {
        if (_settingsStore is null)
        {
            return;
        }

        _monitorBarWindow?.RepositionOnTaskbar(animate: animateMonitorBar);
        ApplyVisualBalanceToSpectrum();

        if (_taskbarIconCenteringService is null)
        {
            return;
        }

        var obstacles = new List<TaskbarOverlayBounds>(2);
        if (_spectrumWindow?.GetNativeTaskbarOccupiedBounds() is { } spectrumBounds)
        {
            obstacles.Add(spectrumBounds);
        }

        if (_monitorBarWindow?.GetNativeTaskbarOccupiedBounds() is { } monitorBounds)
        {
            obstacles.Add(monitorBounds);
        }

        _taskbarIconCenteringService.Refresh(obstacles);
    }

    private void ApplyVisualBalanceToSpectrum()
    {
        if (_settingsStore is null || _spectrumWindow is null || _spectrumService is null)
        {
            return;
        }

        var iconSettings = _settingsStore.Portable.TaskbarIcons;
        var spectrumSettings = _settingsStore.Portable.AudioSpectrum;
        int? balancedBarCount = null;

        if (iconSettings.DynamicCentering &&
            iconSettings.KeepVisualCenter &&
            spectrumSettings.Enabled &&
            _spectrumWindow.TryGetLeftSpectrumBalanceAnchor(
                out var spectrumLeftDip,
                out var taskbarLeftDip,
                out var taskbarWidthDip,
                out var trayLeftDip))
        {
            var rightOccupiedLeftDip = trayLeftDip;
            if (_monitorBarWindow is not null &&
                _monitorBarWindow.TryGetPrimaryRightOccupiedLeftDip(out var monitorLeftDip))
            {
                rightOccupiedLeftDip = Math.Min(rightOccupiedLeftDip, monitorLeftDip);
            }

            balancedBarCount = TaskbarVisualBalancePolicy.ResolveBalancedBarCount(
                taskbarLeftDip,
                taskbarWidthDip,
                spectrumLeftDip,
                rightOccupiedLeftDip,
                spectrumSettings.BarWidth,
                spectrumSettings.BarGap,
                _taskbarIconCenteringService?.LastIconContentWidthDip ?? 0);
        }

        _spectrumWindow.SetDynamicBarCount(balancedBarCount);
        _spectrumService.SetDynamicBarCount(balancedBarCount);
    }

    private void StartSamplingLoop()
    {
        var intervalMs = Math.Clamp(_settingsStore?.Portable.MonitorBar.SamplingIntervalMs ?? 1000, 200, 30000);
        _samplingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(intervalMs) };
        _samplingTimer.Tick += (_, _) => SampleHardwareTick();
        _samplingTimer.Start();
        SampleHardwareTick();
    }

    private async void SampleHardwareTick()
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

        if (Interlocked.Exchange(ref _samplingInProgress, 1) != 0)
        {
            return;
        }

        try
        {
            _latestSnapshot = await Task.Run(() => _hardwareService.Sample(includePanelDetails: false));
            _hasHardwareSample = true;
            _monitorBarWindow?.UpdateSnapshot(_latestSnapshot);
            _settingsWindow?.UpdateHardwareSnapshot(_latestSnapshot);
            CheckThresholdAlerts(_latestSnapshot);
            PersistTodayTraffic();
        }
        catch
        {
        }
        finally
        {
            try
            {
                if (!_fullscreenDetector.IsFullscreenAppActive())
                {
                    _spectrumWindow?.KeepOnTopOfTaskbar();
                    _monitorBarWindow?.KeepOnTopOfTaskbar();
                    SyncTaskbarLayout(animateMonitorBar: true);
                }
            }
            catch
            {
            }

            Interlocked.Exchange(ref _samplingInProgress, 0);
        }
    }

    private void PersistTodayTraffic(bool force = false)
    {
        if (_settingsStore is null || !_hasHardwareSample || (!force && (DateTimeOffset.UtcNow - _lastTrafficPersistUtc).TotalMinutes < 1))
        {
            return;
        }

        _lastTrafficPersistUtc = DateTimeOffset.UtcNow;
        var snapshot = _latestSnapshot;
        _settingsStore.UpdateLocal(current => current with
        {
            TrafficDay = DateTime.Today.ToString("yyyy-MM-dd"),
            TodayUploadBytes = snapshot.TodayUploadBytes,
            TodayDownloadBytes = snapshot.TodayDownloadBytes,
        });
    }

    private void CheckThresholdAlerts(HardwareSnapshot snapshot)
    {
        if (_settingsStore is null)
        {
            return;
        }

        if ((DateTimeOffset.UtcNow - _lastAlertUtc).TotalMinutes < 5)
        {
            return;
        }

        var cfg = _settingsStore.Portable.MonitorBar;
        if (cfg.TodayTrafficAlertEnabled && snapshot.TodayUploadBytes + snapshot.TodayDownloadBytes >= cfg.TodayTrafficAlertThresholdMb * 1024.0 * 1024.0)
        {
            _lastAlertUtc = DateTimeOffset.UtcNow;
            ShowBalloon("今日流量提醒", $"今日已使用 {snapshot.FormatMetric(MetricKind.TodayTraffic, cfg).Text}，已达到设定阈值。");
            return;
        }

        if (cfg.CpuTempAlertEnabled && snapshot.CpuTemperatureC.HasValue && snapshot.CpuTemperatureC.Value >= cfg.CpuTempAlertThreshold)
        {
            _lastAlertUtc = DateTimeOffset.UtcNow;
            ShowBalloon("硬件温度提醒", $"CPU 当前温度 {snapshot.CpuTemperatureC.Value:0}°C，已超过阈值 {cfg.CpuTempAlertThreshold}°C。");
            return;
        }

        if (cfg.GpuTempAlertEnabled && snapshot.GpuTemperatureC.HasValue && snapshot.GpuTemperatureC.Value >= cfg.GpuTempAlertThreshold)
        {
            _lastAlertUtc = DateTimeOffset.UtcNow;
            ShowBalloon("硬件温度提醒", $"显卡当前温度 {snapshot.GpuTemperatureC.Value:0}°C，已超过阈值 {cfg.GpuTempAlertThreshold}°C。");
            return;
        }

        if (cfg.DiskTempAlertEnabled && snapshot.DiskTemperatureC.HasValue && snapshot.DiskTemperatureC.Value >= cfg.DiskTempAlertThreshold)
        {
            _lastAlertUtc = DateTimeOffset.UtcNow;
            ShowBalloon("硬盘温度提醒", $"硬盘当前温度 {snapshot.DiskTemperatureC.Value:0}°C，已超过阈值 {cfg.DiskTempAlertThreshold}°C。");
            return;
        }

        if (cfg.MotherboardTempAlertEnabled && snapshot.MotherboardTemperatureC.HasValue && snapshot.MotherboardTemperatureC.Value >= cfg.MotherboardTempAlertThreshold)
        {
            _lastAlertUtc = DateTimeOffset.UtcNow;
            ShowBalloon("主板温度提醒", $"主板当前温度 {snapshot.MotherboardTemperatureC.Value:0}°C，已超过阈值 {cfg.MotherboardTempAlertThreshold}°C。");
            return;
        }

        if (cfg.MemoryAlertEnabled && snapshot.MemoryUsagePercent >= cfg.MemoryAlertThreshold)
        {
            _lastAlertUtc = DateTimeOffset.UtcNow;
            ShowBalloon("内存占用提醒", $"当前内存占用 {snapshot.MemoryUsagePercent:0}%，已超过阈值 {cfg.MemoryAlertThreshold}%。");
        }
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

        var channels = await _releaseChecker.FetchLatestReleasesAsync();
        var release = SelectPreferredUpdate(channels);
        if (release is null)
        {
            if (channels.Any(channel => channel.Release is not null))
            {
                _settingsStore.UpdateLocal(c => c with { LastAutomaticUpdateCheckUtc = now });
            }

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
            ShowUpdatePromptWindow(release, isAutomatic: true, channels);
        }
    }

    public void ShowUpdatePromptWindow(
        UpdateReleaseInfo release,
        bool isAutomatic,
        IReadOnlyList<UpdateChannelCheckResult>? channels = null)
    {
        var window = EnsureUpdateWindow();
        if (window is null)
        {
            return;
        }

        if (window.IsInstalling)
        {
            return;
        }

        window.ShowUpdateAvailable(release, isAutomatic, channels);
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

        if (window.IsInstalling)
        {
            window.Show();
            window.Activate();
            return;
        }

        using var cts = new CancellationTokenSource();
        window.ShowChecking(cts);
        window.Show();
        window.Activate();

        try
        {
            var channels = await _releaseChecker.FetchLatestReleasesAsync(cts.Token);
            if (!window.IsLoaded || window.IsInstalling)
            {
                return;
            }

            var release = SelectPreferredUpdate(channels);
            var knownRelease = release
                               ?? channels.FirstOrDefault(channel => channel.SourceName == "Gitee" && channel.Release is not null)?.Release
                               ?? channels.FirstOrDefault(channel => channel.Release is not null)?.Release;
            if (knownRelease is null)
            {
                var details = string.Join("；", channels.Select(channel =>
                    $"{channel.SourceName}: {channel.ErrorMessage ?? "没有可更新版本"}"));
                window.ShowFailed("检查更新失败", details, allowRetry: false);
                return;
            }

            if (release is null)
            {
                window.ShowUpToDate(knownRelease, channels);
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
                window.ShowUpdateAvailable(release, isAutomatic: false, channels);
            }
            else
            {
                window.ShowUpToDate(knownRelease, channels);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            window.CompleteChecking(cts);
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
            isAdministrator: _optimizerService?.IsAdministrator() == true,
            defaultRunAsAdministrator: _settingsStore.Local.RunAsAdministratorByDefault,
            onSetDefaultRunAsAdministrator: enabled =>
            {
                RegistryStartupService.WriteInstallerPreferAdmin(enabled);
                _settingsStore.UpdateLocal(c => c with { RunAsAdministratorByDefault = enabled });
            },
            onSkipVersion: skipped => _settingsStore.UpdateLocal(c => c with { SkippedUpdateVersion = skipped }),
            onRequestShutdownForRestart: () => Dispatcher.Invoke(Shutdown));
        _updateWindow.Closed += (_, _) => _updateWindow = null;
        return _updateWindow;
    }

    private static UpdateReleaseInfo? SelectPreferredUpdate(IEnumerable<UpdateChannelCheckResult> channels)
    {
        return channels
            .Where(channel => channel.Release is not null &&
                              UpdateCheckPolicy.IsNewerVersion(AppMetadata.Version, channel.Release.Version))
            .OrderBy(channel => channel.SourceName == "Gitee" ? 0 : 1)
            .Select(channel => channel.Release)
            .FirstOrDefault();
    }

    private void InitializeTrayIcon()
    {
        var isAdmin = _optimizerService?.IsAdministrator() == true;
        _trayIcon = new Forms.NotifyIcon
        {
            Icon = LoadAppTrayIcon(),
            Text = isAdmin
                ? $"{AppMetadata.AppName} v{AppMetadata.Version}"
                : $"{AppMetadata.AppName} v{AppMetadata.Version} (非管理员，部分功能受限)",
            Visible = true,
        };

        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
            {
                ShowSettingsWindow();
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
            case TrayRightClickAction.ShowContextMenu:
                ShowMainTrayMenu();
                break;
            case TrayRightClickAction.OpenSettings:
                ShowSettingsWindow();
                break;
            case TrayRightClickAction.OpenBrightnessFlyout:
                _brightnessFlyoutWindow?.ToggleNearTray();
                break;
            case TrayRightClickAction.OpenClipboardPanel:
                _clipboardPanelWindow?.TogglePanel(ClipboardNativeService.CaptureForegroundWindow());
                break;
            case TrayRightClickAction.OpenTranslateWindow:
                _translatePopupWindow?.OpenAndTranslate(null, TranslateTriggerSource.Input);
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

    private async Task InitializeDisplaysOnStartupAsync()
    {
        if (_brightnessService is null || _settingsStore is null)
        {
            return;
        }

        try
        {
            await _brightnessService.RefreshDisplaysAsync(readCapabilities: true);
            var settings = _settingsStore.Portable.DisplayBrightness;
            if (settings.Enabled && settings.ScheduleEnabled && settings.ApplyScheduleOnStartup)
            {
                Dispatcher.Invoke(() => ApplyScheduledBrightnessIfDue(force: true));
            }
        }
        catch
        {
        }
    }

    private void OnDisplayHardwareChanged(object? sender, EventArgs e)
    {
        if (_settingsStore is null || _brightnessService is null || !_settingsStore.Portable.DisplayBrightness.Enabled)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(1200).ConfigureAwait(false);
            await _brightnessService.RefreshDisplaysAsync(readCapabilities: true).ConfigureAwait(false);
            _brightnessService.ApplyKnownBrightnessToAll();
        });
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume ||
            _settingsStore is null ||
            _brightnessService is null ||
            !_settingsStore.Portable.DisplayBrightness.Enabled ||
            !_settingsStore.Portable.DisplayBrightness.MonitorPowerStateDetection)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(2500).ConfigureAwait(false);
            await _brightnessService.RefreshDisplaysAsync(readCapabilities: false).ConfigureAwait(false);
            _brightnessService.ApplyKnownBrightnessToAll();
        });
    }

    private void HandleDisplayHotkeyTriggered(string normalizedKey)
    {
        if (_settingsStore is null || _brightnessService is null)
        {
            return;
        }

        var settings = _settingsStore.Portable.DisplayBrightness;
        if (!settings.Enabled)
        {
            return;
        }

        var matchingRules = settings.Hotkeys
            .Where(rule => rule.Enabled &&
                           string.Equals(HotkeyStringParser.Normalize(rule.Hotkey), normalizedKey, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matchingRules.Count == 0)
        {
            return;
        }

        var displays = _brightnessService.GetCachedDisplays(includeHidden: false);
        if (displays.Count == 0)
        {
            _ = _brightnessService.RefreshDisplaysAsync(readCapabilities: true);
            return;
        }

        foreach (var rule in matchingRules)
        {
            var targets = ResolveHotkeyTargets(rule, settings, displays);
            if (targets.Count == 0)
            {
                continue;
            }

            if (rule.ActionKind == BrightnessHotkeyActionKind.TurnOffDisplays)
            {
                _brightnessService.TurnOffDisplays(
                    settings.PowerOffBehavior,
                    rule.AllMonitors ? null : targets[0].MonitorKey);
                continue;
            }

            if (rule.ActionKind == BrightnessHotkeyActionKind.SetInputSource)
            {
                var inputVal = (byte)Math.Clamp(rule.Value, 0, 255);
                foreach (var target in targets)
                {
                    _brightnessService.SetInputSource(target.MonitorKey, inputVal);
                }

                continue;
            }

            var lastUpdatedName = string.Empty;
            var lastUpdatedVal = 0;
            foreach (var target in targets)
            {
                switch (rule.TargetMetric)
                {
                    case BrightnessHotkeyTargetMetric.Contrast:
                    {
                        var next = rule.ActionKind == BrightnessHotkeyActionKind.SetValue
                            ? rule.Value
                            : _brightnessService.GetCurrentContrast(target.MonitorKey) + rule.Value;
                        _brightnessService.SetContrast(target.MonitorKey, next);
                        lastUpdatedVal = Math.Clamp(next, 0, 100);
                        lastUpdatedName = $"{_brightnessService.ResolveDisplayName(target)} · 对比度";
                        break;
                    }
                    case BrightnessHotkeyTargetMetric.Volume:
                    {
                        var next = rule.ActionKind == BrightnessHotkeyActionKind.SetValue
                            ? rule.Value
                            : _brightnessService.GetCurrentVolume(target.MonitorKey) + rule.Value;
                        _brightnessService.SetVolume(target.MonitorKey, next);
                        lastUpdatedVal = Math.Clamp(next, 0, 100);
                        lastUpdatedName = $"{_brightnessService.ResolveDisplayName(target)} · 音量";
                        break;
                    }
                    default:
                    {
                        var next = rule.ActionKind == BrightnessHotkeyActionKind.SetValue
                            ? _brightnessService.SetBrightness(target.MonitorKey, rule.Value, notifyOsd: false)
                            : _brightnessService.AdjustBrightness(target.MonitorKey, rule.Value, notifyOsd: false);
                        lastUpdatedVal = next;
                        lastUpdatedName = targets.Count == 1
                            ? _brightnessService.ResolveDisplayName(target)
                            : $"所有显示器 ({targets.Count})";
                        break;
                    }
                }
            }

            if (!string.IsNullOrEmpty(lastUpdatedName) && _fullscreenDetector is not null)
            {
                _brightnessOsdWindow?.ShowLevel(
                    lastUpdatedName,
                    lastUpdatedVal,
                    settings.OsdMode,
                    _fullscreenDetector.IsFullscreenAppActive());
                _brightnessFlyoutWindow?.RefreshIfVisible();
                _settingsWindow?.RefreshBrightnessMonitors();
            }
        }
    }

    private static List<DisplayMonitorInfo> ResolveHotkeyTargets(
        BrightnessHotkeyRule rule,
        DisplayBrightnessSettings settings,
        IReadOnlyList<DisplayMonitorInfo> visibleDisplays)
    {
        if (rule.AllMonitors || settings.SyncAllMonitors || !settings.SeparateHotkeyMonitorControl || string.IsNullOrWhiteSpace(rule.TargetMonitorKey))
        {
            return visibleDisplays.ToList();
        }

        return visibleDisplays
            .Where(d => string.Equals(d.MonitorKey, rule.TargetMonitorKey, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void HandleBrightnessTrayWheel(int direction)
    {
        if (_settingsStore is null || _brightnessService is null)
        {
            return;
        }

        var settings = _settingsStore.Portable.DisplayBrightness;
        if (!settings.Enabled || !settings.ShowDedicatedTrayIcon || !settings.TrayWheelEnabled)
        {
            return;
        }

        var effectiveDir = settings.TrayWheelInvert ? -direction : direction;
        var delta = effectiveDir * Math.Clamp(settings.TrayWheelStep, 1, 20);
        _brightnessService.AdjustAllDisplays(delta, notifyOsd: true);
    }

    private void ShowMainTrayMenu()
    {
        var previousHwnd = ClipboardNativeService.CaptureForegroundWindow();
        _trayMenuWindow?.ShowAtCursor(
        [
            TrayMenuEntry.Item("历史剪贴板", () => _clipboardPanelWindow?.TogglePanel(previousHwnd)),
            TrayMenuEntry.Item("打开翻译弹窗", () => _translatePopupWindow?.OpenAndTranslate(null, TranslateTriggerSource.Input)),
            TrayMenuEntry.Item("截图翻译", () => _ = RunSnipTranslateAsync()),
            TrayMenuEntry.Item("截图识别 (OCR)", () => _ = RunSnipOcrAsync(silent: false)),
            TrayMenuEntry.Separator(),
            TrayMenuEntry.Item("检查更新", () => _ = RunManualUpdateCheckAsync()),
            TrayMenuEntry.Item("打开设置", () => ShowSettingsWindow()),
            TrayMenuEntry.Separator(),
            TrayMenuEntry.Item("重启程序", RestartApplication),
            TrayMenuEntry.Item("退出程序", () => Shutdown()),
        ]);
    }

    private void ShowMonitorContextMenu()
    {
        var previousHwnd = ClipboardNativeService.CaptureForegroundWindow();
        _trayMenuWindow?.ShowAtCursor(
        [
            TrayMenuEntry.Item("历史剪贴板", () => _clipboardPanelWindow?.TogglePanel(previousHwnd)),
            TrayMenuEntry.Item("打开翻译弹窗", () => _translatePopupWindow?.OpenAndTranslate(null, TranslateTriggerSource.Input)),
            TrayMenuEntry.Item("截图翻译", () => _ = RunSnipTranslateAsync()),
            TrayMenuEntry.Item("截图识别 (OCR)", () => _ = RunSnipOcrAsync(silent: false)),
            TrayMenuEntry.Item("亮度调节面板", () => _brightnessFlyoutWindow?.ToggleNearTray()),
            TrayMenuEntry.Separator(),
            TrayMenuEntry.Item("打开设置中心", () => ShowSettingsWindow()),
            TrayMenuEntry.Item("监控条设置", () => ShowSettingsWindow("Monitor")),
            TrayMenuEntry.Item("任务管理器", OpenTaskManager),
            TrayMenuEntry.Separator(),
            TrayMenuEntry.Item("检查更新", () => _ = RunManualUpdateCheckAsync()),
            TrayMenuEntry.Item("重启程序", RestartApplication),
            TrayMenuEntry.Item("退出程序", () => Shutdown()),
        ]);
    }

    private void HandleMonitorBarClickAction(MonitorBarClickAction action)
    {
        if (_settingsStore is null || action == MonitorBarClickAction.None)
        {
            return;
        }

        if (action == MonitorBarClickAction.ShowContextMenu)
        {
            if (_trayMenuWindow?.IsVisible == true)
            {
                _trayMenuWindow.Hide();
            }
            else
            {
                ShowMonitorContextMenu();
            }

            return;
        }

        if (_trayMenuWindow?.IsVisible == true)
        {
            _trayMenuWindow.Hide();
        }

        switch (action)
        {
            case MonitorBarClickAction.OpenSettings:
                ShowSettingsWindow();
                break;
            case MonitorBarClickAction.OpenMonitorSettings:
                ShowSettingsWindow("Monitor");
                break;
            case MonitorBarClickAction.OpenBrightnessPopup:
                _brightnessFlyoutWindow?.ToggleNearTray();
                break;
            case MonitorBarClickAction.OpenClipboardPanel:
                _clipboardPanelWindow?.TogglePanel(ClipboardNativeService.CaptureForegroundWindow());
                break;
            case MonitorBarClickAction.OpenTranslateWindow:
                _translatePopupWindow?.OpenAndTranslate(null, TranslateTriggerSource.Input);
                break;
            case MonitorBarClickAction.SnipTranslate:
                _ = RunSnipTranslateAsync();
                break;
            case MonitorBarClickAction.SnipOcr:
                _ = RunSnipOcrAsync(silent: false);
                break;
            case MonitorBarClickAction.OpenTaskManager:
                OpenTaskManager();
                break;
            case MonitorBarClickAction.ToggleSpectrum:
                _settingsStore.UpdatePortable(current => current with
                {
                    AudioSpectrum = current.AudioSpectrum with { Enabled = !current.AudioSpectrum.Enabled },
                });
                break;
            case MonitorBarClickAction.ToggleDarkMode:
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

    private static void OpenTaskManager()
    {
        try
        {
            Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true });
        }
        catch
        {
        }
    }

    private void RestartApplication()
    {
        var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            ShowBalloon("重启失败", "未能定位当前程序路径。");
            return;
        }

        try
        {
            _singleInstanceMutex?.ReleaseMutex();
        }
        catch
        {
        }

        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "--restart",
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? Environment.CurrentDirectory,
                UseShellExecute = true,
            };
            var started = Process.Start(startInfo);
            if (started is null)
            {
                throw new InvalidOperationException("未能启动新的程序实例。");
            }

            Shutdown();
        }
        catch (Exception ex)
        {
            _singleInstanceMutex = new Mutex(true, "AuraBarWin_SingleInstance_Mutex", out _);
            ShowBalloon("重启失败", ex.Message);
        }
    }

    private void HandleClipboardCaptured(ClipboardItem captured)
    {
        if (_settingsStore is null || _clipboardHistoryStore is null)
        {
            return;
        }

        var saved = _clipboardHistoryStore.AddOrBump(captured, _settingsStore.Portable.Clipboard);
        if (_clipboardStackManager?.IsActive == true)
        {
            _clipboardStackManager.Enqueue(saved);
        }
    }

    private void HandleProductivityAction(ProductivityAction action)
    {
        var foreground = ClipboardNativeService.CaptureForegroundWindow();
        switch (action)
        {
            case ProductivityAction.ClipboardTogglePanel:
                _clipboardPanelWindow?.TogglePanel(foreground);
                break;
            case ProductivityAction.ClipboardToggleStack:
                _clipboardStackWindow?.ToggleVisibility();
                break;
            case ProductivityAction.ClipboardStackSinglePaste:
                _ = PasteNextFromClipboardStackAsync(foreground);
                break;
            case ProductivityAction.ClipboardToggleQuickReply:
                _quickReplyWindow?.Toggle(foreground);
                break;
            case ProductivityAction.TranslateSelection:
                _ = RunSelectionTranslateAsync();
                break;
            case ProductivityAction.TranslateSnip:
                _ = RunSnipTranslateAsync();
                break;
            case ProductivityAction.TranslateInput:
                _translatePopupWindow?.OpenAndTranslate(null, TranslateTriggerSource.Input);
                break;
            case ProductivityAction.OcrSnip:
                _ = RunSnipOcrAsync(silent: false);
                break;
            case ProductivityAction.OcrSilent:
                _ = RunSnipOcrAsync(silent: true);
                break;
        }
    }

    private async Task PasteNextFromClipboardStackAsync(IntPtr targetHwnd)
    {
        if (_clipboardStackManager is null || _clipboardNativeService is null || _settingsStore is null)
        {
            return;
        }

        var next = _clipboardStackManager.TakeNext();
        if (next is null)
        {
            return;
        }

        var cfg = _settingsStore.Portable.Clipboard;
        _clipboardNativeService.WriteItemToClipboard(next, plainTextOnly: cfg.PasteAsPlainTextByDefault);
        if (cfg.EnableSoundEffect)
        {
            ClipboardNativeService.PlayCopyFeedbackSound();
        }

        await ClipboardNativeService.RestoreFocusAndPasteAsync(targetHwnd, cfg.PasteRestoreDelayMs);
    }

    private async Task PasteClipboardStackItemAsync(ClipboardItem item)
    {
        if (_clipboardNativeService is null || _settingsStore is null)
        {
            return;
        }

        var targetHwnd = ClipboardNativeService.CaptureForegroundWindow();
        var cfg = _settingsStore.Portable.Clipboard;
        _clipboardNativeService.WriteItemToClipboard(item, plainTextOnly: cfg.PasteAsPlainTextByDefault);
        if (cfg.EnableSoundEffect)
        {
            ClipboardNativeService.PlayCopyFeedbackSound();
        }

        await ClipboardNativeService.RestoreFocusAndPasteAsync(targetHwnd, cfg.PasteRestoreDelayMs);
    }

    private async Task RunSelectionTranslateAsync()
    {
        if (_clipboardNativeService is null || _translatePopupWindow is null)
        {
            return;
        }

        var selected = await _clipboardNativeService.CaptureSelectedTextViaClipboardAsync();
        _translatePopupWindow.OpenAndTranslate(selected, TranslateTriggerSource.Selection);
    }

    private async Task RunSnipTranslateAsync()
    {
        if (_ocrService is null || _settingsStore is null || _translatePopupWindow is null)
        {
            return;
        }

        await Task.Delay(80);
        var snip = new ScreenSnipOverlayWindow("截图翻译");
        var capturedPng = await snip.CaptureAsync();
        if (capturedPng is null)
        {
            return;
        }

        var activeOcr = _settingsStore.Portable.Translation.OcrServices.FirstOrDefault(s => s.Enabled)?.Name ?? "OCR";
        _translatePopupWindow.OpenPendingStatus("正在识别截图文字...", $"当前 OCR 引擎：{activeOcr}");

        var ocrResult = await _ocrService.RecognizeAsync(capturedPng, _settingsStore.Portable.Translation);
        if (ocrResult.Success && !string.IsNullOrWhiteSpace(ocrResult.FormattedText))
        {
            _translatePopupWindow.OpenAndTranslate(ocrResult.FormattedText, TranslateTriggerSource.Snip);
        }
        else
        {
            _translatePopupWindow.ShowStatusError(
                ocrResult.Success ? "截图区域未识别到文字" : $"截图 OCR 识别失败（{ocrResult.ProviderName}）",
                ocrResult.ErrorMessage ?? "可以放大截图区域重试，或在「翻译与 OCR → OCR 文本识别」切换更高精度的在线/大模型 OCR 服务。",
                offerOcrSettings: true);
        }
    }

    private async Task RunSnipOcrAsync(bool silent)
    {
        if (_ocrService is null || _settingsStore is null || _clipboardNativeService is null || _ocrResultWindow is null)
        {
            return;
        }

        await Task.Delay(80);
        var snip = new ScreenSnipOverlayWindow(silent ? "静默截图 OCR" : "截图 OCR");
        var capturedPng = await snip.CaptureAsync();
        if (capturedPng is null)
        {
            return;
        }

        var ocrResult = await _ocrService.RecognizeAsync(capturedPng, _settingsStore.Portable.Translation);
        if (silent)
        {
            if (ocrResult.Success && !string.IsNullOrWhiteSpace(ocrResult.FormattedText))
            {
                _clipboardNativeService.WritePlainTextSilent(ocrResult.FormattedText);
                ShowBalloon("静默 OCR 完成", $"已复制 {ocrResult.FormattedText.Length} 字到剪贴板。");
            }
            else
            {
                ShowBalloon("静默 OCR 失败", ocrResult.ErrorMessage ?? "未识别到文字。");
            }

            return;
        }

        _ocrResultWindow.ShowResult(capturedPng, ocrResult);
    }

    private void ShowBrightnessTrayMenu()
    {
        _trayMenuWindow?.ShowAtCursor(
        [
            TrayMenuEntry.Item("刷新显示器列表", () =>
            {
                if (_brightnessService is not null)
                {
                    _ = _brightnessService.RefreshDisplaysAsync(readCapabilities: true);
                }
            }),
            TrayMenuEntry.Item("打开设置", () => ShowSettingsWindow("Brightness")),
            TrayMenuEntry.Separator(),
            TrayMenuEntry.Item("重启程序", RestartApplication),
            TrayMenuEntry.Item("退出程序", () => Shutdown()),
        ]);
    }

    private void SyncBrightnessTrayIcon()
    {
        if (_settingsStore is null)
        {
            return;
        }

        var settings = _settingsStore.Portable.DisplayBrightness;
        var showDedicated = settings.Enabled && settings.ShowDedicatedTrayIcon;

        if (showDedicated)
        {
            if (_brightnessTrayIcon is null)
            {
                _brightnessTrayIcon = new Forms.NotifyIcon
                {
                    Icon = CreateBrightnessTrayIcon(),
                    Text = "显示器亮度 (AuraBarWin)",
                    Visible = true,
                };
                _brightnessTrayIcon.MouseClick += (_, args) =>
                {
                    if (args.Button == Forms.MouseButtons.Left)
                    {
                        _brightnessFlyoutWindow?.ToggleNearTray();
                    }
                    else if (args.Button == Forms.MouseButtons.Right)
                    {
                        ShowBrightnessTrayMenu();
                    }
                };
            }
            else
            {
                _brightnessTrayIcon.Visible = true;
            }

            _trayWheelHook?.SetActive(settings.TrayWheelEnabled, IsCursorInPrimaryTrayArea);
        }
        else
        {
            _trayWheelHook?.SetActive(false, null);
            if (_brightnessTrayIcon is not null)
            {
                _brightnessTrayIcon.Visible = false;
                _brightnessTrayIcon.Dispose();
                _brightnessTrayIcon = null;
            }
        }
    }

    private static bool IsCursorInPrimaryTrayArea((int X, int Y) point)
    {
        if (!AuraBarWin.Native.Win32.TaskbarInterop.TryGetPrimaryTaskbarLayout(out _, out _, out var tray) ||
            tray.Width <= 0 ||
            tray.Height <= 0)
        {
            return false;
        }

        return point.X >= tray.Left && point.X <= tray.Right && point.Y >= tray.Top && point.Y <= tray.Bottom;
    }

    private static Icon CreateBrightnessTrayIcon()
    {
        try
        {
            using var bitmap = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using var pen = new Pen(Color.White, 2.2f);
                using var brush = new SolidBrush(Color.White);
                g.FillEllipse(brush, 10, 10, 12, 12);
                for (var i = 0; i < 8; i++)
                {
                    var angle = i * Math.PI / 4.0;
                    var x1 = 16 + (float)(Math.Cos(angle) * 9.5);
                    var y1 = 16 + (float)(Math.Sin(angle) * 9.5);
                    var x2 = 16 + (float)(Math.Cos(angle) * 14.0);
                    var y2 = 16 + (float)(Math.Sin(angle) * 14.0);
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
            }

            var hIcon = bitmap.GetHicon();
            return Icon.FromHandle(hIcon);
        }
        catch
        {
            return LoadAppTrayIcon();
        }
    }

    private void StartBrightnessAutomationLoop()
    {
        _brightnessAutomationTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _brightnessAutomationTimer.Tick += (_, _) => RunBrightnessAutomationTick();
        _brightnessAutomationTimer.Start();
    }

    private void RunBrightnessAutomationTick()
    {
        if (_settingsStore is null || _brightnessService is null || _fullscreenDetector is null)
        {
            return;
        }

        var settings = _settingsStore.Portable.DisplayBrightness;
        if (!settings.Enabled)
        {
            return;
        }

        if (settings.IdleDimEnabled)
        {
            var idleThresholdSec = Math.Max(10, settings.IdleMinutes * 60 + settings.IdleSeconds);
            var idleSec = WindowsDisplayBrightnessService.GetSystemIdleSeconds();
            if (_isIdleDimmed && idleSec < 2.0)
            {
                _isIdleDimmed = false;
                foreach (var (key, saved) in _preIdleDimBrightness)
                {
                    _brightnessService.SetBrightness(key, saved, notifyOsd: false);
                }

                _preIdleDimBrightness.Clear();
            }
            else if (!_isIdleDimmed && idleSec >= idleThresholdSec)
            {
                var blockedByFullscreen = settings.DisableIdleDimInFullscreen && _fullscreenDetector.IsFullscreenAppActive();
                var blockedByMedia = settings.DisableIdleDimDuringMedia && WindowsDisplayBrightnessService.IsAnyAudioSessionPlaying();
                if (!blockedByFullscreen && !blockedByMedia)
                {
                    _preIdleDimBrightness.Clear();
                    foreach (var display in _brightnessService.GetCachedDisplays(includeHidden: false))
                    {
                        var cfg = settings.Monitors.FirstOrDefault(m => string.Equals(m.MonitorKey, display.MonitorKey, StringComparison.OrdinalIgnoreCase));
                        if (cfg?.SkipAutoApply == true)
                        {
                            continue;
                        }

                        var current = _brightnessService.GetCurrentBrightness(display.MonitorKey);
                        _preIdleDimBrightness[display.MonitorKey] = current;
                        if (current > settings.IdleDimBrightnessPercent)
                        {
                            _brightnessService.SetBrightness(display.MonitorKey, settings.IdleDimBrightnessPercent, notifyOsd: false);
                        }
                    }

                    _isIdleDimmed = _preIdleDimBrightness.Count > 0;
                }
            }
        }
        else if (_isIdleDimmed)
        {
            _isIdleDimmed = false;
            _preIdleDimBrightness.Clear();
        }

        if (!_isIdleDimmed && settings.ScheduleEnabled)
        {
            ApplyScheduledBrightnessIfDue(force: false);
        }
    }

    private void ApplyScheduledBrightnessIfDue(bool force)
    {
        if (_settingsStore is null || _brightnessService is null)
        {
            return;
        }

        var settings = _settingsStore.Portable.DisplayBrightness;
        var themeSettings = _settingsStore.Portable.ThemeSwitch;
        var now = DateTime.Now;
        foreach (var display in _brightnessService.GetCachedDisplays(includeHidden: false))
        {
            var target = BrightnessSchedulePolicy.ResolveTargetBrightness(settings, themeSettings, now, display.MonitorKey);
            if (!target.HasValue)
            {
                continue;
            }

            if (force ||
                !_lastScheduledBrightness.TryGetValue(display.MonitorKey, out var prev) ||
                prev != target.Value)
            {
                _lastScheduledBrightness[display.MonitorKey] = target.Value;
                _brightnessService.SetBrightness(display.MonitorKey, target.Value, notifyOsd: false);
            }
        }
    }

    private void ShowSettingsWindow(string? pageId = null, string? subTab = null)
    {
        if (_settingsStore is null || _fullscreenDetector is null || _releaseChecker is null || _optimizerService is null || _themeSwitchService is null || _brightnessService is null ||
            _clipboardHistoryStore is null || _translationHistoryStore is null || _translationEngineHub is null || _ocrService is null)
        {
            return;
        }

        ApplyCurrentUiTheme();
        if (_settingsWindow is null || !_settingsWindow.IsLoaded)
        {
            _settingsWindow = new SettingsWindow(
                _settingsStore,
                _fullscreenDetector,
                _releaseChecker,
                _optimizerService,
                _themeSwitchService,
                _brightnessService,
                _displayHotkeyService!,
                _productivityHotkeyService!,
                () => _brightnessFlyoutWindow?.ToggleNearTray(),
                () => _latestSnapshot,
                () => _spectrumWindow?.DynamicBarCountOverride,
                _clipboardHistoryStore,
                _translationHistoryStore,
                _translationEngineHub,
                _ocrService,
                () => _clipboardPanelWindow?.TogglePanel(ClipboardNativeService.CaptureForegroundWindow()),
                () => _clipboardStackWindow?.ToggleVisibility(),
                () => _quickReplyWindow?.Toggle(ClipboardNativeService.CaptureForegroundWindow()),
                () => _translatePopupWindow?.OpenAndTranslate(null, TranslateTriggerSource.Input),
                text => _translatePopupWindow?.OpenAndTranslate(text, TranslateTriggerSource.History),
                () => _ = RunSnipTranslateAsync(),
                () => _ = RunSnipOcrAsync(silent: false));
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.ExplorerRestarted += HandleExplorerRestarted;
            _settingsWindow.Show();
            if (pageId == "Translation" && !string.IsNullOrWhiteSpace(subTab))
            {
                _settingsWindow.NavigateToTranslationSubTab(subTab);
            }
            else if (!string.IsNullOrWhiteSpace(pageId))
            {
                _settingsWindow.NavigateToExternal(pageId);
            }

            return;
        }

        if (pageId == "Translation" && !string.IsNullOrWhiteSpace(subTab))
        {
            _settingsWindow.NavigateToTranslationSubTab(subTab);
        }
        else if (!string.IsNullOrWhiteSpace(pageId))
        {
            _settingsWindow.NavigateToExternal(pageId);
        }

        _settingsWindow.Activate();
    }

    private void HandleExplorerRestarted()
    {
        ScheduleExplorerRecovery(1500);
        ScheduleExplorerRecovery(4000);
    }

    private void ScheduleExplorerRecovery(int delayMs)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delayMs) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_settingsStore is null)
            {
                return;
            }

            var portable = _settingsStore.Portable;
            _taskbarService?.Apply(portable.TaskbarAppearance);
            _spectrumWindow?.ApplySettings(portable.AudioSpectrum);
            _monitorBarWindow?.ApplySettings(portable.MonitorBar);
            _taskbarIconCenteringService?.Restore();
            RefreshTaskbarIcons();
        };
        timer.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplayHardwareChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        PersistTodayTraffic(force: true);
        _samplingTimer?.Stop();
        _autoUpdateTimer?.Stop();
        _iconLayoutTimer?.Stop();
        _brightnessAutomationTimer?.Stop();
        _taskbarIconCenteringService?.Dispose();
        _trayWheelHook?.Dispose();
        _displayHotkeyService?.Dispose();
        _productivityHotkeyService?.Dispose();
        _clipboardNativeService?.Dispose();
        _ttsPlayer?.Stop();
        _brightnessService?.Dispose();
        _brightnessOsdWindow?.Close();
        _brightnessFlyoutWindow?.Close();
        _clipboardPanelWindow?.Close();
        _clipboardStackWindow?.Close();
        _quickReplyWindow?.Close();
        _translatePopupWindow?.Close();
        _ocrResultWindow?.Close();
        _trayMenuWindow?.Close();
        _spectrumWindow?.Close();
        _monitorBarWindow?.Close();
        _spectrumService?.Dispose();
        _hardwareService?.Dispose();
        _themeSwitchService?.Dispose();
        _taskbarService?.Dispose();
        if (_brightnessTrayIcon is not null)
        {
            _brightnessTrayIcon.Visible = false;
            _brightnessTrayIcon.Dispose();
        }

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }

        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
