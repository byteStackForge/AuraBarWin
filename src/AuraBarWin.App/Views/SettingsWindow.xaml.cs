using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AuraBarWin.App.Services;
using AuraBarWin.Core;
using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using AuraBarWin.Native.Services;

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

    private readonly AppSettingsStore _store;
    private readonly IFullscreenDetector _fullscreenDetector;
    private readonly GitHubGiteeReleaseChecker _releaseChecker;
    private readonly Win10SystemOptimizerService _optimizerService;
    private readonly WindowsDisplayBrightnessService _brightnessService;
    private readonly WindowsThemeSwitchService _themeSwitchService;
    private readonly Func<HardwareSnapshot> _snapshotProvider;
    private readonly Dictionary<string, UIElement> _modulePages = [];
    private readonly Dictionary<string, FrameworkElement> _controls = [];
    private readonly Dictionary<string, DynamicRuleEditor> _ruleEditors = [];
    private bool _isInitializing = true;

    public SettingsWindow(
        AppSettingsStore store,
        IFullscreenDetector fullscreenDetector,
        GitHubGiteeReleaseChecker releaseChecker,
        Win10SystemOptimizerService optimizerService,
        WindowsDisplayBrightnessService brightnessService,
        WindowsThemeSwitchService themeSwitchService,
        Func<HardwareSnapshot> snapshotProvider)
    {
        _store = store;
        _fullscreenDetector = fullscreenDetector;
        _releaseChecker = releaseChecker;
        _optimizerService = optimizerService;
        _brightnessService = brightnessService;
        _themeSwitchService = themeSwitchService;
        _snapshotProvider = snapshotProvider;

        InitializeComponent();
        SidebarVersionText.Text = $"v{AppMetadata.Version}";
        AboutVersionBadge.Text = $"v{AppMetadata.Version}";

        _modulePages["Taskbar"] = BuildTaskbarPage();
        _modulePages["Spectrum"] = BuildSpectrumPage();
        _modulePages["Monitor"] = BuildMonitorPage();
        _modulePages["Theme"] = BuildThemePage();
        _modulePages["Brightness"] = BuildBrightnessPage();
        _modulePages["Optimization"] = BuildOptimizationPage();

        SyncControlsFromStore();
        RenderSavedProfiles();
        _isInitializing = false;
        NavigateTo("AppSettings");
    }

    private void NavigationButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string pageId })
        {
            NavigateTo(pageId);
        }
    }

    private void NavigateTo(string pageId)
    {
        AppSettingsPage.Visibility = pageId == "AppSettings" ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = pageId == "About" ? Visibility.Visible : Visibility.Collapsed;
        ModulePageHost.Visibility = pageId is "AppSettings" or "About" ? Visibility.Collapsed : Visibility.Visible;

        PageHeaderText.Text = pageId switch
        {
            "Taskbar" => "透明任务栏",
            "Spectrum" => "音频频谱",
            "Monitor" => "任务栏监控",
            "Theme" => "自动暗模式",
            "Brightness" => "显示器亮度",
            "Optimization" => "装机优化与系统工具",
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
        else if (pageId == "Brightness")
        {
            RefreshMonitorRows();
        }
        else if (pageId == "Optimization")
        {
            RenderSystemTweaks();
        }
    }

    private void SyncControlsFromStore()
    {
        _isInitializing = true;
        try
        {
            SelectComboByTag(LanguageComboBox, _store.Portable.Language.ToString());
            SelectComboByTag(TrayRightClickCombo, _store.Portable.TrayRightClickAction.ToString());
            LaunchAtLoginToggle.IsChecked = _store.Local.LaunchAtLogin;
            AutoUpdateToggle.IsChecked = _store.Portable.AutoCheckForUpdates;

            SyncTaskbarControls();
            SyncSpectrumControls();
            SyncMonitorControls();
            SyncThemeControls();
            SyncBrightnessControls();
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

    private void LaunchAtLoginToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_isInitializing)
        {
            _store.UpdateLocal(current => current with { LaunchAtLogin = LaunchAtLoginToggle.IsChecked == true });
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
        Width = 1060;
        Height = 740;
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

    private static StackPanel CreateLabel(string title, string description)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
        if (!string.IsNullOrWhiteSpace(description))
        {
            stack.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)System.Windows.Application.Current.FindResource("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 480,
                Margin = new Thickness(0, 3, 12, 0),
            });
        }
        return stack;
    }

    private DockPanel CreateToggleRow(string key, string title, string description, RoutedEventHandler handler)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var toggle = Register(key, new System.Windows.Controls.CheckBox { Style = (Style)FindResource("AppleToggleSwitchStyle"), VerticalAlignment = VerticalAlignment.Center });
        toggle.Click += handler;
        DockPanel.SetDock(toggle, Dock.Right);
        row.Children.Add(toggle);
        row.Children.Add(CreateLabel(title, description));
        return row;
    }

    private DockPanel CreateComboRow(
        string key,
        string title,
        string description,
        IEnumerable<(string Tag, string Text)> options,
        SelectionChangedEventHandler handler,
        double width = 180)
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
        row.Children.Add(CreateLabel(title, description));
        return row;
    }

    private DockPanel CreateTextRow(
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
        return row;
    }

    private DockPanel CreateSliderRow(
        string key,
        string title,
        string description,
        double minimum,
        double maximum,
        double tick,
        RoutedPropertyChangedEventHandler<double> handler,
        double width = 190)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var host = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var valueText = Register($"{key}.text", new TextBlock
        {
            Width = 48,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
            FontSize = 11.5,
        });
        var slider = Register(key, new Slider
        {
            Width = width,
            Minimum = minimum,
            Maximum = maximum,
            TickFrequency = tick,
            IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });
        slider.ValueChanged += handler;
        DockPanel.SetDock(host, Dock.Right);
        host.Children.Add(slider);
        host.Children.Add(valueText);
        row.Children.Add(host);
        row.Children.Add(CreateLabel(title, description));
        return row;
    }

    private Button CreateButton(string content, RoutedEventHandler handler, bool primary = false)
    {
        var button = new Button
        {
            Content = content,
            Style = (Style)FindResource(primary ? "PrimaryPillButtonStyle" : "SecondaryPillButtonStyle"),
        };
        button.Click += handler;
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
