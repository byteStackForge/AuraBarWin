using System.Collections.Concurrent;
using System.Management;
using System.Runtime.InteropServices;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.Native.Services;

public sealed class WindowsDisplayBrightnessService : IDisplayBrightnessService
{
    private const byte VcpCodeLuminance = 0x10;
    private const int HwndBroadcast = 0xFFFF;
    private const uint WmSysCommand = 0x0112;
    private const int ScMonitorPower = 0xF170;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _debounceMap = new();
    private readonly ConcurrentDictionary<string, int> _cachedLevels = new();
    private DisplayBrightnessSettings _settings = new();
    private int _debounceMs = 250;

    public void SetDebounceMs(int debounceMs) => _debounceMs = Math.Clamp(debounceMs, 20, 1000);

    public void Configure(DisplayBrightnessSettings settings)
    {
        _settings = settings;
        SetDebounceMs(settings.UpdateSpeedMs);
    }

    public void TurnOffDisplays()
    {
        PostMessage((IntPtr)HwndBroadcast, WmSysCommand, (IntPtr)ScMonitorPower, (IntPtr)2);
    }

    public IReadOnlyList<DisplayBrightnessInfo> GetDisplays()
    {
        var list = new List<DisplayBrightnessInfo>();
        TryAddInternalWmiDisplays(list);
        TryAddExternalDdcDisplays(list);
        return list;
    }

    public async Task SetBrightnessAsync(string deviceId, int percent, CancellationToken cancellationToken = default)
    {
        if (!_settings.Enabled || (_settings.DisableWhenLocked && IsWorkstationLocked()))
        {
            return;
        }

        var clamped = Math.Clamp(percent, 0, 100);
        _cachedLevels[deviceId] = clamped;

        if (_debounceMap.TryRemove(deviceId, out var prevCts))
        {
            prevCts.Cancel();
            prevCts.Dispose();
        }

        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _debounceMap[deviceId] = cts;

        try
        {
            await Task.Delay(_debounceMs, cts.Token).ConfigureAwait(false);
            if (deviceId.StartsWith("wmi:", StringComparison.Ordinal))
            {
                SetInternalWmiBrightness(clamped);
            }
            else if (deviceId.StartsWith("ddc:", StringComparison.Ordinal) &&
                     int.TryParse(deviceId[4..], out var monitorIndex))
            {
                SetExternalDdcBrightness(monitorIndex, clamped);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async Task AdjustAllDisplaysAsync(int deltaPercent, CancellationToken cancellationToken = default)
    {
        var displays = GetDisplays();
        foreach (var display in displays)
        {
            var current = _cachedLevels.TryGetValue(display.DeviceId, out var cached) ? cached : display.BrightnessPercent;
            await SetBrightnessAsync(display.DeviceId, current + deltaPercent, cancellationToken).ConfigureAwait(false);
        }
    }

    private void TryAddInternalWmiDisplays(List<DisplayBrightnessInfo> list)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness, InstanceName FROM WmiMonitorBrightness");
            var index = 0;
            foreach (ManagementObject obj in searcher.Get())
            {
                var level = Convert.ToInt32(obj["CurrentBrightness"]);
                var id = $"wmi:{index}";
                _cachedLevels[id] = level;
                list.Add(new DisplayBrightnessInfo(id, "内置显示器", level, IsInternalPanel: true, CommunicationMethod: "WMI", IsSupported: true));
                index++;
            }
        }
        catch
        {
        }
    }

    private static void SetInternalWmiBrightness(int percent)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject obj in searcher.Get())
            {
                obj.InvokeMethod("WmiSetBrightness", new object[] { 1u, (byte)percent });
            }
        }
        catch
        {
        }
    }

    private void TryAddExternalDdcDisplays(List<DisplayBrightnessInfo> list)
    {
        var hMonitors = EnumerateHMonitors();
        var ddcIndex = 0;
        foreach (var hMonitor in hMonitors)
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out var count) || count == 0)
            {
                continue;
            }

            var physicalMonitors = new PhysicalMonitor[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, physicalMonitors))
            {
                continue;
            }

            try
            {
                for (var i = 0; i < count; i++)
                {
                    var pm = physicalMonitors[i];
                    var id = $"ddc:{ddcIndex}";
                    var name = string.IsNullOrWhiteSpace(pm.szPhysicalMonitorDescription)
                        ? $"外接显示器 #{ddcIndex + 1}"
                        : pm.szPhysicalMonitorDescription.Trim();

                    if (GetVCPFeatureAndVCPFeatureReply(pm.hPhysicalMonitor, VcpCodeLuminance, out _, out var current, out var max) && max > 0)
                    {
                        var pct = (int)Math.Round(current * 100.0 / max);
                        _cachedLevels[id] = pct;
                        list.Add(new DisplayBrightnessInfo(id, name, pct, IsInternalPanel: false, CommunicationMethod: "DDC/CI", IsSupported: true));
                    }
                    else
                    {
                        list.Add(new DisplayBrightnessInfo(id, name, 100, IsInternalPanel: false, CommunicationMethod: "None (未启用 DDC/CI)", IsSupported: false));
                    }

                    ddcIndex++;
                }
            }
            finally
            {
                DestroyPhysicalMonitors(count, physicalMonitors);
            }
        }
    }

    private static void SetExternalDdcBrightness(int targetIndex, int percent)
    {
        var hMonitors = EnumerateHMonitors();
        var currentIndex = 0;
        foreach (var hMonitor in hMonitors)
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out var count) || count == 0)
            {
                continue;
            }

            var physicalMonitors = new PhysicalMonitor[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, physicalMonitors))
            {
                continue;
            }

            try
            {
                for (var i = 0; i < count; i++)
                {
                    if (currentIndex == targetIndex)
                    {
                        var pm = physicalMonitors[i];
                        uint max = 100;
                        if (GetVCPFeatureAndVCPFeatureReply(pm.hPhysicalMonitor, VcpCodeLuminance, out _, out _, out var queriedMax) && queriedMax > 0)
                        {
                            max = queriedMax;
                        }

                        var rawVal = (uint)Math.Round(percent * max / 100.0);
                        SetVCPFeature(pm.hPhysicalMonitor, VcpCodeLuminance, rawVal);
                        return;
                    }

                    currentIndex++;
                }
            }
            finally
            {
                DestroyPhysicalMonitors(count, physicalMonitors);
            }
        }
    }

    private static List<IntPtr> EnumerateHMonitors()
    {
        var handles = new List<IntPtr>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hMonitor, _, _, _) =>
        {
            handles.Add(hMonitor);
            return true;
        }, IntPtr.Zero);
        return handles;
    }

    public void Dispose()
    {
        foreach (var cts in _debounceMap.Values)
        {
            cts.Cancel();
            cts.Dispose();
        }

        _debounceMap.Clear();
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, IntPtr lprcMonitor, IntPtr dwData);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PhysicalMonitor[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, [In] PhysicalMonitor[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr hMonitor, byte bVCPCode, out uint pvct, out uint pdwCurrentValue, out uint pdwMaximumValue);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetVCPFeature(IntPtr hMonitor, byte bVCPCode, uint dwNewValue);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private static bool IsWorkstationLocked()
    {
        var desktop = OpenInputDesktop(0, false, 0x0100);
        if (desktop == IntPtr.Zero)
        {
            return true;
        }

        try
        {
            var length = 0u;
            GetUserObjectInformation(desktop, 2, IntPtr.Zero, 0, ref length);
            if (length == 0)
            {
                return false;
            }

            var buffer = Marshal.AllocHGlobal((int)length);
            try
            {
                if (!GetUserObjectInformation(desktop, 2, buffer, length, ref length))
                {
                    return false;
                }

                var name = Marshal.PtrToStringUni(buffer) ?? string.Empty;
                return name.Equals("Winlogon", StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            CloseDesktop(desktop);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint dwFlags, [MarshalAs(UnmanagedType.Bool)] bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseDesktop(IntPtr hDesktop);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetUserObjectInformation(IntPtr hObj, int nIndex, IntPtr pvInfo, uint nLength, ref uint lpnLengthNeeded);
}
