using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AuraBarWin.Core.Audio;
using AuraBarWin.Core.Settings;
using AuraBarWin.Native.Win32;
using Microsoft.Win32;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;
using MediaLine = System.Windows.Shapes.Line;
using MediaRectangle = System.Windows.Shapes.Rectangle;

namespace AuraBarWin.App.Views.Overlays;

public partial class TaskbarSpectrumWindow : Window
{
    private AudioSpectrumSettings _settings = new();
    private readonly List<MediaRectangle> _bars = [];
    private readonly List<MediaRectangle> _peakCaps = [];
    private readonly SpectrumPeakCapTracker _peakCapTracker = new();
    private readonly MediaLine _peakHeightGuideLine = new()
    {
        Stroke = new SolidColorBrush(MediaColor.FromRgb(96, 165, 250)),
        StrokeThickness = 1,
        StrokeDashArray = [4, 3],
        SnapsToDevicePixels = true,
        Visibility = Visibility.Collapsed,
    };
    private readonly TextBlock _peakHeightGuideText = new()
    {
        Foreground = Brushes.White,
        FontSize = 11,
    };
    private readonly Border _peakHeightGuideBadge;
    private readonly DispatcherTimer _peakHeightGuideTimer = new()
    {
        Interval = TimeSpan.FromSeconds(1.5),
    };
    private float[]? _latestBands;
    private int? _dynamicBarCountOverride;
    private long _lastRenderTimestamp;
    private double _taskbarHeightDip = 40;
    private bool _silenceSuspended;
    private bool _isLightTheme;
    private MediaBrush _activeBarBrush = Brushes.White;
    private MediaBrush _idleBarBrush = Brushes.White;

    private int EffectiveBarCount => Math.Clamp(_dynamicBarCountOverride ?? _settings.BarCount, 2, 480);
    public int? DynamicBarCountOverride => _dynamicBarCountOverride;

    public TaskbarSpectrumWindow()
    {
        InitializeComponent();
        _peakHeightGuideBadge = new Border
        {
            Background = new SolidColorBrush(MediaColor.FromArgb(235, 24, 24, 27)),
            BorderBrush = new SolidColorBrush(MediaColor.FromRgb(96, 165, 250)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 2, 6, 2),
            Child = _peakHeightGuideText,
            Visibility = Visibility.Collapsed,
        };
        _peakHeightGuideTimer.Tick += (_, _) => HidePeakHeightGuide();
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
        _isLightTheme = ResolveIsLightTheme(settings.ThemeFollowMode);
        UpdateCanvasOpacity();
        RebuildBars();
        RepositionOnTaskbar();

        if (!settings.Enabled)
        {
            _peakHeightGuideTimer.Stop();
            HidePeakHeightGuide();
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

    public void RefreshTheme()
    {
        var nextLight = ResolveIsLightTheme(_settings.ThemeFollowMode);
        if (nextLight == _isLightTheme)
        {
            return;
        }

        _isLightTheme = nextLight;
        RebuildBars();
        if (_latestBands is not null && _latestBands.Length == _bars.Count)
        {
            RenderBands(_latestBands);
        }
    }

    public void SetDynamicBarCount(int? barCount)
    {
        var clamped = barCount.HasValue ? Math.Clamp(barCount.Value, 2, 480) : (int?)null;
        if (_dynamicBarCountOverride == clamped)
        {
            return;
        }

        _dynamicBarCountOverride = clamped;
        if (!_settings.Enabled)
        {
            return;
        }

        RebuildBars(EffectiveBarCount);
        RepositionOnTaskbar();
        if (_latestBands is not null && _latestBands.Length == _bars.Count)
        {
            RenderBands(_latestBands);
        }
    }

    public bool TryGetLeftSpectrumBalanceAnchor(
        out double spectrumLeftDip,
        out double taskbarLeftDip,
        out double taskbarWidthDip,
        out double trayLeftDip)
    {
        spectrumLeftDip = 0;
        taskbarLeftDip = 0;
        taskbarWidthDip = 0;
        trayLeftDip = 0;

        if (!_settings.Enabled ||
            !IsVisible ||
            _settings.Alignment == SpectrumAlignment.TaskbarCenter ||
            !TaskbarInterop.TryGetPrimaryTaskbarLayout(out var taskbar, out var rebar, out var tray))
        {
            return false;
        }

        var dpiScale = GetDpiScale();
        taskbarLeftDip = taskbar.Left / dpiScale.X;
        taskbarWidthDip = taskbar.Width / dpiScale.X;
        trayLeftDip = tray.Width > 0 ? tray.Left / dpiScale.X : taskbar.Right / dpiScale.X;
        spectrumLeftDip = _settings.Alignment == SpectrumAlignment.CustomOffset
            ? taskbarLeftDip + _settings.CustomOffsetX
            : (rebar.Width > 0 ? rebar.Left / dpiScale.X : taskbarLeftDip + 96) + 8;
        return spectrumLeftDip >= taskbarLeftDip && spectrumLeftDip < taskbarLeftDip + taskbarWidthDip / 2.0;
    }

    public void ShowPeakHeightGuide()
    {
        if (!_settings.Enabled)
        {
            return;
        }

        if (!IsVisible)
        {
            Show();
        }

        EnsurePeakHeightGuideElements();
        _peakHeightGuideText.Text = $"峰值 {_settings.MaxHeight:0} px";
        _peakHeightGuideLine.Visibility = Visibility.Visible;
        _peakHeightGuideBadge.Visibility = Visibility.Visible;
        UpdatePeakHeightGuideLayout();
        UpdateCanvasOpacity();
        _peakHeightGuideTimer.Stop();
        _peakHeightGuideTimer.Start();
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

    public TaskbarOverlayBounds? GetLeftTaskbarOccupiedBounds()
    {
        if (!_settings.Enabled ||
            !IsVisible ||
            _settings.Alignment != SpectrumAlignment.TaskbarLeftIdleArea ||
            !double.IsFinite(Left) ||
            !double.IsFinite(Top) ||
            !double.IsFinite(Width) ||
            !double.IsFinite(Height))
        {
            return null;
        }

        return new TaskbarOverlayBounds(
            Left,
            Top + Math.Max(0, Height - _taskbarHeightDip),
            Width,
            _taskbarHeightDip);
    }

    public TaskbarOverlayBounds? GetNativeTaskbarOccupiedBounds()
    {
        if (!_settings.Enabled || !IsVisible)
        {
            return null;
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !TaskbarInterop.GetWindowRect(hwnd, out var bounds) || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        return new TaskbarOverlayBounds(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
    }

    private void RenderBands(float[] bands)
    {
        var maxHeight = SpectrumBarLayoutPolicy.ResolveMaxHeight(_settings.MaxHeight, Height - 2);
        var minHeight = _settings.ShowIdleBars ? Math.Clamp(_settings.MinHeight, 0, maxHeight) : 0;
        var baseBottom = Height - 1;
        var invertedTop = Math.Max(1, Height - _taskbarHeightDip + 1);
        var nowTimestamp = Stopwatch.GetTimestamp();
        var deltaMs = _lastRenderTimestamp == 0
            ? 16.0
            : (nowTimestamp - _lastRenderTimestamp) * 1000.0 / Stopwatch.Frequency;
        _lastRenderTimestamp = nowTimestamp;

        double[]? peakLevels = null;
        var showCaps = _settings.ShowPeakCaps && _peakCaps.Count >= bands.Length;
        var capHeight = Math.Clamp(_settings.PeakCapHeight, 1.0, 6.0);
        if (showCaps)
        {
            peakLevels = _peakCapTracker.Update(bands, deltaMs, _settings.PeakCapFallMs);
        }

        for (var i = 0; i < bands.Length && i < _bars.Count; i++)
        {
            var barHeight = SpectrumBarLayoutPolicy.CalculateBarHeight(bands[i], minHeight, maxHeight);
            var rect = _bars[i];
            rect.Height = barHeight;
            var desiredBrush = _settings.ShowIdleBars && bands[i] <= 0.002f ? _idleBarBrush : _activeBarBrush;
            if (!ReferenceEquals(rect.Fill, desiredBrush))
            {
                rect.Fill = desiredBrush;
            }

            Canvas.SetTop(rect, _settings.InvertVertical ? invertedTop : Math.Max(0, baseBottom - barHeight));

            if (showCaps && peakLevels is not null)
            {
                var cap = _peakCaps[i];
                var peakNorm = peakLevels[i];
                if (peakNorm <= 0.002 && !_settings.ShowIdleBars)
                {
                    cap.Visibility = Visibility.Collapsed;
                }
                else
                {
                    cap.Visibility = Visibility.Visible;
                    var peakHeight = SpectrumBarLayoutPolicy.CalculateBarHeight(peakNorm, minHeight, maxHeight);
                    var capTop = _settings.InvertVertical
                        ? Math.Min(Height - capHeight, invertedTop + peakHeight)
                        : Math.Max(0, baseBottom - Math.Max(peakHeight, capHeight));
                    Canvas.SetTop(cap, capTop);
                }
            }
        }
    }

    public void SetSilenceSuspended(bool suspended)
    {
        _silenceSuspended = suspended;
        if (!_settings.Enabled)
        {
            return;
        }

        UpdateCanvasOpacity();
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
        var barCount = EffectiveBarCount;
        var step = Math.Max(1.0, _settings.BarWidth + _settings.BarGap);
        var desiredWidthDip = Math.Max(4.0, (barCount - 1) * step + Math.Max(1.0, _settings.BarWidth) + 2.0);
        var taskbarLeftDip = taskbar.Left / dpiScale.X;
        var taskbarTopDip = taskbar.Top / dpiScale.Y;
        var taskbarWidthDip = taskbar.Width / dpiScale.X;
        _taskbarHeightDip = Math.Max(28, taskbar.Height / dpiScale.Y);
        var targetHeight = SpectrumBarLayoutPolicy.ResolveOverlayHeight(_taskbarHeightDip, _settings.MaxHeight);

        var leftDip = _settings.Alignment switch
        {
            SpectrumAlignment.TaskbarCenter => taskbarLeftDip + Math.Max(0, (taskbarWidthDip - desiredWidthDip) / 2.0),
            SpectrumAlignment.CustomOffset => taskbarLeftDip + _settings.CustomOffsetX,
            _ => (rebar.Width > 0 ? rebar.Left / dpiScale.X : taskbarLeftDip + 96) + 8,
        };

        var targetWidth = Math.Min(desiredWidthDip, Math.Max(120, taskbarWidthDip * 0.50));
        if (Math.Abs(Left - leftDip) >= 1.0)
        {
            Left = leftDip;
        }

        var targetTop = taskbarTopDip + _taskbarHeightDip - targetHeight + _settings.CustomOffsetY;
        if (Math.Abs(Top - targetTop) >= 1.0)
        {
            Top = targetTop;
        }

        if (Math.Abs(Width - targetWidth) >= 1.0)
        {
            Width = targetWidth;
        }

        if (Math.Abs(Height - targetHeight) >= 1.0)
        {
            Height = targetHeight;
        }

        UpdatePeakHeightGuideLayout();
    }

    private void RebuildBars(int? overrideCount = null)
    {
        SpectrumCanvas.Children.Clear();
        _bars.Clear();
        _peakCaps.Clear();
        _peakCapTracker.Reset();
        _lastRenderTimestamp = 0;

        var count = Math.Clamp(overrideCount ?? EffectiveBarCount, 2, 480);
        _activeBarBrush = CreateBarBrush();
        _idleBarBrush = CreateIdleBarBrush();
        var capBrush = CreatePeakCapBrush();
        var step = Math.Max(1.0, _settings.BarWidth + _settings.BarGap);
        var idleHeight = _settings.ShowIdleBars ? Math.Max(0, _settings.MinHeight) : 0;
        var capHeight = Math.Clamp(_settings.PeakCapHeight, 1.0, 6.0);
        var capRadius = Math.Min(_settings.BarCornerRadius, capHeight / 2.0);
        var barWidth = Math.Max(1.0, _settings.BarWidth);
        var invertedTop = Math.Max(1, Height - _taskbarHeightDip + 1);

        for (var i = 0; i < count; i++)
        {
            var rect = new MediaRectangle
            {
                Width = barWidth,
                Height = idleHeight,
                RadiusX = _settings.BarCornerRadius,
                RadiusY = _settings.BarCornerRadius,
                Fill = _settings.ShowIdleBars ? _idleBarBrush : _activeBarBrush,
                SnapsToDevicePixels = true,
            };
            Canvas.SetLeft(rect, i * step);
            Canvas.SetTop(rect, _settings.InvertVertical ? invertedTop : Math.Max(0, Height - 1 - idleHeight));
            SpectrumCanvas.Children.Add(rect);
            _bars.Add(rect);

            var cap = new MediaRectangle
            {
                Width = barWidth,
                Height = capHeight,
                RadiusX = capRadius,
                RadiusY = capRadius,
                Fill = capBrush,
                SnapsToDevicePixels = true,
                Visibility = _settings.ShowPeakCaps && _settings.ShowIdleBars ? Visibility.Visible : Visibility.Collapsed,
            };
            Canvas.SetLeft(cap, i * step);
            Canvas.SetTop(cap, _settings.InvertVertical ? invertedTop + idleHeight : Math.Max(0, Height - 1 - Math.Max(idleHeight, capHeight)));
            SpectrumCanvas.Children.Add(cap);
            _peakCaps.Add(cap);
        }

        if (_peakHeightGuideLine.Visibility == Visibility.Visible)
        {
            EnsurePeakHeightGuideElements();
            UpdatePeakHeightGuideLayout();
        }
    }

    private void EnsurePeakHeightGuideElements()
    {
        if (!SpectrumCanvas.Children.Contains(_peakHeightGuideLine))
        {
            SpectrumCanvas.Children.Add(_peakHeightGuideLine);
        }

        if (!SpectrumCanvas.Children.Contains(_peakHeightGuideBadge))
        {
            SpectrumCanvas.Children.Add(_peakHeightGuideBadge);
        }
    }

    private void HidePeakHeightGuide()
    {
        _peakHeightGuideTimer.Stop();
        _peakHeightGuideLine.Visibility = Visibility.Collapsed;
        _peakHeightGuideBadge.Visibility = Visibility.Collapsed;
        UpdateCanvasOpacity();
    }

    private void UpdateCanvasOpacity()
    {
        var activeOpacity = Math.Clamp(_settings.OpacityPercent / 100.0, 0.1, 1.0);
        var guideVisible = _peakHeightGuideLine.Visibility == Visibility.Visible;
        SpectrumCanvas.Opacity = _silenceSuspended && !guideVisible ? 0.0 : activeOpacity;
    }

    private void UpdatePeakHeightGuideLayout()
    {
        if (_peakHeightGuideLine.Visibility != Visibility.Visible)
        {
            return;
        }

        var maxHeight = SpectrumBarLayoutPolicy.ResolveMaxHeight(_settings.MaxHeight, Height - 2);
        var taskbarTop = Math.Max(1, Height - _taskbarHeightDip + 1);
        var guideY = _settings.InvertVertical
            ? taskbarTop + maxHeight - 1
            : Height - 1 - maxHeight;
        guideY = Math.Clamp(guideY, 0, Math.Max(0, Height - 1));

        _peakHeightGuideLine.X1 = 0;
        _peakHeightGuideLine.X2 = Math.Max(0, Width);
        _peakHeightGuideLine.Y1 = guideY;
        _peakHeightGuideLine.Y2 = guideY;

        _peakHeightGuideBadge.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var badgeWidth = _peakHeightGuideBadge.DesiredSize.Width;
        var badgeHeight = _peakHeightGuideBadge.DesiredSize.Height;
        var badgeTop = guideY - badgeHeight - 4 >= 0 ? guideY - badgeHeight - 4 : guideY + 4;
        Canvas.SetLeft(_peakHeightGuideBadge, Math.Max(4, Width - badgeWidth - 6));
        Canvas.SetTop(_peakHeightGuideBadge, Math.Clamp(badgeTop, 0, Math.Max(0, Height - badgeHeight)));
    }

    private MediaBrush CreateBarBrush()
    {
        var (primaryHex, secondaryHex) = ResolveThemedBarHexes();
        var primary = ApplyOpacity(TryParseColor(primaryHex, MediaColor.FromArgb(230, 255, 255, 255)), _settings.PrimaryOpacityPercent);
        if (!_settings.UseGradient)
        {
            return new SolidColorBrush(primary);
        }

        var secondary = ApplyOpacity(TryParseColor(secondaryHex, MediaColor.FromArgb(180, 102, 217, 255)), _settings.SecondaryOpacityPercent);
        return new LinearGradientBrush(secondary, primary, 90);
    }

    private MediaBrush CreateIdleBarBrush()
    {
        var (primaryHex, _) = ResolveThemedBarHexes();
        if (_settings.IdleBarUseCustomColor && !string.IsNullOrWhiteSpace(_settings.IdleBarColorHex))
        {
            var customColor = ApplyOpacity(TryParseColor(_settings.IdleBarColorHex, MediaColor.FromArgb(200, 255, 255, 255)), _settings.IdleBarOpacityPercent);
            return new SolidColorBrush(customColor);
        }

        if (_settings.IdleBarOpacityPercent < 100)
        {
            var baseColor = ApplyOpacity(TryParseColor(primaryHex, MediaColor.FromArgb(230, 255, 255, 255)), _settings.IdleBarOpacityPercent);
            return new SolidColorBrush(baseColor);
        }

        return _activeBarBrush;
    }

    private MediaBrush CreatePeakCapBrush()
    {
        var (primaryHex, _) = ResolveThemedBarHexes();
        var capColorHex = _settings.PeakCapUseCustomColor && !string.IsNullOrWhiteSpace(_settings.PeakCapColorHex)
            ? _settings.PeakCapColorHex
            : primaryHex;
        var capColor = ApplyOpacity(TryParseColor(capColorHex, MediaColor.FromArgb(240, 255, 255, 255)), _settings.PeakCapOpacityPercent);
        return new SolidColorBrush(capColor);
    }

    private (string PrimaryHex, string SecondaryHex) ResolveThemedBarHexes()
    {
        if (_settings.ThemeFollowMode == MonitorThemeFollowMode.Disabled)
        {
            return (_settings.PrimaryColorHex, _settings.SecondaryColorHex);
        }

        return _isLightTheme
            ? ("#FF1F2937", "#FF0067C0")
            : ("#FFFFFFFF", "#FF66D9FF");
    }

    private static MediaColor ApplyOpacity(MediaColor color, int opacityPercent)
    {
        var alpha = (byte)Math.Round(Math.Clamp(opacityPercent, 0, 100) * 255.0 / 100.0);
        return MediaColor.FromArgb(alpha, color.R, color.G, color.B);
    }

    private static bool ResolveIsLightTheme(MonitorThemeFollowMode mode)
    {
        return mode switch
        {
            MonitorThemeFollowMode.FollowWindowsMode => ReadPersonalizeLightFlag("SystemUsesLightTheme"),
            MonitorThemeFollowMode.FollowAppMode => ReadPersonalizeLightFlag("AppsUseLightTheme"),
            _ => false,
        };
    }

    private static bool ReadPersonalizeLightFlag(string valueName)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue(valueName) is int value && value != 0;
        }
        catch
        {
            return false;
        }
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
