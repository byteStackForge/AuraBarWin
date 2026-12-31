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
    private readonly List<(MonitorCellConfig Config, TextBlock ValueBlock)> _cellBindings = [];

    public event Action? Clicked;
    public event Action<int, bool>? WheelScrolled;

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
        foreach (var (config, block) in _cellBindings)
        {
            var (text, numeric) = snapshot.FormatMetric(config.Kind);
            block.Text = string.IsNullOrEmpty(config.Label) ? text : $"{config.Label} {text}";
            block.Foreground = ResolveBrush(config.Threshold, numeric);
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
        var targetLeft = Math.Max(taskbar.Left / dpi.X + 200, trayLeftDip - actualW - 4);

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

        var fontFamily = new System.Windows.Media.FontFamily(string.IsNullOrWhiteSpace(_settings.FontFamily) ? "Segoe UI" : _settings.FontFamily);
        var fontWeight = _settings.BoldText ? FontWeights.SemiBold : FontWeights.Normal;
        var fontSize = Math.Clamp(_settings.FontSize, 9.0, 15.0);

        foreach (var column in _settings.Columns)
        {
            if (!column.TopRow.Visible && !column.BottomRow.Visible)
            {
                continue;
            }

            var stack = new StackPanel
            {
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };

            if (column.TopRow.Visible)
            {
                var top = CreateCellTextBlock(fontFamily, fontSize, fontWeight, column.TopRow.Label + " --");
                stack.Children.Add(top);
                _cellBindings.Add((column.TopRow, top));
            }

            if (column.BottomRow.Visible)
            {
                var bottom = CreateCellTextBlock(fontFamily, fontSize, fontWeight, column.BottomRow.Label + " --");
                stack.Children.Add(bottom);
                _cellBindings.Add((column.BottomRow, bottom));
            }

            ColumnsPanel.Children.Add(stack);
        }
    }

    private static TextBlock CreateCellTextBlock(System.Windows.Media.FontFamily fontFamily, double fontSize, FontWeight fontWeight, string initialText)
    {
        return new TextBlock
        {
            Text = initialText,
            FontFamily = fontFamily,
            FontSize = fontSize,
            FontWeight = fontWeight,
            Foreground = new SolidColorBrush(MediaColor.FromArgb(245, 255, 255, 255)),
            LineHeight = fontSize + 4,
        };
    }

    private static SolidColorBrush ResolveBrush(ThresholdRule rule, double? numericValue)
    {
        var hex = rule.NormalHex;
        if (numericValue.HasValue)
        {
            hex = rule.Evaluate(numericValue.Value) switch
            {
                ThresholdSeverity.Critical => rule.CriticalHex,
                ThresholdSeverity.Warning => rule.WarningHex,
                _ => rule.NormalHex,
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
        var stepSign = e.Delta > 0 ? 1 : -1;
        var shiftHeld = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        WheelScrolled?.Invoke(stepSign, shiftHeld);
        e.Handled = true;
    }
}
