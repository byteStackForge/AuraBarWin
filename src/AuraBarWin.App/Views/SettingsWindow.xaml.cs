using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AuraBarWin.App.Services;
using AuraBarWin.Core;
using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Translation;
using AuraBarWin.Native.Services;
using Forms = System.Windows.Forms;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow : Window
{
    private sealed class DynamicRuleEditor
    {
        public required System.Windows.Controls.CheckBox EnabledToggle { get; init; }
        public required ComboBox ModeCombo { get; init; }
        public required TextBox ColorBox { get; init; }
        public required Slider OpacitySlider { get; init; }
        public required TextBlock OpacityText { get; init; }
    }

    private sealed record SliderAdjustmentOptions(string Key, double DefaultStep);

    private readonly AppSettingsStore _store;
    private readonly IFullscreenDetector _fullscreenDetector;
    private readonly GitHubGiteeReleaseChecker _releaseChecker;
    private readonly Win10SystemOptimizerService _optimizerService;
    private readonly WindowsThemeSwitchService _themeSwitchService;
    private readonly WindowsDisplayBrightnessService _brightnessService;
    private readonly DisplayHotkeyService _displayHotkeyService;
    private readonly ProductivityHotkeyService _productivityHotkeyService;
    private readonly Action _toggleBrightnessFlyout;
    private readonly Func<HardwareSnapshot> _snapshotProvider;
    private readonly Func<int?> _spectrumLiveBarCountProvider;
    private readonly ClipboardHistoryStore _clipboardHistoryStore;
    private readonly TranslationHistoryStore _translationHistoryStore;
    private readonly TranslationEngineHub _translationEngineHub;
    private readonly WindowsOcrService _ocrService;
    private readonly Action _openClipboardPanel;
    private readonly Action _toggleClipboardStack;
    private readonly Action _openQuickReplyPanel;
    private readonly Action _openInputTranslate;
    private readonly Action<string> _openTranslateWithText;
    private readonly Action _triggerSnipTranslate;
    private readonly Action _triggerSnipOcr;
    private readonly Dictionary<string, UIElement> _modulePages = [];
    private readonly Dictionary<string, FrameworkElement> _controls = [];
    private readonly Dictionary<string, DynamicRuleEditor> _ruleEditors = [];
    private readonly Dictionary<Slider, RoutedPropertyChangedEventHandler<double>> _sliderCommitHandlers = [];
    private readonly Dictionary<Slider, double> _sliderValuesOnFocus = [];
    private bool _isInitializing = true;
    private string _currentPageId = "Brightness";
    private bool _adminBannerDismissed;

    public SettingsWindow(
        AppSettingsStore store,
        IFullscreenDetector fullscreenDetector,
        GitHubGiteeReleaseChecker releaseChecker,
        Win10SystemOptimizerService optimizerService,
        WindowsThemeSwitchService themeSwitchService,
        WindowsDisplayBrightnessService brightnessService,
        DisplayHotkeyService displayHotkeyService,
        ProductivityHotkeyService productivityHotkeyService,
        Action toggleBrightnessFlyout,
        Func<HardwareSnapshot> snapshotProvider,
        Func<int?> spectrumLiveBarCountProvider,
        ClipboardHistoryStore clipboardHistoryStore,
        TranslationHistoryStore translationHistoryStore,
        TranslationEngineHub translationEngineHub,
        WindowsOcrService ocrService,
        Action openClipboardPanel,
        Action toggleClipboardStack,
        Action openQuickReplyPanel,
        Action openInputTranslate,
        Action<string> openTranslateWithText,
        Action triggerSnipTranslate,
        Action triggerSnipOcr)
    {
        _store = store;
        _fullscreenDetector = fullscreenDetector;
        _releaseChecker = releaseChecker;
        _optimizerService = optimizerService;
        _themeSwitchService = themeSwitchService;
        _brightnessService = brightnessService;
        _displayHotkeyService = displayHotkeyService;
        _productivityHotkeyService = productivityHotkeyService;
        _toggleBrightnessFlyout = toggleBrightnessFlyout;
        _snapshotProvider = snapshotProvider;
        _spectrumLiveBarCountProvider = spectrumLiveBarCountProvider;
        _clipboardHistoryStore = clipboardHistoryStore;
        _translationHistoryStore = translationHistoryStore;
        _translationEngineHub = translationEngineHub;
        _ocrService = ocrService;
        _openClipboardPanel = openClipboardPanel;
        _toggleClipboardStack = toggleClipboardStack;
        _openQuickReplyPanel = openQuickReplyPanel;
        _openInputTranslate = openInputTranslate;
        _openTranslateWithText = openTranslateWithText;
        _triggerSnipTranslate = triggerSnipTranslate;
        _triggerSnipOcr = triggerSnipOcr;

        InitializeComponent();
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        SidebarVersionText.Text = $"v{AppMetadata.Version}";
        AboutVersionBadge.Text = $"v{AppMetadata.Version}";
        UpdateGlobalPrivilegeIndicators();

        _modulePages["Taskbar"] = BuildTaskbarPage();
        _modulePages["Icons"] = BuildTaskbarIconsPage();
        _modulePages["Spectrum"] = BuildSpectrumPage();
        _modulePages["Monitor"] = BuildMonitorPage();
        _modulePages["Brightness"] = BuildBrightnessPage();
        _modulePages["Theme"] = BuildThemePage();
        _modulePages["Clipboard"] = BuildClipboardPage();
        _modulePages["Translation"] = BuildTranslationPage();
        _modulePages["Optimization"] = BuildOptimizationPage();
        _modulePages["Diagnostics"] = BuildDiagnosticsPage();

        SyncControlsFromStore();
        RenderSavedProfiles();
        _isInitializing = false;
        NavigateTo("Brightness");
        Closed += (_, _) => _displayHotkeyService.SetNativeKeyCaptureMode(false);
    }

    internal List<HotkeyBindingDescriptor> CollectAllAppHotkeyBindings()
    {
        var bindings = new List<HotkeyBindingDescriptor>();
        var brightness = _store.Portable.DisplayBrightness;
        for (var i = 0; i < brightness.Hotkeys.Count; i++)
        {
            var r = brightness.Hotkeys[i];
            bindings.Add(new HotkeyBindingDescriptor(
                r.RuleId,
                $"显示器亮度 · 第 {i + 1} 条规则",
                r.Hotkey,
                brightness.Enabled && r.Enabled));
        }

        var clip = _store.Portable.Clipboard;
        bindings.Add(new HotkeyBindingDescriptor("clipboard.hotkey.panel", "历史剪贴板 · 面板快捷键", clip.TogglePanelHotkey, clip.Enabled));
        bindings.Add(new HotkeyBindingDescriptor("clipboard.hotkey.reply", "历史剪贴板 · 快捷回复", clip.ToggleQuickReplyHotkey, clip.Enabled));
        bindings.Add(new HotkeyBindingDescriptor("clipboard.hotkey.stack", "历史剪贴板 · 开启/关闭堆栈", clip.ToggleStackHotkey, clip.Enabled));
        bindings.Add(new HotkeyBindingDescriptor("clipboard.hotkey.stackpaste", "历史剪贴板 · 堆栈单条粘贴", clip.StackSinglePasteHotkey, clip.Enabled));

        var trans = _store.Portable.Translation;
        bindings.Add(new HotkeyBindingDescriptor("trans.hk.selection", "翻译与 OCR · 划词翻译", trans.SelectionTranslateHotkey, trans.Enabled));
        bindings.Add(new HotkeyBindingDescriptor("trans.hk.snip", "翻译与 OCR · 截图翻译", trans.SnipTranslateHotkey, trans.Enabled));
        bindings.Add(new HotkeyBindingDescriptor("trans.hk.input", "翻译与 OCR · 输入翻译", trans.InputTranslateHotkey, trans.Enabled));
        bindings.Add(new HotkeyBindingDescriptor("trans.hk.ocr", "翻译与 OCR · 截图 OCR", trans.SnipOcrHotkey, trans.Enabled));
        bindings.Add(new HotkeyBindingDescriptor("trans.hk.silentocr", "翻译与 OCR · 静默截图 OCR", trans.SilentOcrHotkey, trans.Enabled));

        if (!string.IsNullOrWhiteSpace(_store.Local.GlobalTogglePanelHotkey))
        {
            bindings.Add(new HotkeyBindingDescriptor(
                "local-toggle-panel",
                "全局面板切换",
                _store.Local.GlobalTogglePanelHotkey,
                true));
        }

        return bindings;
    }

    internal string? ProbeExternalHotkeyConflict(string? rawHotkey)
    {
        if (string.IsNullOrWhiteSpace(rawHotkey))
        {
            return null;
        }

        var normalized = HotkeyStringParser.Normalize(rawHotkey);
        if (_productivityHotkeyService.RegistrationConflicts.TryGetValue(normalized, out var prodConflict))
        {
            return prodConflict;
        }

        return _displayHotkeyService.ProbeSystemConflict(normalized, _productivityHotkeyService.OwnsCombo);
    }

    internal void RunGlobalHotkeyConflictCheckDialog()
    {
        _displayHotkeyService.ApplySettings(_store.Portable.DisplayBrightness);
        _productivityHotkeyService.ApplySettings(_store.Portable.Clipboard, _store.Portable.Translation);
        RenderBrightnessHotkeys();
        RefreshAllHotkeyRowConflictBadges();

        var bindings = CollectAllAppHotkeyBindings();
        var issues = new List<string>();
        foreach (var binding in bindings)
        {
            if (!binding.Enabled || string.IsNullOrWhiteSpace(binding.Hotkey))
            {
                continue;
            }

            var normalized = HotkeyStringParser.Normalize(binding.Hotkey);
            var allowNative = binding.Id.StartsWith("hk-", StringComparison.OrdinalIgnoreCase);
            var external = ProbeExternalHotkeyConflict(normalized);
            var result = HotkeyConflictPolicy.EvaluateCandidate(normalized, binding.Id, bindings, external, allowNative);
            if (result.HasIssue)
            {
                issues.Add($"• {binding.OwnerLabel}（{normalized}）：{result.Message}");
            }
        }

        if (issues.Count == 0)
        {
            MessageBox.Show("全应用所有已启用的快捷键均通过全局冲突检测，当前无冲突。", "全局快捷键冲突检查", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show($"发现 {issues.Count} 处快捷键冲突或风险：\n\n{string.Join("\n", issues)}", "全局快捷键冲突检查", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    internal static SolidColorBrush CreateConflictForegroundBrush(HotkeyConflictSeverity severity) =>
        severity == HotkeyConflictSeverity.Conflict
            ? new SolidColorBrush(Color.FromRgb(239, 68, 68))
            : new SolidColorBrush(Color.FromRgb(230, 126, 34));

    internal static SolidColorBrush CreateConflictBackgroundBrush(HotkeyConflictSeverity severity) =>
        severity == HotkeyConflictSeverity.Conflict
            ? new SolidColorBrush(Color.FromArgb(34, 239, 68, 68))
            : new SolidColorBrush(Color.FromArgb(34, 230, 126, 34));

    private void NavigationButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string pageId })
        {
            NavigateTo(pageId);
        }
    }

    public void NavigateToExternal(string pageId)
    {
        SelectSidebarRadio(pageId);
        NavigateTo(pageId);
    }

    public void RefreshBrightnessMonitors()
    {
        if (_currentPageId == "Brightness")
        {
            RenderBrightnessDynamicSections();
        }
    }

    private void NavigateTo(string pageId)
    {
        _currentPageId = pageId;
        AppSettingsPage.Visibility = pageId == "AppSettings" ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = pageId == "About" ? Visibility.Visible : Visibility.Collapsed;
        ModulePageHost.Visibility = pageId is "AppSettings" or "About" ? Visibility.Collapsed : Visibility.Visible;
        UpdateModuleResetButtons();

        PageHeaderText.Text = pageId switch
        {
            "Taskbar" => "透明任务栏",
            "Icons" => "任务栏图标",
            "Spectrum" => "音频频谱",
            "Monitor" => "任务栏监控",
            "Brightness" => "显示器亮度",
            "Theme" => "自动暗模式",
            "Clipboard" => "历史剪贴板",
            "Translation" => "翻译与 OCR",
            "Optimization" => "装机优化与系统工具",
            "Diagnostics" => "资源占用诊断",
            "About" => "关于 AuraBarWin",
            _ => "通用设置",
        };

        if (_modulePages.TryGetValue(pageId, out var page))
        {
            ModulePageHost.Content = page;
        }

        if (pageId == "Monitor")
        {
            RefreshSensorChoices();
        }
        else if (pageId == "Spectrum")
        {
            UpdateSpectrumVisualCenterLockState();
        }
        else if (pageId == "Brightness")
        {
            RenderBrightnessDynamicSections();
        }
        else if (pageId == "Clipboard")
        {
            RenderClipboardSubPage();
            SyncClipboardControls();
        }
        else if (pageId == "Translation")
        {
            RenderTranslationSubPage();
            SyncTranslationControls();
        }
        else if (pageId == "Optimization")
        {
            RenderSystemTweaks();
        }
        else if (pageId == "Diagnostics")
        {
            RenderDiagnosticsView();
        }
    }

    private void SelectSidebarRadio(string pageId)
    {
        foreach (var radio in FindVisualChildren<RadioButton>(this))
        {
            if (string.Equals(radio.Tag as string, pageId, StringComparison.Ordinal))
            {
                radio.IsChecked = true;
                return;
            }
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T matched)
            {
                yield return matched;
            }

            foreach (var nested in FindVisualChildren<T>(child))
            {
                yield return nested;
            }
        }
    }

    public void UpdateHardwareSnapshot(HardwareSnapshot snapshot)
    {
        if (_currentPageId == "Monitor")
        {
            RefreshSensorChoices(snapshot);
        }
    }

    private void SyncControlsFromStore()
    {
        _isInitializing = true;
        try
        {
            SelectComboByTag(LanguageComboBox, _store.Portable.Language.ToString());
            SelectComboByTag(UiThemeFollowCombo, _store.Portable.UiThemeFollowMode.ToString());
            SelectComboByTag(TrayRightClickCombo, _store.Portable.TrayRightClickAction.ToString());
            LaunchAtLoginToggle.IsChecked = _store.Local.LaunchAtLogin;
            RunAsAdminToggle.IsChecked = _store.Local.RunAsAdministratorByDefault;
            AutoUpdateToggle.IsChecked = _store.Portable.AutoCheckForUpdates;

            SyncTaskbarControls();
            SyncTaskbarIconControls();
            SyncSpectrumControls();
            SyncMonitorControls();
            SyncBrightnessControls();
            SyncThemeControls();
            SyncClipboardControls();
            SyncTranslationControls();
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private static void SelectComboByTag(ComboBox combo, string? tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem comboItem && string.Equals(comboItem.Tag as string, tag, StringComparison.Ordinal))
            {
                combo.SelectedItem = comboItem;
                return;
            }
        }
    }

    private static string? SelectedTag(ComboBox combo)
    {
        return (combo.SelectedItem as ComboBoxItem)?.Tag as string;
    }

    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || !Enum.TryParse<AppLanguage>(SelectedTag(LanguageComboBox), out var language))
        {
            return;
        }

        _store.UpdatePortable(current => current with { Language = language });
    }

    private void UiThemeFollowCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || !Enum.TryParse<MonitorThemeFollowMode>(SelectedTag(UiThemeFollowCombo), out var mode))
        {
            return;
        }

        _store.UpdatePortable(current => current with { UiThemeFollowMode = mode });
    }

    private void LaunchAtLoginToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_isInitializing)
        {
            _store.UpdateLocal(current => current with { LaunchAtLogin = LaunchAtLoginToggle.IsChecked == true });
        }
    }

    private void RunAsAdminToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        var enable = RunAsAdminToggle.IsChecked == true;
        RegistryStartupService.WriteInstallerPreferAdmin(enable);
        _store.UpdateLocal(current => current with { RunAsAdministratorByDefault = enable });
        if (enable && !_optimizerService.IsAdministrator())
        {
            var confirm = MessageBox.Show(
                this,
                "已开启「默认以管理员身份运行」。是否立即以管理员权限重启 AuraBarWin？（之后更新与开机自启将自动保持管理员权限，无需再手动重启）",
                AppMetadata.AppName,
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm == MessageBoxResult.Yes)
            {
                RestartAsAdministrator();
            }
        }
    }

    private void AutoUpdateToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_isInitializing)
        {
            _store.UpdatePortable(current => current with { AutoCheckForUpdates = AutoUpdateToggle.IsChecked == true });
        }
    }

    private void TrayRightClickCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || !Enum.TryParse<TrayRightClickAction>(SelectedTag(TrayRightClickCombo), out var action))
        {
            return;
        }

        _store.UpdatePortable(current => current with { TrayRightClickAction = action });
    }

    private void ResetWindowSizeButton_Click(object sender, RoutedEventArgs e)
    {
        Width = 980;
        Height = 740;
    }

    private void UpdateGlobalPrivilegeIndicators()
    {
        var isAdmin = _optimizerService.IsAdministrator();
        GlobalAdminBanner.Visibility = !isAdmin && !_adminBannerDismissed
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (isAdmin)
        {
            SidebarPrivilegeText.Text = "管理员";
            SidebarPrivilegeText.Foreground = (Brush)FindResource("AccentGreenBrush");
            SidebarPrivilegeBadge.Background = (Brush)FindResource("PillBackgroundBrush");
            SidebarPrivilegeBadge.ToolTip = "当前已以管理员身份运行，硬件温度与全部装机优化均可用。";
            SidebarPrivilegeBadge.Cursor = Cursors.Arrow;
        }
        else
        {
            SidebarPrivilegeText.Text = "未提权";
            SidebarPrivilegeText.Foreground = (Brush)FindResource("EditionBadgeFgBrush");
            SidebarPrivilegeBadge.Background = (Brush)FindResource("EditionBadgeBgBrush");
            SidebarPrivilegeBadge.ToolTip = "当前未以管理员身份启动，温度读取与部分装机优化不可用；点击可立即以管理员权限重启。";
            SidebarPrivilegeBadge.Cursor = Cursors.Hand;
        }
    }

    private void GlobalRestartAsAdminButton_Click(object sender, RoutedEventArgs e) => RestartAsAdministrator();

    private void DismissGlobalAdminBannerButton_Click(object sender, RoutedEventArgs e)
    {
        _adminBannerDismissed = true;
        GlobalAdminBanner.Visibility = Visibility.Collapsed;
    }

    private void SidebarPrivilegeBadge_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_optimizerService.IsAdministrator())
        {
            RestartAsAdministrator();
        }
    }

    private void ResetModuleButton_Click(object sender, RoutedEventArgs e)
    {
        var moduleName = _currentPageId switch
        {
            "Taskbar" => "透明任务栏",
            "Icons" => "任务栏图标",
            "Spectrum" => "音频频谱",
            "Monitor" => "任务栏监控",
            "Brightness" => "显示器亮度",
            "Theme" => "自动暗模式",
            "Clipboard" => "历史剪贴板",
            "Translation" => "翻译与 OCR",
            _ => string.Empty,
        };
        if (string.IsNullOrEmpty(moduleName))
        {
            return;
        }

        var confirmed = MessageBox.Show(
            this,
            $"确定恢复“{moduleName}”的默认配置吗？其他模块和已保存的配置方案不受影响。",
            "恢复默认配置",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirmed != MessageBoxResult.Yes)
        {
            return;
        }

        _store.UpdatePortable(current => DesktopModuleResetPolicy.Reset(current, _currentPageId));
        SyncControlsFromStore();
    }

    private void ResetProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var activeProfileId = _store.ProfileLibrary.ActiveProfileId;
        var profile = _store.ProfileLibrary.Profiles.FirstOrDefault(item => item.Id == activeProfileId);
        if (profile is null)
        {
            return;
        }

        var confirmed = MessageBox.Show(
            this,
            $"确定使用方案“{profile.Name}”恢复当前模块吗？其他模块不受影响。",
            "恢复方案值",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirmed != MessageBoxResult.Yes)
        {
            return;
        }

        _store.UpdatePortable(current => DesktopModuleResetPolicy.RestoreModule(current, profile.Snapshot, _currentPageId));
        SyncControlsFromStore();
    }

    private void UpdateModuleResetButtons()
    {
        var isDesktopModule = _currentPageId is "Taskbar" or "Icons" or "Spectrum" or "Monitor" or "Brightness" or "Theme" or "Clipboard" or "Translation";
        ResetModuleButton.Visibility = isDesktopModule ? Visibility.Visible : Visibility.Collapsed;
        ResetProfileButton.Visibility = isDesktopModule ? Visibility.Visible : Visibility.Collapsed;
        if (!isDesktopModule)
        {
            return;
        }

        var activeProfileId = _store.ProfileLibrary.ActiveProfileId;
        var activeProfile = _store.ProfileLibrary.Profiles.FirstOrDefault(item => item.Id == activeProfileId);
        ResetProfileButton.IsEnabled = activeProfile is not null;
        ResetProfileButton.ToolTip = activeProfile is null
            ? "当前没有正在使用的配置方案。"
            : $"使用方案“{activeProfile.Name}”恢复当前模块。";
    }

    private void ExitAppButton_Click(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }

    private void SaveCurrentProfileButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var index = _store.ProfileLibrary.Profiles.Count + 1;
            string suggestedName;
            do
            {
                suggestedName = $"我的配置-{index++}";
            }
            while (_store.ProfileLibrary.Profiles.Any(profile => string.Equals(profile.Name, suggestedName, StringComparison.OrdinalIgnoreCase)));

            var customName = PromptProfileName("保存当前配置", "请输入配置方案名称（1–60 个字符）：", suggestedName);
            if (customName is null)
            {
                return;
            }

            _store.SaveCurrentAsProfile(customName);
            RenderSavedProfiles();
        }
        catch (SettingsTransferException exception)
        {
            ShowWarning(FormatProfileTransferError(exception));
        }
    }

    private void ExportProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var includeSecrets = false;
        if (SettingsTransferDocument.ContainsSecrets(_store.Portable))
        {
            var choice = ShowExportSecretChoiceDialog();
            if (!choice.HasValue)
            {
                return;
            }

            includeSecrets = choice.Value;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "AuraBarWin 配置 (*.json)|*.json",
            FileName = includeSecrets
                ? $"AuraBarWin-settings-private-{DateTime.Now:yyyyMMdd}.json"
                : $"AuraBarWin-settings-{DateTime.Now:yyyyMMdd}.json",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            _store.ExportToFile(dialog.FileName, includeSecrets: includeSecrets);
            var tip = includeSecrets
                ? $"已导出完整配置（含 API 秘钥，请勿分享给他人）：\n{dialog.FileName}"
                : $"已导出配置（已自动脱敏清空所有 API 秘钥）：\n{dialog.FileName}";
            System.Windows.MessageBox.Show(this, tip, AppMetadata.AppName, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            ShowWarning(exception.Message);
        }
    }

    private bool? ShowExportSecretChoiceDialog()
    {
        bool? includeSecretsResult = null;
        var dialog = new Window
        {
            Owner = this,
            Title = "选择配置导出方式",
            Width = 490,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (Brush)FindResource("ContentBackgroundBrush"),
        };
        UiThemeManager.ApplyWindowTheme(dialog, UiThemeManager.CurrentUseLightTheme);

        var root = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
        root.Children.Add(new TextBlock
        {
            Text = "检测到已填写翻译或 OCR 服务的 API 秘钥",
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 6),
        });
        root.Children.Add(new TextBlock
        {
            Text = "请根据使用场景选择导出方式，两种模式导出内容差异如下：",
            FontSize = 12,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            Margin = new Thickness(0, 0, 0, 12),
        });

        Border MakeOptionBox(string title, string badgeText, Brush badgeBg, Brush badgeFg, string retained, string diffNote)
        {
            var box = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 10),
                Background = (Brush)FindResource("CardBackgroundBrush"),
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
                BorderThickness = new Thickness(1),
            };
            var stack = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            head.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(8, 0, 0, 0),
                Background = badgeBg,
                Child = new TextBlock { Text = badgeText, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = badgeFg },
            });
            stack.Children.Add(head);
            stack.Children.Add(new TextBlock
            {
                Text = retained,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("PrimaryTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 3),
            });
            stack.Children.Add(new TextBlock
            {
                Text = diffNote,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap,
            });
            box.Child = stack;
            return box;
        }

        root.Children.Add(MakeOptionBox(
            "脱敏导出",
            "推荐 · 适合分享",
            (Brush)FindResource("AccentBlueSoftBrush"),
            (Brush)FindResource("AccentBlueBrush"),
            "• 保留：全部任务栏/亮度/主题/监控设置、剪贴板设置与快捷回复、翻译/OCR 服务列表（名称、接口地址、模型、Prompt）与收藏夹。",
            "• 差异：自动清空所有翻译与 OCR 服务中的 APP Key / APP Secret / API Key，发给他人不会泄露个人额度。"));

        root.Children.Add(MakeOptionBox(
            "含秘钥完整导出",
            "仅限本人迁移",
            (Brush)FindResource("EditionBadgeBgBrush"),
            (Brush)FindResource("EditionBadgeFgBrush"),
            "• 保留：上述全部配置内容，并额外保留你已填写的 APP Key / APP Secret / API Key。",
            "• 差异：换电脑或重装后导入可直接生效无需重填；文件名自动追加 -private 标识，切勿分享给他人。"));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        var sanitizedBtn = CreateButton("脱敏导出（推荐）", (_, _) =>
        {
            includeSecretsResult = false;
            dialog.Close();
        }, primary: true);
        sanitizedBtn.Margin = new Thickness(0, 0, 8, 0);

        var fullBtn = CreateButton("含秘钥完整导出", (_, _) =>
        {
            includeSecretsResult = true;
            dialog.Close();
        });
        fullBtn.Margin = new Thickness(0, 0, 8, 0);

        var cancelBtn = CreateButton("取消", (_, _) =>
        {
            includeSecretsResult = null;
            dialog.Close();
        });

        buttons.Children.Add(sanitizedBtn);
        buttons.Children.Add(fullBtn);
        buttons.Children.Add(cancelBtn);
        root.Children.Add(buttons);

        dialog.Content = root;
        dialog.ShowDialog();
        return includeSecretsResult;
    }

    private void ImportProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "AuraBarWin 配置 (*.json)|*.json" };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var baseName = Path.GetFileNameWithoutExtension(dialog.FileName);
            var suggested = _store.ProfileLibrary.Profiles.Any(p => string.Equals(p.Name, baseName, StringComparison.OrdinalIgnoreCase))
                ? $"{baseName}-{DateTime.Now:HHmmss}"
                : baseName;
            var customName = PromptProfileName("导入配置方案", "请输入导入后保存的方案名称（1–60 个字符）：", suggested);
            if (customName is null)
            {
                return;
            }

            _store.ImportFromFile(dialog.FileName, customName);
            SyncControlsFromStore();
            RenderSavedProfiles();
        }
        catch (SettingsTransferException exception)
        {
            ShowWarning(FormatProfileTransferError(exception));
        }
        catch (Exception exception)
        {
            ShowWarning(exception.Message);
        }
    }

    private void RenderSavedProfiles()
    {
        UpdateModuleResetButtons();
        SavedProfilesPanel.Children.Clear();
        if (_store.ProfileLibrary.Profiles.Count == 0)
        {
            SavedProfilesPanel.Children.Add(CreateNote("暂无已保存方案，点击「保存当前配置...」即可创建。"));
            return;
        }

        foreach (var profile in _store.ProfileLibrary.Profiles)
        {
            var active = _store.ProfileLibrary.ActiveProfileId == profile.Id;
            var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            DockPanel.SetDock(actions, Dock.Right);

            var apply = CreateButton("使用", (_, _) =>
            {
                _store.ApplyProfile(profile.Id);
                SyncControlsFromStore();
                RenderSavedProfiles();
            });
            apply.Margin = new Thickness(0, 0, 6, 0);
            var rename = CreateButton("重命名", (_, _) =>
            {
                var newName = PromptProfileName("重命名配置方案", "请输入新的方案名称（1–60 个字符）：", profile.Name, excludeProfileId: profile.Id);
                if (newName is null || string.Equals(newName, profile.Name, StringComparison.Ordinal))
                {
                    return;
                }

                try
                {
                    _store.RenameProfile(profile.Id, newName);
                    RenderSavedProfiles();
                }
                catch (SettingsTransferException exception)
                {
                    ShowWarning(FormatProfileTransferError(exception));
                }
            });
            rename.Margin = new Thickness(0, 0, 6, 0);
            var delete = CreateButton("删除", (_, _) =>
            {
                _store.DeleteProfile(profile.Id);
                RenderSavedProfiles();
            });
            actions.Children.Add(apply);
            actions.Children.Add(rename);
            actions.Children.Add(delete);
            row.Children.Add(actions);

            var info = new StackPanel();
            var title = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            title.Children.Add(new TextBlock { Text = profile.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 8, 0) });
            if (active)
            {
                title.Children.Add(new TextBlock { Text = "最近使用", FontSize = 11.5, Foreground = (System.Windows.Media.Brush)FindResource("AccentGreenBrush") });
            }
            info.Children.Add(title);
            info.Children.Add(new TextBlock
            {
                Text = $"保存于 {profile.UpdatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}",
                FontSize = 11,
                Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
                Margin = new Thickness(0, 2, 0, 0),
            });
            row.Children.Add(info);
            SavedProfilesPanel.Children.Add(row);
        }
    }

    private string? PromptProfileName(string title, string promptText, string defaultName, Guid? excludeProfileId = null)
    {
        var dialog = new Window
        {
            Title = title,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.Height,
            Width = 390,
            ShowInTaskbar = false,
            Background = (Brush)FindResource("ContentBackgroundBrush"),
            Foreground = (Brush)FindResource("PrimaryTextBrush"),
        };
        UiThemeManager.ApplyWindowTheme(dialog, UiThemeManager.CurrentUseLightTheme);

        var panel = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
        panel.Children.Add(new TextBlock
        {
            Text = promptText,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });

        var input = new TextBox
        {
            Text = defaultName,
            MaxLength = SettingsProfile.MaximumNameLength,
            Height = 32,
            Margin = new Thickness(0, 0, 0, 6),
        };
        var errorText = new TextBlock
        {
            FontSize = 11.5,
            Foreground = CreateConflictForegroundBrush(HotkeyConflictSeverity.Conflict),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 8),
        };
        panel.Children.Add(input);
        panel.Children.Add(errorText);

        string? confirmedName = null;
        void TryConfirm()
        {
            var trimmed = (input.Text ?? string.Empty).Trim();
            if (trimmed.Length == 0 || trimmed.Length > SettingsProfile.MaximumNameLength)
            {
                errorText.Text = $"名称长度需在 1–{SettingsProfile.MaximumNameLength} 个字符之间。";
                errorText.Visibility = Visibility.Visible;
                input.Focus();
                return;
            }

            var exists = _store.ProfileLibrary.Profiles.Any(p =>
                p.Id != excludeProfileId &&
                string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase));
            if (exists)
            {
                errorText.Text = $"已存在同名方案「{trimmed}」，请换一个名称。";
                errorText.Visibility = Visibility.Visible;
                input.Focus();
                input.SelectAll();
                return;
            }

            confirmedName = trimmed;
            dialog.DialogResult = true;
        }

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0),
        };
        var cancelBtn = CreateButton("取消", (_, _) => dialog.DialogResult = false);
        cancelBtn.IsCancel = true;
        cancelBtn.Margin = new Thickness(0, 0, 8, 0);
        var okBtn = CreateButton("确定", (_, _) => TryConfirm(), primary: true);
        okBtn.IsDefault = true;
        buttons.Children.Add(cancelBtn);
        buttons.Children.Add(okBtn);
        panel.Children.Add(buttons);

        dialog.Content = panel;
        dialog.Loaded += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };

        return dialog.ShowDialog() == true ? confirmedName : null;
    }

    private static string FormatProfileTransferError(SettingsTransferException exception) =>
        exception.Code switch
        {
            SettingsTransferErrorCode.InvalidProfileName => $"配置方案名称无效（长度需为 1–{SettingsProfile.MaximumNameLength} 个字符）。",
            SettingsTransferErrorCode.DuplicateProfileName => "已存在同名配置方案，请换一个名称。",
            SettingsTransferErrorCode.TooManyProfiles => $"最多只能保存 {SettingsProfileLibrary.MaximumProfileCount} 个配置方案，请先删除不需要的方案。",
            _ => exception.Message,
        };

    private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Application.Current is App app)
        {
            await app.RunManualUpdateCheckAsync();
        }
    }

    private void OpenGitHubButton_Click(object sender, RoutedEventArgs e) => OpenUrl(AppMetadata.GitHubRepositoryUrl);
    private void OpenGiteeButton_Click(object sender, RoutedEventArgs e) => OpenUrl(AppMetadata.GiteeRepositoryUrl);
    private void OpenReleasesButton_Click(object sender, RoutedEventArgs e) => OpenUrl(AppMetadata.GitHubReleasesUrl);

    private static void OpenUrl(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void ShowWarning(string message)
    {
        System.Windows.MessageBox.Show(this, message, AppMetadata.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private T Control<T>(string key) where T : FrameworkElement => (T)_controls[key];

    private T Register<T>(string key, T control) where T : FrameworkElement
    {
        _controls[key] = control;
        return control;
    }

    private static StackPanel CreatePage()
    {
        return new StackPanel();
    }

    private Border CreateCard(params UIElement[] children)
    {
        var stack = new StackPanel();
        foreach (var child in children)
        {
            stack.Children.Add(child);
        }

        return new Border { Style = (Style)FindResource("SettingsCardStyle"), Child = stack };
    }

    private static StackPanel CreateLabel(string title, string description, string? perfHint = null)
    {
        var stack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Background = System.Windows.Media.Brushes.Transparent,
        };
        if (string.IsNullOrWhiteSpace(perfHint))
        {
            stack.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
        }
        else
        {
            var titleRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
            });
            titleRow.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(42, 245, 158, 11)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(140, 245, 158, 11)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = $"⚡ {perfHint}",
                    FontSize = 10.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11)),
                    VerticalAlignment = VerticalAlignment.Center,
                },
            });
            stack.Children.Add(titleRow);
        }
        if (!string.IsNullOrWhiteSpace(description))
        {
            stack.ToolTip = new ToolTip
            {
                Content = new TextBlock
                {
                    Text = description,
                    FontSize = 12,
                    LineHeight = 18,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 380,
                },
            };
            ToolTipService.SetInitialShowDelay(stack, 250);
            ToolTipService.SetShowDuration(stack, 15000);
        }
        return stack;
    }

    private Border CreateSettingRow(DockPanel row)
    {
        row.Margin = new Thickness(0);
        var border = new Border
        {
            Child = row,
            Padding = new Thickness(9, 5, 9, 5),
            Margin = new Thickness(0, 0, 0, 2),
            CornerRadius = new CornerRadius(6),
            BorderBrush = (Brush)FindResource("DividerBrush"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Background = Brushes.Transparent,
        };
        border.MouseEnter += (_, _) => border.Background = (Brush)FindResource("SidebarHoverBrush");
        border.MouseLeave += (_, _) => border.Background = Brushes.Transparent;
        return border;
    }

    private Border CreateToggleRow(string key, string title, string description, RoutedEventHandler handler, string? perfHint = null)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var toggle = Register(key, new System.Windows.Controls.CheckBox { Style = (Style)FindResource("AppleToggleSwitchStyle"), VerticalAlignment = VerticalAlignment.Center });
        toggle.Click += handler;
        DockPanel.SetDock(toggle, Dock.Right);
        row.Children.Add(toggle);
        row.Children.Add(CreateLabel(title, description, perfHint));
        return CreateSettingRow(row);
    }

    private Border CreateComboRow(
        string key,
        string title,
        string description,
        IEnumerable<(string Tag, string Text)> options,
        SelectionChangedEventHandler handler,
        double width = 180,
        string? perfHint = null)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var combo = Register(key, new ComboBox { Width = width, VerticalAlignment = VerticalAlignment.Center });
        foreach (var option in options)
        {
            combo.Items.Add(new ComboBoxItem { Tag = option.Tag, Content = option.Text });
        }
        combo.SelectionChanged += handler;
        DockPanel.SetDock(combo, Dock.Right);
        row.Children.Add(combo);
        row.Children.Add(CreateLabel(title, description, perfHint));
        return CreateSettingRow(row);
    }

    private Border CreateTextRow(
        string key,
        string title,
        string description,
        RoutedEventHandler handler,
        double width = 180)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var box = Register(key, new TextBox { Width = width, VerticalAlignment = VerticalAlignment.Center });
        box.LostFocus += handler;
        DockPanel.SetDock(box, Dock.Right);
        row.Children.Add(box);
        row.Children.Add(CreateLabel(title, description));
        return CreateSettingRow(row);
    }

    private Border CreateColorRow(string key, string title, string description, RoutedEventHandler handler)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var box = Register(key, new TextBox { Width = 105, VerticalAlignment = VerticalAlignment.Center });
        box.LostFocus += handler;
        var host = CreateColorEditorHost(box, handler);
        DockPanel.SetDock(host, Dock.Right);
        row.Children.Add(host);
        row.Children.Add(CreateLabel(title, description));
        return CreateSettingRow(row);
    }

    private FrameworkElement CreateColorEditorHost(TextBox box, RoutedEventHandler handler)
    {
        var host = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var preview = new Border
        {
            Width = 26,
            Height = 22,
            Margin = new Thickness(0, 0, 6, 0),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            ToolTip = "颜色预览",
        };
        void UpdatePreview()
        {
            preview.Background = TryParseColor(box.Text, out var color)
                ? new SolidColorBrush(color)
                : Brushes.Transparent;
        }
        box.TextChanged += (_, _) => UpdatePreview();
        var choose = CreateButton("选择", (_, _) =>
        {
            var raw = box.Text.Trim().TrimStart('#');
            var hasAlpha = raw.Length == 8;
            TryParseColor(box.Text, out var current);
            using var dialog = new Forms.ColorDialog
            {
                AllowFullOpen = true,
                FullOpen = true,
                AnyColor = true,
                Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B),
            };
            if (dialog.ShowDialog() == Forms.DialogResult.OK)
            {
                var selected = dialog.Color;
                box.Text = hasAlpha
                    ? $"#{current.A:X2}{selected.R:X2}{selected.G:X2}{selected.B:X2}"
                    : $"#{selected.R:X2}{selected.G:X2}{selected.B:X2}";
                handler(box, new RoutedEventArgs());
            }
        });
        choose.Margin = new Thickness(6, 0, 0, 0);
        host.Children.Add(preview);
        host.Children.Add(box);
        host.Children.Add(choose);
        UpdatePreview();
        return host;
    }

    private Border CreateFontRow(string key, string title, string description, RoutedEventHandler handler)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var host = new StackPanel { Orientation = Orientation.Horizontal };
        var box = Register(key, new TextBox { Width = 170, VerticalAlignment = VerticalAlignment.Center });
        box.LostFocus += handler;
        var choose = CreateButton("选择字体", (_, _) =>
        {
            using var dialog = new Forms.FontDialog { FontMustExist = true, ShowEffects = false };
            if (dialog.ShowDialog() == Forms.DialogResult.OK)
            {
                box.Text = dialog.Font.FontFamily.Name;
                handler(box, new RoutedEventArgs());
            }
        });
        choose.Margin = new Thickness(6, 0, 0, 0);
        host.Children.Add(box);
        host.Children.Add(choose);
        DockPanel.SetDock(host, Dock.Right);
        row.Children.Add(host);
        row.Children.Add(CreateLabel(title, description));
        return CreateSettingRow(row);
    }

    private Border CreateProgramPathRow(string key, string title, string description, RoutedEventHandler handler)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var host = new StackPanel { Orientation = Orientation.Horizontal };
        var box = Register(key, new TextBox { Width = 250, VerticalAlignment = VerticalAlignment.Center });
        box.LostFocus += handler;
        var browse = CreateButton("浏览", (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "应用程序|*.exe|所有文件|*.*",
            };
            if (dialog.ShowDialog(this) == true)
            {
                box.Text = dialog.FileName;
                handler(box, new RoutedEventArgs());
            }
        });
        browse.Margin = new Thickness(6, 0, 0, 0);
        host.Children.Add(box);
        host.Children.Add(browse);
        DockPanel.SetDock(host, Dock.Right);
        row.Children.Add(host);
        row.Children.Add(CreateLabel(title, description));
        return CreateSettingRow(row);
    }

    private static bool TryParseColor(string text, out Color color)
    {
        var raw = text.Trim().TrimStart('#');
        if ((raw.Length == 6 || raw.Length == 8) && raw.All(Uri.IsHexDigit))
        {
            try
            {
                color = (Color)ColorConverter.ConvertFromString("#" + raw);
                return true;
            }
            catch
            {
            }
        }

        color = Colors.Black;
        return false;
    }

    private Border CreateSliderRow(
        string key,
        string title,
        string description,
        double minimum,
        double maximum,
        double tick,
        RoutedPropertyChangedEventHandler<double> handler,
        double width = 190,
        string? perfHint = null)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var host = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var valueText = Register($"{key}.text", new TextBlock
        {
            MinWidth = 62,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
            FontSize = 11.5,
        });
        var options = new SliderAdjustmentOptions(key, tick);
        var effectiveStep = ResolveSliderStep(options, minimum, maximum);
        var slider = Register(key, new Slider
        {
            Width = width,
            Minimum = minimum,
            Maximum = maximum,
            TickFrequency = effectiveStep,
            SmallChange = effectiveStep,
            LargeChange = effectiveStep * 10,
            IsSnapToTickEnabled = true,
            Focusable = true,
            Tag = options,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });
        slider.ToolTip = $"点击选中后用方向键或滚轮调节；未选中时滚轮滚动页面，失焦自动保存。当前步长：{FormatSliderStep(effectiveStep)}";
        _sliderCommitHandlers[slider] = handler;
        slider.GotKeyboardFocus += Slider_GotKeyboardFocus;
        slider.LostKeyboardFocus += Slider_LostKeyboardFocus;
        slider.PreviewMouseLeftButtonDown += Slider_PreviewMouseLeftButtonDown;
        slider.PreviewKeyDown += Slider_PreviewKeyDown;
        slider.PreviewMouseWheel += Slider_PreviewMouseWheel;
        slider.ValueChanged += handler;
        valueText.Margin = new Thickness(0, 0, 10, 0);
        var stepLabel = new TextBlock
        {
            Text = "步长",
            FontSize = 11,
            Foreground = (Brush)FindResource("MutedTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        };
        var stepBox = Register($"{key}.step", new TextBox
        {
            Width = 52,
            Text = FormatSliderStep(effectiveStep),
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Tag = slider,
            ToolTip = "自定义方向键和滚轮每次调节的数值；按 Enter 或移开焦点生效。",
        });
        stepBox.LostFocus += SliderStepBox_LostFocus;
        stepBox.PreviewKeyDown += SliderStepBox_PreviewKeyDown;
        DockPanel.SetDock(host, Dock.Right);
        host.Children.Add(slider);
        host.Children.Add(valueText);
        host.Children.Add(stepLabel);
        host.Children.Add(stepBox);
        row.Children.Add(host);
        row.Children.Add(CreateLabel(title, description, perfHint));
        return CreateSettingRow(row);
    }

    private double ResolveSliderStep(SliderAdjustmentOptions options, double minimum, double maximum)
    {
        if (_store.Portable.SliderSteps.TryGetValue(options.Key, out var configuredStep) &&
            SliderAdjustmentPolicy.TryNormalizeStep(configuredStep, options.DefaultStep, minimum, maximum, out var normalizedStep))
        {
            return normalizedStep;
        }

        return options.DefaultStep;
    }

    private static string FormatSliderStep(double step) => step.ToString("0.##", CultureInfo.CurrentCulture);

    private static void ApplySliderStep(Slider slider, TextBox? stepBox, double step)
    {
        slider.TickFrequency = step;
        slider.SmallChange = step;
        slider.LargeChange = step * 10;
        slider.ToolTip = $"点击选中后用方向键或滚轮调节；未选中时滚轮滚动页面，失焦自动保存。当前步长：{FormatSliderStep(step)}";
        if (stepBox is not null)
        {
            stepBox.Text = FormatSliderStep(step);
        }
    }

    private void Slider_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Slider slider || !slider.IsKeyboardFocusWithin)
        {
            return;
        }

        var direction = e.Key switch
        {
            Key.Up or Key.Right => 1,
            Key.Down or Key.Left => -1,
            _ => 0,
        };
        if (direction != 0)
        {
            AdjustSlider(slider, direction);
            e.Handled = true;
        }
    }

    private void Slider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not Slider slider || e.Delta == 0 || !slider.IsKeyboardFocusWithin)
        {
            return;
        }

        AdjustSlider(slider, e.Delta > 0 ? 1 : -1);
        e.Handled = true;
    }

    private void Slider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is Slider slider && !slider.IsKeyboardFocusWithin)
        {
            Keyboard.Focus(slider);
        }
    }

    private void Slider_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is Slider slider)
        {
            _sliderValuesOnFocus[slider] = slider.Value;
        }
    }

    private void Slider_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not Slider slider || slider.IsKeyboardFocusWithin)
        {
            return;
        }

        if (_sliderValuesOnFocus.Remove(slider, out var initialValue) &&
            Math.Abs(initialValue - slider.Value) > 0.0001 &&
            _sliderCommitHandlers.TryGetValue(slider, out var handler))
        {
            handler(slider, new RoutedPropertyChangedEventArgs<double>(initialValue, slider.Value));
        }
    }

    private static void AdjustSlider(Slider slider, int direction)
    {
        var snapToTick = slider.IsSnapToTickEnabled;
        slider.IsSnapToTickEnabled = false;
        slider.Value = SliderAdjustmentPolicy.Adjust(
            slider.Value,
            slider.Minimum,
            slider.Maximum,
            slider.SmallChange,
            direction);
        slider.IsSnapToTickEnabled = snapToTick;
    }

    private void SliderStepBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox stepBox)
        {
            CommitSliderStep(stepBox);
        }
    }

    private void SliderStepBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox { Tag: Slider slider } stepBox)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            CommitSliderStep(stepBox);
            slider.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            stepBox.Text = FormatSliderStep(slider.SmallChange);
            slider.Focus();
            e.Handled = true;
        }
    }

    private void CommitSliderStep(TextBox stepBox)
    {
        if (stepBox.Tag is not Slider { Tag: SliderAdjustmentOptions options } slider)
        {
            return;
        }

        var previousStep = slider.SmallChange;
        var currentCultureParsed = double.TryParse(stepBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var requestedStep);
        if (!currentCultureParsed)
        {
            double.TryParse(stepBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out requestedStep);
        }

        if (!SliderAdjustmentPolicy.TryNormalizeStep(requestedStep, options.DefaultStep, slider.Minimum, slider.Maximum, out var normalizedStep))
        {
            stepBox.Text = FormatSliderStep(slider.SmallChange);
            return;
        }

        ApplySliderStep(slider, stepBox, normalizedStep);
        if (Math.Abs(previousStep - normalizedStep) < 0.000001)
        {
            return;
        }

        _store.UpdatePortable(current =>
        {
            var steps = new Dictionary<string, double>(current.SliderSteps ?? [], StringComparer.OrdinalIgnoreCase);
            if (Math.Abs(normalizedStep - options.DefaultStep) < 0.000001)
            {
                steps.Remove(options.Key);
            }
            else
            {
                steps[options.Key] = normalizedStep;
            }

            return current with { SliderSteps = steps };
        });
    }

    private Button CreateButton(string content, RoutedEventHandler? handler, bool primary = false)
    {
        var button = new Button
        {
            Content = content,
            Style = (Style)FindResource(primary ? "PrimaryPillButtonStyle" : "SecondaryPillButtonStyle"),
        };
        if (handler is not null)
        {
            button.Click += handler;
        }

        return button;
    }

    private static TextBlock CreateNote(string text)
    {
        return new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11.5,
            Foreground = (System.Windows.Media.Brush)System.Windows.Application.Current.FindResource("SecondaryTextBrush"),
            Margin = new Thickness(0, 0, 0, 10),
        };
    }

    private static Separator CreateDivider()
    {
        return new Separator
        {
            Background = (System.Windows.Media.Brush)System.Windows.Application.Current.FindResource("DividerBrush"),
            Margin = new Thickness(0, 0, 0, 13),
        };
    }
}
