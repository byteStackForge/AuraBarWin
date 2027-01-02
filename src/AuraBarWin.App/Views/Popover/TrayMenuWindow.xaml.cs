using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AuraBarWin.App.Services;
using Forms = System.Windows.Forms;

namespace AuraBarWin.App.Views.Popover;

public sealed record TrayMenuEntry(string? Label, Action? Action, bool IsSeparator = false)
{
    public static TrayMenuEntry Separator() => new(null, null, IsSeparator: true);
    public static TrayMenuEntry Item(string label, Action action) => new(label, action, IsSeparator: false);
}

public partial class TrayMenuWindow : Window
{
    private bool _isShowing;

    public TrayMenuWindow()
    {
        InitializeComponent();
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        Deactivated += (_, _) =>
        {
            if (!_isShowing && IsVisible)
            {
                Hide();
            }
        };
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                Hide();
                args.Handled = true;
            }
        };
    }

    public void ShowAtCursor(IReadOnlyList<TrayMenuEntry> entries)
    {
        _isShowing = true;
        try
        {
            UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
            BuildMenu(entries);

            if (!IsVisible)
            {
                Opacity = 0;
                Show();
            }

            UpdateLayout();
            PositionNearCursor();
            Opacity = 1;

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetForegroundWindow(hwnd);
            }

            Activate();
            Focus();
        }
        finally
        {
            _isShowing = false;
        }
    }

    private void BuildMenu(IReadOnlyList<TrayMenuEntry> entries)
    {
        MenuHost.Children.Clear();
        var itemStyle = (Style)FindResource("TrayMenuItemButtonStyle");

        foreach (var entry in entries)
        {
            if (entry.IsSeparator)
            {
                MenuHost.Children.Add(new Border
                {
                    Height = 1,
                    Margin = new Thickness(6, 5, 6, 5),
                    Background = (Brush)FindResource("DividerBrush"),
                });
                continue;
            }

            var button = new Button
            {
                Content = entry.Label ?? string.Empty,
                Style = itemStyle,
            };
            button.Click += (_, _) =>
            {
                Hide();
                if (entry.Action is not null)
                {
                    Dispatcher.BeginInvoke(entry.Action);
                }
            };
            MenuHost.Children.Add(button);
        }
    }

    private void PositionNearCursor()
    {
        var cursorPx = Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(cursorPx);
        var dpi = VisualTreeHelper.GetDpi(this);
        var scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        var scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        var workLeft = screen.WorkingArea.Left / scaleX;
        var workTop = screen.WorkingArea.Top / scaleY;
        var workRight = screen.WorkingArea.Right / scaleX;
        var workBottom = screen.WorkingArea.Bottom / scaleY;

        var cursorX = cursorPx.X / scaleX;
        var cursorY = cursorPx.Y / scaleY;

        var width = ActualWidth > 20 ? ActualWidth : 184;
        var height = ActualHeight > 20 ? ActualHeight : 148;

        var left = cursorX - (width / 2.0);
        left = Math.Clamp(left, workLeft + 2, Math.Max(workLeft + 2, workRight - width - 2));

        double top;
        if (cursorY >= workBottom - 4)
        {
            top = workBottom - height + 4;
        }
        else if (cursorY - height >= workTop + 2)
        {
            top = cursorY - height;
        }
        else
        {
            top = cursorY;
        }

        top = Math.Clamp(top, workTop + 2, Math.Max(workTop + 2, workBottom - height + 4));

        Left = left;
        Top = top;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
