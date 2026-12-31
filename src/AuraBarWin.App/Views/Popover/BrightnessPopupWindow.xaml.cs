using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AuraBarWin.App.Services;
using AuraBarWin.Core.Modules;
using AuraBarWin.Native.Services;
using MediaColor = System.Windows.Media.Color;

namespace AuraBarWin.App.Views.Popover;

public partial class BrightnessPopupWindow : Window
{
    private readonly AppSettingsStore _store;
    private readonly WindowsDisplayBrightnessService _brightnessService;
    private readonly Action _openSettingsAction;
    private IReadOnlyList<DisplayBrightnessInfo> _visibleDisplays = [];

    public BrightnessPopupWindow(
        AppSettingsStore store,
        WindowsDisplayBrightnessService brightnessService,
        Action openSettingsAction)
    {
        InitializeComponent();
        _store = store;
        _brightnessService = brightnessService;
        _openSettingsAction = openSettingsAction;
        SizeChanged += (_, _) =>
        {
            if (IsVisible)
            {
                PositionAboveTray();
            }
        };
    }

    public void TogglePopup()
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        if (!_store.Portable.DisplayBrightness.Enabled)
        {
            return;
        }

        RefreshDisplays();
        Show();
        PositionAboveTray();
        Activate();
    }

    private void RefreshDisplays()
    {
        var settings = _store.Portable.DisplayBrightness;
        var allDisplays = _brightnessService.GetDisplays();
        _visibleDisplays = allDisplays
            .Where(d => !settings.HiddenMonitorIds.Contains(d.DeviceId))
            .ToList();

        DisplaysHost.Children.Clear();
        if (_visibleDisplays.Count == 0)
        {
            DisplaysHost.Children.Add(new TextBlock
            {
                Text = "未检测到可用显示器。",
                Foreground = new SolidColorBrush(MediaColor.FromRgb(180, 180, 180)),
                FontSize = 12,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
            });
            return;
        }

        foreach (var display in _visibleDisplays)
        {
            var displayName = settings.CustomMonitorNames.TryGetValue(display.DeviceId, out var custom) && !string.IsNullOrWhiteSpace(custom)
                ? custom
                : display.FriendlyName;

            var itemPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
            var titleRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var commTag = new TextBlock
            {
                Text = display.CommunicationMethod,
                FontSize = 10.5,
                Foreground = new SolidColorBrush(display.IsSupported ? MediaColor.FromRgb(130, 190, 255) : MediaColor.FromRgb(230, 130, 110)),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(commTag, Dock.Right);
            titleRow.Children.Add(commTag);
            titleRow.Children.Add(new TextBlock
            {
                Text = $"🖥  {displayName}",
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(240, 240, 240)),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            itemPanel.Children.Add(titleRow);

            var sliderRow = new DockPanel();
            var valueText = new TextBlock
            {
                Text = display.IsSupported ? $"{display.BrightnessPercent}" : "--",
                Width = 38,
                TextAlignment = TextAlignment.Right,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(242, 242, 242)),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(valueText, Dock.Right);
            sliderRow.Children.Add(valueText);

            var slider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = display.BrightnessPercent,
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                IsEnabled = display.IsSupported,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
            };
            var deviceId = display.DeviceId;
            slider.ValueChanged += (_, args) =>
            {
                var level = (int)Math.Round(args.NewValue);
                valueText.Text = $"{level}";
                if (_store.Portable.DisplayBrightness.SyncAllDisplays)
                {
                    foreach (var target in _visibleDisplays.Where(item => item.IsSupported))
                    {
                        _ = _brightnessService.SetBrightnessAsync(target.DeviceId, level);
                    }
                }
                else
                {
                    _ = _brightnessService.SetBrightnessAsync(deviceId, level);
                }

                _store.UpdatePortable(c =>
                {
                    var map = new Dictionary<string, int>(c.DisplayBrightness.LastSavedBrightness) { [deviceId] = level };
                    return c with { DisplayBrightness = c.DisplayBrightness with { LastSavedBrightness = map } };
                });
            };

            sliderRow.Children.Add(slider);
            itemPanel.Children.Add(sliderRow);
            DisplaysHost.Children.Add(itemPanel);
        }
    }

    private void PositionAboveTray()
    {
        var workArea = SystemParameters.WorkArea;
        UpdateLayout();
        var h = ActualHeight > 40 ? ActualHeight : DesiredSize.Height;
        if (h < 40)
        {
            h = 160;
        }

        Left = Math.Max(workArea.Left + 8, workArea.Right - Width - 8);
        Top = Math.Max(workArea.Top + 8, workArea.Bottom - h - 6);
    }

    private void TurnOffDisplaysButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _brightnessService.TurnOffDisplays();
    }

    private void OpenSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _openSettingsAction();
    }

    private void Window_Deactivated(object sender, EventArgs e) => Hide();

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
        }
    }
}
