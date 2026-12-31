using System.Windows;
using System.Windows.Controls;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private UIElement BuildMonitorPage()
    {
        var page = CreatePage();
        page.Children.Add(CreateCard(
            CreateToggleRow("monitor.enabled", "启用任务栏监控条", "保留 TrafficMonitor 的双行信息、硬件传感器、单位和告警能力。", (_, _) => ApplyMonitorSettings()),
            CreateDivider(),
            CreateComboRow("monitor.click", "单击监控条动作", "默认不执行操作，避免误触。", [
                ("None", "不执行任何操作"),
                ("OpenSettings", "打开设置中心"),
                ("OpenBrightnessPopup", "打开亮度面板"),
            ], (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.alignleft", "显示在任务栏左侧", "关闭时自动贴齐系统通知区域左侧。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.driver", "启用温度 / 频率传感器", "需要管理员权限时，可在装机优化页一键提权重启。", (_, _) => ApplyMonitorDriverSettings()),
            CreateSliderRow("monitor.interval", "监控时间间隔", "500–5000 毫秒，默认 1000 毫秒。", 500, 5000, 100, (_, _) => ApplyMonitorSettings())));

        page.Children.Add(CreateCard(
            CreateNote("颜色和字体：保持 TrafficMonitor 原设置项，不额外添加加粗等无关功能。"),
            CreateTextRow("monitor.fontfamily", "字体", "默认 Microsoft YaHei UI，可填写系统已安装字体。", (_, _) => ApplyMonitorSettings(), 190),
            CreateSliderRow("monitor.fontsize", "字体大小", "8.5–15。", 8.5, 15, 0.5, (_, _) => ApplyMonitorSettings()),
            CreateTextRow("monitor.textcolor", "文本颜色", "RGB 或 ARGB 十六进制。", (_, _) => ApplyMonitorSettings(), 140),
            CreateSliderRow("monitor.itemspacing", "项目间距", "列与列之间的像素间距。", 2, 24, 1, (_, _) => ApplyMonitorSettings()),
            CreateSliderRow("monitor.verticalspacing", "垂直间距", "双行之间的额外像素间距。", 0, 6, 0.5, (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.rightalign", "数值右对齐", "保持数字宽度稳定，减少跳动。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.unitspace", "数值和单位用空格分隔", "例如 25 %、33 °C。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.hidepercent", "不显示百分号", "仅隐藏 % 符号，不改变数值。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.graph", "显示资源占用图底色", "在 CPU、显卡、内存和硬盘占用文字下绘制占用比例底图。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.tooltip", "显示鼠标提示", "悬停时查看实时网速、CPU、内存与本机 IP。", (_, _) => ApplyMonitorSettings())));

        page.Children.Add(CreateCard(
            CreateNote("单位设置：支持 TrafficMonitor 的字节/比特、自动/KB/MB 显示方式。"),
            CreateComboRow("monitor.speedunit", "网速单位", string.Empty, [
                ("BytesPerSecond", "B（字节）"),
                ("BitsPerSecond", "b（比特）"),
            ], (_, _) => ApplyMonitorSettings()),
            CreateComboRow("monitor.speedscale", "单位选择", string.Empty, [
                ("Auto", "自动"),
                ("FixedKB", "固定 KB / Kb"),
                ("FixedMB", "固定 MB / Mb"),
            ], (_, _) => ApplyMonitorSettings())));

        page.Children.Add(CreateCard(
            CreateNote("硬件监控：可选择独立硬件分组、硬盘和 CPU 温度来源。"),
            CreateToggleRow("monitor.cpu", "监控 CPU", "CPU 占用、温度和频率。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.gpu", "监控显卡", "显卡占用和温度。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.storage", "监控硬盘", "硬盘活动和温度。", (_, _) => ApplyMonitorSettings()),
            CreateToggleRow("monitor.motherboard", "监控主板", "主板/超级 IO 温度。", (_, _) => ApplyMonitorSettings()),
            CreateComboRow("monitor.disk", "选择监控的硬盘", "传感器列表在启用硬件监控并采样后自动刷新。", [("", "自动选择")], (_, _) => ApplyMonitorSettings(), 250),
            CreateComboRow("monitor.cputemp", "选择 CPU 温度", "支持 Core Average、Package 等实际传感器名称。", [("Core Average", "自动 / Core Average")], (_, _) => ApplyMonitorSettings(), 250)));

        page.Children.Add(CreateCard(
            CreateToggleRow("monitor.alert", "启用硬件阈值通知", "超过阈值后通过系统托盘提醒，5 分钟内不重复。", (_, _) => ApplyMonitorSettings()),
            CreateTextRow("monitor.alert.cpu", "CPU 温度提醒阈值", "摄氏度，默认 80。", (_, _) => ApplyMonitorSettings(), 100),
            CreateTextRow("monitor.alert.gpu", "显卡温度提醒阈值", "摄氏度，默认 80。", (_, _) => ApplyMonitorSettings(), 100),
            CreateTextRow("monitor.alert.mem", "内存占用提醒阈值", "百分比，默认 85。", (_, _) => ApplyMonitorSettings(), 100)));

        var columnsCard = CreateCard(CreateNote("监控列显隐：默认保留你原来使用的双行 6 列布局。"));
        var columnsHost = Register("monitor.columns.host", new StackPanel());
        ((StackPanel)columnsCard.Child).Children.Add(columnsHost);
        page.Children.Add(columnsCard);
        return page;
    }

    private void SyncMonitorControls()
    {
        var settings = _store.Portable.MonitorBar;
        SetToggle("monitor.enabled", settings.Enabled);
        SetCombo("monitor.click", settings.ClickAction.ToString());
        SetToggle("monitor.alignleft", settings.AlignLeft);
        SetToggle("monitor.driver", _store.Local.HardwareSensorDriverEnabled);
        SetSlider("monitor.interval", settings.SamplingIntervalMs, $"{settings.SamplingIntervalMs}ms");
        SetText("monitor.fontfamily", settings.FontFamily);
        SetSlider("monitor.fontsize", settings.FontSize, $"{settings.FontSize:0.0}");
        SetText("monitor.textcolor", settings.TextColorHex);
        SetSlider("monitor.itemspacing", settings.ItemSpacing, $"{settings.ItemSpacing:0}px");
        SetSlider("monitor.verticalspacing", settings.VerticalSpacing, $"{settings.VerticalSpacing:0.0}px");
        SetToggle("monitor.rightalign", settings.RightAlignValues);
        SetToggle("monitor.unitspace", settings.SeparateValueAndUnitWithSpace);
        SetToggle("monitor.hidepercent", settings.HidePercentSign);
        SetCombo("monitor.speedunit", settings.SpeedUnit.ToString());
        SetCombo("monitor.speedscale", settings.SpeedScale.ToString());
        SetToggle("monitor.graph", settings.ShowUsageGraph);
        SetToggle("monitor.tooltip", settings.ShowMouseTooltip);
        SetToggle("monitor.cpu", settings.MonitorCpu);
        SetToggle("monitor.gpu", settings.MonitorGpu);
        SetToggle("monitor.storage", settings.MonitorStorage);
        SetToggle("monitor.motherboard", settings.MonitorMotherboard);
        SetToggle("monitor.alert", settings.EnableTempAlert);
        SetText("monitor.alert.cpu", settings.CpuTempAlertThreshold.ToString());
        SetText("monitor.alert.gpu", settings.GpuTempAlertThreshold.ToString());
        SetText("monitor.alert.mem", settings.MemoryAlertThreshold.ToString());
        RenderMonitorColumns();
    }

    private void ApplyMonitorDriverSettings()
    {
        if (!_isInitializing)
        {
            _store.UpdateLocal(current => current with { HardwareSensorDriverEnabled = GetToggle("monitor.driver") });
        }
    }

    private void ApplyMonitorSettings()
    {
        if (_isInitializing)
        {
            return;
        }

        var current = _store.Portable.MonitorBar;
        Control<TextBlock>("monitor.interval.text").Text = $"{(int)GetSlider("monitor.interval")}ms";
        Control<TextBlock>("monitor.fontsize.text").Text = $"{GetSlider("monitor.fontsize"):0.0}";
        Control<TextBlock>("monitor.itemspacing.text").Text = $"{GetSlider("monitor.itemspacing"):0}px";
        Control<TextBlock>("monitor.verticalspacing.text").Text = $"{GetSlider("monitor.verticalspacing"):0.0}px";

        _store.UpdatePortable(snapshot => snapshot with
        {
            MonitorBar = current with
            {
                Enabled = GetToggle("monitor.enabled"),
                ClickAction = Enum.Parse<MonitorBarClickAction>(GetCombo("monitor.click") ?? current.ClickAction.ToString()),
                AlignLeft = GetToggle("monitor.alignleft"),
                SamplingIntervalMs = (int)GetSlider("monitor.interval"),
                FontFamily = GetText("monitor.fontfamily"),
                FontSize = GetSlider("monitor.fontsize"),
                TextColorHex = GetText("monitor.textcolor"),
                ItemSpacing = GetSlider("monitor.itemspacing"),
                VerticalSpacing = GetSlider("monitor.verticalspacing"),
                RightAlignValues = GetToggle("monitor.rightalign"),
                SeparateValueAndUnitWithSpace = GetToggle("monitor.unitspace"),
                HidePercentSign = GetToggle("monitor.hidepercent"),
                SpeedUnit = Enum.Parse<SpeedUnitKind>(GetCombo("monitor.speedunit") ?? current.SpeedUnit.ToString()),
                SpeedScale = Enum.Parse<SpeedUnitScale>(GetCombo("monitor.speedscale") ?? current.SpeedScale.ToString()),
                ShowUsageGraph = GetToggle("monitor.graph"),
                ShowMouseTooltip = GetToggle("monitor.tooltip"),
                MonitorCpu = GetToggle("monitor.cpu"),
                MonitorGpu = GetToggle("monitor.gpu"),
                MonitorStorage = GetToggle("monitor.storage"),
                MonitorMotherboard = GetToggle("monitor.motherboard"),
                PreferredDiskName = GetCombo("monitor.disk") ?? string.Empty,
                PreferredCpuTempSensor = GetCombo("monitor.cputemp") ?? "Core Average",
                EnableTempAlert = GetToggle("monitor.alert"),
                CpuTempAlertThreshold = ParseInt(GetText("monitor.alert.cpu"), current.CpuTempAlertThreshold),
                GpuTempAlertThreshold = ParseInt(GetText("monitor.alert.gpu"), current.GpuTempAlertThreshold),
                MemoryAlertThreshold = ParseInt(GetText("monitor.alert.mem"), current.MemoryAlertThreshold),
            },
        });
    }

    private void RefreshSensorChoices()
    {
        var snapshot = _snapshotProvider();
        _isInitializing = true;
        try
        {
            RefreshSensorCombo(Control<ComboBox>("monitor.disk"), snapshot.AvailableDisks, _store.Portable.MonitorBar.PreferredDiskName, "自动选择");
            RefreshSensorCombo(Control<ComboBox>("monitor.cputemp"), snapshot.AvailableCpuTempSensors, _store.Portable.MonitorBar.PreferredCpuTempSensor, "自动 / Core Average");
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private static void RefreshSensorCombo(ComboBox combo, IReadOnlyList<string> values, string preferred, string automaticLabel)
    {
        combo.Items.Clear();
        combo.Items.Add(new ComboBoxItem { Tag = string.Empty, Content = automaticLabel });
        foreach (var value in values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(item => item))
        {
            combo.Items.Add(new ComboBoxItem { Tag = value, Content = value });
        }

        SelectComboByTag(combo, preferred);
        if (combo.SelectedItem is null)
        {
            combo.SelectedIndex = 0;
        }
    }

    private void RenderMonitorColumns()
    {
        var host = Control<StackPanel>("monitor.columns.host");
        host.Children.Clear();
        foreach (var column in _store.Portable.MonitorBar.Columns)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 8) };
            var toggle = new System.Windows.Controls.CheckBox
            {
                IsChecked = column.TopRow.Visible || column.BottomRow.Visible,
                Style = (Style)FindResource("AppleToggleSwitchStyle"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(toggle, Dock.Right);
            var columnId = column.ColumnId;
            toggle.Click += (_, _) =>
            {
                var visible = toggle.IsChecked == true;
                _store.UpdatePortable(current => current with
                {
                    MonitorBar = current.MonitorBar with
                    {
                        Columns = current.MonitorBar.Columns.Select(item => item.ColumnId == columnId
                            ? item with
                            {
                                TopRow = item.TopRow with { Visible = visible },
                                BottomRow = item.BottomRow with { Visible = visible },
                            }
                            : item).ToList(),
                    },
                });
            };
            row.Children.Add(toggle);
            var description = string.IsNullOrEmpty(column.BottomRow.Label)
                ? column.TopRow.Label
                : $"{column.TopRow.Label} / {column.BottomRow.Label}";
            row.Children.Add(CreateLabel(description, $"{column.TopRow.Kind} / {column.BottomRow.Kind}"));
            host.Children.Add(row);
        }
    }

    private static int ParseInt(string text, int fallback)
    {
        return int.TryParse(text, out var value) ? value : fallback;
    }
}
