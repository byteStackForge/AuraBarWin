using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AuraBarWin.Native.Services;

public sealed class TrayIconWheelHook : IDisposable
{
    private const int WhMouseLl = 14;
    private const int WmMouseWheel = 0x020A;

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    private readonly LowLevelMouseProc _hookProc;
    private Func<(int X, int Y), bool>? _hitTest;
    private IntPtr _hookHandle;
    private bool _disposed;

    public event Action<int>? WheelScrolled;

    public TrayIconWheelHook()
    {
        _hookProc = HookCallback;
    }

    public void SetActive(bool enabled, Func<(int X, int Y), bool>? hitTest)
    {
        _hitTest = hitTest;
        if (enabled && _hookHandle == IntPtr.Zero && !_disposed)
        {
            using var process = Process.GetCurrentProcess();
            var moduleHandle = GetModuleHandle(process.MainModule?.ModuleName);
            _hookHandle = SetWindowsHookEx(WhMouseLl, _hookProc, moduleHandle, 0);
        }
        else if (!enabled && _hookHandle != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam == (IntPtr)WmMouseWheel && _hitTest is not null)
        {
            var hookStruct = Marshal.PtrToStructure<MsLlHookStruct>(lParam);
            if (_hitTest((hookStruct.Point.X, hookStruct.Point.Y)))
            {
                var delta = (short)((hookStruct.MouseData >> 16) & 0xFFFF);
                if (delta != 0)
                {
                    WheelScrolled?.Invoke(delta > 0 ? 1 : -1);
                }
            }
        }

        return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SetActive(false, null);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MsLlHookStruct
    {
        public PointStruct Point;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);
}
