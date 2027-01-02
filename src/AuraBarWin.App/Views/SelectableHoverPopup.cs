using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AuraBarWin.App.Views;

public sealed class SelectableHoverPopup
{
    private readonly FrameworkElement _owner;
    private readonly Border _content;
    private readonly Popup _popup;
    private readonly DispatcherTimer _openTimer;
    private readonly DispatcherTimer _closeTimer;

    public SelectableHoverPopup(FrameworkElement owner, string text)
    {
        _owner = owner;
        _openTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _openTimer.Tick += (_, _) => Open();
        _closeTimer.Tick += (_, _) => CloseIfOutside();

        var copyButton = new Button
        {
            Content = "复制全部",
            Style = (Style)owner.FindResource("SecondaryPillButtonStyle"),
            FontSize = 11,
            Padding = new Thickness(9, 3, 9, 3),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        copyButton.Click += (_, _) =>
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                copyButton.Content = "已复制";
            }
            catch
            {
                copyButton.Content = "复制失败";
            }
        };

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
        DockPanel.SetDock(copyButton, Dock.Right);
        header.Children.Add(copyButton);
        header.Children.Add(new TextBlock
        {
            Text = "作用与手动设置（内容可选中复制）",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var textBox = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            IsReadOnlyCaretVisible = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 280,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            Cursor = Cursors.IBeam,
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
            FontSize = 12,
        };

        var panel = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        panel.Children.Add(header);
        panel.Children.Add(textBox);
        _content = new Border
        {
            Width = 560,
            Padding = new Thickness(14, 12, 14, 12),
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            Background = (Brush)owner.FindResource("CardBackgroundBrush"),
            BorderBrush = (Brush)owner.FindResource("CardBorderBrush"),
            Child = panel,
        };
        _popup = new Popup
        {
            Child = _content,
            PlacementTarget = owner,
            Placement = PlacementMode.Bottom,
            HorizontalOffset = 4,
            VerticalOffset = 3,
            AllowsTransparency = true,
            StaysOpen = true,
            Focusable = true,
        };

        owner.MouseEnter += (_, _) => ScheduleOpen();
        owner.MouseLeave += (_, _) => ScheduleClose();
        owner.Unloaded += (_, _) => Close();
        _content.MouseEnter += (_, _) =>
        {
            _openTimer.Stop();
            _closeTimer.Stop();
        };
        _content.MouseLeave += (_, _) => ScheduleClose();
    }

    public event Action<SelectableHoverPopup>? Opening;

    public void Close()
    {
        _openTimer.Stop();
        _closeTimer.Stop();
        _popup.IsOpen = false;
    }

    private void ScheduleOpen()
    {
        _closeTimer.Stop();
        if (!_popup.IsOpen)
        {
            _openTimer.Stop();
            _openTimer.Start();
        }
    }

    private void ScheduleClose()
    {
        _openTimer.Stop();
        if (_popup.IsOpen)
        {
            _closeTimer.Stop();
            _closeTimer.Start();
        }
    }

    private void Open()
    {
        _openTimer.Stop();
        if (!_owner.IsLoaded || !_owner.IsVisible)
        {
            return;
        }

        Opening?.Invoke(this);
        _popup.IsOpen = true;
    }

    private void CloseIfOutside()
    {
        _closeTimer.Stop();
        if (!_owner.IsMouseOver && !_content.IsMouseOver)
        {
            Close();
        }
    }
}
