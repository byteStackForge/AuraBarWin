using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AuraBarWin.App.Services;
using AuraBarWin.Core;
using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Updates;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettingsStore _store;
    private readonly IFullscreenDetector _fullscreenDetector;
    private readonly GitHubGiteeReleaseChecker _releaseChecker;
    private readonly Win10SystemOptimizerService _optimizerService;
    private readonly UpdateCheckPolicy _updatePolicy = new();
    private bool _isInitializing;

    public SettingsWindow(
        AppSettingsStore store,
        IFullscreenDetector fullscreenDetector,
        GitHubGiteeReleaseChecker releaseChecker,
        Win10SystemOptimizerService optimizerService)
    {
        _isInitializing = true;
        _store = store;
        _fullscreenDetector = fullscreenDetector;
        _releaseChecker = releaseChecker;
        _optimizerService = optimizerService;
        InitializeComponent();

        SidebarVersionText.Text = $"v{AppMetadata.Version}";
        AboutVersionBadge.Text = $"v{AppMetadata.Version}";
        AboutEditionBadge.Text = AppMetadata.EditionBadge;
        AutoLogonUserBox.Text = Environment.UserName;

        SyncControlsFromStore();
        RenderSavedProfiles();
    }

    private void SyncControlsFromStore()
    {
        _isInitializing = true;
        try
        {
            SelectComboByTag(LanguageComboBox, _store.Portable.Language.ToString());
            SelectComboByTag(TaskbarNormalModeCombo, _store.Portable.TaskbarAppearance.NormalState.ToString());
            SelectComboByTag(TaskbarMaximizedModeCombo, _store.Portable.TaskbarAppearance.MaximizedWindowState.ToString());
            SelectComboByTag(WindowsThemeModeCombo, _store.Portable.ThemeSwitch.WindowsMode.ToString());
            SelectComboByTag(AppThemeModeCombo, _store.Portable.ThemeSwitch.AppMode.ToString());
            SelectComboByTag(MonitorClickActionCombo, _store.Portable.MonitorBar.ClickAction.ToString());
            SelectComboByTag(VolumeScrollModeCombo, _store.Portable.AudioBrightness.VolumeScrollMode.ToString());
            SelectComboByTag(BrightnessScrollModeCombo, _store.Portable.AudioBrightness.BrightnessScrollMode.ToString());

            LaunchAtLoginToggle.IsChecked = _store.Local.LaunchAtLogin;
            HardwareSensorDriverToggle.IsChecked = _store.Local.HardwareSensorDriverEnabled;
            AutoUpdateToggle.IsChecked = _store.Portable.AutoCheckForUpdates;
            TaskbarTransparentToggle.IsChecked = _store.Portable.TaskbarAppearance.Enabled;

            ThemeSwitchEnabledToggle.IsChecked = _store.Portable.ThemeSwitch.Enabled;
            LightStartHourBox.Text = _store.Portable.ThemeSwitch.LightStartHour.ToString();
            DarkStartHourBox.Text = _store.Portable.ThemeSwitch.DarkStartHour.ToString();
            TitleBarAccentToggle.IsChecked = _store.Portable.ThemeSwitch.AccentColorOnTitleBars;
            TaskbarDarkAccentToggle.IsChecked = _store.Portable.ThemeSwitch.AccentColorOnTaskbarInDarkMode;
            ColorFilterToggle.IsChecked = _store.Portable.ThemeSwitch.ColorFilterEnabled;

            SpectrumEnabledToggle.IsChecked = _store.Portable.AudioSpectrum.Enabled;
            SpectrumBarCountSlider.Value = _store.Portable.AudioSpectrum.BarCount;
            SpectrumBarCountText.Text = $"{_store.Portable.AudioSpectrum.BarCount}";
            SpectrumSensitivitySlider.Value = _store.Portable.AudioSpectrum.Sensitivity;
            SpectrumSensitivityText.Text = $"{_store.Portable.AudioSpectrum.Sensitivity:0.0}x";
            SpectrumGradientToggle.IsChecked = _store.Portable.AudioSpectrum.UseGradient;
            SpectrumPauseFullscreenToggle.IsChecked = _store.Portable.AudioSpectrum.PauseInFullscreen;

            MonitorBarEnabledToggle.IsChecked = _store.Portable.MonitorBar.Enabled;
            MonitorBoldTextToggle.IsChecked = _store.Portable.MonitorBar.BoldText;
            RenderMonitorColumnEditors();

            ShowPerAppMixerToggle.IsChecked = _store.Portable.AudioBrightness.ShowPerAppVolumeMixer;
            SyncMonitorsToggle.IsChecked = _store.Portable.AudioBrightness.SyncExternalMonitorBrightness;

            PanelSpacingSlider.Value = _store.Portable.StatusPanel.FloatingCardSpacing;
            PanelSpacingText.Text = $"{_store.Portable.StatusPanel.FloatingCardSpacing:0}pt";
            PanelOpacitySlider.Value = _store.Portable.StatusPanel.AcrylicOpacity;
            PanelOpacityText.Text = $"{Math.Round(_store.Portable.StatusPanel.AcrylicOpacity * 100)}%";
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag as string, tag, StringComparison.Ordinal))
            {
                combo.SelectedItem = item;
                return;
            }
        }
    }

    private void RenderMonitorColumnEditors()
    {
        MonitorColumnsEditorPanel.Children.Clear();
        foreach (var col in _store.Portable.MonitorBar.Columns)
        {
            var columnId = col.ColumnId;
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var toggle = new System.Windows.Controls.CheckBox
            {
                IsChecked = col.TopRow.Visible || col.BottomRow.Visible,
                Style = (Style)FindResource("AppleToggleSwitchStyle"),
            };
            DockPanel.SetDock(toggle, Dock.Right);
            toggle.Click += (_, _) =>
            {
                var visible = toggle.IsChecked == true;
                _store.UpdatePortable(current =>
                {
                    var updatedColumns = current.MonitorBar.Columns
                        .Select(c => c.ColumnId == columnId
                            ? c with
                            {
                                TopRow = c.TopRow with { Visible = visible },
                                BottomRow = c.BottomRow with { Visible = visible && !string.IsNullOrEmpty(c.BottomRow.Label) },
                            }
                            : c)
                        .ToList();
                    return current with { MonitorBar = current.MonitorBar with { Columns = updatedColumns } };
                });
            };
            row.Children.Add(toggle);
            var desc = string.IsNullOrEmpty(col.BottomRow.Label)
                ? $"{col.TopRow.Label} ({col.TopRow.Kind})"
                : $"{col.TopRow.Label} / {col.BottomRow.Label}";
            row.Children.Add(new TextBlock { Text = desc, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            MonitorColumnsEditorPanel.Children.Add(row);
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing || SidebarList is null)
        {
            return;
        }

        var query = SearchBox.Text ?? string.Empty;
        var matches = SettingsSearchCatalog.Search(query)
            .Select(item => item.PageId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (ListBoxItem item in SidebarList.Items)
        {
            var tag = item.Tag as string ?? string.Empty;
            item.Visibility = string.IsNullOrWhiteSpace(query) || matches.Contains(tag)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private void SidebarList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || AppSettingsPage is null || SidebarList.SelectedItem is not ListBoxItem selected || selected.Tag is not string pageId)
        {
            return;
        }

        AppSettingsPage.Visibility = pageId == "AppSettings" ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = pageId == "About" ? Visibility.Visible : Visibility.Collapsed;
        TaskbarPage.Visibility = pageId == "Appearance.Taskbar" ? Visibility.Visible : Visibility.Collapsed;
        ThemeSwitchPage.Visibility = pageId == "Appearance.Theme" ? Visibility.Visible : Visibility.Collapsed;
        SpectrumPage.Visibility = pageId == "Appearance.Spectrum" ? Visibility.Visible : Visibility.Collapsed;
        MonitorPage.Visibility = pageId is "Appearance.MonitorLayout" or "Monitoring.Sensors" ? Visibility.Visible : Visibility.Collapsed;
        AudioBrightnessPage.Visibility = pageId is "System.Audio" or "System.Brightness" ? Visibility.Visible : Visibility.Collapsed;
        OptimizationPage.Visibility = pageId == "System.Optimization" ? Visibility.Visible : Visibility.Collapsed;
        StatusPanelPage.Visibility = pageId == "StatusPanel" ? Visibility.Visible : Visibility.Collapsed;

        if (pageId == "System.Optimization")
        {
            RenderSystemTweaks();
        }

        if (pageId == "AppSettings")
        {
            PageHeaderText.SetResourceReference(TextBlock.TextProperty, "Nav.AppSettings");
            return;
        }

        if (pageId == "About")
        {
            PageHeaderText.SetResourceReference(TextBlock.TextProperty, "Nav.About");
            return;
        }

        var catalogItem = SettingsSearchCatalog.AllItems.FirstOrDefault(item => item.PageId == pageId);
        PageHeaderText.Text = catalogItem?.TitleZh ?? pageId;
    }

    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || LanguageComboBox.SelectedItem is not ComboBoxItem item || item.Tag is not string tag)
        {
            return;
        }

        if (Enum.TryParse<AppLanguage>(tag, out var language))
        {
            _store.UpdatePortable(current => current with { Language = language });
            RenderSavedProfiles();
        }
    }

    private void LaunchAtLoginToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        var enabled = LaunchAtLoginToggle.IsChecked == true;
        _store.UpdateLocal(current => current with { LaunchAtLogin = enabled });
    }

    private void AutoUpdateToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        var enabled = AutoUpdateToggle.IsChecked == true;
        _store.UpdatePortable(current => current with { AutoCheckForUpdates = enabled });
    }

    private void TaskbarTransparentToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        var enabled = TaskbarTransparentToggle.IsChecked == true;
        _store.UpdatePortable(current => current with
        {
            TaskbarAppearance = current.TaskbarAppearance with { Enabled = enabled },
        });
    }

    private void TaskbarModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing ||
            TaskbarNormalModeCombo.SelectedItem is not ComboBoxItem normalItem ||
            TaskbarMaximizedModeCombo.SelectedItem is not ComboBoxItem maxItem)
        {
            return;
        }

        if (Enum.TryParse<TaskbarAccentMode>(normalItem.Tag as string, out var normalMode) &&
            Enum.TryParse<TaskbarAccentMode>(maxItem.Tag as string, out var maxMode))
        {
            _store.UpdatePortable(c => c with
            {
                TaskbarAppearance = c.TaskbarAppearance with
                {
                    NormalState = normalMode,
                    MaximizedWindowState = maxMode,
                },
            });
        }
    }

    private void ThemeConfigChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        _store.UpdatePortable(c => c with
        {
            ThemeSwitch = c.ThemeSwitch with
            {
                Enabled = ThemeSwitchEnabledToggle.IsChecked == true,
                AccentColorOnTitleBars = TitleBarAccentToggle.IsChecked == true,
                AccentColorOnTaskbarInDarkMode = TaskbarDarkAccentToggle.IsChecked == true,
                ColorFilterEnabled = ColorFilterToggle.IsChecked == true,
            },
        });
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing ||
            WindowsThemeModeCombo.SelectedItem is not ComboBoxItem winItem ||
            AppThemeModeCombo.SelectedItem is not ComboBoxItem appItem)
        {
            return;
        }

        if (Enum.TryParse<ThemeModePolicy>(winItem.Tag as string, out var winMode) &&
            Enum.TryParse<AppThemeModePolicy>(appItem.Tag as string, out var appMode))
        {
            _store.UpdatePortable(c => c with
            {
                ThemeSwitch = c.ThemeSwitch with
                {
                    WindowsMode = winMode,
                    AppMode = appMode,
                },
            });
        }
    }

    private void ThemeScheduleBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        if (int.TryParse(LightStartHourBox.Text, out var lightHour) &&
            int.TryParse(DarkStartHourBox.Text, out var darkHour))
        {
            lightHour = Math.Clamp(lightHour, 0, 23);
            darkHour = Math.Clamp(darkHour, 0, 23);
            LightStartHourBox.Text = lightHour.ToString();
            DarkStartHourBox.Text = darkHour.ToString();
            _store.UpdatePortable(c => c with
            {
                ThemeSwitch = c.ThemeSwitch with
                {
                    LightStartHour = lightHour,
                    DarkStartHour = darkHour,
                },
            });
        }
    }

    private void RenderSystemTweaks()
    {
        var isAdmin = _optimizerService.IsAdministrator();
        AdminStatusText.Text = isAdmin ? "当前权限：管理员（全部开关可直接生效）" : "当前权限：标准用户（部分服务与 SSD 优化需提权）";
        RestartAdminButton.Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;

        SystemTweaksListPanel.Children.Clear();
        foreach (var state in _optimizerService.InspectAll())
        {
            var tweakId = state.Definition.Id;
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            var toggle = new System.Windows.Controls.CheckBox
            {
                IsChecked = state.IsOptimized,
                Style = (Style)FindResource("AppleToggleSwitchStyle"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(toggle, Dock.Right);
            toggle.Click += (_, _) =>
            {
                var enable = toggle.IsChecked == true;
                var result = _optimizerService.ApplyTweak(tweakId, enable);
                if (!result.Success)
                {
                    toggle.IsChecked = !enable;
                    System.Windows.MessageBox.Show(this, result.Message, AppMetadata.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };

            row.Children.Add(toggle);
            var info = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            var badge = state.Definition.CautionWarning ? " [谨慎]" : (state.Definition.RequiresAdmin ? " [需管理员]" : string.Empty);
            info.Children.Add(new TextBlock
            {
                Text = state.Definition.TitleZh + badge,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
            });
            info.Children.Add(new TextBlock
            {
                Text = state.Definition.DescriptionZh,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
                Margin = new Thickness(0, 2, 0, 0),
            });
            row.Children.Add(info);
            SystemTweaksListPanel.Children.Add(row);
        }
    }

    private void RefreshTweaksButton_Click(object sender, RoutedEventArgs e) => RenderSystemTweaks();

    private void RestartAdminButton_Click(object sender, RoutedEventArgs e)
    {
        var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
        if (_optimizerService.RestartAsAdministrator(exePath))
        {
            System.Windows.Application.Current.Shutdown();
        }
    }

    private void CheckActivationButton_Click(object sender, RoutedEventArgs e)
    {
        var output = _optimizerService.QueryWindowsActivationStatus();
        System.Windows.MessageBox.Show(this, output, "Win10 激活状态检测 (slmgr)", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OpenNetplwizButton_Click(object sender, RoutedEventArgs e) => _optimizerService.LaunchNetplwiz();

    private void OpenDiskCleanupButton_Click(object sender, RoutedEventArgs e) => _optimizerService.LaunchDiskCleanup();

    private void EnableAutoLogonButton_Click(object sender, RoutedEventArgs e)
    {
        var result = _optimizerService.ConfigureAutoLogon(AutoLogonUserBox.Text, AutoLogonPasswordBox.Password, enabled: true);
        System.Windows.MessageBox.Show(this, result.Message, AppMetadata.AppName, MessageBoxButton.OK, result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void DisableAutoLogonButton_Click(object sender, RoutedEventArgs e)
    {
        var result = _optimizerService.ConfigureAutoLogon(AutoLogonUserBox.Text, string.Empty, enabled: false);
        System.Windows.MessageBox.Show(this, result.Message, AppMetadata.AppName, MessageBoxButton.OK, result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void SpectrumConfigChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        _store.UpdatePortable(c => c with
        {
            AudioSpectrum = c.AudioSpectrum with
            {
                Enabled = SpectrumEnabledToggle.IsChecked == true,
                UseGradient = SpectrumGradientToggle.IsChecked == true,
                PauseInFullscreen = SpectrumPauseFullscreenToggle.IsChecked == true,
            },
        });
    }

    private void SpectrumSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing)
        {
            return;
        }

        var bars = (int)Math.Round(SpectrumBarCountSlider.Value);
        var sens = Math.Round(SpectrumSensitivitySlider.Value, 1);
        SpectrumBarCountText.Text = $"{bars}";
        SpectrumSensitivityText.Text = $"{sens:0.0}x";
        _store.UpdatePortable(c => c with
        {
            AudioSpectrum = c.AudioSpectrum with { BarCount = bars, Sensitivity = sens },
        });
    }

    private void MonitorConfigChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        _store.UpdatePortable(c => c with
        {
            MonitorBar = c.MonitorBar with
            {
                Enabled = MonitorBarEnabledToggle.IsChecked == true,
                BoldText = MonitorBoldTextToggle.IsChecked == true,
            },
        });
    }

    private void MonitorClickActionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || MonitorClickActionCombo.SelectedItem is not ComboBoxItem item)
        {
            return;
        }

        if (Enum.TryParse<MonitorBarClickAction>(item.Tag as string, out var action))
        {
            _store.UpdatePortable(c => c with
            {
                MonitorBar = c.MonitorBar with { ClickAction = action },
            });
        }
    }

    private void HardwareSensorDriverToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        var enabled = HardwareSensorDriverToggle.IsChecked == true;
        _store.UpdateLocal(c => c with { HardwareSensorDriverEnabled = enabled });
    }

    private void AudioBrightnessConfigChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing)
        {
            return;
        }

        _store.UpdatePortable(c => c with
        {
            AudioBrightness = c.AudioBrightness with
            {
                ShowPerAppVolumeMixer = ShowPerAppMixerToggle.IsChecked == true,
                SyncExternalMonitorBrightness = SyncMonitorsToggle.IsChecked == true,
            },
        });
    }

    private void AudioBrightnessCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing ||
            VolumeScrollModeCombo.SelectedItem is not ComboBoxItem volItem ||
            BrightnessScrollModeCombo.SelectedItem is not ComboBoxItem briItem)
        {
            return;
        }

        if (Enum.TryParse<ScrollWheelTriggerMode>(volItem.Tag as string, out var volMode) &&
            Enum.TryParse<ScrollWheelTriggerMode>(briItem.Tag as string, out var briMode))
        {
            _store.UpdatePortable(c => c with
            {
                AudioBrightness = c.AudioBrightness with
                {
                    VolumeScrollMode = volMode,
                    BrightnessScrollMode = briMode,
                },
            });
        }
    }

    private void StatusPanelSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing)
        {
            return;
        }

        var spacing = Math.Round(PanelSpacingSlider.Value);
        var opacity = Math.Round(PanelOpacitySlider.Value, 2);
        PanelSpacingText.Text = $"{spacing:0}pt";
        PanelOpacityText.Text = $"{Math.Round(opacity * 100)}%";
        _store.UpdatePortable(c => c with
        {
            StatusPanel = c.StatusPanel with { FloatingCardSpacing = spacing, AcrylicOpacity = opacity },
        });
    }

    private void ResetWindowSizeButton_Click(object sender, RoutedEventArgs e)
    {
        Width = 980;
        Height = 680;
    }

    private void SaveCurrentProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var nextIndex = _store.ProfileLibrary.Profiles.Count + 1;
        var name = $"我的配置-{nextIndex}";
        try
        {
            _store.SaveCurrentAsProfile(name);
            RenderSavedProfiles();
        }
        catch (SettingsTransferException ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, AppMetadata.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ExportProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "AuraBarWin Profile (*.json)|*.json",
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
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, AppMetadata.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ImportProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "AuraBarWin Profile (*.json)|*.json",
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var defaultName = Path.GetFileNameWithoutExtension(dialog.FileName);
            _store.ImportFromFile(dialog.FileName, $"{defaultName}-{DateTime.Now:HHmmss}");
            SyncControlsFromStore();
            RenderSavedProfiles();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, AppMetadata.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RenderSavedProfiles()
    {
        SavedProfilesPanel.Children.Clear();
        if (_store.ProfileLibrary.Profiles.Count == 0)
        {
            var emptyText = new TextBlock
            {
                FontSize = 12,
                Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
                Margin = new Thickness(0, 4, 0, 4),
            };
            emptyText.SetResourceReference(TextBlock.TextProperty, "Settings.Profiles.Empty");
            SavedProfilesPanel.Children.Add(emptyText);
            return;
        }

        foreach (var profile in _store.ProfileLibrary.Profiles)
        {
            var isActive = _store.ProfileLibrary.ActiveProfileId == profile.Id;
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };

            var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            DockPanel.SetDock(actions, Dock.Right);

            var applyBtn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("SecondaryPillButtonStyle"),
                Margin = new Thickness(0, 0, 6, 0),
            };
            applyBtn.SetResourceReference(ContentControl.ContentProperty, "Settings.Profiles.Apply");
            applyBtn.Click += (_, _) =>
            {
                _store.ApplyProfile(profile.Id);
                SyncControlsFromStore();
                RenderSavedProfiles();
            };

            var deleteBtn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("SecondaryPillButtonStyle"),
            };
            deleteBtn.SetResourceReference(ContentControl.ContentProperty, "Settings.Profiles.Delete");
            deleteBtn.Click += (_, _) =>
            {
                _store.DeleteProfile(profile.Id);
                RenderSavedProfiles();
            };

            actions.Children.Add(applyBtn);
            actions.Children.Add(deleteBtn);
            row.Children.Add(actions);

            var infoStack = new StackPanel();
            var titleLine = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            titleLine.Children.Add(new TextBlock
            {
                Text = profile.Name,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 8, 0),
            });

            if (isActive)
            {
                var badge = new TextBlock
                {
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (System.Windows.Media.Brush)FindResource("AccentGreenBrush"),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                badge.SetResourceReference(TextBlock.TextProperty, "Settings.Profiles.RecentlyUsed");
                titleLine.Children.Add(badge);
            }

            infoStack.Children.Add(titleLine);
            infoStack.Children.Add(new TextBlock
            {
                Text = $"保存于 {profile.UpdatedAtUtc.ToLocalTime():yyyy年MM月dd日 HH:mm}",
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
                Margin = new Thickness(0, 2, 0, 0),
            });

            row.Children.Add(infoStack);
            SavedProfilesPanel.Children.Add(row);
        }
    }

    private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        var release = await _releaseChecker.FetchLatestReleaseAsync();
        if (release is null)
        {
            System.Windows.MessageBox.Show(this, "暂未获取到远程 Release（仓库尚未发布正式版本或网络受限）。", AppMetadata.AppName, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var decision = _updatePolicy.EvaluateRelease(
            AppMetadata.Version,
            release,
            _store.Local.SkippedUpdateVersion,
            _fullscreenDetector.IsFullscreenAppActive(),
            _store.Portable.DeferUpdatesDuringFullscreen,
            isManualCheck: true);

        if (decision == UpdateDecision.PromptUser && System.Windows.Application.Current is App app)
        {
            app.ShowUpdatePromptWindow(release);
            return;
        }

        System.Windows.MessageBox.Show(this, $"当前已是最新版本 v{AppMetadata.Version}。", AppMetadata.AppName, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OpenGitHubButton_Click(object sender, RoutedEventArgs e) => OpenUrl(AppMetadata.GitHubRepositoryUrl);
    private void OpenGiteeButton_Click(object sender, RoutedEventArgs e) => OpenUrl(AppMetadata.GiteeRepositoryUrl);
    private void OpenReleasesButton_Click(object sender, RoutedEventArgs e) => OpenUrl(AppMetadata.GitHubReleasesUrl);
    private void OpenReferenceButton_Click(object sender, RoutedEventArgs e) => OpenUrl(AppMetadata.InspiredByProjectUrl);

    private static void OpenUrl(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
