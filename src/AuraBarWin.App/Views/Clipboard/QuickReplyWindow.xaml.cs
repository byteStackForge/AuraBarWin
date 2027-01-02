using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AuraBarWin.App.Services;
using AuraBarWin.Core.Clipboard;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views.Clipboard;

public partial class QuickReplyWindow : Window
{
    private readonly AppSettingsStore _settingsStore;
    private readonly ClipboardNativeService _nativeService;
    private readonly Action _openSettingsAction;
    private string _activeGroupId = string.Empty;
    private IntPtr _targetWindowHwnd = IntPtr.Zero;
    private bool _isShowing;

    public QuickReplyWindow(
        AppSettingsStore settingsStore,
        ClipboardNativeService nativeService,
        Action openSettingsAction)
    {
        _settingsStore = settingsStore;
        _nativeService = nativeService;
        _openSettingsAction = openSettingsAction;

        InitializeComponent();
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        Deactivated += (_, _) =>
        {
            if (!_isShowing && IsVisible)
            {
                Hide();
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Hide();
                e.Handled = true;
            }
        };
    }

    public void Toggle(IntPtr previousForegroundHwnd)
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        _isShowing = true;
        try
        {
            _targetWindowHwnd = previousForegroundHwnd;
            UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
            var cfg = _settingsStore.Portable.Clipboard;
            if (string.IsNullOrEmpty(_activeGroupId) || cfg.QuickReplyGroups.All(g => g.Id != _activeGroupId))
            {
                _activeGroupId = cfg.QuickReplyGroups.FirstOrDefault()?.Id ?? string.Empty;
            }

            SearchBox.Text = string.Empty;
            RenderAll();
            Show();
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetForegroundWindow(hwnd);
            }

            Activate();
            SearchBox.Focus();
        }
        finally
        {
            _isShowing = false;
        }
    }

    private void RenderAll()
    {
        var cfg = _settingsStore.Portable.Clipboard;
        GroupsHost.Children.Clear();
        foreach (var group in cfg.QuickReplyGroups.OrderBy(g => g.SortOrder))
        {
            var selected = group.Id == _activeGroupId;
            var pill = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 0, 0, 4),
                Cursor = Cursors.Hand,
                Background = selected ? (Brush)FindResource("AccentBlueSoftBrush") : Brushes.Transparent,
                Child = new TextBlock
                {
                    Text = group.Name,
                    FontSize = 12.5,
                    FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = selected ? (Brush)FindResource("AccentBlueBrush") : (Brush)FindResource("PrimaryTextBrush"),
                },
            };
            pill.MouseLeftButtonUp += (_, _) =>
            {
                _activeGroupId = group.Id;
                RenderAll();
            };
            GroupsHost.Children.Add(pill);
        }

        RepliesHost.Children.Clear();
        var query = (SearchBox.Text ?? string.Empty).Trim();
        var items = cfg.QuickReplyItems
            .Where(item => string.IsNullOrEmpty(query)
                ? item.GroupId == _activeGroupId
                : item.Title.Contains(query, StringComparison.OrdinalIgnoreCase) || item.Content.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.SortOrder)
            .ToList();

        if (items.Count == 0)
        {
            RepliesHost.Children.Add(new TextBlock
            {
                Text = "该分组暂无快捷回复，点击右上角「管理」添加。",
                FontSize = 12,
                Foreground = (Brush)FindResource("MutedTextBrush"),
                Margin = new Thickness(6, 16, 6, 0),
            });
            return;
        }

        foreach (var item in items)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 7),
                BorderThickness = new Thickness(1),
                Background = (Brush)FindResource("InputBackgroundBrush"),
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
                Cursor = Cursors.Hand,
            };
            var stack = new StackPanel();
            if (!string.IsNullOrWhiteSpace(item.Title))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = item.Title,
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 0, 0, 3),
                });
            }

            stack.Children.Add(new TextBlock
            {
                Text = item.Content,
                FontSize = 12,
                Foreground = (Brush)FindResource("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 64,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            card.Child = stack;
            card.MouseEnter += (_, _) => card.BorderBrush = (Brush)FindResource("AccentBlueBrush");
            card.MouseLeave += (_, _) => card.BorderBrush = (Brush)FindResource("CardBorderBrush");
            card.MouseLeftButtonUp += async (_, _) => await SendQuickReplyAsync(item);
            RepliesHost.Children.Add(card);
        }
    }

    private async Task SendQuickReplyAsync(QuickReplyItem item)
    {
        var cfg = _settingsStore.Portable.Clipboard;
        _nativeService.WritePlainTextSilent(item.Content);
        if (cfg.EnableSoundEffect)
        {
            ClipboardNativeService.PlayCopyFeedbackSound();
        }

        var targetHwnd = _targetWindowHwnd;
        var shouldPaste = cfg.QuickReplyClickAction is ClipboardItemAction.InputContent or ClipboardItemAction.InputPlainText;
        if (shouldPaste || cfg.QuickReplyAutoClose)
        {
            Hide();
        }

        if (shouldPaste)
        {
            await ClipboardNativeService.RestoreFocusAndPasteAsync(targetHwnd, cfg.PasteRestoreDelayMs);
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RenderAll();

    private void OpenManagerBtn_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _openSettingsAction();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
