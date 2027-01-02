using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AuraBarWin.App.Services;
using AuraBarWin.Core.Clipboard;
using Forms = System.Windows.Forms;

namespace AuraBarWin.App.Views.Clipboard;

public partial class ClipboardStackWindow : Window
{
    private readonly AppSettingsStore _settingsStore;
    private readonly ClipboardStackManager _stackManager;
    private readonly Action<ClipboardItem> _pasteSingleCallback;
    private bool _hasPositioned;

    public ClipboardStackWindow(
        AppSettingsStore settingsStore,
        ClipboardStackManager stackManager,
        Action<ClipboardItem> pasteSingleCallback)
    {
        _settingsStore = settingsStore;
        _stackManager = stackManager;
        _pasteSingleCallback = pasteSingleCallback;

        InitializeComponent();
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        _stackManager.Changed += () => Dispatcher.BeginInvoke(RefreshView);
    }

    public void ToggleVisibility()
    {
        if (IsVisible)
        {
            _stackManager.SetActive(false);
            Hide();
            return;
        }

        ShowStack();
    }

    public void ShowStack()
    {
        _stackManager.SetActive(true);
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        RefreshView();

        if (!_hasPositioned)
        {
            var screen = Forms.Screen.PrimaryScreen ?? Forms.Screen.AllScreens[0];
            var dpi = VisualTreeHelper.GetDpi(this);
            var sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            var sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
            Left = screen.WorkingArea.Right / sx - Width - 18;
            Top = screen.WorkingArea.Bottom / sy - Height - 18;
            _hasPositioned = true;
        }

        if (!IsVisible)
        {
            Show();
        }
    }

    public void RefreshView()
    {
        var cfg = _settingsStore.Portable.Clipboard;
        CountBadge.Text = $"({_stackManager.Items.Count})";
        LockBtn.Content = _stackManager.IsLocked ? "🔒" : "🔓";
        ReverseBtn.ToolTip = _stackManager.ReverseOrder ? "当前：后进先出（点击反转）" : "当前：先进先出（点击反转）";
        HintText.Text = $"按 {cfg.StackSinglePasteHotkey} 逐条粘贴（{(_stackManager.ReverseOrder ? "倒序" : "正序")}）";

        StackItemsHost.Children.Clear();
        if (_stackManager.Items.Count == 0)
        {
            StackItemsHost.Children.Add(new TextBlock
            {
                Text = "堆栈已开启，连续复制多段内容会自动排队，按单条粘贴快捷键逐条输出。",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("MutedTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 14, 4, 0),
            });
            return;
        }

        var ordered = _stackManager.ReverseOrder
            ? _stackManager.Items.Select((item, idx) => (item, idx)).Reverse().ToList()
            : _stackManager.Items.Select((item, idx) => (item, idx)).ToList();

        for (var displayPos = 0; displayPos < ordered.Count; displayPos++)
        {
            var (item, rawIndex) = ordered[displayPos];
            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6),
                BorderThickness = new Thickness(1),
                Background = displayPos == 0 ? (Brush)FindResource("AccentBlueSoftBrush") : (Brush)FindResource("InputBackgroundBrush"),
                BorderBrush = displayPos == 0 ? (Brush)FindResource("AccentBlueBrush") : (Brush)FindResource("CardBorderBrush"),
                Cursor = Cursors.Hand,
            };

            var dock = new DockPanel();
            var removeBtn = new Button
            {
                Content = "×",
                Width = 20,
                Height = 20,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = (Brush)FindResource("MutedTextBrush"),
                Cursor = Cursors.Hand,
            };
            removeBtn.Click += (_, e) =>
            {
                e.Handled = true;
                _stackManager.RemoveAt(rawIndex);
            };
            DockPanel.SetDock(removeBtn, Dock.Right);
            dock.Children.Add(removeBtn);

            dock.Children.Add(new TextBlock
            {
                Text = $"{displayPos + 1}. {ClipboardHistoryPolicy.RemoveLineBreaks(item.TextContent)}",
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            });
            row.Child = dock;
            row.MouseLeftButtonUp += (_, _) => _pasteSingleCallback(item);
            StackItemsHost.Children.Add(row);
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void ReverseBtn_Click(object sender, RoutedEventArgs e) => _stackManager.ToggleReverse();
    private void LockBtn_Click(object sender, RoutedEventArgs e) => _stackManager.ToggleLock();
    private void ClearBtn_Click(object sender, RoutedEventArgs e) => _stackManager.Clear();
    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        _stackManager.SetActive(false);
        Hide();
    }
}
