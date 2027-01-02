using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AuraBarWin.Core;
using AuraBarWin.Core.Optimization;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private TextBox? _autoLogonUserBox;
    private PasswordBox? _autoLogonPasswordBox;
    private SelectableHoverPopup? _activeTweakPopup;
    public event Action? ExplorerRestarted;

    private UIElement BuildOptimizationPage()
    {
        var page = CreatePage();
        Deactivated += (_, _) => _activeTweakPopup?.Close();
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

        var toolsCard = CreateCard(CreateNote("装机常用工具：重启资源管理器使设置立即生效、清理磁盘/旧系统、开机自动登录与激活检查。"));
        var toolsStack = (StackPanel)toolsCard.Child;
        var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        var restartExplorer = CreateButton("重启资源管理器", (_, _) => RestartWindowsExplorer());
        restartExplorer.Margin = new Thickness(0, 0, 8, 6);
        var diskCleanup = CreateButton("清理 C 盘 / Windows.old", (_, _) => _optimizerService.LaunchDiskCleanup());
        diskCleanup.Margin = new Thickness(0, 0, 8, 6);
        var netplwiz = CreateButton("自动登录向导", (_, _) => _optimizerService.LaunchNetplwiz());
        netplwiz.Margin = new Thickness(0, 0, 8, 6);
        var activation = CreateButton("检查永久激活", (_, _) => CheckActivation());
        activation.Margin = new Thickness(0, 0, 8, 6);
        var guide = CreateButton("查看原帖说明", (_, _) => OpenUrl("https://bbs.pcbeta.com/viewthread-1656891-1-3.html"));
        guide.Margin = new Thickness(0, 0, 8, 6);
        buttons.Children.Add(restartExplorer);
        buttons.Children.Add(diskCleanup);
        buttons.Children.Add(netplwiz);
        buttons.Children.Add(activation);
        buttons.Children.Add(guide);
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

        page.Children.Add(CreateCard(
            new TextBlock
            {
                Text = $"建议开启 · {SystemTweakCatalog.AllTweaks.Count(item => item.IsRecommended)} 项",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8),
            },
            Register("optimizer.tweaks.recommended.host", new StackPanel())));
        page.Children.Add(CreateCard(
            new TextBlock
            {
                Text = $"按需调整 · {SystemTweakCatalog.AllTweaks.Count(item => !item.IsRecommended)} 项",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8),
            },
            CreateNote("这些项目更依赖个人使用习惯；悬停可查看副作用、系统位置和手动操作。"),
            Register("optimizer.tweaks.optional.host", new StackPanel())));
        return page;
    }

    private void RenderSystemTweaks()
    {
        if (!_controls.ContainsKey("optimizer.tweaks.recommended.host"))
        {
            return;
        }

        var isAdmin = _optimizerService.IsAdministrator();
        Control<TextBlock>("optimizer.admin.text").Text = isAdmin
            ? "当前权限：管理员（全部开关可直接生效）"
            : "当前权限：标准用户（部分优化需提权）";
        Control<Button>("optimizer.restart").Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;

        _activeTweakPopup?.Close();
        var states = _optimizerService.InspectAll();
        RenderSystemTweakGroup("optimizer.tweaks.recommended.host", states.Where(state => state.Definition.IsRecommended));
        RenderSystemTweakGroup("optimizer.tweaks.optional.host", states.Where(state => !state.Definition.IsRecommended));
    }

    private void RenderSystemTweakGroup(string hostKey, IEnumerable<SystemTweakState> states)
    {
        var host = Control<StackPanel>(hostKey);
        host.Children.Clear();
        var items = states.ToList();
        for (var index = 0; index < items.Count; index++)
        {
            var state = items[index];
            var rowBorder = new Border
            {
                Padding = new Thickness(9, 7, 9, 7),
                CornerRadius = new CornerRadius(6),
                Background = Brushes.Transparent,
            };
            rowBorder.MouseEnter += (_, _) => rowBorder.Background = (Brush)FindResource("SidebarHoverBrush");
            rowBorder.MouseLeave += (_, _) => rowBorder.Background = Brushes.Transparent;

            var row = new DockPanel();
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
            row.Children.Add(CreateSystemTweakLabel(state.Definition));
            rowBorder.Child = row;

            var details = $"{state.Definition.TitleZh}\n\n{state.Definition.DescriptionZh}\n\n—— 系统位置与手动操作 ——\n{state.Definition.SystemDetailsZh.Trim()}";
            var popup = new SelectableHoverPopup(rowBorder, details);
            popup.Opening += opened =>
            {
                if (!ReferenceEquals(_activeTweakPopup, opened))
                {
                    _activeTweakPopup?.Close();
                }

                _activeTweakPopup = opened;
            };
            host.Children.Add(rowBorder);
            if (index < items.Count - 1)
            {
                host.Children.Add(new Border
                {
                    Height = 1,
                    Margin = new Thickness(9, 1, 9, 1),
                    Background = (Brush)FindResource("DividerBrush"),
                });
            }
        }
    }

    private static StackPanel CreateSystemTweakLabel(SystemTweakDefinition definition)
    {
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        var titleLine = new StackPanel { Orientation = Orientation.Horizontal };
        titleLine.Children.Add(new TextBlock
        {
            Text = definition.TitleZh,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });
        if (definition.RequiresAdmin)
        {
            titleLine.Children.Add(new Border
            {
                Margin = new Thickness(7, 0, 0, 0),
                Padding = new Thickness(5, 1, 5, 1),
                CornerRadius = new CornerRadius(4),
                Background = (Brush)System.Windows.Application.Current.FindResource("PillBackgroundBrush"),
                Child = new TextBlock
                {
                    Text = "需管理员",
                    FontSize = 10,
                    FontWeight = FontWeights.Normal,
                    Foreground = (Brush)System.Windows.Application.Current.FindResource("SecondaryTextBrush"),
                },
            });
        }

        label.Children.Add(titleLine);
        return label;
    }

    private void RestartAsAdministrator()
    {
        RegistryStartupService.WriteInstallerPreferAdmin(true);
        _store.UpdateLocal(current => current with { RunAsAdministratorByDefault = true });
        var exePath = Environment.ProcessPath ?? System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
        if (_optimizerService.RestartAsAdministrator(exePath, "--no-auto-elevate --elevated-restart"))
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
        if (result.Success)
        {
            ExplorerRestarted?.Invoke();
        }
        else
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
