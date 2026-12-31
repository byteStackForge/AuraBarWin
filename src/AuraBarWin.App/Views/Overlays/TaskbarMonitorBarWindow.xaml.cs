using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using AuraBarWin.Native.Win32;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;

namespace AuraBarWin.App.Views.Overlays;

public partial class TaskbarMonitorBarWindow : Window
{
    private TaskbarMonitorBarSettings _settings = new();
    private readonly List<(MonitorCellConfig Config, TextBlock ValueBlock, Border? UsageFill)> _cellBindings = [];

    public event Action? Clicked;

    public TaskbarMonitorBarWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            TaskbarInterop.MakeToolOverlay(hwnd);
            RepositionOnTaskbar();
        };
        SizeChanged += (_, _) => RepositionOnTaskbar();
    }

    public void ApplySettings(TaskbarMonitorBarSettings settings)
    {
        _settings = settings;
        RebuildGrid();
        if (!settings.Enabled)
        {
            Hide();
            return;
        }

        if (!IsVisible)
        {
            Show();
        }

        RepositionOnTaskbar();
    }

    public void UpdateSnapshot(HardwareSnapshot snapshot)
    {
        foreach (var (config, block, usageFill) in _cellBindings)
        {
            var (text, numeric) = snapshot.FormatMetric(config.Kind, _settings);
            block.Text = string.IsNullOrEmpty(config.Label) ? text : $"{config.Label} {text}";
            block.Foreground = ResolveBrush(config.Threshold, numeric);
            if (usageFill is not null && numeric.HasValue)
            {
                var pct = config.Kind is MetricKind.CpuUsage or MetricKind.GpuUsage or MetricKind.MemoryUsage or MetricKind.DiskUsage
                    ? Math.Clamp(numeric.Value, 0, 100) / 100.0
                    : 0;
                usageFill.Width = Math.Round(pct * 58.0);
            }
        }

        if (_settings.ShowMouseTooltip)
        {
            var up = ByteRateFormatter.Format(snapshot.UploadBytesPerSec, _settings.SpeedUnit, _settings.SpeedScale).Trim();
            var down = ByteRateFormatter.Format(snapshot.DownloadBytesPerSec, _settings.SpeedUnit, _settings.SpeedScale).Trim();
            RootBorder.ToolTip = $"网速：↑{up}  ↓{down}\nCPU：{snapshot.CpuUsagePercent:0}%  内存：{snapshot.MemoryUsagePercent:0}%\n本机 IP：{snapshot.LocalIpAddress}";
        }
        else
        {
            RootBorder.ToolTip = null;
        }
    }

    public void KeepOnTopOfTaskbar()
    {
        if (!_settings.Enabled || !IsVisible)
        {
            return;
        }

        RepositionOnTaskbar();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            TaskbarInterop.SetWindowPos(hwnd, TaskbarInterop.HwndTopMost, 0, 0, 0, 0, TaskbarInterop.SwpNoMove | TaskbarInterop.SwpNoSize | TaskbarInterop.SwpNoActivate);
        }
    }

    public void RepositionOnTaskbar()
    {
        if (!TaskbarInterop.TryGetPrimaryTaskbarLayout(out var taskbar, out _, out var tray))
        {
            return;
        }

        var dpi = GetDpiScale();
        var taskbarTopDip = taskbar.Top / dpi.Y;
        var taskbarHeightDip = Math.Max(30, taskbar.Height / dpi.Y);
        var trayLeftDip = tray.Width > 0 ? tray.Left / dpi.X : (taskbar.Right / dpi.X) - 180;

        var actualW = ActualWidth > 20 ? ActualWidth : 420;
        var targetLeft = _settings.AlignLeft
            ? taskbar.Left / dpi.X + 96
            : Math.Max(taskbar.Left / dpi.X + 200, trayLeftDip - actualW - 4);

        if (Math.Abs(Height - taskbarHeightDip) >= 1.0)
        {
            Height = taskbarHeightDip;
        }

        if (Math.Abs(Top - taskbarTopDip) >= 1.0)
        {
            Top = taskbarTopDip;
        }

        if (Math.Abs(Left - targetLeft) >= 1.0)
        {
            Left = targetLeft;
        }
    }

    private void RebuildGrid()
    {
        ColumnsPanel.Children.Clear();
        _cellBindings.Clear();

        var fontFamily = new System.Windows.Media.FontFamily(string.IsNullOrWhiteSpace(_settings.FontFamily) ? "Microsoft YaHei UI" : _settings.FontFamily);
        var fontSize = Math.Clamp(_settings.FontSize, 8.5, 15.0);
        var itemGap = Math.Clamp(_settings.ItemSpacing, 2.0, 24.0);
        var vertGap = Math.Clamp(_settings.VerticalSpacing, 0.0, 6.0);
        var alignment = _settings.RightAlignValues ? TextAlignment.Right : TextAlignment.Left;

        foreach (var column in _settings.Columns)
        {
            if (!column.TopRow.Visible && !column.BottomRow.Visible)
            {
                continue;
            }

            var stack = new StackPanel
            {
                Margin = new Thickness(0, 0, itemGap, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };

            if (column.TopRow.Visible)
            {
                var (host, block, fill) = CreateCellHost(fontFamily, fontSize, alignment, column.TopRow.Label + " --", vertGap / 2.0);
                stack.Children.Add(host);
                _cellBindings.Add((column.TopRow, block, fill));
            }

            if (column.BottomRow.Visible)
            {
                var (host, block, fill) = CreateCellHost(fontFamily, fontSize, alignment, column.BottomRow.Label + " --", 0);
                stack.Children.Add(host);
                _cellBindings.Add((column.BottomRow, block, fill));
            }

            ColumnsPanel.Children.Add(stack);
        }
    }

    private (UIElement Host, TextBlock Block, Border? Fill) CreateCellHost(
        System.Windows.Media.FontFamily fontFamily,
        double fontSize,
        TextAlignment alignment,
        string initialText,
        double bottomMargin)
    {
        var block = new TextBlock
        {
            Text = initialText,
            FontFamily = fontFamily,
            FontSize = fontSize,
            TextAlignment = alignment,
            Foreground = ResolveDefaultBrush(),
            LineHeight = fontSize + 4,
        };

        if (!_settings.ShowUsageGraph)
        {
            block.Margin = new Thickness(0, 0, 0, bottomMargin);
            return (block, block, null);
        }

        var grid = new Grid { Margin = new Thickness(0, 0, 0, bottomMargin) };
        var fill = new Border
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Background = new SolidColorBrush(MediaColor.FromArgb(85, 85, 160, 255)),
            CornerRadius = new CornerRadius(2),
            Width = 0,
        };
        grid.Children.Add(fill);
        grid.Children.Add(block);
        return (grid, block, fill);
    }

    private SolidColorBrush ResolveDefaultBrush()
    {
        try
        {
            return new SolidColorBrush((MediaColor)MediaColorConverter.ConvertFromString(_settings.TextColorHex));
        }
        catch
        {
            return new SolidColorBrush(Colors.White);
        }
    }

    private SolidColorBrush ResolveBrush(ThresholdRule rule, double? numericValue)
    {
        var hex = _settings.TextColorHex;
        if (numericValue.HasValue)
        {
            hex = rule.Evaluate(numericValue.Value) switch
            {
                ThresholdSeverity.Critical => rule.CriticalHex,
                ThresholdSeverity.Warning => rule.WarningHex,
                _ => _settings.TextColorHex,
            };
        }

        try
        {
            var color = (MediaColor)MediaColorConverter.ConvertFromString(hex);
            return new SolidColorBrush(color);
        }
        catch
        {
            return new SolidColorBrush(Colors.White);
        }
    }

    private System.Windows.Point GetDpiScale()
    {
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget is not null
            ? new System.Windows.Point(source.CompositionTarget.TransformToDevice.M11, source.CompositionTarget.TransformToDevice.M22)
            : new System.Windows.Point(1.0, 1.0);
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => Clicked?.Invoke();

    private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
    }
}
