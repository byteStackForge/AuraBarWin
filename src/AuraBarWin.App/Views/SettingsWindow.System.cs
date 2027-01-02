using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
    private IReadOnlyList<SystemTweakState>? _lastSystemTweakStates;
    private bool _showProfileTweaksOnly;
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

        var presetCard = CreateCard();
        var presetStack = (StackPanel)presetCard.Child;
        presetStack.Children.Add(new TextBlock
        {
            Text = "一键装机预设",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 5),
        });
        presetStack.Children.Add(CreateNote("预设只修改列出的优化项，未列出的开关保持不变。执行前先预览变更；需要管理员权限的项目请提权后运行。"));
        var presetButtons = new UniformGrid { Columns = 3, Margin = new Thickness(0, 10, 0, 4) };
        for (var presetIndex = 0; presetIndex < SystemOptimizationPresetCatalog.AllPresets.Count; presetIndex++)
        {
            var preset = SystemOptimizationPresetCatalog.AllPresets[presetIndex];
            var button = CreateButton(preset.NameZh, async (_, _) => await ApplyOptimizationPresetAsync(preset), primary: preset.Id == "clean-daily");
            button.Margin = new Thickness(0, 0, presetIndex < SystemOptimizationPresetCatalog.AllPresets.Count - 1 ? 8 : 0, 6);
            button.MinHeight = 34;
            button.ToolTip = preset.DescriptionZh;
            presetButtons.Children.Add(button);
        }

        presetStack.Children.Add(presetButtons);
        page.Children.Add(presetCard);

        var profileCard = CreateCard();
        var profileStack = (StackPanel)profileCard.Child;
        profileStack.Children.Add(new TextBlock
        {
            Text = "配置方案习惯标记",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 5),
        });
        profileStack.Children.Add(CreateNote("「方案开启」表示配置文件中记录了你的开启习惯，不代表当前电脑已生效。开关始终显示本机真实状态，手动调整不会覆盖方案标记。"));
        var profileListRow = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var profileFilter = Register("optimizer.profile-filter", CreateButton("仅看方案开启项", (_, _) =>
        {
            _showProfileTweaksOnly = !_showProfileTweaksOnly;
            RenderSystemTweaks(_lastSystemTweakStates);
        }));
        profileFilter.Margin = new Thickness(10, 0, 0, 4);
        DockPanel.SetDock(profileFilter, Dock.Right);
        profileListRow.Children.Add(profileFilter);
        var profileListText = Register("optimizer.profile-list.text", new TextBlock
        {
            FontSize = 11.5,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 4),
        });
        profileListRow.Children.Add(profileListText);
        profileStack.Children.Add(profileListRow);
        page.Children.Add(profileCard);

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

        _autoLogonUserBox = new TextBox { Width = 145, Text = Environment.UserName, ToolTip = "Windows 用户名" };
        _autoLogonPasswordBox = new PasswordBox { Width = 145, ToolTip = "账户密码（可留空）" };
        var logonRow = new WrapPanel();
        StackPanel MakeLoginField(string label, FrameworkElement input)
        {
            var field = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 6) };
            field.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                Foreground = (Brush)FindResource("SecondaryTextBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            });
            field.Children.Add(input);
            return field;
        }

        logonRow.Children.Add(MakeLoginField("用户名", _autoLogonUserBox));
        logonRow.Children.Add(MakeLoginField("密码", _autoLogonPasswordBox));
        var enable = CreateButton("启用自动登录", (_, _) => ConfigureAutoLogon(true), primary: true);
        enable.Margin = new Thickness(0, 0, 8, 6);
        var disable = CreateButton("关闭自动登录", (_, _) => ConfigureAutoLogon(false));
        disable.Margin = new Thickness(0, 0, 0, 6);
        logonRow.Children.Add(enable);
        logonRow.Children.Add(disable);
        toolsStack.Children.Add(logonRow);
        page.Children.Add(toolsCard);

        AddTweakCategoryCard(page, TweakCategory.ExplorerAndDesktop, "资源管理器与桌面", "optimizer.tweaks.explorer.host");
        AddTweakCategoryCard(page, TweakCategory.PrivacyAndInterruptions, "去广告与防打扰", "optimizer.tweaks.privacy.host");
        AddTweakCategoryCard(page, TweakCategory.SystemAndStartup, "效率、启动与系统体验", "optimizer.tweaks.system.host");
        AddTweakCategoryCard(page, TweakCategory.PerformanceAndSsd, "性能、电源与磁盘", "optimizer.tweaks.performance.host");
        AddTweakCategoryCard(page, TweakCategory.ServicesAndNetwork, "服务、网络与安全", "optimizer.tweaks.services.host");
        return page;
    }

    private void AddTweakCategoryCard(StackPanel page, TweakCategory category, string title, string hostKey)
    {
        var definitions = SystemTweakCatalog.AllTweaks.Where(item => item.Category == category).ToList();
        page.Children.Add(CreateCard(
            new TextBlock
            {
                Text = $"{title} · {definitions.Count} 项（建议 {definitions.Count(item => item.IsRecommended)} 项）",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8),
            },
            Register(hostKey, new StackPanel())));
    }

    private void RenderSystemTweaks(IReadOnlyList<SystemTweakState>? states = null)
    {
        if (!_controls.ContainsKey("optimizer.tweaks.explorer.host"))
        {
            return;
        }

        var isAdmin = _optimizerService.IsAdministrator();
        Control<TextBlock>("optimizer.admin.text").Text = isAdmin
            ? "当前权限：管理员（全部开关可直接生效）"
            : "当前权限：标准用户（部分优化需提权）";
        Control<Button>("optimizer.restart").Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;

        _activeTweakPopup?.Close();
        states ??= _optimizerService.InspectAll();
        _lastSystemTweakStates = states;
        var profileTweakIds = new HashSet<string>(_store.Portable.SystemOptimization.EnabledTweakIds, StringComparer.OrdinalIgnoreCase);
        if (profileTweakIds.Count == 0)
        {
            _showProfileTweaksOnly = false;
        }

        var markerSummary = SystemOptimizationMarkerPolicy.Summarize(states, profileTweakIds);
        RenderSystemTweakGroup("optimizer.tweaks.explorer.host", states.Where(state => state.Definition.Category == TweakCategory.ExplorerAndDesktop), profileTweakIds);
        RenderSystemTweakGroup("optimizer.tweaks.privacy.host", states.Where(state => state.Definition.Category == TweakCategory.PrivacyAndInterruptions), profileTweakIds);
        RenderSystemTweakGroup("optimizer.tweaks.system.host", states.Where(state => state.Definition.Category == TweakCategory.SystemAndStartup), profileTweakIds);
        RenderSystemTweakGroup("optimizer.tweaks.performance.host", states.Where(state => state.Definition.Category == TweakCategory.PerformanceAndSsd), profileTweakIds);
        RenderSystemTweakGroup("optimizer.tweaks.services.host", states.Where(state => state.Definition.Category == TweakCategory.ServicesAndNetwork), profileTweakIds);

        var filterButton = Control<Button>("optimizer.profile-filter");
        filterButton.Visibility = profileTweakIds.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        filterButton.Content = _showProfileTweaksOnly ? "显示全部优化项" : "仅看方案开启项";
        Control<TextBlock>("optimizer.profile-list.text").Text = profileTweakIds.Count > 0
            ? $"方案开启 {markerSummary.ProfileEnabledCount} 项 · 当前已开启 {markerSummary.SystemMatchedCount} 项 · 待手动开启 {markerSummary.PendingManualCount} 项。"
            : "当前方案没有优化标记；保存或导出时会记录本机已开启项。";
    }

    private void RenderSystemTweakGroup(string hostKey, IEnumerable<SystemTweakState> states, IReadOnlySet<string> profileTweakIds)
    {
        var host = Control<StackPanel>(hostKey);
        host.Children.Clear();
        var items = states
            .Where(state => !_showProfileTweaksOnly || profileTweakIds.Contains(state.Definition.Id))
            .ToList();
        if (items.Count == 0)
        {
            host.Children.Add(CreateNote("该分类没有方案开启项。"));
            return;
        }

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
            toggle.Click += async (_, _) =>
            {
                var enable = toggle.IsChecked == true;
                toggle.IsEnabled = false;
                if (enable && state.Definition.CautionWarning)
                {
                    var confirm = MessageBox.Show(
                        this,
                        state.Definition.CautionMessageZh ?? "此操作存在较高风险，确定继续吗？",
                        AppMetadata.AppName,
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (confirm != MessageBoxResult.Yes)
                    {
                        toggle.IsChecked = false;
                        toggle.IsEnabled = true;
                        return;
                    }
                }

                if (enable && !string.IsNullOrWhiteSpace(state.Definition.MutuallyExclusiveTweakId))
                {
                    var linkedDefinition = SystemTweakCatalog.AllTweaks.First(item => item.Id == state.Definition.MutuallyExclusiveTweakId);
                    if (_optimizerService.InspectOne(linkedDefinition).IsOptimized)
                    {
                        var confirm = MessageBox.Show(
                            this,
                            $"开启「{state.Definition.TitleZh}」需要先关闭「{linkedDefinition.TitleZh}」，是否继续？",
                            AppMetadata.AppName,
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Information);
                        if (confirm != MessageBoxResult.Yes)
                        {
                            toggle.IsChecked = false;
                            toggle.IsEnabled = true;
                            return;
                        }
                    }
                }

                var result = await Task.Run(() => _optimizerService.ApplyTweak(tweakId, enable));
                if (!result.Success)
                {
                    toggle.IsChecked = !enable;
                    toggle.IsEnabled = true;
                    ShowWarning(result.Message);
                    return;
                }

                var states = await Task.Run(() => _optimizerService.InspectAll());
                RenderSystemTweaks(states);
            };
            row.Children.Add(toggle);
            row.Children.Add(CreateSystemTweakLabel(state.Definition, profileTweakIds.Contains(state.Definition.Id)));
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

    private static StackPanel CreateSystemTweakLabel(SystemTweakDefinition definition, bool isMarkedInProfile)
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

        if (definition.IsRecommended)
        {
            titleLine.Children.Add(new Border
            {
                Margin = new Thickness(7, 0, 0, 0),
                Padding = new Thickness(5, 1, 5, 1),
                CornerRadius = new CornerRadius(4),
                Background = (Brush)System.Windows.Application.Current.FindResource("AccentBlueSoftBrush"),
                Child = new TextBlock
                {
                    Text = "建议",
                    FontSize = 10,
                    FontWeight = FontWeights.Normal,
                    Foreground = (Brush)System.Windows.Application.Current.FindResource("AccentBlueBrush"),
                },
            });
        }

        if (isMarkedInProfile)
        {
            titleLine.Children.Add(new Border
            {
                Margin = new Thickness(7, 0, 0, 0),
                Padding = new Thickness(5, 1, 5, 1),
                CornerRadius = new CornerRadius(4),
                Background = (Brush)System.Windows.Application.Current.FindResource("EditionBadgeBgBrush"),
                ToolTip = "该选项在当前配置方案中标记为开启；右侧开关仅表示本机真实状态。",
                Child = new TextBlock
                {
                    Text = "方案开启",
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)System.Windows.Application.Current.FindResource("EditionBadgeFgBrush"),
                },
            });
        }

        label.Children.Add(titleLine);
        return label;
    }

    private async Task ApplyOptimizationPresetAsync(SystemOptimizationPreset preset)
    {
        var states = await Task.Run(() => _optimizerService.InspectAll());
        var changes = SystemOptimizationPlanner.GetRequiredChanges(states, preset.Changes);
        await PreviewAndApplyOptimizationChangesAsync(preset.NameZh, preset.DescriptionZh, states, changes);
    }

    private async Task PreviewAndApplyOptimizationChangesAsync(
        string title,
        string description,
        IReadOnlyList<SystemTweakState> states,
        IReadOnlyList<SystemTweakPresetChange> changes)
    {
        if (changes.Count == 0)
        {
            MessageBox.Show(this, "当前系统状态已符合所选清单，无需修改。", title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var definitions = states.ToDictionary(item => item.Definition.Id, StringComparer.OrdinalIgnoreCase);
        var lines = changes.Select(change =>
        {
            var definition = definitions[change.TweakId].Definition;
            return $"{(change.Enabled ? "开启" : "关闭")}  {definition.TitleZh}";
        });
        var hasCaution = changes.Any(change => change.Enabled && definitions[change.TweakId].Definition.CautionWarning);
        var preview = $"{description}\n\n本次将调整 {changes.Count} 项：\n\n{string.Join("\n", lines)}";
        if (hasCaution)
        {
            preview += "\n\n其中包含高风险项，请确认已了解对应安全影响。";
        }

        var confirm = MessageBox.Show(
            this,
            preview,
            title,
            MessageBoxButton.YesNo,
            hasCaution ? MessageBoxImage.Warning : MessageBoxImage.Information);
        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        var failures = new List<string>();
        var succeeded = 0;
        foreach (var change in changes)
        {
            var result = await Task.Run(() => _optimizerService.ApplyTweak(change.TweakId, change.Enabled));
            if (result.Success)
            {
                succeeded++;
            }
            else
            {
                failures.Add($"{definitions[change.TweakId].Definition.TitleZh}：{result.Message}");
            }
        }

        var refreshedStates = await Task.Run(() => _optimizerService.InspectAll());
        RenderSystemTweaks(refreshedStates);
        var summary = $"已完成：成功 {succeeded} 项，失败 {failures.Count} 项。";
        if (failures.Count > 0)
        {
            summary += $"\n\n{string.Join("\n", failures)}";
        }

        MessageBox.Show(this, summary, title, MessageBoxButton.OK, failures.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void SynchronizeOptimizationSnapshot(IReadOnlyList<SystemTweakState>? states = null)
    {
        states ??= _optimizerService.InspectAll();
        var enabledIds = states
            .Where(state => state.IsOptimized)
            .Select(state => state.Definition.Id)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (_store.Portable.SystemOptimization.EnabledTweakIds.SequenceEqual(enabledIds, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        _store.UpdatePortable(current => current with
        {
            SystemOptimization = current.SystemOptimization with { EnabledTweakIds = enabledIds },
        });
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
