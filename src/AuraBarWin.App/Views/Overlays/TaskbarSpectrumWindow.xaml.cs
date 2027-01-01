using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using AuraBarWin.Core.Settings;
using AuraBarWin.Native.Win32;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;
using MediaRectangle = System.Windows.Shapes.Rectangle;

namespace AuraBarWin.App.Views.Overlays;

public partial class TaskbarSpectrumWindow : Window
{
    private AudioSpectrumSettings _settings = new();
    private readonly List<MediaRectangle> _bars = [];
    private float[]? _latestBands;

    public TaskbarSpectrumWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            TaskbarInterop.MakeClickThroughOverlay(hwnd);
            RepositionOnTaskbar();
        };
    }

    public void ApplySettings(AudioSpectrumSettings settings)
    {
        _settings = settings;
        SpectrumCanvas.Opacity = Math.Clamp(settings.OpacityPercent / 100.0, 0.1, 1.0);
        RebuildBars();
        RepositionOnTaskbar();

        if (!settings.Enabled)
        {
            Hide();
        }
        else
        {
            if (!IsVisible)
            {
                Show();
            }

            if (_latestBands is not null && _latestBands.Length == _bars.Count)
            {
                RenderBands(_latestBands);
            }
        }
    }

    public void UpdateBands(float[] bands)
    {
        _latestBands = bands;
        if (!_settings.Enabled || !IsVisible)
        {
            return;
        }

        if (_bars.Count != bands.Length)
        {
            RebuildBars(bands.Length);
        }

        RenderBands(bands);
    }

    private void RenderBands(float[] bands)
    {
        var maxHeight = SpectrumBarLayoutPolicy.ResolveMaxHeight(_settings.MaxHeight, Height - 2);
        var minHeight = _settings.ShowIdleBars ? Math.Clamp(_settings.MinHeight, 0, maxHeight) : 0;
        var baseBottom = Height - 1;
        for (var i = 0; i < bands.Length && i < _bars.Count; i++)
        {
            var barHeight = SpectrumBarLayoutPolicy.CalculateBarHeight(bands[i], minHeight, maxHeight);
            var rect = _bars[i];
            rect.Height = barHeight;
            Canvas.SetTop(rect, _settings.InvertVertical ? 1 : Math.Max(0, baseBottom - barHeight));
        }
    }

    public void SetSilenceSuspended(bool suspended)
    {
        if (!_settings.Enabled)
        {
            return;
        }

        var activeOpacity = Math.Clamp(_settings.OpacityPercent / 100.0, 0.1, 1.0);
        SpectrumCanvas.Opacity = suspended ? 0.0 : activeOpacity;
    }

    public void KeepOnTopOfTaskbar()
    {
        if (!_settings.Enabled || !IsVisible)
        {
            return;
        }

        RepositionOnTaskbar();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            TaskbarInterop.SetWindowPos(hwnd, TaskbarInterop.HwndTopMost, 0, 0, 0, 0, TaskbarInterop.SwpNoMove | TaskbarInterop.SwpNoSize | TaskbarInterop.SwpNoActivate);
        }
    }

    public void RepositionOnTaskbar()
    {
        if (!TaskbarInterop.TryGetPrimaryTaskbarLayout(out var taskbar, out var rebar, out _))
        {
            return;
        }

        var dpiScale = GetDpiScale();
        var barCount = Math.Clamp(_settings.BarCount, 2, 480);
        var desiredWidthDip = barCount * (_settings.BarWidth + _settings.BarGap) + 8;
        var taskbarLeftDip = taskbar.Left / dpiScale.X;
        var taskbarTopDip = taskbar.Top / dpiScale.Y;
        var taskbarWidthDip = taskbar.Width / dpiScale.X;
        var taskbarHeightDip = Math.Max(28, taskbar.Height / dpiScale.Y);

        var leftDip = _settings.Alignment switch
        {
            SpectrumAlignment.TaskbarCenter => taskbarLeftDip + Math.Max(0, (taskbarWidthDip - desiredWidthDip) / 2.0),
            SpectrumAlignment.CustomOffset => taskbarLeftDip + Math.Clamp(_settings.CustomOffsetX, 0, Math.Max(0, taskbarWidthDip - 80)),
            _ => (rebar.Width > 0 ? rebar.Left / dpiScale.X : taskbarLeftDip + 96) + 8,
        };

        var targetWidth = Math.Min(desiredWidthDip, Math.Max(120, taskbarWidthDip * 0.50));
        if (Math.Abs(Left - leftDip) >= 1.0)
        {
            Left = leftDip;
        }

        var targetTop = taskbarTopDip + _settings.CustomOffsetY;
        if (Math.Abs(Top - targetTop) >= 1.0)
        {
            Top = targetTop;
        }

        if (Math.Abs(Width - targetWidth) >= 1.0)
        {
            Width = targetWidth;
        }

        if (Math.Abs(Height - taskbarHeightDip) >= 1.0)
        {
            Height = taskbarHeightDip;
        }
    }

    private void RebuildBars(int? overrideCount = null)
    {
        SpectrumCanvas.Children.Clear();
        _bars.Clear();

        var count = Math.Clamp(overrideCount ?? _settings.BarCount, 2, 480);
        var brush = CreateBarBrush();
        var step = Math.Max(1.0, _settings.BarWidth + _settings.BarGap);
        var idleHeight = _settings.ShowIdleBars ? Math.Max(0, _settings.MinHeight) : 0;

        for (var i = 0; i < count; i++)
        {
            var rect = new MediaRectangle
            {
                Width = Math.Max(1.0, _settings.BarWidth),
                Height = idleHeight,
                RadiusX = _settings.BarCornerRadius,
                RadiusY = _settings.BarCornerRadius,
                Fill = brush,
                SnapsToDevicePixels = true,
            };
            Canvas.SetLeft(rect, i * step);
            Canvas.SetTop(rect, _settings.InvertVertical ? 1 : Math.Max(0, Height - 1 - idleHeight));
            SpectrumCanvas.Children.Add(rect);
            _bars.Add(rect);
        }
    }

    private MediaBrush CreateBarBrush()
    {
        var primary = TryParseColor(_settings.PrimaryColorHex, MediaColor.FromArgb(230, 255, 255, 255));
        if (!_settings.UseGradient)
        {
            return new SolidColorBrush(primary);
        }

        var secondary = TryParseColor(_settings.SecondaryColorHex, MediaColor.FromArgb(180, 102, 217, 255));
        return new LinearGradientBrush(secondary, primary, 90);
    }

    private static MediaColor TryParseColor(string hex, MediaColor fallback)
    {
        try
        {
            return MediaColorConverter.ConvertFromString(hex) is MediaColor color ? color : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private System.Windows.Point GetDpiScale()
    {
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget is not null
            ? new System.Windows.Point(source.CompositionTarget.TransformToDevice.M11, source.CompositionTarget.TransformToDevice.M22)
            : new System.Windows.Point(1.0, 1.0);
    }
}
