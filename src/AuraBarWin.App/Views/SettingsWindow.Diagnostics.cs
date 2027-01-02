using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AuraBarWin.Core.Diagnostics;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private const int DiagnosticsMaxSamples = 12;
    private readonly AppResourceDiagnosticsService _diagnosticsService = new();
    private readonly List<AppResourceSample> _diagnosticSamples = [];
    private DispatcherTimer? _diagnosticsTimer;
    private bool _isDiagnosticsSampling;
    private int _diagnosticsRemainingTicks;

    private UIElement BuildDiagnosticsPage()
    {
        var page = CreatePage();

        var headerRow = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var checkButton = Register("diag.check.btn", CreateButton("检测当前资源占用（6秒）", (_, _) => ToggleDiagnosticsSampling(), primary: true));
        checkButton.Margin = new Thickness(0, 0, 8, 0);
        var analyzeButton = CreateButton("刷新配置分析", (_, _) => RenderDiagnosticsView());
        actions.Children.Add(checkButton);
        actions.Children.Add(analyzeButton);
        DockPanel.SetDock(actions, Dock.Right);
        headerRow.Children.Add(actions);

        var statusStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        statusStack.Children.Add(new TextBlock
        {
            Text = "AuraBarWin 资源占用诊断",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
        });
        statusStack.Children.Add(Register("diag.status.text", new TextBlock
        {
            Text = "点击右侧按钮进行 6 秒实时采样，不采样时零后台开销。",
            FontSize = 11.5,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            Margin = new Thickness(0, 3, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        }));
        headerRow.Children.Add(statusStack);

        var verdictBanner = Register("diag.verdict.banner", new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 12),
            Background = (Brush)FindResource("InputBackgroundBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
        });
        var verdictStack = new StackPanel();
        var verdictTitleRow = new StackPanel { Orientation = Orientation.Horizontal };
        verdictTitleRow.Children.Add(Register("diag.verdict.badge", new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(7, 2, 7, 2),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Register("diag.verdict.badge.text", new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold }),
        }));
        verdictTitleRow.Children.Add(Register("diag.verdict.headline", new TextBlock
        {
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        }));
        verdictStack.Children.Add(verdictTitleRow);
        verdictStack.Children.Add(Register("diag.verdict.summary", new TextBlock
        {
            FontSize = 12,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        }));
        verdictBanner.Child = verdictStack;

        var kpiGrid = new UniformGrid { Columns = 4, Margin = new Thickness(-4, 0, -4, 0) };
        kpiGrid.Children.Add(CreateDiagnosticKpiCard("diag.kpi.cpu", "应用 CPU 占用", "--%", "等待检测"));
        kpiGrid.Children.Add(CreateDiagnosticKpiCard("diag.kpi.mem", "工作集内存", "-- MB", "等待检测"));
        kpiGrid.Children.Add(CreateDiagnosticKpiCard("diag.kpi.heap", "托管堆 / 私有内存", "-- MB", "等待检测"));
        kpiGrid.Children.Add(CreateDiagnosticKpiCard("diag.kpi.sys", "线程 / 窗口对象", "--", "等待检测"));

        page.Children.Add(CreateCard(headerRow, verdictBanner, kpiGrid));

        var cpuChartHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var cpuChartStats = Register("diag.chart.cpu.stats", new TextBlock
        {
            Text = "点击「检测当前资源占用」生成实时曲线",
            FontSize = 11.5,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        DockPanel.SetDock(cpuChartStats, Dock.Right);
        cpuChartHeader.Children.Add(cpuChartStats);
        cpuChartHeader.Children.Add(new TextBlock
        {
            Text = "CPU 实时占用趋势图",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var cpuChartBorder = new Border
        {
            Height = 128,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Background = (Brush)FindResource("InputBackgroundBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 14),
            ClipToBounds = true,
        };
        var cpuCanvas = Register("diag.chart.cpu.canvas", new Canvas { Height = 108, ClipToBounds = true });
        cpuCanvas.SizeChanged += (_, _) => RedrawDiagnosticsCpuChart();
        cpuChartBorder.Child = cpuCanvas;

        var memBarTitle = new TextBlock
        {
            Text = "内存组成与各模块预估开销占比",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 8),
        };
        var memoryBarsHost = Register("diag.chart.memory.host", new StackPanel { Margin = new Thickness(0, 0, 0, 12) });
        var sharesHost = Register("diag.shares.host", new StackPanel());
        page.Children.Add(CreateCard(cpuChartHeader, cpuChartBorder, memBarTitle, memoryBarsHost, CreateDivider(), sharesHost));

        page.Children.Add(CreateCard(
            new TextBlock
            {
                Text = "当前配置开销明细与优化建议",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 4),
            },
            CreateNote("根据当前已开启的桌面增强项自动评估，可按电脑配置直接点击右侧「前往调整」关闭或调低高开销选项。"),
            Register("diag.items.host", new StackPanel())));

        Closed += (_, _) => StopDiagnosticsSampling();
        return page;
    }

    private Border CreateDiagnosticKpiCard(string keyPrefix, string title, string initialValue, string initialSub)
    {
        var card = new Border
        {
            Margin = new Thickness(4, 0, 4, 0),
            Padding = new Thickness(10, 9, 10, 9),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Background = (Brush)FindResource("InputBackgroundBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
        };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 11,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
        });
        stack.Children.Add(Register($"{keyPrefix}.value", new TextBlock
        {
            Text = initialValue,
            FontSize = 17,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 4, 0, 2),
        }));
        stack.Children.Add(Register($"{keyPrefix}.sub", new TextBlock
        {
            Text = initialSub,
            FontSize = 10.5,
            Foreground = (Brush)FindResource("MutedTextBrush"),
            TextWrapping = TextWrapping.Wrap,
        }));
        card.Child = stack;
        return card;
    }

    private void ToggleDiagnosticsSampling()
    {
        if (_isDiagnosticsSampling)
        {
            StopDiagnosticsSampling();
            Control<TextBlock>("diag.status.text").Text = _diagnosticSamples.Count > 0
                ? $"已手动停止采样（已记录 {_diagnosticSamples.Count} 个采样点）。"
                : "已停止采样。";
            return;
        }

        _diagnosticSamples.Clear();
        _diagnosticsService.ResetBaseline();
        _diagnosticsRemainingTicks = DiagnosticsMaxSamples;
        _isDiagnosticsSampling = true;
        Control<Button>("diag.check.btn").Content = "停止检测...";
        Control<TextBlock>("diag.status.text").Text = "正在实时采集 AuraBarWin 进程 CPU、内存与系统对象（0/12）...";

        _diagnosticsTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _diagnosticsTimer.Tick -= OnDiagnosticsTimerTick;
        _diagnosticsTimer.Tick += OnDiagnosticsTimerTick;
        _diagnosticsTimer.Start();
    }

    private void OnDiagnosticsTimerTick(object? sender, EventArgs e)
    {
        if (!_isDiagnosticsSampling)
        {
            StopDiagnosticsSampling();
            return;
        }

        var sample = _diagnosticsService.Sample();
        _diagnosticSamples.Add(sample);
        _diagnosticsRemainingTicks--;

        var completed = _diagnosticSamples.Count;
        if (_diagnosticsRemainingTicks <= 0)
        {
            StopDiagnosticsSampling();
            Control<TextBlock>("diag.status.text").Text =
                $"检测完成（共 {completed} 次采样，时间 {DateTime.Now:HH:mm:ss}）；修改配置后可再次点击检测对比前后差异。";
        }
        else
        {
            Control<TextBlock>("diag.status.text").Text =
                $"正在实时采集 AuraBarWin 资源占用（{completed}/{DiagnosticsMaxSamples}）...";
        }

        RenderDiagnosticsView();
    }

    private void StopDiagnosticsSampling()
    {
        _isDiagnosticsSampling = false;
        if (_diagnosticsTimer is not null)
        {
            _diagnosticsTimer.Stop();
            _diagnosticsTimer.Tick -= OnDiagnosticsTimerTick;
        }

        if (_controls.ContainsKey("diag.check.btn"))
        {
            Control<Button>("diag.check.btn").Content = "检测当前资源占用（6秒）";
        }
    }

    private void RenderDiagnosticsView()
    {
        if (!_controls.ContainsKey("diag.items.host"))
        {
            return;
        }

        var latest = _diagnosticSamples.Count > 0 ? _diagnosticSamples[^1] : null;
        double? avgCpu = _diagnosticSamples.Count > 0 ? _diagnosticSamples.Average(s => s.AppCpuPercent) : null;
        double? peakCpu = _diagnosticSamples.Count > 0 ? _diagnosticSamples.Max(s => s.AppCpuPercent) : null;
        double? avgMem = _diagnosticSamples.Count > 0 ? _diagnosticSamples.Average(s => s.WorkingSetMb) : null;

        if (latest is not null && avgCpu.HasValue && peakCpu.HasValue)
        {
            var hw = _snapshotProvider();
            var totalMemMb = latest.TotalSystemMemoryGb * 1024.0;
            var memRatio = totalMemMb > 0 ? latest.WorkingSetMb * 100.0 / totalMemMb : 0;

            Control<TextBlock>("diag.kpi.cpu.value").Text = $"{avgCpu.Value:0.00}%";
            Control<TextBlock>("diag.kpi.cpu.sub").Text = $"峰值 {peakCpu.Value:0.00}% · {latest.LogicalProcessorCount} 核 · 整机 {hw.CpuUsagePercent:0}%";

            Control<TextBlock>("diag.kpi.mem.value").Text = $"{latest.WorkingSetMb:0.0} MB";
            Control<TextBlock>("diag.kpi.mem.sub").Text = totalMemMb > 0
                ? $"占本机 {latest.TotalSystemMemoryGb:0.#}GB 的 {memRatio:0.00}%"
                : "实时工作集内存";

            Control<TextBlock>("diag.kpi.heap.value").Text = $"{latest.ManagedHeapMb:0.0} MB";
            Control<TextBlock>("diag.kpi.heap.sub").Text = $"私有内存 {latest.PrivateMemoryMb:0.0} MB";

            Control<TextBlock>("diag.kpi.sys.value").Text = $"{latest.ThreadCount} 线程";
            Control<TextBlock>("diag.kpi.sys.sub").Text = $"句柄 {latest.HandleCount} · GDI {latest.GdiObjectCount} · USER {latest.UserObjectCount}";

            Control<TextBlock>("diag.chart.cpu.stats").Text =
                $"均值 {avgCpu.Value:0.00}% · 峰值 {peakCpu.Value:0.00}% · 当前 {latest.AppCpuPercent:0.00}%";
        }

        var report = ConfigResourceAdvisor.Analyze(
            _store.Portable,
            _spectrumLiveBarCountProvider(),
            avgCpu,
            avgMem);

        ApplyVerdictBanner(report);
        RedrawDiagnosticsCpuChart();
        RenderDiagnosticsMemoryBars(latest);
        RenderDiagnosticsModuleShares(report.ModuleShares);
        RenderDiagnosticsCostItems(report.CostItems);
    }

    private void ApplyVerdictBanner(ConfigResourceReport report)
    {
        var (badgeText, accentColor) = report.OverallLevel switch
        {
            ResourceImpactLevel.High => ("负载偏高", Color.FromRgb(239, 68, 68)),
            ResourceImpactLevel.Medium => ("负载适中", Color.FromRgb(245, 158, 11)),
            _ => ("轻量流畅", Color.FromRgb(34, 197, 94)),
        };

        var badge = Control<Border>("diag.verdict.badge");
        badge.Background = new SolidColorBrush(Color.FromArgb(40, accentColor.R, accentColor.G, accentColor.B));
        badge.BorderBrush = new SolidColorBrush(Color.FromArgb(140, accentColor.R, accentColor.G, accentColor.B));
        badge.BorderThickness = new Thickness(1);
        var badgeLabel = Control<TextBlock>("diag.verdict.badge.text");
        badgeLabel.Text = badgeText;
        badgeLabel.Foreground = new SolidColorBrush(accentColor);

        Control<TextBlock>("diag.verdict.headline").Text = report.OverallHeadline;
        Control<TextBlock>("diag.verdict.summary").Text = report.OverallSummary;
    }

    private void RedrawDiagnosticsCpuChart()
    {
        if (!_controls.ContainsKey("diag.chart.cpu.canvas"))
        {
            return;
        }

        var canvas = Control<Canvas>("diag.chart.cpu.canvas");
        canvas.Children.Clear();
        var width = canvas.ActualWidth > 20 ? canvas.ActualWidth : 640;
        var height = canvas.ActualHeight > 20 ? canvas.ActualHeight : 108;
        var plotTop = 10.0;
        var plotBottom = height - 16.0;
        var plotHeight = Math.Max(20.0, plotBottom - plotTop);

        if (_diagnosticSamples.Count == 0)
        {
            var hint = new TextBlock
            {
                Text = "尚未采样 — 点击上方「检测当前资源占用」后，将在此绘制 6 秒实时 CPU 占用曲线",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("MutedTextBrush"),
            };
            Canvas.SetLeft(hint, 12);
            Canvas.SetTop(hint, height / 2.0 - 8);
            canvas.Children.Add(hint);
            return;
        }

        var maxValue = Math.Max(5.0, Math.Ceiling(_diagnosticSamples.Max(s => s.AppCpuPercent) * 1.25));
        var gridStroke = (Brush)FindResource("DividerBrush");
        foreach (var fraction in new[] { 0.0, 0.5, 1.0 })
        {
            var y = plotBottom - plotHeight * fraction;
            canvas.Children.Add(new Line
            {
                X1 = 36,
                X2 = width - 6,
                Y1 = y,
                Y2 = y,
                Stroke = gridStroke,
                StrokeThickness = 1,
                StrokeDashArray = [3, 3],
            });
            var axisLabel = new TextBlock
            {
                Text = $"{maxValue * fraction:0.#}%",
                FontSize = 10,
                Foreground = (Brush)FindResource("MutedTextBrush"),
            };
            Canvas.SetLeft(axisLabel, 0);
            Canvas.SetTop(axisLabel, Math.Max(0, y - 7));
            canvas.Children.Add(axisLabel);
        }

        var plotLeft = 40.0;
        var plotWidth = Math.Max(40.0, width - plotLeft - 8.0);
        var stepX = plotWidth / Math.Max(1, DiagnosticsMaxSamples - 1);
        var linePoints = new PointCollection();
        var areaPoints = new PointCollection { new Point(plotLeft, plotBottom) };

        for (var i = 0; i < _diagnosticSamples.Count; i++)
        {
            var x = plotLeft + i * stepX;
            var norm = Math.Clamp(_diagnosticSamples[i].AppCpuPercent / maxValue, 0.0, 1.0);
            var y = plotBottom - norm * plotHeight;
            var point = new Point(x, y);
            linePoints.Add(point);
            areaPoints.Add(point);
        }

        var lastX = plotLeft + (_diagnosticSamples.Count - 1) * stepX;
        areaPoints.Add(new Point(lastX, plotBottom));

        var accentBrush = (Brush)FindResource("AccentBlueBrush");
        var accentColor = accentBrush is SolidColorBrush sb ? sb.Color : Color.FromRgb(10, 132, 255);
        canvas.Children.Add(new Polygon
        {
            Points = areaPoints,
            Fill = new SolidColorBrush(Color.FromArgb(48, accentColor.R, accentColor.G, accentColor.B)),
        });
        canvas.Children.Add(new Polyline
        {
            Points = linePoints,
            Stroke = accentBrush,
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
        });

        foreach (var point in linePoints)
        {
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = accentBrush,
            };
            Canvas.SetLeft(dot, point.X - 3);
            Canvas.SetTop(dot, point.Y - 3);
            canvas.Children.Add(dot);
        }
    }

    private void RenderDiagnosticsMemoryBars(AppResourceSample? latest)
    {
        var host = Control<StackPanel>("diag.chart.memory.host");
        host.Children.Clear();
        if (latest is null)
        {
            host.Children.Add(new TextBlock
            {
                Text = "尚未采样内存数据；点击「检测当前资源占用」查看本应用工作集、私有内存与托管堆对比。",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("MutedTextBrush"),
            });
            return;
        }

        var maxMb = Math.Max(100.0, Math.Max(latest.WorkingSetMb, latest.PrivateMemoryMb) * 1.15);
        host.Children.Add(CreateProgressMetricBar("工作集内存（任务管理器常见指标）", $"{latest.WorkingSetMb:0.0} MB", latest.WorkingSetMb / maxMb, Color.FromRgb(10, 132, 255)));
        host.Children.Add(CreateProgressMetricBar("私有提交内存（独占虚拟内存）", $"{latest.PrivateMemoryMb:0.0} MB", latest.PrivateMemoryMb / maxMb, Color.FromRgb(99, 102, 241)));
        host.Children.Add(CreateProgressMetricBar(".NET 托管堆内存（C# 对象占用）", $"{latest.ManagedHeapMb:0.0} MB", latest.ManagedHeapMb / maxMb, Color.FromRgb(52, 199, 89)));
    }

    private void RenderDiagnosticsModuleShares(IReadOnlyList<ModuleCostShare> shares)
    {
        var host = Control<StackPanel>("diag.shares.host");
        host.Children.Clear();
        host.Children.Add(new TextBlock
        {
            Text = "已开启模块相对负载分布（按配置权重估算）",
            FontSize = 12,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            Margin = new Thickness(0, 0, 0, 8),
        });

        var palette = new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            ["Spectrum"] = Color.FromRgb(10, 132, 255),
            ["Monitor"] = Color.FromRgb(245, 158, 11),
            ["Taskbar"] = Color.FromRgb(52, 199, 89),
            ["Icons"] = Color.FromRgb(168, 85, 247),
            ["Brightness"] = Color.FromRgb(234, 179, 8),
            ["Theme"] = Color.FromRgb(20, 184, 166),
            ["AppSettings"] = Color.FromRgb(142, 142, 147),
        };

        foreach (var share in shares)
        {
            var color = palette.TryGetValue(share.ModuleId, out var c) ? c : Color.FromRgb(10, 132, 255);
            host.Children.Add(CreateProgressMetricBar(
                $"{share.ModuleName} · {share.Summary}",
                $"{share.Percentage:0.#}%",
                share.Percentage / 100.0,
                color));
        }
    }

    private UIElement CreateProgressMetricBar(string label, string rightValue, double ratio, Color fillColor)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
        var valueBlock = new TextBlock
        {
            Text = rightValue,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
        };
        DockPanel.SetDock(valueBlock, Dock.Right);
        header.Children.Add(valueBlock);
        header.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 10, 0),
        });
        panel.Children.Add(header);

        var track = new Grid { Height = 7 };
        track.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(3.5),
            Background = (Brush)FindResource("ProgressTrackBrush"),
        });
        var fillBar = new Border
        {
            CornerRadius = new CornerRadius(3.5),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(fillColor),
        };
        var clampedRatio = Math.Clamp(ratio, 0.02, 1.0);
        track.SizeChanged += (_, args) => fillBar.Width = Math.Max(6, args.NewSize.Width * clampedRatio);
        track.Children.Add(fillBar);
        panel.Children.Add(track);
        return panel;
    }

    private void RenderDiagnosticsCostItems(IReadOnlyList<ResourceCostItem> items)
    {
        var host = Control<StackPanel>("diag.items.host");
        host.Children.Clear();
        if (items.Count == 0)
        {
            host.Children.Add(new TextBlock
            {
                Text = "当前未开启任何高资源消耗模块，处于极简常驻状态。",
                FontSize = 12.5,
                Foreground = (Brush)FindResource("AccentGreenBrush"),
                Margin = new Thickness(0, 4, 0, 4),
            });
            return;
        }

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var (levelText, levelColor) = item.Level switch
            {
                ResourceImpactLevel.High => ("高开销", Color.FromRgb(239, 68, 68)),
                ResourceImpactLevel.Medium => ("中开销", Color.FromRgb(245, 158, 11)),
                _ => ("低开销", Color.FromRgb(10, 132, 255)),
            };

            var row = new Border
            {
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, i < items.Count - 1 ? 8 : 0),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Background = (Brush)FindResource("InputBackgroundBrush"),
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
            };
            var dock = new DockPanel();
            var jumpButton = CreateButton("前往调整", (_, _) => NavigateToModuleFromDiagnostics(item));
            jumpButton.Padding = new Thickness(10, 4, 10, 4);
            jumpButton.FontSize = 11.5;
            jumpButton.VerticalAlignment = VerticalAlignment.Center;
            jumpButton.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(jumpButton, Dock.Right);
            dock.Children.Add(jumpButton);

            var info = new StackPanel();
            var titleLine = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            titleLine.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(0, 0, 6, 2),
                Background = new SolidColorBrush(Color.FromArgb(40, levelColor.R, levelColor.G, levelColor.B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(140, levelColor.R, levelColor.G, levelColor.B)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = levelText,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(levelColor),
                },
            });
            titleLine.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(0, 0, 8, 2),
                Background = (Brush)FindResource("PillBackgroundBrush"),
                Child = new TextBlock
                {
                    Text = $"{item.ModuleName} · {item.ResourceType}",
                    FontSize = 10.5,
                    Foreground = (Brush)FindResource("SecondaryTextBrush"),
                },
            });
            titleLine.Children.Add(new TextBlock
            {
                Text = item.FeatureTitle,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
            });
            info.Children.Add(titleLine);

            info.Children.Add(new TextBlock
            {
                Text = item.Explanation,
                FontSize = 11.8,
                Foreground = (Brush)FindResource("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap,
            });
            info.Children.Add(new TextBlock
            {
                Text = $"建议：{item.Suggestion}",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("MutedTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
            });

            dock.Children.Add(info);
            row.Child = dock;
            host.Children.Add(row);
        }
    }

    private void NavigateToModuleFromDiagnostics(ResourceCostItem item)
    {
        SelectSidebarRadio(item.ModuleId);
        NavigateTo(item.ModuleId, item.TargetControlKey);
    }
}
