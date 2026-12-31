using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AuraBarWin.App.Services;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Modules;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views.Popover;

public partial class StatusPanelWindow : Window
{
    private readonly AppSettingsStore _store;
    private readonly WasapiAudioControlService _audioService;
    private readonly WindowsDisplayBrightnessService _brightnessService;
    private readonly Action _openSettingsAction;
    private IReadOnlyList<AudioEndpointInfo> _outputDevices = [];
    private IReadOnlyList<DisplayBrightnessInfo> _displays = [];
    private bool _isRefreshing;

    public event Action<bool>? PanelVisibilityChanged;

    public StatusPanelWindow(
        AppSettingsStore store,
        WasapiAudioControlService audioService,
        WindowsDisplayBrightnessService brightnessService,
        Action openSettingsAction)
    {
        _isRefreshing = true;
        _store = store;
        _audioService = audioService;
        _brightnessService = brightnessService;
        _openSettingsAction = openSettingsAction;
        InitializeComponent();
        _isRefreshing = false;
        SizeChanged += (_, _) =>
        {
            if (IsVisible)
            {
                PositionAboveTray();
            }
        };
    }

    public void TogglePanel(HardwareSnapshot latestSnapshot)
    {
        if (IsVisible)
        {
            HidePanel();
            return;
        }

        MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 24);
        ApplyPanelStyling();
        RefreshAudioAndDisplays();
        UpdateHardwareSnapshot(latestSnapshot);
        Show();
        PositionAboveTray();
        Activate();
        PanelVisibilityChanged?.Invoke(true);
    }

    public void HidePanel()
    {
        if (!IsVisible)
        {
            return;
        }

        Hide();
        PanelVisibilityChanged?.Invoke(false);
    }

    public void UpdateHardwareSnapshot(HardwareSnapshot snapshot)
    {
        LocalIpText.Text = $"IP: {snapshot.LocalIpAddress}";
        var up = ByteRateFormatter.Format(snapshot.UploadBytesPerSec).Trim();
        var down = ByteRateFormatter.Format(snapshot.DownloadBytesPerSec).Trim();
        var cpuTemp = snapshot.CpuTemperatureC.HasValue ? $" · {snapshot.CpuTemperatureC.Value:0}°C" : string.Empty;
        HardwareSummaryText.Text = $"CPU {snapshot.CpuUsagePercent:0}%{cpuTemp} · 内存 {snapshot.MemoryUsagePercent:0}% · ↑{up} ↓{down}";

        TopProcessesPanel.Children.Clear();
        foreach (var proc in snapshot.TopProcesses)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var mem = new TextBlock
            {
                Text = $"{proc.MemoryMb:0} MB",
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
            };
            DockPanel.SetDock(mem, Dock.Right);
            row.Children.Add(mem);
            row.Children.Add(new TextBlock
            {
                Text = proc.Name,
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("PrimaryTextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            TopProcessesPanel.Children.Add(row);
        }
    }

    private void ApplyPanelStyling()
    {
        var panelSettings = _store.Portable.StatusPanel;
        var spacing = Math.Clamp(panelSettings.FloatingCardSpacing, 2, 16);
        var radius = new CornerRadius(Math.Clamp(panelSettings.CardCornerRadius, 6, 22));
        var alpha = (byte)Math.Clamp((int)Math.Round(panelSettings.AcrylicOpacity * 255), 160, 252);
        var cardBg = new SolidColorBrush(System.Windows.Media.Color.FromArgb(alpha, 255, 255, 255));

        Border[] cards = [AudioCard, BrightnessCard, HardwareCard, QuickToggleCard];
        for (var i = 0; i < cards.Length; i++)
        {
            cards[i].CornerRadius = radius;
            cards[i].Background = cardBg;
            cards[i].Margin = i < cards.Length - 1 ? new Thickness(0, 0, 0, spacing) : new Thickness(0);
        }

        PerAppExpander.Visibility = _store.Portable.AudioBrightness.ShowPerAppVolumeMixer ? Visibility.Visible : Visibility.Collapsed;
        SyncBrightnessCheck.IsChecked = _store.Portable.AudioBrightness.SyncExternalMonitorBrightness;
        UpdateQuickToggleStyles();
    }

    private void RefreshAudioAndDisplays()
    {
        _isRefreshing = true;
        try
        {
            _outputDevices = _audioService.GetOutputDevices();
            OutputDeviceCombo.Items.Clear();
            AudioEndpointInfo? activeEndpoint = null;
            foreach (var endpoint in _outputDevices)
            {
                var item = new ComboBoxItem { Content = endpoint.FriendlyName, Tag = endpoint.Id };
                OutputDeviceCombo.Items.Add(item);
                if (endpoint.IsDefault)
                {
                    activeEndpoint = endpoint;
                    OutputDeviceCombo.SelectedItem = item;
                }
            }

            if (activeEndpoint is not null)
            {
                MasterVolumeSlider.Value = activeEndpoint.VolumePercent;
                MasterVolumeText.Text = activeEndpoint.IsMuted ? "静音" : $"{activeEndpoint.VolumePercent}%";
                MuteButton.Content = activeEndpoint.IsMuted ? "取消静音" : "静音";
            }

            AudioSessionsPanel.Children.Clear();
            var sessions = _audioService.GetActiveSessions();
            if (sessions.Count == 0)
            {
                AudioSessionsPanel.Children.Add(new TextBlock
                {
                    Text = "当前无活跃应用音频会话",
                    FontSize = 11.5,
                    Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
                });
            }
            else
            {
                foreach (var session in sessions)
                {
                    var stack = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
                    var header = new DockPanel();
                    var pctText = new TextBlock
                    {
                        Text = session.IsMuted ? "静音" : $"{session.VolumePercent}%",
                        FontSize = 11,
                        Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
                    };
                    DockPanel.SetDock(pctText, Dock.Right);
                    header.Children.Add(pctText);
                    header.Children.Add(new TextBlock { Text = session.DisplayName, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
                    stack.Children.Add(header);

                    var slider = new Slider { Minimum = 0, Maximum = 100, Value = session.VolumePercent, IsSnapToTickEnabled = true, TickFrequency = 1 };
                    var pid = session.ProcessId;
                    slider.ValueChanged += (_, args) =>
                    {
                        var value = (int)Math.Round(args.NewValue);
                        pctText.Text = $"{value}%";
                        _audioService.SetSessionVolume(pid, value);
                    };
                    stack.Children.Add(slider);
                    AudioSessionsPanel.Children.Add(stack);
                }
            }

            _displays = _brightnessService.GetDisplays();
            DisplaysPanel.Children.Clear();
            BrightnessPresetsRow.Visibility = _displays.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_displays.Count == 0)
            {
                DisplaysPanel.Children.Add(new TextBlock
                {
                    Text = "当前未检测到支持硬件亮度调节的显示器（需显示器开启 DDC/CI）",
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 11.5,
                    Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
                });
            }
            else
            {
                foreach (var display in _displays)
                {
                    var stack = new StackPanel { Margin = new Thickness(0, 3, 0, 4) };
                    var header = new DockPanel();
                    var pctText = new TextBlock
                    {
                        Text = $"{display.BrightnessPercent}%",
                        FontSize = 11.5,
                        Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
                    };
                    DockPanel.SetDock(pctText, Dock.Right);
                    header.Children.Add(pctText);
                    header.Children.Add(new TextBlock { Text = display.FriendlyName, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
                    stack.Children.Add(header);

                    var slider = new Slider { Minimum = 0, Maximum = 100, Value = display.BrightnessPercent, IsSnapToTickEnabled = true, TickFrequency = 1 };
                    var deviceId = display.DeviceId;
                    slider.ValueChanged += (_, args) =>
                    {
                        var level = (int)Math.Round(args.NewValue);
                        pctText.Text = $"{level}%";
                        if (_store.Portable.AudioBrightness.SyncExternalMonitorBrightness)
                        {
                            foreach (var other in _displays)
                            {
                                _ = _brightnessService.SetBrightnessAsync(other.DeviceId, level);
                            }
                        }
                        else
                        {
                            _ = _brightnessService.SetBrightnessAsync(deviceId, level);
                        }
                    };
                    stack.Children.Add(slider);
                    DisplaysPanel.Children.Add(stack);
                }
            }
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void PositionAboveTray()
    {
        var workArea = SystemParameters.WorkArea;
        UpdateLayout();
        var h = ActualHeight > 40 ? ActualHeight : DesiredSize.Height;
        if (h < 40)
        {
            h = 460;
        }

        Left = Math.Max(workArea.Left + 8, workArea.Right - Width - 10);
        Top = Math.Max(workArea.Top + 8, workArea.Bottom - h - 8);
    }

    private void UpdateQuickToggleStyles()
    {
        ToggleTransparentBtn.Opacity = _store.Portable.TaskbarAppearance.Enabled ? 1.0 : 0.55;
        ToggleSpectrumBtn.Opacity = _store.Portable.AudioSpectrum.Enabled ? 1.0 : 0.55;
        ToggleMonitorBtn.Opacity = _store.Portable.MonitorBar.Enabled ? 1.0 : 0.55;
        ToggleDarkModeBtn.Content = _store.Portable.ThemeSwitch.WindowsMode == AuraBarWin.Core.Settings.ThemeModePolicy.AlwaysLight ? "浅色" : "深色";
    }

    private void OutputDeviceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isRefreshing || OutputDeviceCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string id)
        {
            return;
        }

        _audioService.SetDefaultOutputDevice(id);
    }

    private void MasterVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isRefreshing)
        {
            return;
        }

        var level = (int)Math.Round(e.NewValue);
        MasterVolumeText.Text = $"{level}%";
        _audioService.SetMasterVolume(level);
    }

    private void MuteButton_Click(object sender, RoutedEventArgs e)
    {
        _audioService.ToggleMasterMute();
        RefreshAudioAndDisplays();
    }

    private void SyncBrightnessCheck_Click(object sender, RoutedEventArgs e)
    {
        var sync = SyncBrightnessCheck.IsChecked == true;
        _store.UpdatePortable(c => c with { AudioBrightness = c.AudioBrightness with { SyncExternalMonitorBrightness = sync } });
    }

    private void BrightnessPreset25_Click(object sender, RoutedEventArgs e) => ApplyBrightnessPreset(25);
    private void BrightnessPreset65_Click(object sender, RoutedEventArgs e) => ApplyBrightnessPreset(65);
    private void BrightnessPreset100_Click(object sender, RoutedEventArgs e) => ApplyBrightnessPreset(100);

    private void ApplyBrightnessPreset(int level)
    {
        foreach (var display in _displays)
        {
            _ = _brightnessService.SetBrightnessAsync(display.DeviceId, level);
        }

        RefreshAudioAndDisplays();
    }

    private void ToggleTransparentBtn_Click(object sender, RoutedEventArgs e)
    {
        _store.UpdatePortable(c => c with { TaskbarAppearance = c.TaskbarAppearance with { Enabled = !c.TaskbarAppearance.Enabled } });
        UpdateQuickToggleStyles();
    }

    private void ToggleSpectrumBtn_Click(object sender, RoutedEventArgs e)
    {
        _store.UpdatePortable(c => c with { AudioSpectrum = c.AudioSpectrum with { Enabled = !c.AudioSpectrum.Enabled } });
        UpdateQuickToggleStyles();
    }

    private void ToggleMonitorBtn_Click(object sender, RoutedEventArgs e)
    {
        _store.UpdatePortable(c => c with { MonitorBar = c.MonitorBar with { Enabled = !c.MonitorBar.Enabled } });
        UpdateQuickToggleStyles();
    }

    private void ToggleDarkModeBtn_Click(object sender, RoutedEventArgs e)
    {
        var nextMode = _store.Portable.ThemeSwitch.WindowsMode == AuraBarWin.Core.Settings.ThemeModePolicy.AlwaysLight
            ? AuraBarWin.Core.Settings.ThemeModePolicy.AlwaysDark
            : AuraBarWin.Core.Settings.ThemeModePolicy.AlwaysLight;
        _store.UpdatePortable(c => c with
        {
            ThemeSwitch = c.ThemeSwitch with { Enabled = true, WindowsMode = nextMode },
        });
        UpdateQuickToggleStyles();
    }

    private void OpenSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        HidePanel();
        _openSettingsAction();
    }

    private void Window_Deactivated(object sender, EventArgs e) => HidePanel();

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HidePanel();
        }
    }
}
