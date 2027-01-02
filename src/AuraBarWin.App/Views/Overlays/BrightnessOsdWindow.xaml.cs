using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AuraBarWin.Core.Brightness;
using AuraBarWin.Native.Win32;

namespace AuraBarWin.App.Views.Overlays;

public partial class BrightnessOsdWindow : Window
{
    private readonly DispatcherTimer _hideTimer = new() { Interval = TimeSpan.FromMilliseconds(1600) };

    public BrightnessOsdWindow()
    {
        InitializeComponent();
        _hideTimer.Tick += (_, _) => FadeOutAndHide();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            TaskbarInterop.MakeClickThroughOverlay(hwnd);
        };
    }

    public void ShowLevel(string displayName, int percent, BrightnessOsdMode mode, bool isFullscreenActive)
    {
        if (mode == BrightnessOsdMode.Disabled)
        {
            return;
        }

        if (mode == BrightnessOsdMode.MaxCompatibility && isFullscreenActive)
        {
            return;
        }

        var clamped = Math.Clamp(percent, 0, 100);
        MonitorNameText.Text = string.IsNullOrWhiteSpace(displayName) ? "显示器" : displayName;
        PercentText.Text = $"{clamped}%";
        LevelProgressBar.Value = clamped;

        BeginAnimation(OpacityProperty, null);
        Opacity = 0.96;
        PositionBottomCenter();

        if (!IsVisible)
        {
            Show();
        }

        if (mode == BrightnessOsdMode.ForceTopMost)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                TaskbarInterop.SetWindowPos(
                    hwnd,
                    TaskbarInterop.HwndTopMost,
                    0,
                    0,
                    0,
                    0,
                    TaskbarInterop.SwpNoMove | TaskbarInterop.SwpNoSize | TaskbarInterop.SwpNoActivate);
            }
        }

        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void PositionBottomCenter()
    {
        var workArea = SystemParameters.WorkArea;
        const double pillWidth = 268;
        const double pillHeight = 62;
        Left = workArea.Left + (workArea.Width - pillWidth) / 2.0;
        Top = workArea.Bottom - pillHeight - 28;
    }

    private void FadeOutAndHide()
    {
        _hideTimer.Stop();
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            if (!_hideTimer.IsEnabled)
            {
                Hide();
            }
        };
        BeginAnimation(OpacityProperty, fade);
    }
}
