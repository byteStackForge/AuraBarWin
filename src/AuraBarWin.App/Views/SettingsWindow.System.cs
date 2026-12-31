using System.Windows;
using System.Windows.Controls;
using AuraBarWin.Core;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private TextBox? _autoLogonUserBox;
    private PasswordBox? _autoLogonPasswordBox;

    private UIElement BuildBrightnessPage()
    {
        var page = CreatePage();
        page.Children.Add(CreateCard(
            CreateToggleRow("brightness.enabled", "启用显示器亮度调节", "替代 Twinkle Tray；托盘图标左键打开亮度面板。", (_, _) => ApplyBrightnessSettings()),
            CreateDivider(),
            CreateComboRow("brightness.speed", "亮度更新速度", "限制 DDC/CI 写入频率，避免显示器闪烁。", [
                ("50", "极快（50ms）"),
                ("100", "较快（100ms）"),
                ("250", "一般（250ms）"),
                ("500", "较慢（500ms）"),
                ("1000", "慢速（1000ms）"),
            ], (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.sync", "多显示器联动同步", "调整任意显示器时同步全部支持的显示器。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.restore", "启动时恢复上次亮度", "AuraBarWin 启动时恢复关闭前保存的亮度。", (_, _) => ApplyBrightnessSettings()),
            CreateToggleRow("brightness.locked", "锁定屏幕时禁用", "锁屏期间不访问显示器，避免多用户冲突。", (_, _) => ApplyBrightnessSettings())));

        page.Children.Add(CreateCard(
            CreateToggleRow("brightness.schedule.enabled", "启用定时调整", "在每天指定整点自动应用日间和夜间亮度。", (_, _) => ApplyBrightnessSettings()),
            CreateTextRow("brightness.day.hour", "日间开始时间（时）", "默认 08:00。", (_, _) => ApplyBrightnessSettings(), 100),
            CreateSliderRow("brightness.day.level", "日间亮度", "默认 80%。", 0, 100, 5, (_, _) => ApplyBrightnessSettings()),
            CreateTextRow("brightness.night.hour", "夜间开始时间（时）", "默认 22:00。", (_, _) => ApplyBrightnessSettings(), 100),
            CreateSliderRow("brightness.night.level", "夜间亮度", "默认 35%。", 0, 100, 5, (_, _) => ApplyBrightnessSettings())));

        var monitorCard = CreateCard(CreateNote("显示器管理：重命名、隐藏以及查看每台显示器的 DDC/CI 支持状态。"));
        var stack = (StackPanel)monitorCard.Child;
        var refreshRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var refresh = CreateButton("重新检测显示器", (_, _) => RefreshMonitorRows());
        DockPanel.SetDock(refresh, Dock.Right);
        refreshRow.Children.Add(refresh);
        refreshRow.Children.Add(CreateNote("找不到兼容显示器时，请在显示器 OSD 菜单中启用 DDC/CI。"));
        stack.Children.Add(refreshRow);
        stack.Children.Add(Register("brightness.monitors.host", new StackPanel()));
        page.Children.Add(monitorCard);
        return page;
    }

    private void SyncBrightnessControls()
    {
        var settings = _store.Portable.DisplayBrightness;
        SetToggle("brightness.enabled", settings.Enabled);
        SetCombo("brightness.speed", settings.UpdateSpeedMs.ToString());
        SetToggle("brightness.sync", settings.SyncAllDisplays);
        SetToggle("brightness.restore", settings.RestoreOnStartup);
        SetToggle("brightness.locked", settings.DisableWhenLocked);
        SetToggle("brightness.schedule.enabled", settings.ScheduleEnabled);
        SetText("brightness.day.hour", settings.DayStartHour.ToString());
        SetSlider("brightness.day.level", settings.DayBrightness, $"{settings.DayBrightness}%");
        SetText("brightness.night.hour", settings.NightStartHour.ToString());
        SetSlider("brightness.night.level", settings.NightBrightness, $"{settings.NightBrightness}%");
    }

    private void ApplyBrightnessSettings()
    {
        if (_isInitializing)
        {
            return;
        }

        var current = _store.Portable.DisplayBrightness;
        Control<TextBlock>("brightness.day.level.text").Text = $"{(int)GetSlider("brightness.day.level")}%";
        Control<TextBlock>("brightness.night.level.text").Text = $"{(int)GetSlider("brightness.night.level")}%";
        _store.UpdatePortable(snapshot => snapshot with
        {
            DisplayBrightness = current with
            {
                Enabled = GetToggle("brightness.enabled"),
                UpdateSpeedMs = ParseInt(GetCombo("brightness.speed") ?? string.Empty, current.UpdateSpeedMs),
                SyncAllDisplays = GetToggle("brightness.sync"),
                RestoreOnStartup = GetToggle("brightness.restore"),
                DisableWhenLocked = GetToggle("brightness.locked"),
                ScheduleEnabled = GetToggle("brightness.schedule.enabled"),
                DayStartHour = Math.Clamp(ParseInt(GetText("brightness.day.hour"), current.DayStartHour), 0, 23),
                DayBrightness = (int)GetSlider("brightness.day.level"),
                NightStartHour = Math.Clamp(ParseInt(GetText("brightness.night.hour"), current.NightStartHour), 0, 23),
                NightBrightness = (int)GetSlider("brightness.night.level"),
            },
        });
    }

    private void RefreshMonitorRows()
    {
        if (!_controls.ContainsKey("brightness.monitors.host"))
        {
            return;
        }

        var host = Control<StackPanel>("brightness.monitors.host");
        host.Children.Clear();
        var settings = _store.Portable.DisplayBrightness;
        var displays = _brightnessService.GetDisplays();
        if (displays.Count == 0)
        {
            host.Children.Add(CreateNote("当前未检测到显示器。"));
            return;
        }

        foreach (var display in displays)
        {
            var deviceId = display.DeviceId;
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 12) };
            var hiddenToggle = new System.Windows.Controls.CheckBox
            {
                Style = (Style)FindResource("AppleToggleSwitchStyle"),
                IsChecked = settings.HiddenMonitorIds.Contains(deviceId),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "隐藏此显示器",
            };
            DockPanel.SetDock(hiddenToggle, Dock.Right);
            hiddenToggle.Click += (_, _) =>
            {
                var hidden = hiddenToggle.IsChecked == true;
                _store.UpdatePortable(current =>
                {
                    var ids = current.DisplayBrightness.HiddenMonitorIds
                        .Where(id => id != deviceId)
                        .ToList();
                    if (hidden)
                    {
                        ids.Add(deviceId);
                    }
                    return current with { DisplayBrightness = current.DisplayBrightness with { HiddenMonitorIds = ids } };
                });
            };

            var alias = new TextBox
            {
                Width = 150,
                Margin = new Thickness(0, 0, 12, 0),
                Text = settings.CustomMonitorNames.TryGetValue(deviceId, out var custom) ? custom : string.Empty,
                ToolTip = "自定义名称，留空恢复原名",
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(alias, Dock.Right);
            alias.LostFocus += (_, _) =>
            {
                var value = alias.Text.Trim();
                _store.UpdatePortable(current =>
                {
                    var names = new Dictionary<string, string>(current.DisplayBrightness.CustomMonitorNames);
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        names.Remove(deviceId);
                    }
                    else
                    {
                        names[deviceId] = value;
                    }
                    return current with { DisplayBrightness = current.DisplayBrightness with { CustomMonitorNames = names } };
                });
            };

            row.Children.Add(hiddenToggle);
            row.Children.Add(alias);
            row.Children.Add(CreateLabel(
                display.FriendlyName,
                $"{display.CommunicationMethod} · {(display.IsSupported ? "支持亮度调节" : "不支持")}"));
            host.Children.Add(row);
        }
    }

    private UIElement BuildOptimizationPage()
    {
        var page = CreatePage();
        var adminCard = CreateCard();
        var adminStack = (StackPanel)adminCard.Child;
        var adminRow = new DockPanel();
        var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        var restart = Register("optimizer.restart", CreateButton("以管理员权限重启", (_, _) => RestartAsAdministrator(), primary: true));
        restart.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(restart);
        actions.Children.Add(CreateButton("刷新检测", (_, _) => RenderSystemTweaks()));
        DockPanel.SetDock(actions, Dock.Right);
        adminRow.Children.Add(actions);
        var adminText = Register("optimizer.admin.text", new TextBlock { FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        adminRow.Children.Add(adminText);
        adminStack.Children.Add(adminRow);
        adminStack.Children.Add(CreateNote("所有优化开关均可逆：开启应用优化，关闭恢复系统默认；本机状态不会随 JSON 配置迁移。"));
        page.Children.Add(adminCard);

        var toolsCard = CreateCard(CreateNote("装机常用工具：永久激活检查、开机自动登录和 Windows.old 清理。"));
        var toolsStack = (StackPanel)toolsCard.Child;
        var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        var activation = CreateButton("检查 Win10 是否永久激活", (_, _) => CheckActivation());
        activation.Margin = new Thickness(0, 0, 8, 6);
        var netplwiz = CreateButton("打开自动登录向导", (_, _) => _optimizerService.LaunchNetplwiz());
        netplwiz.Margin = new Thickness(0, 0, 8, 6);
        buttons.Children.Add(activation);
        buttons.Children.Add(netplwiz);
        buttons.Children.Add(CreateButton("C 盘磁盘清理 / Windows.old", (_, _) => _optimizerService.LaunchDiskCleanup()));
        toolsStack.Children.Add(buttons);

        _autoLogonUserBox = new TextBox { Width = 145, Margin = new Thickness(0, 0, 8, 6), Text = Environment.UserName, ToolTip = "Windows 用户名" };
        _autoLogonPasswordBox = new PasswordBox { Width = 145, Margin = new Thickness(0, 0, 8, 6), ToolTip = "账户密码（可留空）" };
        var logonRow = new WrapPanel();
        logonRow.Children.Add(_autoLogonUserBox);
        logonRow.Children.Add(_autoLogonPasswordBox);
        var enable = CreateButton("启用自动登录", (_, _) => ConfigureAutoLogon(true), primary: true);
        enable.Margin = new Thickness(0, 0, 8, 6);
        var disable = CreateButton("关闭自动登录", (_, _) => ConfigureAutoLogon(false));
        logonRow.Children.Add(enable);
        logonRow.Children.Add(disable);
        toolsStack.Children.Add(logonRow);
        page.Children.Add(toolsCard);

        var tweaksCard = CreateCard(CreateNote("Win10 与 SSD 优化开关清单"));
        ((StackPanel)tweaksCard.Child).Children.Add(Register("optimizer.tweaks.host", new StackPanel()));
        page.Children.Add(tweaksCard);
        return page;
    }

    private void RenderSystemTweaks()
    {
        if (!_controls.ContainsKey("optimizer.tweaks.host"))
        {
            return;
        }

        var isAdmin = _optimizerService.IsAdministrator();
        Control<TextBlock>("optimizer.admin.text").Text = isAdmin
            ? "当前权限：管理员（全部开关可直接生效）"
            : "当前权限：标准用户（部分优化需提权）";
        Control<Button>("optimizer.restart").Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;

        var host = Control<StackPanel>("optimizer.tweaks.host");
        host.Children.Clear();
        foreach (var state in _optimizerService.InspectAll())
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 10) };
            var toggle = new System.Windows.Controls.CheckBox
            {
                IsChecked = state.IsOptimized,
                Style = (Style)FindResource("AppleToggleSwitchStyle"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(toggle, Dock.Right);
            var tweakId = state.Definition.Id;
            toggle.Click += (_, _) =>
            {
                var enable = toggle.IsChecked == true;
                if (enable && state.Definition.CautionWarning)
                {
                    var confirm = System.Windows.MessageBox.Show(this, "此操作可能降低系统网络防护能力，确定继续吗？", AppMetadata.AppName, MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (confirm != MessageBoxResult.Yes)
                    {
                        toggle.IsChecked = false;
                        return;
                    }
                }

                var result = _optimizerService.ApplyTweak(tweakId, enable);
                if (!result.Success)
                {
                    toggle.IsChecked = !enable;
                    ShowWarning(result.Message);
                }
            };
            row.Children.Add(toggle);
            row.Children.Add(CreateLabel(
                state.Definition.TitleZh + (state.Definition.RequiresAdmin ? " [需管理员]" : string.Empty),
                state.Definition.DescriptionZh));
            host.Children.Add(row);
        }
    }

    private void RestartAsAdministrator()
    {
        var exePath = Environment.ProcessPath ?? System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
        if (_optimizerService.RestartAsAdministrator(exePath))
        {
            System.Windows.Application.Current.Shutdown();
        }
    }

    private void CheckActivation()
    {
        var output = _optimizerService.QueryWindowsActivationStatus();
        System.Windows.MessageBox.Show(this, output, "Win10 激活状态检测", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ConfigureAutoLogon(bool enabled)
    {
        var result = _optimizerService.ConfigureAutoLogon(
            _autoLogonUserBox?.Text ?? Environment.UserName,
            enabled ? _autoLogonPasswordBox?.Password ?? string.Empty : string.Empty,
            enabled);
        System.Windows.MessageBox.Show(this, result.Message, AppMetadata.AppName, MessageBoxButton.OK, result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }
}
