using System.Windows;
using System.Windows.Media;
using AuraBarWin.Core.Clipboard;
using AuraBarWin.Core.Translation;
using AuraBarWin.Native.Services;
using Forms = System.Windows.Forms;

namespace AuraBarWin.App.Services;

public static class WindowPositionHelper
{
    public static void PositionClipboardPanel(Window window, ClipboardSettings settings, double widthDip, double heightDip)
    {
        var cursorPx = Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(cursorPx);
        var (scaleX, scaleY) = GetDpiScale(window);

        var workLeft = screen.WorkingArea.Left / scaleX;
        var workTop = screen.WorkingArea.Top / scaleY;
        var workWidth = screen.WorkingArea.Width / scaleX;
        var workHeight = screen.WorkingArea.Height / scaleY;
        var workRight = workLeft + workWidth;
        var workBottom = workTop + workHeight;

        if (settings.PanelStyle == ClipboardPanelStyle.Horizontal)
        {
            var targetWidth = Math.Max(640, workWidth - 28);
            window.Width = targetWidth;
            window.Height = heightDip;
            window.Left = workLeft + (workWidth - targetWidth) / 2.0;
            window.Top = workBottom - heightDip - 10;
            return;
        }

        double left;
        double top;
        switch (settings.WindowPosition)
        {
            case ClipboardWindowPositionMode.LastClosed when settings.LastClosedX.HasValue && settings.LastClosedY.HasValue:
                left = settings.LastClosedX.Value;
                top = settings.LastClosedY.Value;
                break;
            case ClipboardWindowPositionMode.FollowInputCaret when ClipboardNativeService.TryGetInputCaretScreenPoint(out var caretPx):
                left = caretPx.X / scaleX + 8;
                top = caretPx.Y / scaleY + 8;
                break;
            case ClipboardWindowPositionMode.FollowMouseCursor:
            case ClipboardWindowPositionMode.FollowInputCaret:
                left = cursorPx.X / scaleX + 12;
                top = cursorPx.Y / scaleY + 12;
                break;
            case ClipboardWindowPositionMode.ScreenCenter:
                left = workLeft + (workWidth - widthDip) / 2.0;
                top = workTop + (workHeight - heightDip) / 2.0;
                break;
            case ClipboardWindowPositionMode.ScreenBottomCenter:
                left = workLeft + (workWidth - widthDip) / 2.0;
                top = workBottom - heightDip - 16;
                break;
            case ClipboardWindowPositionMode.ScreenRightEdge:
                left = workRight - widthDip - 14;
                top = workTop + (workHeight - heightDip) / 2.0;
                break;
            case ClipboardWindowPositionMode.CustomCoordinates:
                left = settings.CustomPositionX;
                top = settings.CustomPositionY;
                break;
            default:
                left = workLeft + (workWidth - widthDip) / 2.0;
                top = workTop + (workHeight - heightDip) / 2.0;
                break;
        }

        if (settings.ClampToCurrentMonitor)
        {
            left = Math.Clamp(left, workLeft + 6, Math.Max(workLeft + 6, workRight - widthDip - 6));
            top = Math.Clamp(top, workTop + 6, Math.Max(workTop + 6, workBottom - heightDip - 6));
        }

        window.Left = left;
        window.Top = top;
    }

    public static void PositionTranslationWindow(
        Window window,
        TranslationWindowLocationMode mode,
        double? lastX,
        double? lastY,
        double customX,
        double customY,
        bool clampToMonitor,
        double widthDip,
        double estimatedHeightDip)
    {
        var cursorPx = Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(cursorPx);
        var (scaleX, scaleY) = GetDpiScale(window);

        var workLeft = screen.WorkingArea.Left / scaleX;
        var workTop = screen.WorkingArea.Top / scaleY;
        var workWidth = screen.WorkingArea.Width / scaleX;
        var workHeight = screen.WorkingArea.Height / scaleY;
        var workRight = workLeft + workWidth;
        var workBottom = workTop + workHeight;

        double left;
        double top;
        switch (mode)
        {
            case TranslationWindowLocationMode.LastClosed when lastX.HasValue && lastY.HasValue:
                left = lastX.Value;
                top = lastY.Value;
                break;
            case TranslationWindowLocationMode.NearMouseCursor:
                left = cursorPx.X / scaleX + 14;
                top = cursorPx.Y / scaleY + 14;
                break;
            case TranslationWindowLocationMode.ScreenTopRight:
                left = workRight - widthDip - 18;
                top = workTop + 18;
                break;
            case TranslationWindowLocationMode.ScreenBottomRight:
                left = workRight - widthDip - 18;
                top = workBottom - estimatedHeightDip - 18;
                break;
            case TranslationWindowLocationMode.CustomCoordinates:
                left = customX;
                top = customY;
                break;
            default:
                left = workLeft + (workWidth - widthDip) / 2.0;
                top = workTop + Math.Max(40, (workHeight - estimatedHeightDip) / 3.0);
                break;
        }

        if (clampToMonitor)
        {
            left = Math.Clamp(left, workLeft + 8, Math.Max(workLeft + 8, workRight - widthDip - 8));
            top = Math.Clamp(top, workTop + 8, Math.Max(workTop + 8, workBottom - Math.Min(estimatedHeightDip, workHeight - 16) - 8));
        }

        window.Left = left;
        window.Top = top;
    }

    public static double GetCurrentScreenWorkHeightDip(Window window)
    {
        var cursorPx = Forms.Cursor.Position;
        var screen = Forms.Screen.FromPoint(cursorPx);
        var (_, scaleY) = GetDpiScale(window);
        return screen.WorkingArea.Height / scaleY;
    }

    private static (double ScaleX, double ScaleY) GetDpiScale(Window window)
    {
        try
        {
            var dpi = VisualTreeHelper.GetDpi(window);
            return (dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0, dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0);
        }
        catch
        {
            return (1.0, 1.0);
        }
    }
}
