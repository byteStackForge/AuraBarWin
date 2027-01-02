using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AuraBarWin.App.Services;
using AuraBarWin.Core;
using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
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
    private readonly Action _toggleBrightnessFlyout;
    private readonly Func<HardwareSnapshot> _snapshotProvider;
    private readonly Func<int?> _spectrumLiveBarCountProvider;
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
        Action toggleBrightnessFlyout,
        Func<HardwareSnapshot> snapshotProvider,
        Func<int?> spectrumLiveBarCountProvider)
    {
        _store = store;
        _fullscreenDetector = fullscreenDetector;
        _releaseChecker = releaseChecker;
        _optimizerService = optimizerService;
        _themeSwitchService = themeSwitchService;
        _brightnessService = brightnessService;
        _toggleBrightnessFlyout = toggleBrightnessFlyout;
        _snapshotProvider = snapshotProvider;
        _spectrumLiveBarCountProvider = spectrumLiveBarCountProvider;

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
        _modulePages["Optimization"] = BuildOptimizationPage();
        _modulePages["Diagnostics"] = BuildDiagnosticsPage();

        SyncControlsFromStore();
        RenderSavedProfiles();
        _isInitializing = false;
        NavigateTo("Brightness");
    }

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
        var isDesktopModule = _currentPageId is "Taskbar" or "Icons" or "Spectrum" or "Monitor" or "Brightness" or "Theme";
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
            string name;
            do
            {
                name = $"我的配置-{index++}";
            }
            while (_store.ProfileLibrary.Profiles.Any(profile => string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase)));

            _store.SaveCurrentAsProfile(name);
            RenderSavedProfiles();
        }
        catch (SettingsTransferException exception)
        {
            ShowWarning(exception.Message);
        }
    }

    private void ExportProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "AuraBarWin 配置 (*.json)|*.json",
            FileName = $"AuraBarWin-settings-{DateTime.Now:yyyyMMdd}.json",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            _store.ExportToFile(dialog.FileName);
            System.Windows.MessageBox.Show(this, $"已导出到：{dialog.FileName}", AppMetadata.AppName, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            ShowWarning(exception.Message);
        }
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
            var name = Path.GetFileNameWithoutExtension(dialog.FileName);
            _store.ImportFromFile(dialog.FileName, $"{name}-{DateTime.Now:HHmmss}");
            SyncControlsFromStore();
            RenderSavedProfiles();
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
            var delete = CreateButton("删除", (_, _) =>
            {
                _store.DeleteProfile(profile.Id);
                RenderSavedProfiles();
            });
            actions.Children.Add(apply);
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
