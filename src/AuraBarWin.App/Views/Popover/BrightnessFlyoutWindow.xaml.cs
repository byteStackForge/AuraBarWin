using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AuraBarWin.App.Services;
using AuraBarWin.Core.Brightness;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views.Popover;

public partial class BrightnessFlyoutWindow : Window
{
    private readonly AppSettingsStore _store;
    private readonly WindowsDisplayBrightnessService _brightnessService;
    private readonly Action _openBrightnessSettings;
    private bool _isRebuilding;

    public BrightnessFlyoutWindow(
        AppSettingsStore store,
        WindowsDisplayBrightnessService brightnessService,
        Action openBrightnessSettings)
    {
        InitializeComponent();
        _store = store;
        _brightnessService = brightnessService;
        _openBrightnessSettings = openBrightnessSettings;
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        Deactivated += (_, _) => Hide();
    }

    public void ToggleNearTray()
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        RebuildMonitors();
        PositionNearTray();
        Show();
        Activate();

        if (_store.Portable.DisplayBrightness.CheckCurrentValueOnOpen)
        {
            _ = RefreshAndRebuildAsync();
        }
    }

    public void RefreshIfVisible()
    {
        if (IsVisible)
        {
            RebuildMonitors();
        }
    }

    private async Task RefreshAndRebuildAsync()
    {
        try
        {
            await _brightnessService.RefreshDisplaysAsync(readCapabilities: false);
            Dispatcher.Invoke(() =>
            {
                if (IsVisible)
                {
                    RebuildMonitors();
                    PositionNearTray();
                }
            });
        }
        catch
        {
        }
    }

    private void RebuildMonitors()
    {
        _isRebuilding = true;
        try
        {
            MonitorsHost.Children.Clear();
            var settings = _store.Portable.DisplayBrightness;
            var displays = _brightnessService.GetCachedDisplays(includeHidden: false);
            SyncMonitorsCheckBox.IsChecked = settings.SyncAllMonitors;
            SyncMonitorsCheckBox.Visibility = displays.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

            if (displays.Count == 0)
            {
                MonitorsHost.Children.Add(new TextBlock
                {
                    Text = "暂未检测到支持 DDC/CI 或背光调节的实体显示器。\n请确认外接显示器 OSD 菜单已开启 DDC/CI，然后点击右上角「刷新」。",
                    FontSize = 12,
                    Foreground = (Brush)FindResource("SecondaryTextBrush"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(2, 8, 2, 8),
                });
                return;
            }

            foreach (var display in displays)
            {
                MonitorsHost.Children.Add(CreateMonitorCard(display, settings));
            }
        }
        finally
        {
            _isRebuilding = false;
        }
    }

    private Border CreateMonitorCard(DisplayMonitorInfo monitor, DisplayBrightnessSettings settings)
    {
        var perMonitor = settings.Monitors.FirstOrDefault(m =>
            string.Equals(m.MonitorKey, monitor.MonitorKey, StringComparison.OrdinalIgnoreCase));
        var card = new Border
        {
            Background = (Brush)FindResource("InputBackgroundBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(11, 9, 11, 9),
            Margin = new Thickness(0, 0, 0, 8),
        };
        var stack = new StackPanel();

        var titleRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var methodBadge = new Border
        {
            Background = (Brush)FindResource("PillBackgroundBrush"),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1, 6, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = monitor.CommunicationMethod,
                FontSize = 10,
                Foreground = (Brush)FindResource("SecondaryTextBrush"),
            },
        };
        DockPanel.SetDock(methodBadge, Dock.Right);
        titleRow.Children.Add(methodBadge);
        titleRow.Children.Add(new TextBlock
        {
            Text = _brightnessService.ResolveDisplayName(monitor),
            FontSize = 12.8,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("PrimaryTextBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        stack.Children.Add(titleRow);

        var brightnessValue = _brightnessService.GetCurrentBrightness(monitor.MonitorKey);
        stack.Children.Add(CreateMetricSliderRow("亮度", brightnessValue, 0, 100, val =>
        {
            if (_isRebuilding)
            {
                return;
            }

            if (_store.Portable.DisplayBrightness.SyncAllMonitors)
            {
                foreach (var target in _brightnessService.GetCachedDisplays(includeHidden: false))
                {
                    _brightnessService.SetBrightness(target.MonitorKey, val, notifyOsd: false);
                }
            }
            else
            {
                _brightnessService.SetBrightness(monitor.MonitorKey, val, notifyOsd: false);
            }
        }));

        if (monitor.SupportsDdcCi && perMonitor is not null)
        {
            if (perMonitor.ContrastEnabled)
            {
                var contrast = _brightnessService.GetCurrentContrast(monitor.MonitorKey);
                stack.Children.Add(CreateMetricSliderRow("对比度", contrast, perMonitor.ContrastMin, perMonitor.ContrastMax, val =>
                {
                    if (!_isRebuilding) _brightnessService.SetContrast(monitor.MonitorKey, val);
                }));
            }

            if (perMonitor.VolumeEnabled)
            {
                var volume = _brightnessService.GetCurrentVolume(monitor.MonitorKey);
                stack.Children.Add(CreateMetricSliderRow("音量", volume, perMonitor.VolumeMin, perMonitor.VolumeMax, val =>
                {
                    if (!_isRebuilding) _brightnessService.SetVolume(monitor.MonitorKey, val);
                }));
            }

            foreach (var custom in perMonitor.CustomVcpFeatures.Where(f => f.Enabled))
            {
                var vcpCode = BrightnessValueMapper.ParseVcpCodeOrDefault(custom.VcpCodeHex, 0x10);
                var minV = Math.Min(custom.MinValue, custom.MaxValue);
                var maxV = Math.Max(custom.MinValue, custom.MaxValue);
                stack.Children.Add(CreateMetricSliderRow(custom.Name, minV, minV, Math.Max(minV + 1, maxV), val =>
                {
                    if (!_isRebuilding) _brightnessService.SetCustomVcp(monitor.MonitorKey, vcpCode, val);
                }, suffix: string.Empty));
            }

            if (perMonitor.InputSwitchEnabled && monitor.InputSources.Count > 0)
            {
                var inputWrap = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
                foreach (var src in monitor.InputSources)
                {
                    var btn = new Button
                    {
                        Content = src.Label,
                        Style = (Style)FindResource("SecondaryPillButtonStyle"),
                        FontSize = 10.5,
                        Padding = new Thickness(8, 2, 8, 2),
                        Margin = new Thickness(0, 0, 5, 4),
                    };
                    var captured = src.VcpValue;
                    btn.Click += (_, _) => _brightnessService.SetInputSource(monitor.MonitorKey, captured);
                    inputWrap.Children.Add(btn);
                }

                stack.Children.Add(inputWrap);
            }

            if (perMonitor.PowerStateEnabled)
            {
                var powerBtn = new Button
                {
                    Content = "关闭此显示器电源",
                    Style = (Style)FindResource("SecondaryPillButtonStyle"),
                    FontSize = 10.5,
                    Padding = new Thickness(9, 3, 9, 3),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 4, 0, 0),
                };
                powerBtn.Click += (_, _) => _brightnessService.TurnOffDisplays(settings.PowerOffBehavior, monitor.MonitorKey);
                stack.Children.Add(powerBtn);
            }
        }

        card.Child = stack;
        return card;
    }

    private UIElement CreateMetricSliderRow(string label, int initialValue, int min, int max, Action<int> onChanged, string suffix = "%")
    {
        var dock = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var valueText = new TextBlock
        {
            Text = $"{Math.Clamp(initialValue, min, max)}{suffix}",
            Width = 38,
            TextAlignment = TextAlignment.Right,
            FontSize = 11.5,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(valueText, Dock.Right);

        var labelText = new TextBlock
        {
            Text = label,
            Width = 48,
            FontSize = 11.5,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(labelText, Dock.Left);

        var slider = new Slider
        {
            Minimum = min,
            Maximum = Math.Max(min + 1, max),
            Value = Math.Clamp(initialValue, min, Math.Max(min + 1, max)),
            TickFrequency = 1,
            SmallChange = 1,
            LargeChange = 5,
            IsSnapToTickEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 6, 0),
        };
        slider.ValueChanged += (_, args) =>
        {
            var intVal = (int)Math.Round(args.NewValue);
            valueText.Text = $"{intVal}{suffix}";
            onChanged(intVal);
        };
        slider.PreviewMouseWheel += (_, args) =>
        {
            var step = Math.Max(1, _store.Portable.DisplayBrightness.TrayWheelStep);
            var dir = args.Delta > 0 ? 1 : -1;
            if (_store.Portable.DisplayBrightness.TrayWheelInvert) dir = -dir;
            slider.Value = Math.Clamp(slider.Value + dir * step, slider.Minimum, slider.Maximum);
            args.Handled = true;
        };

        dock.Children.Add(valueText);
        dock.Children.Add(labelText);
        dock.Children.Add(slider);
        return dock;
    }

    private void PositionNearTray()
    {
        UpdateLayout();
        var workArea = SystemParameters.WorkArea;
        var actualH = ActualHeight > 20 ? ActualHeight : 220;
        Left = Math.Max(workArea.Left + 8, workArea.Right - Width - 10);
        Top = Math.Max(workArea.Top + 8, workArea.Bottom - actualH - 8);
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await RefreshAndRebuildAsync();
    }

    private void OpenSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _openBrightnessSettings();
    }

    private void TurnOffDisplaysButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _brightnessService.TurnOffDisplays(_store.Portable.DisplayBrightness.PowerOffBehavior);
    }

    private void SyncMonitorsCheckBox_Click(object sender, RoutedEventArgs e)
    {
        var synced = SyncMonitorsCheckBox.IsChecked == true;
        _store.UpdatePortable(current => current with
        {
            DisplayBrightness = current.DisplayBrightness with { SyncAllMonitors = synced },
        });
    }
}
