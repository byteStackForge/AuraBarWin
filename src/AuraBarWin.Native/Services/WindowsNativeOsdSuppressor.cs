using System.Runtime.InteropServices;

namespace AuraBarWin.Native.Services;

public static class WindowsNativeOsdSuppressor
{
    private const int SwHide = 0;
    private static long _suppressUntilTick;
    private static int _loopRunning;

    public static void SuppressBriefly(int durationMs = 450)
    {
        var deadline = Environment.TickCount64 + Math.Clamp(durationMs, 100, 1500);
        Volatile.Write(ref _suppressUntilTick, Math.Max(Volatile.Read(ref _suppressUntilTick), deadline));
        HideNativeBrightnessOsdOnce();

        if (Interlocked.CompareExchange(ref _loopRunning, 1, 0) != 0)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                while (Environment.TickCount64 < Volatile.Read(ref _suppressUntilTick))
                {
                    HideNativeBrightnessOsdOnce();
                    await Task.Delay(20).ConfigureAwait(false);
                }
            }
            catch
            {
            }
            finally
            {
                Volatile.Write(ref _loopRunning, 0);
            }
        });
    }

    public static void HideNativeBrightnessOsdOnce()
    {
        var current = IntPtr.Zero;
        for (var i = 0; i < 16; i++)
        {
            current = FindWindowEx(IntPtr.Zero, current, "NativeHWNDHost", null);
            if (current == IntPtr.Zero)
            {
                break;
            }

            if (!IsWindowVisible(current))
            {
                continue;
            }

            if (GetWindowTextLength(current) != 0)
            {
                continue;
            }

            if (FindWindowEx(current, IntPtr.Zero, "DirectUIHWND", null) == IntPtr.Zero)
            {
                continue;
            }

            if (GetWindowRect(current, out var rect))
            {
                var width = rect.Right - rect.Left;
                var height = rect.Bottom - rect.Top;
                if (width is <= 0 or > 480 || height is <= 0 or > 320)
                {
                    continue;
                }
            }

            ShowWindow(current, SwHide);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect lpRect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
