using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AuraBarWin.Native.Services;
using Point = System.Windows.Point;

namespace AuraBarWin.App.Views.Translation;

public partial class ScreenSnipOverlayWindow : Window
{
    private readonly Bitmap _frozenBitmap;
    private readonly Rectangle _virtualBoundsPx;
    private bool _isDragging;
    private Point _startPointDip;
    private Point _currentPointDip;

    public byte[]? CapturedPngBytes { get; private set; }

    public ScreenSnipOverlayWindow(string hintTitle)
    {
        InitializeComponent();
        TipBannerText.Text = $"{hintTitle}：拖动鼠标框选区域，松手立即识别 · Esc 或右键取消";
        _frozenBitmap = WindowsOcrService.CaptureVirtualScreen(out _virtualBoundsPx);
        FrozenScreenImage.Source = ConvertBitmapToImageSource(_frozenBitmap);

        Loaded += (_, _) =>
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            var sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
            Left = _virtualBoundsPx.Left / sx;
            Top = _virtualBoundsPx.Top / sy;
            Width = _virtualBoundsPx.Width / sx;
            Height = _virtualBoundsPx.Height / sy;
            Activate();
            Focus();
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                CapturedPngBytes = null;
                DialogResult = false;
                Close();
            }
        };

        Closed += (_, _) => _frozenBitmap.Dispose();
    }

    private void OverlayCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDragging = true;
        _startPointDip = e.GetPosition(OverlayCanvas);
        _currentPointDip = _startPointDip;
        OverlayCanvas.CaptureMouse();
        TipBanner.Visibility = Visibility.Collapsed;
        UpdateSelectionVisual();
    }

    private void OverlayCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        _currentPointDip = e.GetPosition(OverlayCanvas);
        UpdateSelectionVisual();
    }

    private void OverlayCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        OverlayCanvas.ReleaseMouseCapture();
        _currentPointDip = e.GetPosition(OverlayCanvas);

        var rectDip = ComputeSelectionDipRect();
        if (rectDip.Width < 8 || rectDip.Height < 8)
        {
            CapturedPngBytes = null;
            DialogResult = false;
            Close();
            return;
        }

        var scaleX = _frozenBitmap.Width / Math.Max(1.0, ActualWidth);
        var scaleY = _frozenBitmap.Height / Math.Max(1.0, ActualHeight);

        var x = Math.Clamp((int)Math.Round(rectDip.X * scaleX), 0, _frozenBitmap.Width - 1);
        var y = Math.Clamp((int)Math.Round(rectDip.Y * scaleY), 0, _frozenBitmap.Height - 1);
        var w = Math.Clamp((int)Math.Round(rectDip.Width * scaleX), 1, _frozenBitmap.Width - x);
        var h = Math.Clamp((int)Math.Round(rectDip.Height * scaleY), 1, _frozenBitmap.Height - y);

        using var cropped = _frozenBitmap.Clone(new Rectangle(x, y, w, h), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var ms = new MemoryStream();
        cropped.Save(ms, ImageFormat.Png);
        CapturedPngBytes = ms.ToArray();
        DialogResult = true;
        Close();
    }

    private void OverlayCanvas_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        CapturedPngBytes = null;
        DialogResult = false;
        Close();
    }

    private Rect ComputeSelectionDipRect()
    {
        var left = Math.Min(_startPointDip.X, _currentPointDip.X);
        var top = Math.Min(_startPointDip.Y, _currentPointDip.Y);
        var width = Math.Abs(_currentPointDip.X - _startPointDip.X);
        var height = Math.Abs(_currentPointDip.Y - _startPointDip.Y);
        return new Rect(left, top, width, height);
    }

    private void UpdateSelectionVisual()
    {
        var rect = ComputeSelectionDipRect();
        SelectionRect.Visibility = Visibility.Visible;
        Canvas.SetLeft(SelectionRect, rect.X);
        Canvas.SetTop(SelectionRect, rect.Y);
        SelectionRect.Width = rect.Width;
        SelectionRect.Height = rect.Height;

        var scaleX = _frozenBitmap.Width / Math.Max(1.0, ActualWidth);
        var scaleY = _frozenBitmap.Height / Math.Max(1.0, ActualHeight);
        SizeBadgeText.Text = $"{(int)Math.Round(rect.Width * scaleX)} × {(int)Math.Round(rect.Height * scaleY)}";
        SizeBadge.Visibility = Visibility.Visible;
        Canvas.SetLeft(SizeBadge, rect.X);
        Canvas.SetTop(SizeBadge, Math.Max(8, rect.Y - 28));
    }

    private static BitmapImage ConvertBitmapToImageSource(Bitmap bitmap)
    {
        using var ms = new MemoryStream();
        bitmap.Save(ms, ImageFormat.Bmp);
        ms.Position = 0;
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = ms;
        img.EndInit();
        img.Freeze();
        return img;
    }
}
