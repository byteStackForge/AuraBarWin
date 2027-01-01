using System.Windows;
using System.Windows.Controls;
using AuraBarWin.Core;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private TextBox? _autoLogonUserBox;
    private PasswordBox? _autoLogonPasswordBox;

    private UIElement BuildOptimizationPage()
    {
        var page = CreatePage();
        var adminCard = CreateCard();
        var adminStack = (StackPanel)adminCard.Child;
        var adminRow = new DockPanel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var restart = Register("optimizer.restart", CreateButton("以管理员权限重启", (_, _) => RestartAsAdministrator(), primary: true));
        restart.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(restart);
        actions.Children.Add(CreateButton("刷新检测", (_, _) => RenderSystemTweaks()));
        DockPanel.SetDock(actions, Dock.Right);
        adminRow.Children.Add(actions);
        var adminText = Register("optimizer.admin.text", new TextBlock { FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        adminRow.Children.Add(adminText);
        adminStack.Children.Add(adminRow);
        adminStack.Children.Add(CreateNote("所有开关都可反向操作，具体含义以标题为准；悬停可查看作用、适用场景和副作用。说明按远景原帖整理，原帖发布较早，请结合自己的搜索、云同步和安全需求选择。"));
        page.Children.Add(adminCard);

        var toolsCard = CreateCard(CreateNote("装机常用工具：永久激活检查、开机自动登录和 Windows.old 清理。"));
        var toolsStack = (StackPanel)toolsCard.Child;
        var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        var activation = CreateButton("检查 Win10 是否永久激活", (_, _) => CheckActivation());
        activation.Margin = new Thickness(0, 0, 8, 6);
        var netplwiz = CreateButton("打开自动登录向导", (_, _) => _optimizerService.LaunchNetplwiz());
        netplwiz.Margin = new Thickness(0, 0, 8, 6);
        var guide = CreateButton("查看原帖优化说明", (_, _) => OpenUrl("https://bbs.pcbeta.com/viewthread-1656891-1-3.html"));
        guide.Margin = new Thickness(0, 0, 8, 6);
        var restartExplorer = CreateButton("重启 Windows 资源管理器", (_, _) => RestartWindowsExplorer());
        restartExplorer.Margin = new Thickness(0, 0, 8, 6);
        buttons.Children.Add(activation);
        buttons.Children.Add(netplwiz);
        buttons.Children.Add(guide);
        buttons.Children.Add(restartExplorer);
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
            var toggle = new CheckBox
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
                    var confirm = MessageBox.Show(this, "此操作可能降低系统网络防护能力，确定继续吗？", AppMetadata.AppName, MessageBoxButton.YesNo, MessageBoxImage.Warning);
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
            Application.Current.Shutdown();
        }
    }

    private void RestartWindowsExplorer()
    {
        var confirm = MessageBox.Show(
            this,
            "任务栏和桌面会短暂消失，已打开的文件资源管理器窗口可能关闭。确定继续吗？",
            AppMetadata.AppName,
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);
        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        var result = _optimizerService.RestartWindowsExplorer();
        if (!result.Success)
        {
            ShowWarning(result.Message);
        }
    }

    private void CheckActivation()
    {
        var output = _optimizerService.QueryWindowsActivationStatus();
        MessageBox.Show(this, output, "Win10 激活状态检测", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ConfigureAutoLogon(bool enabled)
    {
        var result = _optimizerService.ConfigureAutoLogon(
            _autoLogonUserBox?.Text ?? Environment.UserName,
            enabled ? _autoLogonPasswordBox?.Password ?? string.Empty : string.Empty,
            enabled);
        MessageBox.Show(this, result.Message, AppMetadata.AppName, MessageBoxButton.OK, result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }
}
