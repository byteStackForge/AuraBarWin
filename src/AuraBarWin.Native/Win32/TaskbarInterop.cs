using System.Runtime.InteropServices;

namespace AuraBarWin.Native.Win32;

public static class TaskbarInterop
{
    public const int WmSetRedraw = 0x000B;
    public const int WmDwmCompositionChanged = 0x031E;
    public const int GwlExStyle = -20;
    public const int WsExTransparent = 0x00000020;
    public const int WsExToolWindow = 0x00000080;
    public const int WsExLayered = 0x00080000;
    public const int WsExNoActivate = 0x08000000;
    public const uint SwpNoSize = 0x0001;
    public const uint SwpNoMove = 0x0002;
    public const uint SwpNoZOrder = 0x0004;
    public const uint SwpNoActivate = 0x0010;
    public const uint SwpNoSendChanging = 0x0400;
    public const uint SwpAsyncWindowPos = 0x4000;
    public const uint RdwInvalidate = 0x0001;
    public const uint RdwErase = 0x0004;
    public const uint RdwAllChildren = 0x0080;
    public const uint RdwUpdateNow = 0x0100;
    public const uint RdwFrame = 0x0400;
    public static readonly IntPtr HwndTopMost = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    public enum AccentState
    {
        AccentDisabled = 0,
        AccentEnableGradient = 1,
        AccentEnableTransparentGradient = 2,
        AccentEnableBlurBehind = 3,
        AccentEnableAcrylicBlurBehind = 4,
        AccentInvalidState = 5,
    }

    public enum WindowCompositionAttribute
    {
        WcaAccentPolicy = 19,
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AccentPolicy
    {
        public AccentState AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowCompositionAttributeData
    {
        public WindowCompositionAttribute Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string? className, string? windowTitle);

    [DllImport("user32.dll")]
    public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("user32.dll")]
    private static extern int GetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(NativePoint point);

    public const int SwHide = 0;
    public const int SwShow = 5;

    public static string GetWindowClassName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return string.Empty;
        }

        var sb = new System.Text.StringBuilder(128);
        return GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
    }

    public static string GetWindowProcessName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return string.Empty;
        }

        try
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0)
            {
                return string.Empty;
            }

            using var proc = System.Diagnostics.Process.GetProcessById((int)pid);
            return proc.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }

    public static uint ComposeAbgrColor(string rgbHex, int opacity0To255)
    {
        var raw = (rgbHex ?? string.Empty).Trim().TrimStart('#');
        if (raw.Length == 8)
        {
            raw = raw[2..];
        }

        uint rgb = 0;
        if (raw.Length == 6)
        {
            uint.TryParse(raw, System.Globalization.NumberStyles.HexNumber, null, out rgb);
        }

        var alpha = (uint)Math.Clamp(opacity0To255, 0, 255);
        var red = (rgb >> 16) & 0xFF;
        var green = (rgb >> 8) & 0xFF;
        var blue = rgb & 0xFF;
        return (alpha << 24) | (blue << 16) | (green << 8) | red;
    }

    public static void SetAeroPeekButtonVisible(bool visible)
    {
        var taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero)
        {
            return;
        }

        var tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (tray == IntPtr.Zero)
        {
            return;
        }

        var peek = FindWindowEx(tray, IntPtr.Zero, "TrayShowDesktopButtonWClass", null);
        if (peek != IntPtr.Zero)
        {
            ShowWindow(peek, visible ? SwShow : SwHide);
        }
    }

    public static bool IsCursorOverAeroPeekButton()
    {
        return GetCursorPos(out var point) &&
               GetWindowClassName(WindowFromPoint(point)).Equals("TrayShowDesktopButtonWClass", StringComparison.OrdinalIgnoreCase);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int attributeValue, int attributeSize);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int width, int height, [MarshalAs(UnmanagedType.Bool)] bool repaint);

    [DllImport("user32.dll")]
    public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public static void MakeClickThroughOverlay(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var style = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, style | WsExLayered | WsExTransparent | WsExToolWindow | WsExNoActivate);
    }

    public static void MakeToolOverlay(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var style = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, style | WsExToolWindow | WsExNoActivate);
    }

    public static bool TryGetPrimaryTaskbarLayout(out Rect taskbarRect, out Rect rebarRect, out Rect trayRect)
    {
        return TryGetTaskbarLayout(string.Empty, out taskbarRect, out rebarRect, out trayRect);
    }

    public static bool TryGetTaskbarLayout(string? monitorDeviceName, out Rect taskbarRect, out Rect rebarRect, out Rect trayRect)
    {
        taskbarRect = default;
        rebarRect = default;
        trayRect = default;

        var handles = EnumerateTaskbarHandles(true);
        var taskbar = IntPtr.Zero;
        foreach (var candidate in handles)
        {
            if (!GetWindowRect(candidate, out var candidateRect))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(monitorDeviceName) &&
                !string.Equals(GetMonitorDeviceName(candidateRect), monitorDeviceName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            taskbar = candidate;
            taskbarRect = candidateRect;
            break;
        }

        if (taskbar == IntPtr.Zero && !string.IsNullOrWhiteSpace(monitorDeviceName))
        {
            taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar != IntPtr.Zero)
            {
                GetWindowRect(taskbar, out taskbarRect);
            }
        }

        if (taskbar == IntPtr.Zero)
        {
            return false;
        }

        var rebar = FindWindowEx(taskbar, IntPtr.Zero, "ReBarWindow32", null);
        if (rebar != IntPtr.Zero)
        {
            GetWindowRect(rebar, out rebarRect);
        }

        var tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (tray != IntPtr.Zero)
        {
            GetWindowRect(tray, out trayRect);
        }

        return true;
    }

    private static string GetMonitorDeviceName(Rect windowRect)
    {
        var point = new NativePoint
        {
            X = windowRect.Left + windowRect.Width / 2,
            Y = windowRect.Top + windowRect.Height / 2,
        };
        var monitor = MonitorFromPoint(point, 2);
        if (monitor == IntPtr.Zero)
        {
            return string.Empty;
        }

        var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
        return GetMonitorInfo(monitor, ref info) ? info.DeviceName ?? string.Empty : string.Empty;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int Size;
        public Rect Monitor;
        public Rect WorkArea;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string? DeviceName;
    }

    public static bool ApplyAccent(IntPtr hwnd, AccentState state, uint abgrColor)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var accent = new AccentPolicy
        {
            AccentState = state,
            AccentFlags = state == AccentState.AccentDisabled ? 0 : 2,
            GradientColor = abgrColor,
            AnimationId = 0,
        };

        var size = Marshal.SizeOf<AccentPolicy>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WindowCompositionAttribute.WcaAccentPolicy,
                Data = ptr,
                SizeOfData = size,
            };
            return SetWindowCompositionAttribute(hwnd, ref data) != 0;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public static bool? IsAccentCurrent(IntPtr hwnd, AccentState state, uint abgrColor)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var size = Marshal.SizeOf<AccentPolicy>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(default(AccentPolicy), ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WindowCompositionAttribute.WcaAccentPolicy,
                Data = ptr,
                SizeOfData = size,
            };
            if (GetWindowCompositionAttribute(hwnd, ref data) == 0)
            {
                return null;
            }

            var current = Marshal.PtrToStructure<AccentPolicy>(ptr);
            return current.AccentState == state && current.GradientColor == abgrColor;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public static (bool? StartMenuOpen, bool? SearchOpen) GetStartAndSearchVisibility()
    {
        var startFound = false;
        var startVisible = false;
        var searchFound = false;
        var searchVisible = false;

        EnumWindows((hwnd, _) =>
        {
            var windowClass = GetWindowClassName(hwnd);
            if (!windowClass.Equals("Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase) &&
                !windowClass.Equals("ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase) &&
                !windowClass.Equals("WinUIDesktopWin32WindowClass", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var processName = GetWindowProcessName(hwnd);
            var isStart = processName.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase);
            var isSearch = processName.Equals("SearchApp", StringComparison.OrdinalIgnoreCase) ||
                           processName.Equals("SearchUI", StringComparison.OrdinalIgnoreCase) ||
                           processName.Equals("SearchHost", StringComparison.OrdinalIgnoreCase);
            if (!isStart && !isSearch)
            {
                return true;
            }

            var visible = IsWindowVisible(hwnd) && !IsCloaked(hwnd);
            if (isStart)
            {
                startFound = true;
                startVisible |= visible;
            }

            if (isSearch)
            {
                searchFound = true;
                searchVisible |= visible;
            }

            return !startVisible || !searchVisible;
        }, IntPtr.Zero);

        return (
            startFound ? startVisible : null,
            searchFound ? searchVisible : null);
    }

    private static bool IsCloaked(IntPtr hwnd)
    {
        const int dwmwaCloaked = 14;
        return DwmGetWindowAttribute(hwnd, dwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0;
    }

    public static IReadOnlyList<IntPtr> EnumerateTaskbarHandles(bool includeSecondary)
    {
        var handles = new List<IntPtr>();
        var primary = FindWindow("Shell_TrayWnd", null);
        if (primary != IntPtr.Zero)
        {
            handles.Add(primary);
        }

        if (includeSecondary)
        {
            var secondary = IntPtr.Zero;
            while ((secondary = FindWindowEx(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            {
                handles.Add(secondary);
            }
        }

        return handles;
    }

    public static uint ParseArgbHexToAbgr(string hex, uint fallbackAbgr = 0x22000000)
    {
        var raw = (hex ?? string.Empty).Trim().TrimStart('#');
        if (raw.Length == 6)
        {
            raw = "FF" + raw;
        }

        if (raw.Length != 8 || !uint.TryParse(raw, System.Globalization.NumberStyles.HexNumber, null, out var argb))
        {
            return fallbackAbgr;
        }

        var alpha = (argb >> 24) & 0xFF;
        var red = (argb >> 16) & 0xFF;
        var green = (argb >> 8) & 0xFF;
        var blue = argb & 0xFF;
        return (alpha << 24) | (blue << 16) | (green << 8) | red;
    }
}
