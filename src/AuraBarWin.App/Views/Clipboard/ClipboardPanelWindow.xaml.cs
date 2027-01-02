using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AuraBarWin.App.Services;
using AuraBarWin.Core.Clipboard;
using AuraBarWin.Native.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;

namespace AuraBarWin.App.Views.Clipboard;

public partial class ClipboardPanelWindow : Window
{
    private readonly AppSettingsStore _settingsStore;
    private readonly ClipboardHistoryStore _historyStore;
    private readonly ClipboardNativeService _nativeService;
    private readonly ClipboardStackManager _stackManager;
    private readonly Action _openSettingsAction;
    private readonly Action _toggleStackAction;
    private readonly Action _openQuickReplyAction;
    private readonly Dictionary<string, ImageSource?> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Border> _renderedCards = [];
    private readonly List<CardQuickActionRefs> _renderedCardActions = [];

    private sealed record CardQuickActionRefs(Button DeleteButton, Button FavoriteButton, bool IsFavorite);

    private IReadOnlyList<ClipboardItem> _visibleItems = [];
    private string _activeGroupKey = "all";
    private int _selectedIndex;
    private IntPtr _targetWindowHwnd = IntPtr.Zero;
    private bool _isPinned;
    private bool _isShowing;

    public ClipboardPanelWindow(
        AppSettingsStore settingsStore,
        ClipboardHistoryStore historyStore,
        ClipboardNativeService nativeService,
        ClipboardStackManager stackManager,
        Action openSettingsAction,
        Action toggleStackAction,
        Action openQuickReplyAction)
    {
        _settingsStore = settingsStore;
        _historyStore = historyStore;
        _nativeService = nativeService;
        _stackManager = stackManager;
        _openSettingsAction = openSettingsAction;
        _toggleStackAction = toggleStackAction;
        _openQuickReplyAction = openQuickReplyAction;

        InitializeComponent();
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);

        _historyStore.HistoryChanged += () => Dispatcher.BeginInvoke(RefreshIfVisible);
        Deactivated += OnWindowDeactivated;
        PreviewKeyDown += OnWindowPreviewKeyDown;
    }

    public void TogglePanel(IntPtr previousForegroundHwnd)
    {
        if (IsVisible)
        {
            HideAndPersistPosition();
            return;
        }

        ShowPanel(previousForegroundHwnd);
    }

    public void ShowPanel(IntPtr previousForegroundHwnd)
    {
        _isShowing = true;
        try
        {
            _targetWindowHwnd = previousForegroundHwnd;
            var cfg = _settingsStore.Portable.Clipboard;
            _activeGroupKey = ResolveInitialGroupKey(cfg);
            SearchBox.Text = string.Empty;
            ClearSearchBtn.Visibility = Visibility.Collapsed;

            ApplyAppearance(cfg);
            BuildGroupTabs(cfg);
            RefreshItems();

            var (widthDip, heightDip) = ResolvePanelSize(cfg);
            if (cfg.PanelStyle == ClipboardPanelStyle.Vertical)
            {
                Width = widthDip;
                Height = heightDip;
            }

            if (!IsVisible)
            {
                Opacity = 0;
                Show();
            }

            UpdateLayout();
            WindowPositionHelper.PositionClipboardPanel(this, cfg, widthDip, heightDip);
            Opacity = Math.Clamp(cfg.PanelOpacityPercent / 100.0, 0.45, 1.0);

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetForegroundWindow(hwnd);
            }

            Activate();
            if (cfg.DefaultFocus == ClipboardDefaultFocusMode.SearchBox)
            {
                SearchBox.Focus();
            }
            else
            {
                Focus();
            }
        }
        finally
        {
            _isShowing = false;
        }
    }

    public void HideAndPersistPosition()
    {
        if (!IsVisible)
        {
            return;
        }

        var cfg = _settingsStore.Portable.Clipboard;
        var shouldSavePos = cfg.PanelStyle == ClipboardPanelStyle.Vertical;
        var savedLeft = Left;
        var savedTop = Top;
        var savedWidth = (int)Math.Round(ActualWidth);
        var savedHeight = (int)Math.Round(ActualHeight);
        var lastGroup = _activeGroupKey;

        Hide();

        if (shouldSavePos)
        {
            _settingsStore.UpdatePortable(current => current with
            {
                Clipboard = current.Clipboard with
                {
                    LastClosedX = savedLeft,
                    LastClosedY = savedTop,
                    LastExitGroupKey = lastGroup,
                    VerticalPanelWidthPx = cfg.RememberWindowSize ? Math.Clamp(savedWidth, 300, 720) : current.Clipboard.VerticalPanelWidthPx,
                    VerticalPanelHeightPx = cfg.RememberWindowSize ? Math.Clamp(savedHeight, 340, 1080) : current.Clipboard.VerticalPanelHeightPx,
                },
            });
        }
        else if (cfg.LastExitGroupKey != lastGroup)
        {
            _settingsStore.UpdatePortable(current => current with
            {
                Clipboard = current.Clipboard with { LastExitGroupKey = lastGroup },
            });
        }
    }

    public void RefreshIfVisible()
    {
        if (!IsVisible)
        {
            return;
        }

        var cfg = _settingsStore.Portable.Clipboard;
        ApplyAppearance(cfg);
        BuildGroupTabs(cfg);
        RefreshItems();
    }

    private static string ResolveInitialGroupKey(ClipboardSettings cfg) => cfg.DefaultOpenGroup switch
    {
        ClipboardDefaultGroupMode.LastExitGroup => string.IsNullOrWhiteSpace(cfg.LastExitGroupKey) ? "all" : cfg.LastExitGroupKey,
        ClipboardDefaultGroupMode.Favorite => "favorite",
        ClipboardDefaultGroupMode.Text => "text",
        ClipboardDefaultGroupMode.Image => "image",
        ClipboardDefaultGroupMode.File => "file",
        _ => "all",
    };

    private static (double Width, double Height) ResolvePanelSize(ClipboardSettings cfg)
    {
        if (cfg.PanelStyle == ClipboardPanelStyle.Horizontal)
        {
            var height = cfg.HorizontalHeightMode switch
            {
                ClipboardHorizontalHeight.Compact => 230.0,
                ClipboardHorizontalHeight.Tall => 340.0,
                ClipboardHorizontalHeight.Custom => Math.Clamp(cfg.CustomHorizontalHeightPx, 180, 560),
                _ => 280.0,
            };
            return (1000, height);
        }

        return (Math.Clamp(cfg.VerticalPanelWidthPx, 300, 720), Math.Clamp(cfg.VerticalPanelHeightPx, 340, 1080));
    }

    private void ApplyAppearance(ClipboardSettings cfg)
    {
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        var isHorizontal = cfg.PanelStyle == ClipboardPanelStyle.Horizontal;
        ItemsHost.Orientation = isHorizontal ? Orientation.Horizontal : Orientation.Vertical;
        ItemsScrollViewer.VerticalScrollBarVisibility = isHorizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        ItemsScrollViewer.HorizontalScrollBarVisibility = isHorizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;

        RootShell.Background = cfg.ThemeStyle switch
        {
            ClipboardThemeStyle.FrostedLight => new SolidColorBrush(Color.FromArgb(236, 248, 249, 252)),
            ClipboardThemeStyle.FrostedDark => new SolidColorBrush(Color.FromArgb(232, 30, 31, 36)),
            ClipboardThemeStyle.SolidLight => new SolidColorBrush(Color.FromRgb(255, 255, 255)),
            ClipboardThemeStyle.SolidDark => new SolidColorBrush(Color.FromRgb(32, 32, 35)),
            ClipboardThemeStyle.ColorfulLight => new SolidColorBrush(Color.FromArgb(245, 242, 247, 255)),
            ClipboardThemeStyle.DeepDark => new SolidColorBrush(Color.FromRgb(18, 19, 22)),
            _ => (Brush)FindResource("CardBackgroundBrush"),
        };

        var accentBlue = (Brush)FindResource("AccentBlueBrush");
        var pillBg = (Brush)FindResource("PillBackgroundBrush");
        var cardBorder = (Brush)FindResource("CardBorderBrush");
        var primaryText = (Brush)FindResource("PrimaryTextBrush");

        PlainTextToggleBtn.Background = cfg.PasteAsPlainTextByDefault ? accentBlue : pillBg;
        PlainTextToggleBtn.BorderBrush = cfg.PasteAsPlainTextByDefault ? accentBlue : cardBorder;
        PlainTextIconPath.Stroke = cfg.PasteAsPlainTextByDefault ? Brushes.White : primaryText;
        PlainTextToggleBtn.ToolTip = cfg.PasteAsPlainTextByDefault
            ? "纯文本模式：已开启（点击关闭）\n粘贴或复制时自动去除字体/颜色/背景等富文本格式，\n仅保留纯文字；文件条目将转为路径文本。"
            : "纯文本模式：已关闭（点击开启）\n开启后，粘贴/复制将自动去除网页、文档的富文本格式，\n仅保留纯文字；文件条目将转为路径文本。";

        PinPanelBtn.Background = _isPinned ? accentBlue : pillBg;
        PinPanelBtn.BorderBrush = _isPinned ? accentBlue : cardBorder;
        PinIconPath.Stroke = _isPinned ? Brushes.White : primaryText;
        PinIconPath.Fill = _isPinned ? Brushes.White : Brushes.Transparent;
        PinPanelBtn.ToolTip = _isPinned
            ? "固定窗口：已固定（失焦或操作后不自动关闭，点击取消固定）"
            : "固定窗口：未固定（点击固定面板，防止失焦或操作后自动关闭）";
    }

    private void BuildGroupTabs(ClipboardSettings cfg)
    {
        GroupTabsPanel.Children.Clear();
        var groups = new List<(string Key, string Title)>
        {
            ("all", "全部"),
            ("favorite", "收藏"),
            ("text", "文本"),
            ("image", "图片"),
            ("file", "文件"),
            ("link", "链接"),
        };

        foreach (var custom in cfg.CustomGroups)
        {
            if (!string.IsNullOrWhiteSpace(custom.Name))
            {
                groups.Add((custom.Id, custom.Name));
            }
        }

        foreach (var (key, title) in groups)
        {
            var isActive = string.Equals(_activeGroupKey, key, StringComparison.OrdinalIgnoreCase);
            var pill = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                Background = isActive
                    ? (Brush)FindResource("AccentBlueBrush")
                    : (Brush)FindResource("PillBackgroundBrush"),
                Child = new TextBlock
                {
                    Text = title,
                    FontSize = 11.5,
                    FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isActive ? Brushes.White : (Brush)FindResource("PrimaryTextBrush"),
                },
            };

            pill.MouseLeftButtonUp += (_, _) => SwitchGroup(key);
            if (cfg.HoverToSwitchGroup)
            {
                pill.MouseEnter += (_, _) =>
                {
                    if (!string.Equals(_activeGroupKey, key, StringComparison.OrdinalIgnoreCase))
                    {
                        SwitchGroup(key);
                    }
                };
            }

            GroupTabsPanel.Children.Add(pill);
        }
    }

    private void SwitchGroup(string groupKey)
    {
        _activeGroupKey = groupKey;
        _selectedIndex = 0;
        BuildGroupTabs(_settingsStore.Portable.Clipboard);
        RefreshItems();
    }

    private void RefreshItems()
    {
        var cfg = _settingsStore.Portable.Clipboard;
        var all = _historyStore.GetSnapshot();
        _visibleItems = ClipboardHistoryPolicy.FilterAndSort(all, _activeGroupKey, SearchBox.Text);
        _selectedIndex = _visibleItems.Count == 0 ? 0 : Math.Clamp(_selectedIndex, 0, _visibleItems.Count - 1);

        ItemsHost.Children.Clear();
        _renderedCards.Clear();
        _renderedCardActions.Clear();

        EmptyStatePanel.Visibility = _visibleItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        StatusSummaryText.Text = _visibleItems.Count == all.Count
            ? $"共 {all.Count} 条 · 空格预览 · 回车输入"
            : $"匹配 {_visibleItems.Count} / {all.Count} 条";

        var now = DateTimeOffset.UtcNow;
        var isHorizontal = cfg.PanelStyle == ClipboardPanelStyle.Horizontal;

        for (var idx = 0; idx < _visibleItems.Count && idx < 150; idx++)
        {
            var item = _visibleItems[idx];
            var card = isHorizontal
                ? CreateHorizontalCard(item, idx, cfg, now)
                : CreateVerticalCard(item, idx, cfg, now);
            _renderedCards.Add(card);
            ItemsHost.Children.Add(card);
        }

        UpdateSelectionVisuals();
    }

    private Border CreateVerticalCard(ClipboardItem item, int index, ClipboardSettings cfg, DateTimeOffset nowUtc)
    {
        var accent = GetKindAccentColor(item.Kind);
        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 7),
            BorderThickness = new Thickness(1.2),
            Background = (Brush)FindResource("InputBackgroundBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            Cursor = Cursors.Hand,
            Tag = index,
        };

        var root = new StackPanel();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        var quickActions = BuildCardQuickActionButtons(item, isOnAccentBar: false);
        DockPanel.SetDock(quickActions, Dock.Right);
        header.Children.Add(quickActions);

        var leftMeta = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (index < 9 && cfg.NumberShortcutModifier != ClipboardNumberModifier.None)
        {
            leftMeta.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(0, 0, 5, 0),
                Background = (Brush)FindResource("PillBackgroundBrush"),
                Child = new TextBlock { Text = (index + 1).ToString(), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("SecondaryTextBrush") },
            });
        }

        leftMeta.Children.Add(new Border
        {
            Width = 4,
            Height = 14,
            CornerRadius = new CornerRadius(2),
            Background = new SolidColorBrush(accent),
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });

        if (cfg.ShowSourceAppIcon && TryGetProcessIcon(item.SourceExecutablePath) is { } appIcon)
        {
            leftMeta.Children.Add(new Image
            {
                Source = appIcon,
                Width = 14,
                Height = 14,
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        if (item.IsPinned)
        {
            leftMeta.Children.Add(new TextBlock
            {
                Text = "置顶 ",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("AccentBlueBrush"),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        leftMeta.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(item.SourceAppName) ? "剪贴板" : item.SourceAppName,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            MaxWidth = 118,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        });
        leftMeta.Children.Add(new TextBlock
        {
            Text = $" · {ClipboardHistoryPolicy.FormatRelativeTime(item.LastUsedAtUtc, nowUtc)}",
            FontSize = 10.5,
            Foreground = (Brush)FindResource("MutedTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        header.Children.Add(leftMeta);
        root.Children.Add(header);

        root.Children.Add(BuildContentPreview(item, cfg, maxImageHeight: 110));

        if (cfg.ShowCharacterCount)
        {
            root.Children.Add(new TextBlock
            {
                Text = ClipboardHistoryPolicy.FormatMetadataSummary(item),
                FontSize = 10,
                Foreground = (Brush)FindResource("MutedTextBrush"),
                Margin = new Thickness(0, 5, 0, 0),
            });
        }

        card.Child = root;
        AttachCardInteractions(card, item, index);
        return card;
    }

    private Border CreateHorizontalCard(ClipboardItem item, int index, ClipboardSettings cfg, DateTimeOffset nowUtc)
    {
        var accent = GetKindAccentColor(item.Kind);
        var card = new Border
        {
            Width = 236,
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(0, 0, 10, 0),
            BorderThickness = new Thickness(1.2),
            Background = (Brush)FindResource("InputBackgroundBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            Cursor = Cursors.Hand,
            ClipToBounds = true,
            Tag = index,
        };

        var dock = new DockPanel();

        var topBar = new Border
        {
            Background = new SolidColorBrush(accent),
            Padding = new Thickness(10, 6, 10, 6),
        };
        DockPanel.SetDock(topBar, Dock.Top);
        var topDock = new DockPanel();
        var topRight = BuildCardQuickActionButtons(item, isOnAccentBar: true);
        DockPanel.SetDock(topRight, Dock.Right);
        topDock.Children.Add(topRight);
        topDock.Children.Add(new TextBlock
        {
            Text = index < 9 ? $"#{index + 1} {GetKindLabel(item.Kind)}" : GetKindLabel(item.Kind),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
        });
        topBar.Child = topDock;
        dock.Children.Add(topBar);

        var footer = new Border
        {
            Padding = new Thickness(10, 5, 10, 6),
            BorderBrush = (Brush)FindResource("DividerBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = new TextBlock
            {
                Text = $"{ClipboardHistoryPolicy.FormatMetadataSummary(item)} · {ClipboardHistoryPolicy.FormatRelativeTime(item.LastUsedAtUtc, nowUtc)}",
                FontSize = 10,
                Foreground = (Brush)FindResource("MutedTextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            },
        };
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);

        var bodyHost = new Border { Padding = new Thickness(10, 8, 10, 6) };
        bodyHost.Child = BuildContentPreview(item, cfg, maxImageHeight: 130);
        dock.Children.Add(bodyHost);

        card.Child = dock;
        AttachCardInteractions(card, item, index);
        return card;
    }

    private UIElement BuildContentPreview(ClipboardItem item, ClipboardSettings cfg, double maxImageHeight)
    {
        if (item.Kind == ClipboardItemKind.Image && !string.IsNullOrWhiteSpace(item.ImageRelativePath))
        {
            var full = Path.Combine(_historyStore.ImagesDirectory, item.ImageRelativePath);
            if (File.Exists(full))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelHeight = (int)maxImageHeight * 2;
                    bmp.UriSource = new Uri(full, UriKind.Absolute);
                    bmp.EndInit();
                    return new Border
                    {
                        CornerRadius = new CornerRadius(6),
                        ClipToBounds = true,
                        MaxHeight = maxImageHeight,
                        Child = new Image { Source = bmp, Stretch = Stretch.Uniform, MaxHeight = maxImageHeight },
                    };
                }
                catch
                {
                }
            }
        }

        if (item.Kind == ClipboardItemKind.Files && item.FilePaths.Count > 0)
        {
            var previewLines = item.FilePaths.Take(Math.Clamp(cfg.MaxPreviewLines, 2, 6))
                .Select(path => $"📄 {Path.GetFileName(path)}  ({Path.GetDirectoryName(path)})");
            return new TextBlock
            {
                Text = string.Join(Environment.NewLine, previewLines),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = Math.Clamp(cfg.MaxPreviewLines, 2, 8) * 19,
                Foreground = (Brush)FindResource("PrimaryTextBrush"),
            };
        }

        var text = (item.TextContent ?? string.Empty).Trim();
        var displayText = cfg.TextPreviewMode == ClipboardTextPreviewMode.PlainText
            ? ClipboardHistoryPolicy.RemoveLineBreaks(text)
            : text;

        return new TextBlock
        {
            Text = displayText,
            FontSize = 12.5,
            LineHeight = 18.5,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxHeight = Math.Clamp(cfg.MaxPreviewLines, 1, 10) * 19,
            Foreground = item.Kind == ClipboardItemKind.Link
                ? (Brush)FindResource("AccentBlueBrush")
                : (Brush)FindResource("PrimaryTextBrush"),
        };
    }

    private void AttachCardInteractions(Border card, ClipboardItem item, int index)
    {
        card.MouseEnter += (_, _) =>
        {
            _selectedIndex = index;
            UpdateSelectionVisuals();
        };
        card.MouseLeftButtonDown += (_, e) =>
        {
            _selectedIndex = index;
            UpdateSelectionVisuals();
            if (e.ClickCount >= 2)
            {
                ExecuteItemAction(item, _settingsStore.Portable.Clipboard.DoubleClickOrEnterAction);
                e.Handled = true;
            }
        };
        card.ContextMenu = BuildItemContextMenu(item);
    }

    private ContextMenu BuildItemContextMenu(ClipboardItem item)
    {
        var menu = new ContextMenu();
        menu.Items.Add(MakeMenuItem("输入剪切板内容", () => ExecuteItemAction(item, ClipboardItemAction.InputContent)));
        menu.Items.Add(MakeMenuItem("拷贝剪切板内容", () => ExecuteItemAction(item, ClipboardItemAction.CopyOnly)));
        menu.Items.Add(MakeMenuItem("以纯文本粘贴", () => ExecuteItemAction(item, ClipboardItemAction.InputPlainText)));
        if (item.Kind is ClipboardItemKind.Text or ClipboardItemKind.RichText or ClipboardItemKind.Link)
        {
            menu.Items.Add(MakeMenuItem("拷贝（去除换行）", () => CopyTransformedText(item, ClipboardHistoryPolicy.RemoveLineBreaks(item.TextContent))));
            menu.Items.Add(MakeMenuItem("拷贝（去除换行和空格）", () => CopyTransformedText(item, ClipboardHistoryPolicy.RemoveLineBreaksAndSpaces(item.TextContent))));
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(MakeMenuItem("预览 / 编辑 (Space)", () => OpenPreview(item)));
        menu.Items.Add(MakeMenuItem("添加到堆栈", () =>
        {
            _stackManager.Enqueue(item);
            _stackManager.SetActive(true);
            _toggleStackAction();
        }));
        menu.Items.Add(MakeMenuItem(item.IsPinned ? "取消置顶" : "置顶", () =>
            _historyStore.UpdateItem(item.Id, existing => existing with { IsPinned = !existing.IsPinned })));
        menu.Items.Add(MakeMenuItem(item.IsFavorite ? "取消收藏" : "收藏", () =>
            _historyStore.UpdateItem(item.Id, existing => existing with { IsFavorite = !existing.IsFavorite })));

        if (_settingsStore.Portable.Clipboard.CustomGroups.Count > 0)
        {
            var groupSub = new MenuItem { Header = "加入自定义分组" };
            foreach (var group in _settingsStore.Portable.Clipboard.CustomGroups)
            {
                var inGroup = item.CustomGroupIds.Contains(group.Id, StringComparer.OrdinalIgnoreCase);
                groupSub.Items.Add(MakeMenuItem(inGroup ? $"✓ {group.Name}" : group.Name, () =>
                {
                    _historyStore.UpdateItem(item.Id, existing =>
                    {
                        var next = existing.CustomGroupIds.ToList();
                        if (next.Contains(group.Id, StringComparer.OrdinalIgnoreCase))
                        {
                            next.RemoveAll(id => id.Equals(group.Id, StringComparison.OrdinalIgnoreCase));
                        }
                        else
                        {
                            next.Add(group.Id);
                        }

                        return existing with { CustomGroupIds = next };
                    });
                }));
            }

            menu.Items.Add(groupSub);
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(MakeMenuItem("导出为文件...", () => ExportSingleItem(item)));
        menu.Items.Add(MakeMenuItem("删除", () => DeleteItemWithOptionalConfirm(item)));
        return menu;
    }

    private static MenuItem MakeMenuItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private void CopyTransformedText(ClipboardItem item, string text)
    {
        var cfg = _settingsStore.Portable.Clipboard;
        _nativeService.WriteItemToClipboard(item, plainTextOnly: true, overrideText: text);
        if (cfg.EnableSoundEffect)
        {
            ClipboardNativeService.PlayCopyFeedbackSound();
        }

        if (cfg.AutoCloseAfterOperation && !_isPinned)
        {
            HideAndPersistPosition();
        }
    }

    private async void ExecuteItemAction(ClipboardItem item, ClipboardItemAction action)
    {
        var cfg = _settingsStore.Portable.Clipboard;
        var forcePlain = cfg.PasteAsPlainTextByDefault ||
                         action is ClipboardItemAction.InputPlainText or ClipboardItemAction.CopyPlainText;
        var shouldPaste = action is ClipboardItemAction.InputContent or ClipboardItemAction.InputPlainText;

        _nativeService.WriteItemToClipboard(item, plainTextOnly: forcePlain);
        _historyStore.TouchItem(item.Id);
        if (cfg.EnableSoundEffect)
        {
            ClipboardNativeService.PlayCopyFeedbackSound();
        }

        var targetHwnd = _targetWindowHwnd;
        if (shouldPaste || (cfg.AutoCloseAfterOperation && !_isPinned))
        {
            HideAndPersistPosition();
        }

        if (shouldPaste)
        {
            await ClipboardNativeService.RestoreFocusAndPasteAsync(targetHwnd, cfg.PasteRestoreDelayMs);
        }
    }

    private void OpenPreview(ClipboardItem item)
    {
        var preview = new ClipboardPreviewWindow(
            item,
            _historyStore.ImagesDirectory,
            updatedText =>
            {
                var newHash = ClipboardHistoryPolicy.ComputeHash(item.Kind, updatedText);
                _historyStore.UpdateItem(item.Id, existing => existing with
                {
                    TextContent = updatedText,
                    ContentHash = newHash,
                    LastUsedAtUtc = DateTimeOffset.UtcNow,
                });
            },
            copied => ExecuteItemAction(copied, ClipboardItemAction.CopyOnly));
        preview.Show();
        preview.Activate();
    }

    private void ExportSingleItem(ClipboardItem item)
    {
        if (item.Kind == ClipboardItemKind.Image && !string.IsNullOrWhiteSpace(item.ImageRelativePath))
        {
            var src = Path.Combine(_historyStore.ImagesDirectory, item.ImageRelativePath);
            if (!File.Exists(src)) return;
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "PNG 图片 (*.png)|*.png", FileName = $"clipboard-{DateTime.Now:yyyyMMdd-HHmmss}.png" };
            if (dlg.ShowDialog(this) == true)
            {
                File.Copy(src, dlg.FileName, overwrite: true);
            }

            return;
        }

        var textDlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = string.IsNullOrWhiteSpace(item.RtfContent)
                ? "文本文件 (*.txt)|*.txt"
                : "文本文件 (*.txt)|*.txt|RTF 富文本 (*.rtf)|*.rtf",
            FileName = $"clipboard-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
        };
        if (textDlg.ShowDialog(this) == true)
        {
            var isRtf = textDlg.FileName.EndsWith(".rtf", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(item.RtfContent);
            File.WriteAllText(textDlg.FileName, isRtf ? item.RtfContent! : item.TextContent);
        }
    }

    private void DeleteItemWithOptionalConfirm(ClipboardItem item)
    {
        if (_settingsStore.Portable.Clipboard.ConfirmBeforeDelete)
        {
            var res = MessageBox.Show(this, "是否确定删除该条剪贴板记录？", "删除确认", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (res != MessageBoxResult.Yes)
            {
                return;
            }
        }

        _historyStore.DeleteItem(item.Id);
    }

    private void UpdateSelectionVisuals()
    {
        var accentBrush = (Brush)FindResource("AccentBlueBrush");
        var normalBorder = (Brush)FindResource("CardBorderBrush");
        var selectedBg = (Brush)FindResource("AccentBlueSoftBrush");
        var normalBg = (Brush)FindResource("InputBackgroundBrush");

        for (var i = 0; i < _renderedCards.Count; i++)
        {
            var selected = i == _selectedIndex;
            _renderedCards[i].BorderBrush = selected ? accentBrush : normalBorder;
            _renderedCards[i].Background = selected ? selectedBg : normalBg;
            if (i < _renderedCardActions.Count)
            {
                var refs = _renderedCardActions[i];
                refs.DeleteButton.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
                refs.FavoriteButton.Visibility = selected || refs.IsFavorite ? Visibility.Visible : Visibility.Collapsed;
            }
        }
    }

    private StackPanel BuildCardQuickActionButtons(ClipboardItem item, bool isOnAccentBar)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var strokeBrush = isOnAccentBar ? Brushes.White : (Brush)FindResource("SecondaryTextBrush");
        var goldBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));

        Button MakeIconBtn(UIElement icon, string tooltip, Action onClick)
        {
            var btn = new Button
            {
                Width = 22,
                Height = 22,
                Padding = new Thickness(0),
                Margin = new Thickness(2, 0, 0, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Focusable = false,
                ToolTip = tooltip,
                Content = icon,
            };
            btn.PreviewMouseLeftButtonDown += (_, e) => e.Handled = true;
            btn.PreviewMouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                onClick();
            };
            return btn;
        }

        static Viewbox MakeVectorIcon(string pathData, Brush stroke, Brush? fill = null, double strokeThickness = 1.75)
        {
            var path = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = stroke,
                Fill = fill ?? Brushes.Transparent,
                StrokeThickness = strokeThickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            };
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(path);
            return new Viewbox { Width = 13.5, Height = 13.5, Child = canvas };
        }

        // 1. 删除按钮（复刻 iCopy 退格叉号图标）
        var deleteBtn = MakeIconBtn(
            MakeVectorIcon("M9,6 H19 A2,2 0 0,1 21,8 V16 A2,2 0 0,1 19,18 H9 L3,12 Z M12,9.5 L17,14.5 M17,9.5 L12,14.5", strokeBrush),
            "删除此条记录",
            () => DeleteItemWithOptionalConfirm(item));

        // 2. 收藏按钮（未收藏空心星，已收藏实心金星）
        var favBtn = MakeIconBtn(
            MakeVectorIcon(
                "M12,3 L14.8,8.7 L21,9.6 L16.5,14 L17.6,20.2 L12,17.2 L6.4,20.2 L7.5,14 L3,9.6 L9.2,8.7 Z",
                item.IsFavorite ? (isOnAccentBar ? Brushes.White : goldBrush) : strokeBrush,
                item.IsFavorite ? (isOnAccentBar ? Brushes.White : goldBrush) : Brushes.Transparent),
            item.IsFavorite ? "取消收藏" : "收藏此条记录",
            () => _historyStore.UpdateItem(item.Id, existing => existing with { IsFavorite = !existing.IsFavorite }));

        // 3. 仅拷贝按钮（复刻 iCopy 双页复制图标）
        var copyIcon = MakeVectorIcon("M9,9 H19 V19 H9 Z M5,15 H4 A1,1 0 0,1 3,14 V4 A1,1 0 0,1 4,3 H14 A1,1 0 0,1 15,4 V5", strokeBrush);
        Button? copyBtn = null;
        copyBtn = MakeIconBtn(
            copyIcon,
            "仅拷贝到剪贴板",
            () =>
            {
                ExecuteItemAction(item, ClipboardItemAction.CopyOnly);
                if (copyBtn is not null && IsVisible)
                {
                    copyBtn.Content = new TextBlock
                    {
                        Text = "✓",
                        FontSize = 12,
                        FontWeight = FontWeights.Bold,
                        Foreground = isOnAccentBar ? Brushes.White : (Brush)FindResource("AccentGreenBrush"),
                    };
                    var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
                    timer.Tick += (_, _) =>
                    {
                        timer.Stop();
                        copyBtn.Content = copyIcon;
                    };
                    timer.Start();
                }
            });

        panel.Children.Add(deleteBtn);
        panel.Children.Add(favBtn);
        panel.Children.Add(copyBtn);
        _renderedCardActions.Add(new CardQuickActionRefs(deleteBtn, favBtn, item.IsFavorite));
        return panel;
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HideAndPersistPosition();
            e.Handled = true;
            return;
        }

        var cfg = _settingsStore.Portable.Clipboard;
        if (TryHandleNumberShortcut(e, cfg))
        {
            e.Handled = true;
            return;
        }

        if (_visibleItems.Count == 0)
        {
            return;
        }

        var isHorizontal = cfg.PanelStyle == ClipboardPanelStyle.Horizontal;
        if ((!isHorizontal && e.Key == Key.Down) || (isHorizontal && e.Key == Key.Right))
        {
            _selectedIndex = Math.Min(_visibleItems.Count - 1, _selectedIndex + 1);
            UpdateSelectionVisuals();
            ScrollSelectedIntoView();
            e.Handled = true;
        }
        else if ((!isHorizontal && e.Key == Key.Up) || (isHorizontal && e.Key == Key.Left))
        {
            _selectedIndex = Math.Max(0, _selectedIndex - 1);
            UpdateSelectionVisuals();
            ScrollSelectedIntoView();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            ExecuteItemAction(_visibleItems[_selectedIndex], cfg.DoubleClickOrEnterAction);
            e.Handled = true;
        }
        else if (e.Key == Key.Space && !SearchBox.IsKeyboardFocused)
        {
            OpenPreview(_visibleItems[_selectedIndex]);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && !SearchBox.IsKeyboardFocused)
        {
            DeleteItemWithOptionalConfirm(_visibleItems[_selectedIndex]);
            e.Handled = true;
        }
    }

    private bool TryHandleNumberShortcut(KeyEventArgs e, ClipboardSettings cfg)
    {
        if (cfg.NumberShortcutModifier == ClipboardNumberModifier.None)
        {
            return false;
        }

        var mods = Keyboard.Modifiers;
        var matches = cfg.NumberShortcutModifier switch
        {
            ClipboardNumberModifier.Alt => mods == ModifierKeys.Alt,
            ClipboardNumberModifier.Ctrl => mods == ModifierKeys.Control,
            ClipboardNumberModifier.Shift => mods == ModifierKeys.Shift,
            ClipboardNumberModifier.CtrlAlt => mods == (ModifierKeys.Control | ModifierKeys.Alt),
            _ => false,
        };
        if (!matches)
        {
            return false;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var digit = key switch
        {
            >= Key.D1 and <= Key.D9 => key - Key.D1,
            >= Key.NumPad1 and <= Key.NumPad9 => key - Key.NumPad1,
            _ => -1,
        };
        if (digit < 0 || digit >= _visibleItems.Count)
        {
            return false;
        }

        ExecuteItemAction(_visibleItems[digit], cfg.NumberShortcutAction);
        return true;
    }

    private void ScrollSelectedIntoView()
    {
        if (_selectedIndex >= 0 && _selectedIndex < _renderedCards.Count)
        {
            _renderedCards[_selectedIndex].BringIntoView();
        }
    }

    private void ItemsScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_settingsStore.Portable.Clipboard.PanelStyle == ClipboardPanelStyle.Horizontal)
        {
            ItemsScrollViewer.ScrollToHorizontalOffset(ItemsScrollViewer.HorizontalOffset - e.Delta * 0.85);
            e.Handled = true;
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (!_isShowing && !_isPinned && _settingsStore.Portable.Clipboard.CloseOnDeactivate && IsVisible)
        {
            HideAndPersistPosition();
        }
    }

    private void HeaderDragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && _settingsStore.Portable.Clipboard.PanelStyle == ClipboardPanelStyle.Vertical)
        {
            try { DragMove(); } catch { }
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ClearSearchBtn.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Collapsed : Visibility.Visible;
        _selectedIndex = 0;
        RefreshItems();
    }

    private void ClearSearchBtn_Click(object sender, RoutedEventArgs e) => SearchBox.Text = string.Empty;

    private void PlainTextToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        _settingsStore.UpdatePortable(current => current with
        {
            Clipboard = current.Clipboard with { PasteAsPlainTextByDefault = !current.Clipboard.PasteAsPlainTextByDefault },
        });
        ApplyAppearance(_settingsStore.Portable.Clipboard);
    }

    private void PinPanelBtn_Click(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        ApplyAppearance(_settingsStore.Portable.Clipboard);
    }

    private void OpenSettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        HideAndPersistPosition();
        _openSettingsAction();
    }

    private void ToggleStackBtn_Click(object sender, RoutedEventArgs e)
    {
        _toggleStackAction();
    }

    private void OpenQuickReplyBtn_Click(object sender, RoutedEventArgs e)
    {
        HideAndPersistPosition();
        _openQuickReplyAction();
    }

    private void ClearGroupBtn_Click(object sender, RoutedEventArgs e)
    {
        var res = MessageBox.Show(this, "确定清空当前分组的非收藏记录吗？", "清空确认", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (res == MessageBoxResult.Yes)
        {
            _historyStore.ClearGroup(_activeGroupKey, keepFavorites: true);
        }
    }

    private ImageSource? TryGetProcessIcon(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            return null;
        }

        if (_iconCache.TryGetValue(executablePath, out var cached))
        {
            return cached;
        }

        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(executablePath);
            if (icon is not null)
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(16, 16));
                source.Freeze();
                _iconCache[executablePath] = source;
                return source;
            }
        }
        catch
        {
        }

        _iconCache[executablePath] = null;
        return null;
    }

    private static Color GetKindAccentColor(ClipboardItemKind kind) => kind switch
    {
        ClipboardItemKind.Image => Color.FromRgb(236, 72, 153),
        ClipboardItemKind.Files => Color.FromRgb(245, 158, 11),
        ClipboardItemKind.Link => Color.FromRgb(14, 165, 233),
        ClipboardItemKind.RichText => Color.FromRgb(139, 92, 246),
        _ => Color.FromRgb(0, 122, 255),
    };

    private static string GetKindLabel(ClipboardItemKind kind) => kind switch
    {
        ClipboardItemKind.Image => "图片",
        ClipboardItemKind.Files => "文件",
        ClipboardItemKind.Link => "链接",
        ClipboardItemKind.RichText => "富文本",
        _ => "文本",
    };

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
