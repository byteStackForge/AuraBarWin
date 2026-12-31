using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using AuraBarWin.Core.Monitoring;
using LibreHardwareMonitor.Hardware;

namespace AuraBarWin.Native.Services;

public sealed class WindowsHardwareMonitorService : IDisposable
{
    private readonly object _sensorLock = new();
    private Computer? _computer;
    private bool _sensorDriverRequested;
    private bool _sensorDriverActive;
    private ulong _prevIdleTime;
    private ulong _prevKernelTime;
    private ulong _prevUserTime;
    private long _prevBytesSent;
    private long _prevBytesReceived;
    private DateTimeOffset _prevNetSampleUtc = DateTimeOffset.MinValue;
    private bool _cpuInitialized;

    public void SetSensorDriverEnabled(bool enabled)
    {
        lock (_sensorLock)
        {
            _sensorDriverRequested = enabled;
            if (!enabled)
            {
                CloseComputerLocked();
                return;
            }

            if (_computer is not null)
            {
                return;
            }

            try
            {
                var computer = new Computer
                {
                    IsCpuEnabled = true,
                    IsGpuEnabled = true,
                    IsMotherboardEnabled = true,
                    IsStorageEnabled = true,
                    IsMemoryEnabled = false,
                    IsNetworkEnabled = false,
                    IsControllerEnabled = false,
                };
                computer.Open();
                _computer = computer;
                _sensorDriverActive = true;
            }
            catch
            {
                CloseComputerLocked();
            }
        }
    }

    public HardwareSnapshot Sample(bool includePanelDetails)
    {
        var (uploadRate, downloadRate, localIp) = SampleNetwork();
        var cpuUsage = SampleCpuUsage();
        var memoryUsage = SampleMemoryUsage();
        var batteryPct = SampleBatteryPercent();

        double? gpuUsage = null;
        double? cpuTemp = null;
        double? gpuTemp = null;
        double? diskUsage = null;
        double? motherboardTemp = null;
        double? diskTemp = null;
        double? cpuFreqGHz = null;
        bool driverActive;

        lock (_sensorLock)
        {
            driverActive = _sensorDriverActive && _computer is not null;
            if (_computer is not null && _sensorDriverRequested)
            {
                ReadLibreHardwareSensors(
                    _computer,
                    ref gpuUsage,
                    ref cpuTemp,
                    ref gpuTemp,
                    ref diskUsage,
                    ref motherboardTemp,
                    ref diskTemp,
                    ref cpuFreqGHz);
            }
        }

        IReadOnlyList<TopProcessSample> topProcesses = includePanelDetails
            ? SampleTopMemoryProcesses(5)
            : [];

        return new HardwareSnapshot
        {
            UploadBytesPerSec = uploadRate,
            DownloadBytesPerSec = downloadRate,
            CpuUsagePercent = cpuUsage,
            GpuUsagePercent = gpuUsage,
            CpuTemperatureC = cpuTemp,
            GpuTemperatureC = gpuTemp,
            MemoryUsagePercent = memoryUsage,
            DiskUsagePercent = diskUsage,
            MotherboardTemperatureC = motherboardTemp,
            DiskTemperatureC = diskTemp,
            CpuFrequencyGHz = cpuFreqGHz,
            BatteryPercent = batteryPct,
            LocalIpAddress = localIp,
            SensorDriverActive = driverActive,
            TopProcesses = topProcesses,
        };
    }

    private static void ReadLibreHardwareSensors(
        Computer computer,
        ref double? gpuUsage,
        ref double? cpuTemp,
        ref double? gpuTemp,
        ref double? diskUsage,
        ref double? motherboardTemp,
        ref double? diskTemp,
        ref double? cpuFreqGHz)
    {
        var cpuClockSumMHz = 0.0;
        var cpuClockCount = 0;

        try
        {
            foreach (var hardware in computer.Hardware)
            {
                hardware.Update();
                foreach (var sub in hardware.SubHardware)
                {
                    sub.Update();
                }

                switch (hardware.HardwareType)
                {
                    case HardwareType.Cpu:
                        foreach (var sensor in hardware.Sensors)
                        {
                            if (!sensor.Value.HasValue)
                            {
                                continue;
                            }

                            if (sensor.SensorType == SensorType.Temperature &&
                                (cpuTemp is null || sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) || sensor.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase)))
                            {
                                cpuTemp = sensor.Value.Value;
                            }
                            else if (sensor.SensorType == SensorType.Clock &&
                                     sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                            {
                                cpuClockSumMHz += sensor.Value.Value;
                                cpuClockCount++;
                            }
                        }

                        break;

                    case HardwareType.GpuNvidia:
                    case HardwareType.GpuAmd:
                    case HardwareType.GpuIntel:
                        foreach (var sensor in hardware.Sensors)
                        {
                            if (!sensor.Value.HasValue)
                            {
                                continue;
                            }

                            if (sensor.SensorType == SensorType.Load &&
                                sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                            {
                                gpuUsage = sensor.Value.Value;
                            }
                            else if (sensor.SensorType == SensorType.Temperature &&
                                     (gpuTemp is null || sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase)))
                            {
                                gpuTemp = sensor.Value.Value;
                            }
                        }

                        break;

                    case HardwareType.Motherboard:
                        foreach (var sub in hardware.SubHardware)
                        {
                            foreach (var sensor in sub.Sensors)
                            {
                                if (sensor.SensorType == SensorType.Temperature &&
                                    sensor.Value.HasValue &&
                                    sensor.Value.Value > 0 &&
                                    sensor.Value.Value < 110 &&
                                    motherboardTemp is null)
                                {
                                    motherboardTemp = sensor.Value.Value;
                                }
                            }
                        }

                        break;

                    case HardwareType.Storage:
                        foreach (var sensor in hardware.Sensors)
                        {
                            if (!sensor.Value.HasValue)
                            {
                                continue;
                            }

                            if (sensor.SensorType == SensorType.Temperature && diskTemp is null)
                            {
                                diskTemp = sensor.Value.Value;
                            }
                            else if (sensor.SensorType == SensorType.Load &&
                                     sensor.Name.Contains("Total Activity", StringComparison.OrdinalIgnoreCase))
                            {
                                diskUsage = Math.Max(diskUsage ?? 0, sensor.Value.Value);
                            }
                        }

                        break;
                }
            }

            if (cpuClockCount > 0)
            {
                cpuFreqGHz = (cpuClockSumMHz / cpuClockCount) / 1000.0;
            }
        }
        catch
        {
        }
    }

    private (double UploadRate, double DownloadRate, string LocalIp) SampleNetwork()
    {
        long sent = 0;
        long received = 0;
        var localIp = "--";

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var stats = nic.GetIPv4Statistics();
                sent += stats.BytesSent;
                received += stats.BytesReceived;

                if (localIp == "--")
                {
                    var ipv4 = nic.GetIPProperties().UnicastAddresses
                        .FirstOrDefault(addr => addr.Address.AddressFamily == AddressFamily.InterNetwork);
                    if (ipv4 is not null)
                    {
                        localIp = ipv4.Address.ToString();
                    }
                }
            }
        }
        catch
        {
        }

        var now = DateTimeOffset.UtcNow;
        if (_prevNetSampleUtc == DateTimeOffset.MinValue)
        {
            _prevNetSampleUtc = now;
            _prevBytesSent = sent;
            _prevBytesReceived = received;
            return (0, 0, localIp);
        }

        var seconds = Math.Max(0.2, (now - _prevNetSampleUtc).TotalSeconds);
        var up = Math.Max(0, (sent - _prevBytesSent) / seconds);
        var down = Math.Max(0, (received - _prevBytesReceived) / seconds);
        _prevNetSampleUtc = now;
        _prevBytesSent = sent;
        _prevBytesReceived = received;
        return (up, down, localIp);
    }

    private double SampleCpuUsage()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return 0;
        }

        var idleVal = FileTimeToUInt64(idle);
        var kernelVal = FileTimeToUInt64(kernel);
        var userVal = FileTimeToUInt64(user);

        if (!_cpuInitialized)
        {
            _cpuInitialized = true;
            _prevIdleTime = idleVal;
            _prevKernelTime = kernelVal;
            _prevUserTime = userVal;
            return 0;
        }

        var idleDelta = idleVal - _prevIdleTime;
        var totalDelta = (kernelVal - _prevKernelTime) + (userVal - _prevUserTime);
        _prevIdleTime = idleVal;
        _prevKernelTime = kernelVal;
        _prevUserTime = userVal;

        if (totalDelta == 0)
        {
            return 0;
        }

        return Math.Clamp((1.0 - (double)idleDelta / totalDelta) * 100.0, 0, 100);
    }

    private static double SampleMemoryUsage()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? status.MemoryLoad : 0;
    }

    private static double? SampleBatteryPercent()
    {
        if (!GetSystemPowerStatus(out var powerStatus) || powerStatus.BatteryLifePercent > 100)
        {
            return null;
        }

        return powerStatus.BatteryLifePercent;
    }

    private static IReadOnlyList<TopProcessSample> SampleTopMemoryProcesses(int count)
    {
        var list = new List<TopProcessSample>();
        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    var memMb = proc.WorkingSet64 / (1024.0 * 1024.0);
                    list.Add(new TopProcessSample(proc.Id, proc.ProcessName, 0, memMb));
                }
                catch
                {
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch
        {
        }

        return list.OrderByDescending(item => item.MemoryMb).Take(count).ToList();
    }

    private void CloseComputerLocked()
    {
        _sensorDriverActive = false;
        if (_computer is null)
        {
            return;
        }

        try
        {
            _computer.Close();
        }
        catch
        {
        }
        finally
        {
            _computer = null;
        }
    }

    public void Dispose()
    {
        lock (_sensorLock)
        {
            CloseComputerLocked();
        }
    }

    private static ulong FileTimeToUInt64(System.Runtime.InteropServices.ComTypes.FILETIME ft) =>
        ((ulong)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(
        out System.Runtime.InteropServices.ComTypes.FILETIME idleTime,
        out System.Runtime.InteropServices.ComTypes.FILETIME kernelTime,
        out System.Runtime.InteropServices.ComTypes.FILETIME userTime);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus lpSystemPowerStatus);
}
