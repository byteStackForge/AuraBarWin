using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Clipboard;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private string _clipboardSubTab = "main";
    private string _selectedQuickReplyGroupId = "common";

    private UIElement BuildClipboardPage()
    {
        var page = CreatePage();

        var topToolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var openPanelBtn = CreateButton("打开剪贴板面板", (_, _) => _openClipboardPanel(), primary: true);
        openPanelBtn.Margin = new Thickness(0, 0, 8, 4);
        var openStackBtn = CreateButton("开启 / 隐藏堆栈", (_, _) => _toggleClipboardStack());
        openStackBtn.Margin = new Thickness(0, 0, 8, 4);
        var openReplyBtn = CreateButton("打开快捷回复", (_, _) => _openQuickReplyPanel());
        openReplyBtn.Margin = new Thickness(0, 0, 0, 4);
        topToolbar.Children.Add(openPanelBtn);
        topToolbar.Children.Add(openStackBtn);
        topToolbar.Children.Add(openReplyBtn);

        page.Children.Add(CreateCard(
            CreateToggleRow("clipboard.enabled", "启用历史剪贴板（iCopy 风格）", "自动记录文本、富文本、图片与文件历史，支持竖向/横向双形态面板、剪贴板堆栈、快捷回复与黑名单；所有设置与快捷回复均可随 JSON 配置导出。", (_, _) => ApplyClipboardSettings()),
            CreateDivider(),
            CreateNote("快捷操作：点击后立即打开对应窗口或切换功能面板，不会改变下方设置页面。"),
            topToolbar));

        page.Children.Add(CreateCard(
            CreateNote("设置分类：切换下方显示的配置内容，不会执行窗口或系统操作。"),
            Register("clipboard.subtabs.host", new UniformGrid { Columns = 4 })));

        page.Children.Add(Register("clipboard.subpage.host", new StackPanel()));
        RenderClipboardSubTabs();
        RenderClipboardSubPage();
        return page;
    }

    private void RenderClipboardSubTabs()
    {
        if (!_controls.TryGetValue("clipboard.subtabs.host", out var hostEl) || hostEl is not UniformGrid host)
        {
            return;
        }

        host.Children.Clear();
        var tabs = new (string Id, string Label)[]
        {
            ("main", "📋 剪切板"),
            ("reply", "↩ 快捷回复"),
            ("blacklist", "✋ 黑名单"),
            ("backup", "☁ 数据备份"),
        };

        for (var index = 0; index < tabs.Length; index++)
        {
            var (id, label) = tabs[index];
            var active = string.Equals(_clipboardSubTab, id, StringComparison.Ordinal);
            var btn = CreateSettingsTabButton(label, active, (_, _) =>
            {
                _clipboardSubTab = id;
                RenderClipboardSubTabs();
                RenderClipboardSubPage();
                SyncClipboardControls();
            });
            btn.Margin = new Thickness(0, 0, index < tabs.Length - 1 ? 4 : 0, 0);
            host.Children.Add(btn);
        }
    }

    private void RenderClipboardSubPage()
    {
        if (!_controls.TryGetValue("clipboard.subpage.host", out var hostEl) || hostEl is not StackPanel host)
        {
            return;
        }

        host.Children.Clear();
        switch (_clipboardSubTab)
        {
            case "reply":
                BuildClipboardQuickReplyTab(host);
                break;
            case "blacklist":
                BuildClipboardBlacklistTab(host);
                break;
            case "backup":
                BuildClipboardBackupTab(host);
                break;
            default:
                BuildClipboardMainTab(host);
                break;
        }
    }

    private void BuildClipboardMainTab(StackPanel host)
    {
        var cfg = _store.Portable.Clipboard;

        var row1 = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var panelCard = CreateCard(
            CreateSectionMiniHeader("⌘", "#F59E0B", "唤出/关闭剪切板面板"),
            CreateComboRow("clipboard.doubletap", "双击修饰键唤出", "快速双击指定修饰键即可唤出或关闭剪贴板面板（无需组合键）。", [
                ("None", "暂无"),
                ("Ctrl", "双击 Ctrl"),
                ("Alt", "双击 Alt"),
                ("Shift", "双击 Shift"),
            ], (_, _) => ApplyClipboardSettings(), 130),
            CreateHotkeyTextRow("clipboard.hotkey.panel", "面板快捷键", "例如 Ctrl+Shift+V、Alt+V。", cfg.TogglePanelHotkey, () => ApplyClipboardSettings()),
            CreateHotkeyTextRow("clipboard.hotkey.reply", "快捷回复快捷键", "独立唤出快捷回复浮窗的快捷键。", cfg.ToggleQuickReplyHotkey, () => ApplyClipboardSettings()));
        Grid.SetColumn(panelCard, 0);
        row1.Children.Add(panelCard);

        var stackCard = CreateCard(
            CreateSectionMiniHeader("📚", "#38BDF8", "剪切板堆栈"),
            CreateHotkeyTextRow("clipboard.hotkey.stack", "开启/关闭堆栈", "开启后连续复制会自动排队，默认 Ctrl+Shift+C。", cfg.ToggleStackHotkey, () => ApplyClipboardSettings()),
            CreateHotkeyTextRow("clipboard.hotkey.stackpaste", "单条粘贴", "依次粘贴堆栈中的下一条内容，默认 Ctrl+Alt+V。", cfg.StackSinglePasteHotkey, () => ApplyClipboardSettings()),
            CreateToggleRow("clipboard.stack.reverse", "默认倒序粘贴（后进先出）", "开启后先粘贴最新复制的条目。", (_, _) => ApplyClipboardSettings()),
            CreateToggleRow("clipboard.stack.lock", "默认锁定（粘贴不移除）", "锁定后逐条粘贴不会自动清空已发送条目。", (_, _) => ApplyClipboardSettings()));
        Grid.SetColumn(stackCard, 2);
        row1.Children.Add(stackCard);
        host.Children.Add(row1);

        var hotkeyCheckWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var clipCheckBtn = CreateButton("检测全局快捷键冲突", (_, _) => RunGlobalHotkeyConflictCheckDialog());
        clipCheckBtn.Padding = new Thickness(10, 4, 10, 4);
        clipCheckBtn.FontSize = 11.5;
        hotkeyCheckWrap.Children.Add(clipCheckBtn);
        host.Children.Add(hotkeyCheckWrap);

        var row2 = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var interactCard = CreateCard(
            CreateSectionMiniHeader("🎛", "#8B5CF6", "交互设置"),
            CreateComboRow("clipboard.nummod", "数字快捷键 (+ 1~9)", "面板打开时按住修饰键加 1~9 快捷操作前 9 条记录。", [
                ("None", "暂无"),
                ("Alt", "Alt"),
                ("Ctrl", "Ctrl"),
                ("Shift", "Shift"),
                ("CtrlAlt", "Ctrl + Alt"),
            ], (_, _) => ApplyClipboardSettings(), 130),
            CreateComboRow("clipboard.numaction", "按下数字键后", "触发数字快捷键时的动作。", [
                ("InputContent", "输入剪切板内容"),
                ("CopyOnly", "拷贝剪切板内容"),
                ("InputPlainText", "以纯文本输入"),
                ("CopyPlainText", "拷贝为纯文本"),
            ], (_, _) => ApplyClipboardSettings(), 150),
            CreateComboRow("clipboard.enteraction", "双击 / 回车", "双击条目或按 Enter 时的默认动作。", [
                ("InputContent", "输入剪切板内容"),
                ("CopyOnly", "拷贝剪切板内容"),
                ("InputPlainText", "以纯文本输入"),
                ("CopyPlainText", "拷贝为纯文本"),
            ], (_, _) => ApplyClipboardSettings(), 150),
            CreateToggleRow("clipboard.autoclose", "操作完成后自动关闭窗口", "粘贴或复制完成后自动隐藏剪贴板面板。", (_, _) => ApplyClipboardSettings()),
            CreateToggleRow("clipboard.closedeactivate", "失焦自动关闭窗口", "点击面板外区域时自动隐藏（未置顶时生效）。", (_, _) => ApplyClipboardSettings()),
            CreateToggleRow("clipboard.hoverswitch", "光标悬浮切换分组", "鼠标移到顶部分组标签时立即切换，无需点击。", (_, _) => ApplyClipboardSettings()),
            CreateToggleRow("clipboard.plaintext", "默认粘贴为纯文本", "去除富文本格式与字体样式，仅粘贴纯文本。", (_, _) => ApplyClipboardSettings()),
            CreateToggleRow("clipboard.sound", "开启剪切板音效", "粘贴/复制操作时播放轻提示音效。", (_, _) => ApplyClipboardSettings()),
            CreateToggleRow("clipboard.confirmdelete", "删除内容时二次确认", "避免误按 Delete 清掉重要剪贴板记录。", (_, _) => ApplyClipboardSettings()),
            CreateSliderRow("clipboard.pastedelay", "恢复焦点粘贴延迟 (ms)", "若个别应用粘贴过快丢字，可适当调高至 80~140ms。", 20, 260, 10, (_, _) => ApplyClipboardSettings()));
        Grid.SetColumn(interactCard, 0);
        row2.Children.Add(interactCard);

        var displayCard = CreateCard(
            CreateSectionMiniHeader("🖥", "#007AFF", "显示设置"),
            BuildClipboardStyleSelector(cfg),
            CreateComboRow("clipboard.hheight", "横向面板高度", "仅横向样式生效；选自定义时可在下方调整像素高度。", [
                ("Compact", "紧凑 (230px)"),
                ("Default", "默认 (280px)"),
                ("Tall", "加高 (340px)"),
                ("Custom", "自定义像素"),
            ], (_, _) => ApplyClipboardSettings(), 140),
            CreateComboRow("clipboard.position", "窗口出现位置（竖向）", "支持复刻原版「上次关闭位置/跟随光标」以及多种固定/自定义坐标位置。", [
                ("LastClosed", "上次关闭的位置"),
                ("FollowMouseCursor", "跟随鼠标光标"),
                ("FollowInputCaret", "自动跟随输入光标"),
                ("ScreenCenter", "当前屏幕居中"),
                ("ScreenBottomCenter", "屏幕底部居中"),
                ("ScreenRightEdge", "屏幕右侧停靠"),
                ("CustomCoordinates", "自定义固定坐标 (X, Y)"),
            ], (_, _) => ApplyClipboardSettings(), 165),
            BuildClipboardCustomCoordRow(cfg),
            CreateToggleRow("clipboard.remembersize", "记住手动拖拽后的窗口尺寸", "拖拽改变竖向面板宽高后自动保存。", (_, _) => ApplyClipboardSettings()),
            CreateToggleRow("clipboard.clampmonitor", "限制弹窗在当前屏幕工作区内", "避免多屏或靠近边缘时窗口被截断。", (_, _) => ApplyClipboardSettings()),
            CreateComboRow("clipboard.theme", "面板主题风格", "支持 iCopy 多套亮色/暗色/毛玻璃主题。", [
                ("FollowApp", "跟随应用主题"),
                ("FrostedLight", "毛玻璃亮色"),
                ("FrostedDark", "毛玻璃暗色"),
                ("SolidLight", "纯色亮色"),
                ("SolidDark", "纯色暗色"),
                ("ColorfulLight", "多彩亮色"),
                ("DeepDark", "深邃暗色"),
            ], (_, _) => ApplyClipboardSettings(), 150),
            CreateSliderRow("clipboard.opacity", "面板不透明度 (%)", "调整剪贴板悬浮窗透明度（45%–100%）。", 45, 100, 1, (_, _) => ApplyClipboardSettings()),
            CreateComboRow("clipboard.textpreview", "文本预览", "富文本保留换行段落；纯文本压缩为紧凑单段预览。", [
                ("RichText", "富文本显示"),
                ("PlainText", "纯文本显示"),
            ], (_, _) => ApplyClipboardSettings(), 140),
            CreateComboRow("clipboard.focus", "默认聚焦", "唤出面板时焦点默认停在第一个条目或搜索框。", [
                ("FirstItem", "第一个条目"),
                ("SearchBox", "搜索框"),
            ], (_, _) => ApplyClipboardSettings(), 140),
            CreateComboRow("clipboard.defaultgroup", "默认打开分组", "每次打开面板时默认激活的分组。", [
                ("All", "全部"),
                ("LastExitGroup", "上次退出时分组"),
                ("Favorite", "收藏"),
                ("Text", "文本"),
                ("Image", "图片"),
                ("File", "文件"),
            ], (_, _) => ApplyClipboardSettings(), 140),
            CreateToggleRow("clipboard.showicon", "显示来源应用图标", "在每条记录头部展示复制来源软件的图标。", (_, _) => ApplyClipboardSettings()),
            CreateToggleRow("clipboard.showcount", "显示字符数与尺寸信息", "在条目底部显示字符数、图片分辨率或文件数。", (_, _) => ApplyClipboardSettings()));
        Grid.SetColumn(displayCard, 2);
        row2.Children.Add(displayCard);
        host.Children.Add(row2);

        var retentionSlider = Register("clipboard.retention", new Slider
        {
            Minimum = 0,
            Maximum = 6,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            TickPlacement = TickPlacement.BottomRight,
            Value = (int)cfg.RetentionPeriod,
        });
        retentionSlider.ValueChanged += (_, _) =>
        {
            if (!_isInitializing) ApplyClipboardSettings();
        };

        var retentionLabels = new UniformGrid { Columns = 7, Margin = new Thickness(0, 4, 0, 8) };
        foreach (var lbl in new[] { "天", "周", "月", "季度", "半年", "年", "无限制" })
        {
            retentionLabels.Children.Add(new TextBlock
            {
                Text = lbl,
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (Brush)FindResource("AccentBlueBrush"),
            });
        }

        var retentionRow = new StackPanel { Margin = new Thickness(9, 8, 9, 4) };
        retentionRow.Children.Add(new TextBlock { Text = "存储时间限制", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        retentionRow.Children.Add(retentionSlider);
        retentionRow.Children.Add(retentionLabels);

        var customGroupPanel = new StackPanel { Margin = new Thickness(9, 6, 9, 4) };
        var addGroupRow = new DockPanel { Margin = new Thickness(0, 4, 0, 8) };
        var newGroupBox = new TextBox { Width = 180, Margin = new Thickness(0, 0, 8, 0) };
        var addGroupBtn = CreateButton("+ 新建自定义分组", (_, _) =>
        {
            var name = newGroupBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) return;
            if (name.Length > 10) name = name[..10];
            _store.UpdatePortable(current =>
            {
                var list = current.Clipboard.CustomGroups.ToList();
                list.Add(new ClipboardCustomGroup { Name = name });
                return current with { Clipboard = current.Clipboard with { CustomGroups = list } };
            });
            RenderClipboardSubPage();
            SyncClipboardControls();
        });
        addGroupRow.Children.Add(newGroupBox);
        addGroupRow.Children.Add(addGroupBtn);
        customGroupPanel.Children.Add(new TextBlock { Text = "自定义分组（右键条目可归入对应分组）", FontSize = 12.5, FontWeight = FontWeights.SemiBold });
        customGroupPanel.Children.Add(addGroupRow);

        var groupChips = new WrapPanel();
        foreach (var group in cfg.CustomGroups)
        {
            var chip = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 8, 4),
                Margin = new Thickness(0, 0, 6, 6),
                Background = (Brush)FindResource("PillBackgroundBrush"),
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = group.Name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            var del = new Button { Content = "×", Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Padding = new Thickness(2, 0, 2, 0) };
            del.Click += (_, _) =>
            {
                _store.UpdatePortable(current => current with
                {
                    Clipboard = current.Clipboard with
                    {
                        CustomGroups = current.Clipboard.CustomGroups.Where(g => g.Id != group.Id).ToList(),
                    },
                });
                RenderClipboardSubPage();
                SyncClipboardControls();
            };
            sp.Children.Add(del);
            chip.Child = sp;
            groupChips.Children.Add(chip);
        }

        customGroupPanel.Children.Add(groupChips);

        host.Children.Add(CreateCard(
            CreateSectionMiniHeader("🕒", "#0EA5E9", "剪切板历史记录限制与分组"),
            CreateComboRow("clipboard.disklimit", "占用磁盘空间大小限制", "超过磁盘占用上限时优先清理最旧的非收藏图片记录以释放空间。", [
                ("256", "256 MB"),
                ("512", "512 MB"),
                ("1024", "1 GB"),
                ("2048", "2 GB"),
                ("4096", "4 GB"),
                ("8192", "8 GB"),
            ], (_, _) => ApplyClipboardSettings(), 140),
            retentionRow,
            CreateSliderRow("clipboard.maxcount", "最大历史记录条数", "超过该数量后自动淘汰最早记录。", 100, 10000, 100, (_, _) => ApplyClipboardSettings()),
            CreateToggleRow("clipboard.protectpinned", "自动清理时保护置顶与收藏条目", "达到时间或磁盘限制时跳过置顶和已收藏条目。", (_, _) => ApplyClipboardSettings()),
            CreateDivider(),
            customGroupPanel));
    }

    private UIElement BuildClipboardStyleSelector(ClipboardSettings cfg)
    {
        var wrapper = new Grid { Margin = new Thickness(9, 4, 9, 8) };
        wrapper.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        wrapper.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        wrapper.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Border MakeStyleCard(ClipboardPanelStyle style, string title, bool isHorizontalPreview)
        {
            var selected = cfg.PanelStyle == style;
            var previewCanvas = new Border
            {
                Width = 44,
                Height = 30,
                CornerRadius = new CornerRadius(5),
                Background = new LinearGradientBrush(Color.FromRgb(253, 186, 116), Color.FromRgb(249, 115, 22), 35),
                Padding = new Thickness(3),
                Child = isHorizontalPreview
                    ? new Border { Height = 9, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)) }
                    : new Border { Width = 14, HorizontalAlignment = HorizontalAlignment.Right, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)) },
            };

            var dock = new DockPanel();
            DockPanel.SetDock(previewCanvas, Dock.Right);
            dock.Children.Add(previewCanvas);
            dock.Children.Add(new TextBlock
            {
                Text = (selected ? "◉ " : "○ ") + title,
                FontSize = 12.5,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
            });

            var card = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 8, 10, 8),
                BorderThickness = new Thickness(selected ? 1.8 : 1),
                Background = selected ? (Brush)FindResource("AccentBlueSoftBrush") : (Brush)FindResource("InputBackgroundBrush"),
                BorderBrush = selected ? (Brush)FindResource("AccentBlueBrush") : (Brush)FindResource("CardBorderBrush"),
                Cursor = Cursors.Hand,
                Child = dock,
            };
            card.MouseLeftButtonUp += (_, _) =>
            {
                _store.UpdatePortable(current => current with { Clipboard = current.Clipboard with { PanelStyle = style } });
                RenderClipboardSubPage();
                SyncClipboardControls();
            };
            return card;
        }

        var hCard = MakeStyleCard(ClipboardPanelStyle.Horizontal, "横向", true);
        var vCard = MakeStyleCard(ClipboardPanelStyle.Vertical, "竖向", false);
        Grid.SetColumn(hCard, 0);
        Grid.SetColumn(vCard, 2);
        wrapper.Children.Add(hCard);
        wrapper.Children.Add(vCard);
        return wrapper;
    }

    private UIElement BuildClipboardCustomCoordRow(ClipboardSettings cfg)
    {
        var container = new StackPanel { Margin = new Thickness(9, 4, 9, 6) };
        container.Children.Add(new TextBlock
        {
            Text = "自定义坐标 / 尺寸",
            FontSize = 11.5,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            Margin = new Thickness(0, 0, 0, 6),
        });
        var row = new WrapPanel();
        var xBox = Register("clipboard.customx", new TextBox { Width = 54, Text = ((int)cfg.CustomPositionX).ToString(), ToolTip = "自定义 X 坐标" });
        var yBox = Register("clipboard.customy", new TextBox { Width = 54, Text = ((int)cfg.CustomPositionY).ToString(), ToolTip = "自定义 Y 坐标" });
        var wBox = Register("clipboard.vwidth", new TextBox { Width = 54, Text = cfg.VerticalPanelWidthPx.ToString(), ToolTip = "竖向宽度 (px)" });
        var hBox = Register("clipboard.vheight", new TextBox { Width = 54, Text = cfg.VerticalPanelHeightPx.ToString(), ToolTip = "竖向高度 (px)" });
        var applyBtn = CreateButton("应用", (_, _) => ApplyClipboardSettings());
        applyBtn.Padding = new Thickness(8, 2, 8, 2);
        applyBtn.FontSize = 11;
        applyBtn.Margin = new Thickness(0, 0, 0, 4);

        StackPanel MakeField(string label, TextBox box)
        {
            var field = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 4) };
            field.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                Foreground = (Brush)FindResource("SecondaryTextBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
            });
            field.Children.Add(box);
            return field;
        }

        row.Children.Add(MakeField("X", xBox));
        row.Children.Add(MakeField("Y", yBox));
        row.Children.Add(MakeField("宽", wBox));
        row.Children.Add(MakeField("高", hBox));
        row.Children.Add(applyBtn);
        container.Children.Add(row);
        return container;
    }

    private void BuildClipboardQuickReplyTab(StackPanel host)
    {
        var cfg = _store.Portable.Clipboard;
        if (cfg.QuickReplyGroups.All(g => g.Id != _selectedQuickReplyGroupId))
        {
            _selectedQuickReplyGroupId = cfg.QuickReplyGroups.FirstOrDefault()?.Id ?? string.Empty;
        }

        var csvToolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var exportCsvBtn = CreateButton("导出 CSV 批量备份", (_, _) =>
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "CSV 表格 (*.csv)|*.csv", FileName = $"AuraBarWin-QuickReplies-{DateTime.Now:yyyyMMdd}.csv" };
            if (dlg.ShowDialog(this) == true)
            {
                var c = _store.Portable.Clipboard;
                File.WriteAllText(dlg.FileName, ClipboardHistoryPolicy.ExportQuickRepliesToCsv(c.QuickReplyGroups, c.QuickReplyItems), System.Text.Encoding.UTF8);
                MessageBox.Show(this, "快捷回复 CSV 导出完成。", "快捷回复", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        });
        exportCsvBtn.Margin = new Thickness(0, 0, 8, 4);
        var importCsvBtn = CreateButton("从 CSV 批量导入", (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "CSV 表格 (*.csv)|*.csv" };
            if (dlg.ShowDialog(this) == true)
            {
                var csv = File.ReadAllText(dlg.FileName);
                _store.UpdatePortable(current =>
                {
                    var (groups, items) = ClipboardHistoryPolicy.ImportQuickRepliesFromCsv(csv, current.Clipboard.QuickReplyGroups, current.Clipboard.QuickReplyItems);
                    return current with { Clipboard = current.Clipboard with { QuickReplyGroups = groups, QuickReplyItems = items } };
                });
                RenderClipboardSubPage();
            }
        });
        importCsvBtn.Margin = new Thickness(0, 0, 8, 4);
        csvToolbar.Children.Add(exportCsvBtn);
        csvToolbar.Children.Add(importCsvBtn);

        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var groupStack = new StackPanel();
        groupStack.Children.Add(new TextBlock { Text = "回复分组", FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        var groupAddRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var newGrpBox = new TextBox { Margin = new Thickness(0, 0, 6, 0) };
        var newGrpBtn = CreateButton("+", (_, _) =>
        {
            var name = newGrpBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) return;
            var created = new QuickReplyGroup { Name = name.Length > 10 ? name[..10] : name, SortOrder = cfg.QuickReplyGroups.Count };
            _store.UpdatePortable(current =>
            {
                var next = current.Clipboard.QuickReplyGroups.ToList();
                next.Add(created);
                return current with { Clipboard = current.Clipboard with { QuickReplyGroups = next } };
            });
            _selectedQuickReplyGroupId = created.Id;
            RenderClipboardSubPage();
        });
        DockPanel.SetDock(newGrpBtn, Dock.Right);
        groupAddRow.Children.Add(newGrpBtn);
        groupAddRow.Children.Add(newGrpBox);
        groupStack.Children.Add(groupAddRow);

        foreach (var grp in cfg.QuickReplyGroups.OrderBy(g => g.SortOrder))
        {
            var isSel = grp.Id == _selectedQuickReplyGroupId;
            var row = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 6, 6, 6),
                Margin = new Thickness(0, 0, 0, 4),
                Background = isSel ? (Brush)FindResource("AccentBlueSoftBrush") : Brushes.Transparent,
                Cursor = Cursors.Hand,
            };
            var dp = new DockPanel();
            if (cfg.QuickReplyGroups.Count > 1)
            {
                var delGrp = new Button { Content = "×", Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
                delGrp.Click += (_, e) =>
                {
                    e.Handled = true;
                    _store.UpdatePortable(current => current with
                    {
                        Clipboard = current.Clipboard with
                        {
                            QuickReplyGroups = current.Clipboard.QuickReplyGroups.Where(g => g.Id != grp.Id).ToList(),
                            QuickReplyItems = current.Clipboard.QuickReplyItems.Where(i => i.GroupId != grp.Id).ToList(),
                        },
                    });
                    RenderClipboardSubPage();
                };
                DockPanel.SetDock(delGrp, Dock.Right);
                dp.Children.Add(delGrp);
            }

            dp.Children.Add(new TextBlock { Text = grp.Name, FontSize = 12.5, FontWeight = isSel ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center });
            row.Child = dp;
            row.MouseLeftButtonUp += (_, _) =>
            {
                _selectedQuickReplyGroupId = grp.Id;
                RenderClipboardSubPage();
            };
            groupStack.Children.Add(row);
        }

        var leftCard = CreateCard(groupStack);
        Grid.SetColumn(leftCard, 0);
        split.Children.Add(leftCard);

        var itemStack = new StackPanel();
        itemStack.Children.Add(new TextBlock { Text = "添加新快捷回复", FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        var titleBox = new TextBox { Margin = new Thickness(0, 0, 0, 6), ToolTip = "短语标题（可选）" };
        var contentBox = new TextBox { AcceptsReturn = true, Height = 64, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 0, 6), ToolTip = "短语正文内容" };
        var addItemBtn = CreateButton("+ 添加到当前分组", (_, _) =>
        {
            var content = contentBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(content)) return;
            var title = string.IsNullOrWhiteSpace(titleBox.Text) ? content.Split('\n')[0].Trim() : titleBox.Text.Trim();
            _store.UpdatePortable(current =>
            {
                var items = current.Clipboard.QuickReplyItems.ToList();
                items.Add(new QuickReplyItem
                {
                    GroupId = _selectedQuickReplyGroupId,
                    Title = title,
                    Content = content,
                    SortOrder = items.Count,
                });
                return current with { Clipboard = current.Clipboard with { QuickReplyItems = items } };
            });
            RenderClipboardSubPage();
        }, primary: true);
        itemStack.Children.Add(new TextBlock { Text = "标题：", FontSize = 11.5, Foreground = (Brush)FindResource("SecondaryTextBrush") });
        itemStack.Children.Add(titleBox);
        itemStack.Children.Add(new TextBlock { Text = "内容：", FontSize = 11.5, Foreground = (Brush)FindResource("SecondaryTextBrush") });
        itemStack.Children.Add(contentBox);
        itemStack.Children.Add(addItemBtn);
        itemStack.Children.Add(CreateDivider());

        foreach (var item in cfg.QuickReplyItems.Where(i => i.GroupId == _selectedQuickReplyGroupId).OrderBy(i => i.SortOrder))
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                BorderThickness = new Thickness(1),
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
                Background = (Brush)FindResource("InputBackgroundBrush"),
            };
            var dp = new DockPanel();
            var delBtn = CreateButton("删除", (_, _) =>
            {
                _store.UpdatePortable(current => current with
                {
                    Clipboard = current.Clipboard with
                    {
                        QuickReplyItems = current.Clipboard.QuickReplyItems.Where(x => x.Id != item.Id).ToList(),
                    },
                });
                RenderClipboardSubPage();
            });
            DockPanel.SetDock(delBtn, Dock.Right);
            dp.Children.Add(delBtn);
            var info = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            info.Children.Add(new TextBlock { Text = item.Title, FontSize = 12.5, FontWeight = FontWeights.SemiBold });
            info.Children.Add(new TextBlock { Text = item.Content, FontSize = 11.5, Foreground = (Brush)FindResource("SecondaryTextBrush"), TextWrapping = TextWrapping.Wrap, MaxHeight = 44 });
            dp.Children.Add(info);
            row.Child = dp;
            itemStack.Children.Add(row);
        }

        var rightCard = CreateCard(itemStack);
        Grid.SetColumn(rightCard, 2);
        split.Children.Add(rightCard);

        host.Children.Add(CreateCard(
            CreateNote("快捷回复已包含在 AuraBarWin JSON 配置文件中，导出配置即可整套迁移；也支持单独 CSV 批量导入导出。"),
            csvToolbar));
        host.Children.Add(split);
    }

    private void BuildClipboardBlacklistTab(StackPanel host)
    {
        var cfg = _store.Portable.Clipboard;
        var runningProcesses = ClipboardNativeService.GetRunningWindowProcessNames();

        Border BuildBlacklistCard(string title, string desc, IReadOnlyList<string> currentList, Action<List<string>> saveList)
        {
            var addRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
            var procBox = new ComboBox { IsEditable = true, Width = 200, Margin = new Thickness(0, 0, 8, 4) };
            foreach (var p in runningProcesses)
            {
                procBox.Items.Add(p);
            }

            var addBtn = CreateButton("+ 添加进程名", (_, _) =>
            {
                var name = ClipboardHistoryPolicy.NormalizeProcessName(procBox.Text ?? string.Empty);
                if (string.IsNullOrWhiteSpace(name)) return;
                var next = currentList.ToList();
                if (!next.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    next.Add(name);
                    saveList(next);
                    RenderClipboardSubPage();
                }
            }, primary: true);
            addRow.Children.Add(procBox);
            addRow.Children.Add(addBtn);

            var chips = new WrapPanel();
            foreach (var entry in currentList)
            {
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(10, 4, 8, 4),
                    Margin = new Thickness(0, 0, 6, 6),
                    Background = (Brush)FindResource("PillBackgroundBrush"),
                };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = entry, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
                var remove = new Button { Content = "×", Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
                remove.Click += (_, _) =>
                {
                    saveList(currentList.Where(x => !x.Equals(entry, StringComparison.OrdinalIgnoreCase)).ToList());
                    RenderClipboardSubPage();
                };
                sp.Children.Add(remove);
                chip.Child = sp;
                chips.Children.Add(chip);
            }

            return CreateCard(
                CreateSectionMiniHeader("✋", "#EF4444", title),
                CreateNote(desc),
                addRow,
                chips);
        }

        host.Children.Add(BuildBlacklistCard(
            "剪贴板监听黑名单（隐私保护）",
            "黑名单中的应用处于前台时，其复制的密码或隐私内容不会被记录到剪贴板历史中。",
            cfg.CaptureBlacklistProcesses,
            next => _store.UpdatePortable(c => c with { Clipboard = c.Clipboard with { CaptureBlacklistProcesses = next } })));

        host.Children.Add(BuildBlacklistCard(
            "快捷键忽略黑名单",
            "黑名单中的应用处于激活状态（如全屏游戏、远程桌面）时，自动忽略剪贴板和翻译快捷键，防止干扰。",
            cfg.HotkeyBlacklistProcesses,
            next => _store.UpdatePortable(c => c with { Clipboard = c.Clipboard with { HotkeyBlacklistProcesses = next } })));
    }

    private void BuildClipboardBackupTab(StackPanel host)
    {
        var usageMb = _clipboardHistoryStore.ComputeTotalDiskUsageBytes() / (1024.0 * 1024.0);
        var count = _clipboardHistoryStore.GetSnapshot().Count;

        var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) };
        var exportZipBtn = CreateButton("导出完整备份 (.zip)", (_, _) =>
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "剪贴板备份包 (*.zip)|*.zip", FileName = $"AuraBarWin-ClipboardBackup-{DateTime.Now:yyyyMMdd}.zip" };
            if (dlg.ShowDialog(this) == true)
            {
                _clipboardHistoryStore.ExportBackupZip(dlg.FileName, _store.Portable.Clipboard, includeHistory: true, includeSettings: true);
                MessageBox.Show(this, $"已导出完整备份到：{dlg.FileName}", "数据备份", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }, primary: true);
        exportZipBtn.Margin = new Thickness(0, 0, 8, 4);

        var importZipBtn = CreateButton("从备份包恢复 (.zip)", (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "剪贴板备份包 (*.zip)|*.zip" };
            if (dlg.ShowDialog(this) == true)
            {
                var restoredSettings = _clipboardHistoryStore.ImportBackupZip(dlg.FileName, importHistory: true, importSettings: true);
                if (restoredSettings is not null)
                {
                    _store.UpdatePortable(c => c with { Clipboard = restoredSettings });
                }

                RenderClipboardSubPage();
                MessageBox.Show(this, "备份恢复完成。", "数据备份", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        });
        importZipBtn.Margin = new Thickness(0, 0, 8, 4);

        var clearAllBtn = CreateButton("清空全部历史记录", (_, _) =>
        {
            if (MessageBox.Show(this, "确定清空所有剪贴板历史记录（包含收藏）吗？", "清空历史", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                _clipboardHistoryStore.ClearGroup("all", keepFavorites: false);
                RenderClipboardSubPage();
            }
        });
        actions.Children.Add(exportZipBtn);
        actions.Children.Add(importZipBtn);
        actions.Children.Add(clearAllBtn);

        host.Children.Add(CreateCard(
            CreateSectionMiniHeader("☁", "#0EA5E9", "本地数据统计与完整备份"),
            CreateNote($"当前已保存 {count} 条剪贴板历史，占用磁盘空间约 {usageMb:0.00} MB。数据目录：{_clipboardHistoryStore.BaseDirectory}"),
            CreateNote("提示：在「通用设置 → 配置方案与导入导出」导出 JSON 时，会自动包含本页全部剪贴板设置、快捷回复、自定义分组和黑名单；如需连同历史图片一并打包迁移，请使用下方 ZIP 完整备份。"),
            actions));
    }

    private Border CreateSectionMiniHeader(string icon, string badgeColorHex, string title)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 8) };
        row.Children.Add(new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(badgeColorHex)),
            Margin = new Thickness(0, 0, 8, 0),
            Child = new TextBlock { Text = icon, FontSize = 11.5, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        row.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        return new Border { Child = row };
    }

    private Border CreateHotkeyTextRow(string key, string title, string desc, string initialValue, Action onChanged)
    {
        var outerDock = new DockPanel();
        var row = new DockPanel();
        var controlsWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var box = Register(key, new TextBox
        {
            Width = 112,
            Height = 28,
            Text = initialValue,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            ToolTip = "留空即不占用全局快捷键；点击右侧「录制」按下组合键并自动检测全局冲突（存在冲突时标红提示）。",
        });
        var conflictBadge = Register($"{key}.conflict", new TextBlock
        {
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
            Visibility = Visibility.Collapsed,
        });

        var lastCommitted = HotkeyStringParser.Normalize(initialValue);
        var isCapturing = false;

        void CommitCandidate(string raw)
        {
            var normalized = HotkeyStringParser.Normalize(raw);
            if (string.Equals(normalized, lastCommitted, StringComparison.OrdinalIgnoreCase))
            {
                box.Text = normalized;
                UpdateHotkeyRowConflictBadge(key, normalized);
                return;
            }

            if (!string.IsNullOrWhiteSpace(normalized))
            {
                var external = ProbeExternalHotkeyConflict(normalized);
                var result = HotkeyConflictPolicy.EvaluateCandidate(normalized, key, CollectAllAppHotkeyBindings(), external, allowNativeBrightnessKey: false);
                if (result.HasIssue)
                {
                    var choice = MessageBox.Show(
                        $"检测到快捷键「{normalized}」存在冲突或风险：\n\n{result.Message}\n\n是否取消本次设置？\n（点击「是」取消并恢复原值；点击「否」强制保存）",
                        "全局快捷键冲突检查",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (choice == MessageBoxResult.Yes)
                    {
                        box.Text = lastCommitted;
                        UpdateHotkeyRowConflictBadge(key, lastCommitted);
                        return;
                    }
                }
            }

            lastCommitted = normalized;
            box.Text = normalized;
            if (!_isInitializing)
            {
                onChanged();
            }

            RefreshAllHotkeyRowConflictBadges();
        }

        box.LostFocus += (_, _) =>
        {
            if (!isCapturing)
            {
                CommitCandidate(box.Text);
            }
        };
        box.KeyDown += (_, e) =>
        {
            if (!isCapturing && e.Key == Key.Enter)
            {
                CommitCandidate(box.Text);
                e.Handled = true;
            }
        };

        var recordBtn = CreateButton("录制", (_, _) =>
        {
            isCapturing = true;
            box.Text = "请按键...";
            box.Focus();
            KeyEventHandler? captureHandler = null;
            RoutedEventHandler? cancelOnBlur = null;

            void Cleanup()
            {
                isCapturing = false;
                if (captureHandler is not null) box.PreviewKeyDown -= captureHandler;
                if (cancelOnBlur is not null) box.LostFocus -= cancelOnBlur;
            }

            cancelOnBlur = (_, _) =>
            {
                if (isCapturing)
                {
                    Cleanup();
                    box.Text = lastCommitted;
                }
            };

            captureHandler = (_, args) =>
            {
                var k = args.Key == Key.System ? args.SystemKey : args.Key;
                if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                {
                    return;
                }

                if (k == Key.Escape)
                {
                    Cleanup();
                    box.Text = lastCommitted;
                    args.Handled = true;
                    return;
                }

                var parts = new List<string>(4);
                var mods = Keyboard.Modifiers;
                if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
                if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
                if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
                if ((mods & ModifierKeys.Windows) != 0) parts.Add("Win");
                parts.Add(k.ToString());
                var captured = HotkeyStringParser.Normalize(string.Join("+", parts));
                Cleanup();
                args.Handled = true;
                CommitCandidate(captured);
            };

            box.PreviewKeyDown += captureHandler;
            box.LostFocus += cancelOnBlur;
        });
        recordBtn.Padding = new Thickness(7, 3, 7, 3);
        recordBtn.FontSize = 11;
        recordBtn.Margin = new Thickness(5, 0, 4, 0);

        var clearBtn = CreateButton("×", (_, _) => CommitCandidate(string.Empty));
        clearBtn.ToolTip = "清除此快捷键";
        clearBtn.Padding = new Thickness(6, 3, 6, 3);
        clearBtn.FontSize = 11;

        controlsWrap.Children.Add(box);
        controlsWrap.Children.Add(recordBtn);
        controlsWrap.Children.Add(clearBtn);
        DockPanel.SetDock(controlsWrap, Dock.Right);
        row.Children.Add(controlsWrap);
        row.Children.Add(CreateLabel(title, desc));
        DockPanel.SetDock(conflictBadge, Dock.Bottom);
        outerDock.Children.Add(conflictBadge);
        outerDock.Children.Add(row);

        UpdateHotkeyRowConflictBadge(key, initialValue);
        return CreateSettingRow(outerDock);
    }

    private void UpdateHotkeyRowConflictBadge(string key, string? hotkeyValue)
    {
        if (!_controls.TryGetValue($"{key}.conflict", out var badgeObj) || badgeObj is not TextBlock badge)
        {
            return;
        }

        var box = _controls.TryGetValue(key, out var tbObj) ? tbObj as TextBox : null;
        var normalized = HotkeyStringParser.Normalize(hotkeyValue);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            badge.Visibility = Visibility.Collapsed;
            badge.Text = string.Empty;
            if (box is not null)
            {
                box.ClearValue(Border.BorderBrushProperty);
                box.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
            }

            return;
        }

        var external = ProbeExternalHotkeyConflict(normalized);
        var result = HotkeyConflictPolicy.EvaluateCandidate(normalized, key, CollectAllAppHotkeyBindings(), external, allowNativeBrightnessKey: false);
        if (result.HasIssue)
        {
            var brush = CreateConflictForegroundBrush(result.Severity);
            badge.Text = $"⚠ {result.Message}";
            badge.Foreground = brush;
            badge.Visibility = Visibility.Visible;
            if (box is not null)
            {
                box.BorderBrush = brush;
                box.Foreground = brush;
            }
        }
        else
        {
            badge.Visibility = Visibility.Collapsed;
            badge.Text = string.Empty;
            if (box is not null)
            {
                box.ClearValue(Border.BorderBrushProperty);
                box.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
            }
        }
    }

    internal void RefreshAllHotkeyRowConflictBadges()
    {
        string[] keys =
        [
            "clipboard.hotkey.panel",
            "clipboard.hotkey.reply",
            "clipboard.hotkey.stack",
            "clipboard.hotkey.stackpaste",
            "trans.hk.selection",
            "trans.hk.snip",
            "trans.hk.input",
            "trans.hk.ocr",
            "trans.hk.silentocr",
        ];
        foreach (var k in keys)
        {
            if (_controls.TryGetValue(k, out var tbObj) && tbObj is TextBox tb)
            {
                UpdateHotkeyRowConflictBadge(k, tb.Text);
            }
        }
    }

    private void SyncClipboardControls()
    {
        var cfg = _store.Portable.Clipboard;
        if (_controls.TryGetValue("clipboard.enabled", out var en) && en is CheckBox cb) cb.IsChecked = cfg.Enabled;
        if (_clipboardSubTab != "main") return;

        TrySelectCombo("clipboard.doubletap", cfg.DoubleTapModifier.ToString());
        TrySetText("clipboard.hotkey.panel", cfg.TogglePanelHotkey);
        TrySetText("clipboard.hotkey.reply", cfg.ToggleQuickReplyHotkey);
        TrySetText("clipboard.hotkey.stack", cfg.ToggleStackHotkey);
        TrySetText("clipboard.hotkey.stackpaste", cfg.StackSinglePasteHotkey);
        RefreshAllHotkeyRowConflictBadges();
        TrySetCheck("clipboard.stack.reverse", cfg.StackReverseOrder);
        TrySetCheck("clipboard.stack.lock", cfg.StackLockItems);
        TrySelectCombo("clipboard.nummod", cfg.NumberShortcutModifier.ToString());
        TrySelectCombo("clipboard.numaction", cfg.NumberShortcutAction.ToString());
        TrySelectCombo("clipboard.enteraction", cfg.DoubleClickOrEnterAction.ToString());
        TrySetCheck("clipboard.autoclose", cfg.AutoCloseAfterOperation);
        TrySetCheck("clipboard.closedeactivate", cfg.CloseOnDeactivate);
        TrySetCheck("clipboard.hoverswitch", cfg.HoverToSwitchGroup);
        TrySetCheck("clipboard.plaintext", cfg.PasteAsPlainTextByDefault);
        TrySetCheck("clipboard.sound", cfg.EnableSoundEffect);
        TrySetCheck("clipboard.confirmdelete", cfg.ConfirmBeforeDelete);
        TrySetSlider("clipboard.pastedelay", cfg.PasteRestoreDelayMs);
        TrySelectCombo("clipboard.hheight", cfg.HorizontalHeightMode.ToString());
        TrySelectCombo("clipboard.position", cfg.WindowPosition.ToString());
        TrySetCheck("clipboard.remembersize", cfg.RememberWindowSize);
        TrySetCheck("clipboard.clampmonitor", cfg.ClampToCurrentMonitor);
        TrySelectCombo("clipboard.theme", cfg.ThemeStyle.ToString());
        TrySetSlider("clipboard.opacity", cfg.PanelOpacityPercent);
        TrySelectCombo("clipboard.textpreview", cfg.TextPreviewMode.ToString());
        TrySelectCombo("clipboard.focus", cfg.DefaultFocus.ToString());
        TrySelectCombo("clipboard.defaultgroup", cfg.DefaultOpenGroup.ToString());
        TrySetCheck("clipboard.showicon", cfg.ShowSourceAppIcon);
        TrySetCheck("clipboard.showcount", cfg.ShowCharacterCount);
        TrySelectCombo("clipboard.disklimit", cfg.DiskSpaceLimitMb.ToString());
        TrySetSlider("clipboard.retention", (int)cfg.RetentionPeriod);
        TrySetSlider("clipboard.maxcount", cfg.MaxHistoryCount);
        TrySetCheck("clipboard.protectpinned", cfg.ProtectPinnedAndFavoritesFromCleanup);
    }

    private void ApplyClipboardSettings()
    {
        if (_isInitializing) return;

        _store.UpdatePortable(current =>
        {
            var prev = current.Clipboard;
            var next = prev with
            {
                Enabled = TryGetCheck("clipboard.enabled", prev.Enabled),
            };

            if (_clipboardSubTab == "main")
            {
                next = next with
                {
                    DoubleTapModifier = TryGetEnum("clipboard.doubletap", prev.DoubleTapModifier),
                    TogglePanelHotkey = HotkeyStringParser.Normalize(TryGetText("clipboard.hotkey.panel", prev.TogglePanelHotkey)),
                    ToggleQuickReplyHotkey = HotkeyStringParser.Normalize(TryGetText("clipboard.hotkey.reply", prev.ToggleQuickReplyHotkey)),
                    ToggleStackHotkey = HotkeyStringParser.Normalize(TryGetText("clipboard.hotkey.stack", prev.ToggleStackHotkey)),
                    StackSinglePasteHotkey = HotkeyStringParser.Normalize(TryGetText("clipboard.hotkey.stackpaste", prev.StackSinglePasteHotkey)),
                    StackReverseOrder = TryGetCheck("clipboard.stack.reverse", prev.StackReverseOrder),
                    StackLockItems = TryGetCheck("clipboard.stack.lock", prev.StackLockItems),
                    NumberShortcutModifier = TryGetEnum("clipboard.nummod", prev.NumberShortcutModifier),
                    NumberShortcutAction = TryGetEnum("clipboard.numaction", prev.NumberShortcutAction),
                    DoubleClickOrEnterAction = TryGetEnum("clipboard.enteraction", prev.DoubleClickOrEnterAction),
                    AutoCloseAfterOperation = TryGetCheck("clipboard.autoclose", prev.AutoCloseAfterOperation),
                    CloseOnDeactivate = TryGetCheck("clipboard.closedeactivate", prev.CloseOnDeactivate),
                    HoverToSwitchGroup = TryGetCheck("clipboard.hoverswitch", prev.HoverToSwitchGroup),
                    PasteAsPlainTextByDefault = TryGetCheck("clipboard.plaintext", prev.PasteAsPlainTextByDefault),
                    EnableSoundEffect = TryGetCheck("clipboard.sound", prev.EnableSoundEffect),
                    ConfirmBeforeDelete = TryGetCheck("clipboard.confirmdelete", prev.ConfirmBeforeDelete),
                    PasteRestoreDelayMs = (int)Math.Round(TryGetSlider("clipboard.pastedelay", prev.PasteRestoreDelayMs)),
                    HorizontalHeightMode = TryGetEnum("clipboard.hheight", prev.HorizontalHeightMode),
                    WindowPosition = TryGetEnum("clipboard.position", prev.WindowPosition),
                    CustomPositionX = TryGetDoubleText("clipboard.customx", prev.CustomPositionX),
                    CustomPositionY = TryGetDoubleText("clipboard.customy", prev.CustomPositionY),
                    VerticalPanelWidthPx = (int)Math.Round(TryGetDoubleText("clipboard.vwidth", prev.VerticalPanelWidthPx)),
                    VerticalPanelHeightPx = (int)Math.Round(TryGetDoubleText("clipboard.vheight", prev.VerticalPanelHeightPx)),
                    RememberWindowSize = TryGetCheck("clipboard.remembersize", prev.RememberWindowSize),
                    ClampToCurrentMonitor = TryGetCheck("clipboard.clampmonitor", prev.ClampToCurrentMonitor),
                    ThemeStyle = TryGetEnum("clipboard.theme", prev.ThemeStyle),
                    PanelOpacityPercent = TryGetSlider("clipboard.opacity", prev.PanelOpacityPercent),
                    TextPreviewMode = TryGetEnum("clipboard.textpreview", prev.TextPreviewMode),
                    DefaultFocus = TryGetEnum("clipboard.focus", prev.DefaultFocus),
                    DefaultOpenGroup = TryGetEnum("clipboard.defaultgroup", prev.DefaultOpenGroup),
                    ShowSourceAppIcon = TryGetCheck("clipboard.showicon", prev.ShowSourceAppIcon),
                    ShowCharacterCount = TryGetCheck("clipboard.showcount", prev.ShowCharacterCount),
                    DiskSpaceLimitMb = int.TryParse(TryGetComboTag("clipboard.disklimit"), out var mb) ? mb : prev.DiskSpaceLimitMb,
                    RetentionPeriod = (ClipboardRetentionPeriod)Math.Clamp((int)Math.Round(TryGetSlider("clipboard.retention", (int)prev.RetentionPeriod)), 0, 6),
                    MaxHistoryCount = (int)Math.Round(TryGetSlider("clipboard.maxcount", prev.MaxHistoryCount)),
                    ProtectPinnedAndFavoritesFromCleanup = TryGetCheck("clipboard.protectpinned", prev.ProtectPinnedAndFavoritesFromCleanup),
                };
            }

            return current with { Clipboard = next };
        });
    }

    private void TrySelectCombo(string key, string tag)
    {
        if (_controls.TryGetValue(key, out var el) && el is ComboBox cb) SelectComboByTag(cb, tag);
    }

    private void TrySetCheck(string key, bool value)
    {
        if (_controls.TryGetValue(key, out var el) && el is CheckBox cb) cb.IsChecked = value;
    }

    private void TrySetSlider(string key, double value)
    {
        if (_controls.TryGetValue(key, out var el) && el is Slider sl) sl.Value = value;
    }

    private void TrySetText(string key, string value)
    {
        if (_controls.TryGetValue(key, out var el) && el is TextBox tb) tb.Text = value;
    }

    private bool TryGetCheck(string key, bool fallback) =>
        _controls.TryGetValue(key, out var el) && el is CheckBox cb ? cb.IsChecked == true : fallback;

    private double TryGetSlider(string key, double fallback) =>
        _controls.TryGetValue(key, out var el) && el is Slider sl ? sl.Value : fallback;

    private string TryGetText(string key, string fallback) =>
        _controls.TryGetValue(key, out var el) && el is TextBox tb ? tb.Text : fallback;

    private double TryGetDoubleText(string key, double fallback) =>
        _controls.TryGetValue(key, out var el) && el is TextBox tb && double.TryParse(tb.Text, out var parsed) ? parsed : fallback;

    private string? TryGetComboTag(string key) =>
        _controls.TryGetValue(key, out var el) && el is ComboBox cb ? SelectedTag(cb) : null;

    private TEnum TryGetEnum<TEnum>(string key, TEnum fallback) where TEnum : struct =>
        TryGetComboTag(key) is { } tag && Enum.TryParse<TEnum>(tag, out var parsed) ? parsed : fallback;
}
