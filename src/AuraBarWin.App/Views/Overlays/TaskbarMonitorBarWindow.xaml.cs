using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using AuraBarWin.Native.Win32;
using Microsoft.Win32;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;
using MediaRectangle = System.Windows.Shapes.Rectangle;

namespace AuraBarWin.App.Views.Overlays;

public partial class TaskbarMonitorBarWindow : Window
{
    private sealed class CellBinding
    {
        public required MonitorCellConfig Config { get; init; }
        public required TextBlock LabelBlock { get; init; }
        public required TextBlock ValueBlock { get; init; }
        public required double Width { get; init; }
        public required double Height { get; init; }
        public Border? UsageFill { get; init; }
        public Canvas? HistoryCanvas { get; init; }
        public List<double> History { get; } = [];
    }

    private readonly List<CellBinding> _cellBindings = [];
    private TaskbarMonitorBarSettings _settings = new();
    private bool _isLightTheme;
    private bool _isBackgroundLightTheme;
    private bool _isGraphLightTheme;
    private bool _hasTargetLeft;
    private double _targetLeftDip;
    private bool _isGliding;
    private double _glideStartLeft;
    private double _glideTargetLeft;
    private long _glideStartedTimestamp;
    private bool _isPositionedOnRightSide;

    public Func<TaskbarOverlayBounds?>? LeftNeighborBoundsProvider { get; set; }
    public event Action<MonitorBarClickAction>? ClickActionRequested;

    public TaskbarMonitorBarWindow()
    {
        InitializeComponent();
        MouseLeftButtonDown += OnMonitorMouseLeftButtonDown;
        MouseLeftButtonUp += OnMonitorMouseLeftButtonUp;
        MouseRightButtonDown += OnMonitorMouseRightButtonDown;
        MouseRightButtonUp += OnMonitorMouseRightButtonUp;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            TaskbarInterop.MakeToolOverlay(hwnd);
            RepositionOnTaskbar();
        };
    }

    private void OnMonitorMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.ClickAction != MonitorBarClickAction.None)
        {
            e.Handled = true;
        }
    }

    private void OnMonitorMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var action = _settings.ClickAction;
        if (action == MonitorBarClickAction.None)
        {
            return;
        }

        e.Handled = true;
        ClickActionRequested?.Invoke(action);
    }

    private void OnMonitorMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_settings.ResolveRightClickAction() != MonitorBarClickAction.None)
        {
            e.Handled = true;
        }
    }

    private void OnMonitorMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        var action = _settings.ResolveRightClickAction();
        if (action == MonitorBarClickAction.None)
        {
            return;
        }

        e.Handled = true;
        ClickActionRequested?.Invoke(action);
    }

    public void ApplySettings(TaskbarMonitorBarSettings settings)
    {
        _settings = settings;
        UpdateResolvedThemeFlags(settings);
        RebuildGrid();
        if (!settings.Enabled)
        {
            StopGlide();
            _hasTargetLeft = false;
            Hide();
            return;
        }

        if (!IsVisible)
        {
            Show();
        }

        RepositionOnTaskbar();
    }

    public void RefreshTheme()
    {
        if (UpdateResolvedThemeFlags(_settings))
        {
            RebuildGrid();
        }
    }

    public void UpdateSnapshot(HardwareSnapshot snapshot)
    {
        if (UpdateResolvedThemeFlags(_settings))
        {
            RebuildGrid();
        }

        foreach (var binding in _cellBindings)
        {
            var (text, numeric) = snapshot.FormatMetric(binding.Config, _settings);
            binding.LabelBlock.Text = binding.Config.Label;
            binding.LabelBlock.Foreground = ResolveLabelBrush(binding.Config);
            binding.ValueBlock.Text = text;
            binding.ValueBlock.Foreground = ResolveValueBrush(binding.Config, numeric);
            var graphPercent = snapshot.GetGraphPercent(binding.Config, _settings);
            if (binding.UsageFill is not null)
            {
                binding.UsageFill.Width = graphPercent.HasValue ? Math.Round(binding.Width * graphPercent.Value / 100.0) : 0;
                binding.UsageFill.Background = ResolveGraphBrush(graphPercent);
            }

            if (binding.HistoryCanvas is not null && graphPercent.HasValue)
            {
                UpdateScrollingGraph(binding, graphPercent.Value);
            }
        }

        if (_settings.ShowMouseTooltip)
        {
            var upload = ByteRateFormatter.Format(snapshot.UploadBytesPerSec, _settings.SpeedUnit, _settings.SpeedScale).Trim();
            var download = ByteRateFormatter.Format(snapshot.DownloadBytesPerSec, _settings.SpeedUnit, _settings.SpeedScale).Trim();
            RootBorder.ToolTip = $"网速：↑{upload}  ↓{download}\n" +
                                 $"CPU：{snapshot.CpuUsagePercent:0}%  内存：{snapshot.MemoryUsagePercent:0}%\n" +
                                 $"CPU 温度：{snapshot.FormatMetric(MetricKind.CpuTemperature, _settings).Text}  " +
                                 $"显卡温度：{snapshot.FormatMetric(MetricKind.GpuTemperature, _settings).Text}\n" +
                                 $"硬盘温度：{snapshot.FormatMetric(MetricKind.DiskTemperature, _settings).Text}  " +
                                 $"主板温度：{snapshot.FormatMetric(MetricKind.MotherboardTemperature, _settings).Text}\n" +
                                 $"CPU 频率：{snapshot.FormatMetric(MetricKind.CpuFrequency, _settings).Text}  " +
                                 $"今日流量：{snapshot.FormatMetric(MetricKind.TodayTraffic, _settings).Text}\n" +
                                 $"本机 IP：{snapshot.LocalIpAddress}";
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

        RepositionOnTaskbar(animate: true);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            TaskbarInterop.SetWindowPos(hwnd, TaskbarInterop.HwndTopMost, 0, 0, 0, 0, TaskbarInterop.SwpNoMove | TaskbarInterop.SwpNoSize | TaskbarInterop.SwpNoActivate);
        }
    }

    public TaskbarOverlayBounds? GetNativeTaskbarOccupiedBounds()
    {
        if (!_settings.Enabled || !IsVisible)
        {
            return null;
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !TaskbarInterop.GetWindowRect(hwnd, out var bounds) || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        if (_hasTargetLeft && _isGliding)
        {
            var dpi = GetDpiScale();
            var targetLeftPx = Math.Round(_targetLeftDip * dpi.X);
            return new TaskbarOverlayBounds(targetLeftPx, bounds.Top, bounds.Width, bounds.Height);
        }

        return new TaskbarOverlayBounds(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
    }

    public bool TryGetPrimaryRightOccupiedLeftDip(out double leftDip)
    {
        leftDip = 0;
        if (!_settings.Enabled || !IsVisible || !_isPositionedOnRightSide)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(_settings.TargetMonitorDeviceName) &&
            TaskbarInterop.TryGetPrimaryTaskbarLayout(out var primaryTaskbar, out _, out _) &&
            TaskbarInterop.TryGetTaskbarLayout(_settings.TargetMonitorDeviceName, out var targetTaskbar, out _, out _) &&
            (primaryTaskbar.Left != targetTaskbar.Left || primaryTaskbar.Top != targetTaskbar.Top))
        {
            return false;
        }

        leftDip = _hasTargetLeft ? _targetLeftDip : Left;
        return double.IsFinite(leftDip);
    }

    public void RepositionOnTaskbar(bool animate = false)
    {
        if (!_settings.Enabled)
        {
            return;
        }

        if (!TaskbarInterop.TryGetTaskbarLayout(_settings.TargetMonitorDeviceName, out var taskbar, out var rebar, out var tray))
        {
            return;
        }

        var dpi = GetDpiScale();
        var taskbarTopDip = taskbar.Top / dpi.Y + _settings.WindowOffsetTop;
        var taskbarHeightDip = Math.Max(30, taskbar.Height / dpi.Y);
        var taskbarLeftDip = taskbar.Left / dpi.X;
        var trayLeftDip = tray.Width > 0 ? tray.Left / dpi.X : taskbar.Right / dpi.X - 180;
        var fallbackRightLeft = Math.Max(taskbarLeftDip, trayLeftDip - Width - 4) + _settings.WindowOffsetLeft;
        var targetLeft = _settings.AlignLeft
            ? TaskbarOverlayLayoutPolicy.ResolveMonitorLeft(
                (rebar.Width > 0 ? rebar.Left / dpi.X : taskbarLeftDip + 96) + _settings.WindowOffsetLeft,
                fallbackRightLeft,
                Width,
                trayLeftDip - 4,
                _settings.WindowOffsetLeft,
                taskbarTopDip,
                taskbarHeightDip,
                LeftNeighborBoundsProvider?.Invoke())
            : fallbackRightLeft;
        _isPositionedOnRightSide = !_settings.AlignLeft || Math.Abs(targetLeft - fallbackRightLeft) < 0.5;

        if (Math.Abs(Height - taskbarHeightDip) >= 0.5)
        {
            Height = taskbarHeightDip;
        }

        if (Math.Abs(Top - taskbarTopDip) >= 0.5)
        {
            Top = taskbarTopDip;
        }

        var hadTarget = _hasTargetLeft;
        _targetLeftDip = targetLeft;
        _hasTargetLeft = true;

        if (animate && hadTarget && IsVisible && Math.Abs(Left - targetLeft) >= 1.0 && Math.Abs(Left - targetLeft) <= 400)
        {
            StartGlide(targetLeft);
            return;
        }

        StopGlide();
        if (Math.Abs(Left - targetLeft) >= 0.5)
        {
            Left = targetLeft;
        }
    }

    private void StartGlide(double targetLeft)
    {
        if (_isGliding && Math.Abs(_glideTargetLeft - targetLeft) < 0.5)
        {
            return;
        }

        _glideStartLeft = Left;
        _glideTargetLeft = targetLeft;
        _glideStartedTimestamp = Stopwatch.GetTimestamp();
        if (!_isGliding)
        {
            _isGliding = true;
            CompositionTarget.Rendering += OnGlideRendering;
        }
    }

    private void OnGlideRendering(object? sender, EventArgs e)
    {
        if (!_isGliding)
        {
            return;
        }

        var elapsedMs = (Stopwatch.GetTimestamp() - _glideStartedTimestamp) * 1000.0 / Stopwatch.Frequency;
        var progress = Math.Clamp(elapsedMs / 140.0, 0.0, 1.0);
        var eased = 1.0 - Math.Pow(1.0 - progress, 3);
        Left = _glideStartLeft + (_glideTargetLeft - _glideStartLeft) * eased;
        if (progress >= 1.0)
        {
            Left = _glideTargetLeft;
            StopGlide();
        }
    }

    private void StopGlide()
    {
        if (!_isGliding)
        {
            return;
        }

        _isGliding = false;
        CompositionTarget.Rendering -= OnGlideRendering;
    }

    protected override void OnClosed(EventArgs e)
    {
        StopGlide();
        base.OnClosed(e);
    }

    private void RebuildGrid()
    {
        ColumnsPanel.Children.Clear();
        _cellBindings.Clear();
        RootBorder.Background = ResolveBackgroundBrush();
        var graphBrush = ResolveGraphBrush(null);
        var borderBrush = ResolveGraphBorderBrush();
        var fontFamily = new System.Windows.Media.FontFamily(string.IsNullOrWhiteSpace(_settings.FontFamily) ? "Microsoft YaHei UI" : _settings.FontFamily);
        var fontSize = Math.Clamp(_settings.FontSize, 6, 32);
        var fontWeight = ResolveFontWeight(_settings.FontWeight);
        var itemGap = Math.Clamp(_settings.ItemSpacing, 0, 100);
        var verticalGap = Math.Clamp(_settings.VerticalSpacing, 0, 30);
        var taskbarHeight = GetTaskbarHeight();
        var horizontal = _settings.HorizontalArrangement;
        var totalWidth = 0.0;

        foreach (var column in _settings.Columns)
        {
            var cells = new[] { column.TopRow, column.BottomRow }.Where(cell => cell.Visible).ToList();
            if (cells.Count == 0)
            {
                continue;
            }

            if (horizontal)
            {
                foreach (var cell in cells)
                {
                    totalWidth += AddColumn([cell], column.CustomWidth, fontFamily, fontSize, fontWeight, itemGap, verticalGap, taskbarHeight, true, graphBrush, borderBrush);
                }
            }
            else
            {
                totalWidth += AddColumn(cells, column.CustomWidth, fontFamily, fontSize, fontWeight, itemGap, verticalGap, taskbarHeight, false, graphBrush, borderBrush);
            }
        }

        Width = Math.Max(1, totalWidth);
        ColumnsPanel.Width = Width;
        RootBorder.Width = Width;
    }

    private double AddColumn(
        IReadOnlyList<MonitorCellConfig> cells,
        double? customWidth,
        System.Windows.Media.FontFamily fontFamily,
        double fontSize,
        FontWeight fontWeight,
        double itemGap,
        double verticalGap,
        double taskbarHeight,
        bool singleRow,
        MediaBrush graphBrush,
        MediaBrush borderBrush)
    {
        var measurements = cells.Select(cell => MeasureCell(cell, fontFamily, fontSize, fontWeight)).ToList();
        var wrapSingle = !singleRow &&
                         cells.Count == 1 &&
                         _settings.WrapSingleItemInColumn &&
                         !string.IsNullOrEmpty(cells[0].Label);
        var autoWidth = wrapSingle
            ? Math.Max(measurements[0].LabelWidth, measurements[0].ValueWidth)
            : measurements.Max(measurement => measurement.TotalWidth);
        var desiredWidth = customWidth is > 0
            ? customWidth.Value
            : autoWidth + _settings.ColumnWidthAdjustment;
        var columnWidth = Math.Max(16, Math.Round(desiredWidth));
        var stack = new StackPanel
        {
            Width = columnWidth,
            Margin = new Thickness(itemGap, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var rowHeight = singleRow || wrapSingle
            ? taskbarHeight
            : Math.Max(fontSize + 4, (taskbarHeight - verticalGap) / 2.0);
        for (var index = 0; index < cells.Count; index++)
        {
            var margin = !singleRow && !wrapSingle && index == 0 ? new Thickness(0, 0, 0, verticalGap) : new Thickness(0);
            stack.Children.Add(CreateCell(
                cells[index],
                measurements[index],
                columnWidth,
                rowHeight,
                verticalGap,
                margin,
                fontFamily,
                fontSize,
                fontWeight,
                graphBrush,
                borderBrush,
                wrapSingle));
        }

        ColumnsPanel.Children.Add(stack);
        return columnWidth + itemGap;
    }

    private UIElement CreateCell(
        MonitorCellConfig config,
        CellMeasurement measurement,
        double columnWidth,
        double rowHeight,
        double verticalGap,
        Thickness margin,
        System.Windows.Media.FontFamily fontFamily,
        double fontSize,
        FontWeight fontWeight,
        MediaBrush graphBrush,
        MediaBrush borderBrush,
        bool wrapped)
    {
        var grid = new Grid
        {
            Width = columnWidth,
            Height = rowHeight,
            Margin = margin,
            ClipToBounds = true,
        };
        var showGraph = config.ShowGraph ?? (IsNetworkMetric(config.Kind) ? _settings.ShowNetworkGraph : _settings.ShowUsageGraph);
        var supportsGraph = SupportsGraph(config.Kind);
        Border? fill = null;
        Canvas? historyCanvas = null;
        if (showGraph && supportsGraph)
        {
            if (_settings.GraphType == MonitorGraphType.Scrolling)
            {
                historyCanvas = new Canvas { Width = columnWidth, Height = rowHeight, ClipToBounds = true, IsHitTestVisible = false };
                grid.Children.Add(historyCanvas);
            }
            else
            {
                fill = new Border
                {
                    Width = 0,
                    Height = rowHeight,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    Background = graphBrush,
                    IsHitTestVisible = false,
                };
                grid.Children.Add(fill);
            }

            if (config.ShowGraphBorder ?? _settings.ShowGraphBorder)
            {
                grid.Children.Add(new MediaRectangle
                {
                    Width = Math.Max(1, columnWidth - 1),
                    Height = Math.Max(1, rowHeight - 1),
                    Stroke = borderBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = [2, 2],
                    IsHitTestVisible = false,
                });
            }
        }

        var textGrid = new Grid { Width = columnWidth, Height = rowHeight };
        var label = new TextBlock
        {
            Text = config.Label,
            FontFamily = fontFamily,
            FontSize = fontSize,
            FontWeight = fontWeight,
            TextAlignment = TextAlignment.Left,
            Foreground = ResolveLabelBrush(config),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var value = new TextBlock
        {
            Text = "--",
            FontFamily = fontFamily,
            FontSize = fontSize,
            FontWeight = fontWeight,
            TextAlignment = _settings.RightAlignValues ? TextAlignment.Right : TextAlignment.Left,
            Foreground = ResolveValueBrush(config, null),
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (wrapped)
        {
            var splitRowHeight = Math.Max(fontSize + 4, (rowHeight - verticalGap) / 2.0);
            textGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(splitRowHeight) });
            textGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(verticalGap) });
            textGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(label, 0);
            Grid.SetRow(value, 2);
            textGrid.Children.Add(label);
            textGrid.Children.Add(value);
        }
        else
        {
            var effectiveLabelWidth = Math.Min(measurement.LabelWidth, Math.Max(0, columnWidth - 8));
            label.Width = effectiveLabelWidth;
            textGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(effectiveLabelWidth) });
            textGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            textGrid.Children.Add(label);
            Grid.SetColumn(value, 1);
            textGrid.Children.Add(value);
        }

        grid.Children.Add(textGrid);
        _cellBindings.Add(new CellBinding
        {
            Config = config,
            LabelBlock = label,
            ValueBlock = value,
            Width = columnWidth,
            Height = rowHeight,
            UsageFill = fill,
            HistoryCanvas = historyCanvas,
        });
        return grid;
    }

    private CellMeasurement MeasureCell(MonitorCellConfig config, System.Windows.Media.FontFamily fontFamily, double fontSize, FontWeight fontWeight)
    {
        var labelWidth = string.IsNullOrEmpty(config.Label) ? 0 : MeasureText(config.Label, fontFamily, fontSize, fontWeight);
        var sample = new HardwareSnapshot { TotalMemoryBytes = 16.0 * 1024 * 1024 * 1024 }.GetMetricSampleText(config.Kind, _settings);
        var valueWidth = MeasureText(sample, fontFamily, fontSize, fontWeight);
        return new CellMeasurement(labelWidth, valueWidth, labelWidth + valueWidth);
    }

    private double MeasureText(string text, System.Windows.Media.FontFamily fontFamily, double fontSize, FontWeight fontWeight)
    {
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(fontFamily, FontStyles.Normal, fontWeight, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, fontSize, MediaBrushes.Black, pixelsPerDip);
        return Math.Ceiling(formatted.WidthIncludingTrailingWhitespace) + 1;
    }

    private void UpdateScrollingGraph(CellBinding binding, double percent)
    {
        binding.History.Add(percent);
        var capacity = Math.Max(2, (int)Math.Ceiling(binding.Width));
        while (binding.History.Count > capacity)
        {
            binding.History.RemoveAt(0);
        }

        var canvas = binding.HistoryCanvas!;
        canvas.Children.Clear();
        for (var index = 1; index < binding.History.Count; index++)
        {
            var value = binding.History[index];
            var height = Math.Max(1, binding.Height * value / 100.0);
            var line = new MediaRectangle { Width = 1, Height = height, Fill = ResolveGraphBrush(value) };
            Canvas.SetLeft(line, binding.Width - index - 1);
            Canvas.SetTop(line, binding.Height - height);
            canvas.Children.Add(line);
        }
    }

    private MediaBrush ResolveBackgroundBrush()
    {
        if (_settings.BackgroundTransparent)
        {
            return _settings.HasAnyClickAction()
                ? new SolidColorBrush(MediaColor.FromArgb(1, 0, 0, 0))
                : MediaBrushes.Transparent;
        }

        var backgroundMode = _settings.ResolveBackgroundThemeFollowMode();
        var useLightBackground = backgroundMode == MonitorThemeFollowMode.Disabled
            ? _isLightTheme
            : _isBackgroundLightTheme;
        var baseHex = useLightBackground ? _settings.LightBackgroundColorHex : _settings.BackgroundColorHex;
        var withOpacity = MonitorGraphColorPolicy.ApplyOpacity(baseHex, _settings.BackgroundOpacityPercent);
        return ParseBrush(withOpacity, Colors.Black);
    }

    private MediaBrush ResolveGraphBrush(double? percent)
    {
        var accent = SystemParameters.WindowGlassColor;
        var accentHex = $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";
        var resolvedHex = MonitorGraphColorPolicy.ResolveColorHex(percent, _settings, accentHex, _isGraphLightTheme);
        return ParseBrush(resolvedHex, MediaColor.FromArgb(102, 90, 90, 90));
    }

    private MediaBrush ResolveGraphBorderBrush()
    {
        var accent = SystemParameters.WindowGlassColor;
        var accentHex = $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";
        var resolvedHex = MonitorGraphColorPolicy.ResolveBorderColorHex(_settings, accentHex, _isGraphLightTheme);
        return ParseBrush(resolvedHex, MediaColor.FromArgb(115, 255, 255, 255));
    }

    private static FontWeight ResolveFontWeight(MonitorFontWeight weight) => weight switch
    {
        MonitorFontWeight.Light => FontWeights.Light,
        MonitorFontWeight.Medium => FontWeights.Medium,
        MonitorFontWeight.SemiBold => FontWeights.SemiBold,
        MonitorFontWeight.Bold => FontWeights.Bold,
        _ => FontWeights.Normal,
    };

    private MediaBrush ResolveLabelBrush(MonitorCellConfig config)
    {
        var defaultHex = _isLightTheme ? _settings.LightTextColorHex : _settings.TextColorHex;
        var custom = _settings.SpecifyEachItemColor ? config.LabelColorHex : string.Empty;
        var resolved = ApplyTextOpacity(string.IsNullOrWhiteSpace(custom) ? defaultHex : custom);
        return ParseBrush(resolved, _isLightTheme ? Colors.Black : Colors.White);
    }

    private MediaBrush ResolveValueBrush(MonitorCellConfig config, double? numeric)
    {
        var defaultHex = _isLightTheme ? _settings.LightTextColorHex : _settings.TextColorHex;
        var custom = _settings.SpecifyEachItemColor ? config.ValueColorHex : string.Empty;
        var colorHex = string.IsNullOrWhiteSpace(custom) ? defaultHex : custom;
        if (numeric.HasValue)
        {
            colorHex = config.Threshold.Evaluate(numeric.Value) switch
            {
                ThresholdSeverity.Critical => config.Threshold.CriticalHex,
                ThresholdSeverity.Warning => config.Threshold.WarningHex,
                _ => colorHex,
            };
        }

        return ParseBrush(ApplyTextOpacity(colorHex), _isLightTheme ? Colors.Black : Colors.White);
    }

    private string ApplyTextOpacity(string colorHex)
    {
        var opacity = Math.Clamp(_settings.TextOpacityPercent, 10, 100);
        return opacity >= 100 ? colorHex : MonitorGraphColorPolicy.ApplyOpacity(colorHex, opacity);
    }

    private static SolidColorBrush ParseBrush(string hex, MediaColor fallback)
    {
        try
        {
            return new SolidColorBrush((MediaColor)MediaColorConverter.ConvertFromString(hex));
        }
        catch
        {
            return new SolidColorBrush(fallback);
        }
    }

    private double GetTaskbarHeight()
    {
        if (TaskbarInterop.TryGetTaskbarLayout(_settings.TargetMonitorDeviceName, out var taskbar, out _, out _))
        {
            var dpi = GetDpiScale();
            return Math.Max(30, taskbar.Height / dpi.Y);
        }

        return 40;
    }

    private static bool IsNetworkMetric(MetricKind kind) =>
        kind is MetricKind.NetworkUpload or MetricKind.NetworkDownload or MetricKind.NetworkTotal;

    private static bool SupportsGraph(MetricKind kind) =>
        IsNetworkMetric(kind) || kind is MetricKind.CpuUsage or MetricKind.GpuUsage or MetricKind.MemoryUsage or
        MetricKind.DiskUsage or MetricKind.CpuTemperature or MetricKind.GpuTemperature or MetricKind.MotherboardTemperature or
        MetricKind.DiskTemperature or MetricKind.BatteryPercentage or MetricKind.SystemVolume or MetricKind.BluetoothBattery;

    private bool UpdateResolvedThemeFlags(TaskbarMonitorBarSettings settings)
    {
        var nextTextLight = ResolveIsLightForMode(settings.ResolveThemeFollowMode());
        var nextBgLight = ResolveIsLightForMode(settings.ResolveBackgroundThemeFollowMode());
        var nextGraphLight = ResolveIsLightForMode(settings.ResolveGraphThemeFollowMode());
        var changed = nextTextLight != _isLightTheme ||
                      nextBgLight != _isBackgroundLightTheme ||
                      nextGraphLight != _isGraphLightTheme;
        _isLightTheme = nextTextLight;
        _isBackgroundLightTheme = nextBgLight;
        _isGraphLightTheme = nextGraphLight;
        return changed;
    }

    private static bool ResolveIsLightForMode(MonitorThemeFollowMode mode)
    {
        return mode switch
        {
            MonitorThemeFollowMode.FollowWindowsMode => ReadPersonalizeLightFlag("SystemUsesLightTheme"),
            MonitorThemeFollowMode.FollowAppMode => ReadPersonalizeLightFlag("AppsUseLightTheme"),
            _ => false,
        };
    }

    private static bool ReadPersonalizeLightFlag(string valueName)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue(valueName) is int value && value != 0;
        }
        catch
        {
            return false;
        }
    }

    private System.Windows.Point GetDpiScale()
    {
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget is not null
            ? new System.Windows.Point(source.CompositionTarget.TransformToDevice.M11, source.CompositionTarget.TransformToDevice.M22)
            : new System.Windows.Point(1.0, 1.0);
    }

    private sealed record CellMeasurement(double LabelWidth, double ValueWidth, double TotalWidth);
}
