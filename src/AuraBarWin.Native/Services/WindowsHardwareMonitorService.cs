using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using LibreHardwareMonitor.Hardware;
using NAudio.CoreAudioApi;

namespace AuraBarWin.Native.Services;

public sealed class WindowsHardwareMonitorService : IDisposable
{
    private readonly object _sensorLock = new();
    private Computer? _computer;
    private bool _sensorDriverRequested;
    private bool _sensorDriverActive;
    private DateTimeOffset _sensorRetryNotBeforeUtc = DateTimeOffset.MinValue;
    private string _sensorStatusMessage = "硬件传感器尚未初始化。";
    private TaskbarMonitorBarSettings _monitorSettings = new();
    private ulong _prevIdleTime;
    private ulong _prevKernelTime;
    private ulong _prevUserTime;
    private long _prevBytesSent;
    private long _prevBytesReceived;
    private DateTimeOffset _prevNetSampleUtc = DateTimeOffset.MinValue;
    private bool _cpuInitialized;
    private readonly WindowsCpuFrequency _cpuFrequency = new();
    private readonly PdhCounter _cpuUtilityCounter = new(@"\Processor Information(_Total)\% Processor Utility");
    private readonly PdhCounter _cpuTimeCounter = new(@"\Processor Information(_Total)\% Processor Time");
    private readonly PdhCounter _diskActivityCounter = new(@"\PhysicalDisk(_Total)\% Disk Time");
    private DateTime _trafficDay = DateTime.Today;
    private double _todayUploadBytes;
    private double _todayDownloadBytes;
    private DateTimeOffset _lastBluetoothSampleUtc = DateTimeOffset.MinValue;
    private IReadOnlyList<BluetoothBatterySample> _cachedBluetoothDevices = [];

    public void Configure(TaskbarMonitorBarSettings settings)
    {
        lock (_sensorLock)
        {
            var hardwareGroupsChanged =
                _monitorSettings.MonitorCpu != settings.MonitorCpu ||
                _monitorSettings.MonitorGpu != settings.MonitorGpu ||
                _monitorSettings.MonitorStorage != settings.MonitorStorage ||
                _monitorSettings.MonitorMotherboard != settings.MonitorMotherboard;

            _monitorSettings = settings;
            if (hardwareGroupsChanged && _sensorDriverRequested)
            {
                CloseComputerLocked();
                OpenComputerLocked();
            }
        }
    }

    public void SetSensorDriverEnabled(bool enabled)
    {
        lock (_sensorLock)
        {
            _sensorDriverRequested = enabled;
            if (!enabled)
            {
                CloseComputerLocked();
                _sensorStatusMessage = "硬件传感器已停用。";
                return;
            }

            if (_computer is not null)
            {
                return;
            }

            OpenComputerLocked();
        }
    }

    private void OpenComputerLocked()
    {
        _sensorStatusMessage = "正在初始化硬件传感器...";
        try
        {
            var computer = new Computer
            {
                IsCpuEnabled = _monitorSettings.MonitorCpu,
                IsGpuEnabled = _monitorSettings.MonitorGpu,
                IsMotherboardEnabled = _monitorSettings.MonitorMotherboard,
                IsStorageEnabled = _monitorSettings.MonitorStorage,
                IsMemoryEnabled = false,
                IsNetworkEnabled = false,
                IsControllerEnabled = _monitorSettings.MonitorMotherboard,
            };
            _computer = computer;
            computer.Open();
            _sensorDriverActive = true;
            _sensorStatusMessage = "硬件传感器已连接，正在等待首次采样。";
        }
        catch (Exception ex)
        {
            CloseComputerLocked();
            _sensorRetryNotBeforeUtc = DateTimeOffset.UtcNow.AddSeconds(5);
            _sensorStatusMessage = $"硬件传感器初始化失败：{ex.Message}";
        }
    }

    public HardwareSnapshot Sample(bool includePanelDetails)
    {
        var (uploadRate, downloadRate, localIp) = SampleNetwork();
        var cpuUsage = SampleCpuUsage(_monitorSettings.CpuUsageMethod);
        var (memoryUsage, totalMemory, usedMemory, availableMemory) = SampleMemoryUsage();
        var batteryPct = SampleBatteryPercent();
        var (systemVolumePercent, systemVolumeMuted) = SampleSystemVolume();
        var bluetoothDevices = SampleBluetoothDevices();
        var pdhCpuFrequency = _cpuFrequency.GetFrequencyGHz();

        double? gpuUsage = null;
        double? hardwareCpuUsage = null;
        double? cpuTemp = null;
        double? gpuTemp = null;
        double? diskUsage = null;
        double? motherboardTemp = null;
        double? diskTemp = null;
        double? cpuFreqGHz = pdhCpuFrequency;
        bool driverActive;
        string sensorStatus;
        var availableDisks = new List<string>();
        var availableCpuSensors = new List<string>();
        var sensorReadErrors = new List<string>();
        var availableNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces()
            .Select(item => item.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(item => item)
            .ToList();

        lock (_sensorLock)
        {
            if (_sensorDriverRequested && _computer is null && DateTimeOffset.UtcNow >= _sensorRetryNotBeforeUtc)
            {
                OpenComputerLocked();
            }

            driverActive = _sensorDriverActive && _computer is not null;
            if (_computer is not null && _sensorDriverRequested)
            {
                ReadLibreHardwareSensors(
                    _computer,
                    _monitorSettings.PreferredDiskName,
                    _monitorSettings.PreferredCpuTempSensor,
                    availableDisks,
                    availableCpuSensors,
                    ref hardwareCpuUsage,
                    ref gpuUsage,
                    ref cpuTemp,
                    ref gpuTemp,
                    ref diskUsage,
                    ref motherboardTemp,
                    ref diskTemp,
                    ref cpuFreqGHz,
                    sensorReadErrors);

                _sensorStatusMessage = sensorReadErrors.Count > 0
                    ? $"部分传感器读取失败：{string.Join("；", sensorReadErrors.Distinct().Take(2))}"
                    : availableCpuSensors.Count == 0 && availableDisks.Count == 0
                        ? "传感器服务已启动，但尚未发现 CPU 温度或硬盘传感器。"
                        : $"传感器读取正常：{availableCpuSensors.Distinct().Count()} 项 CPU 温度，{availableDisks.Distinct().Count()} 个硬盘。";
            }

            sensorStatus = _sensorStatusMessage;
        }

        if (_monitorSettings.CpuUsageMethod == CpuUsageAcquireMethod.HardwareMonitor && hardwareCpuUsage.HasValue)
        {
            cpuUsage = hardwareCpuUsage.Value;
        }

        if (!diskUsage.HasValue && _diskActivityCounter.TryGetValue(out var pdhDiskUsage))
        {
            diskUsage = Math.Clamp(pdhDiskUsage, 0, 100);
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
            TotalMemoryBytes = totalMemory,
            MemoryUsedBytes = usedMemory,
            MemoryAvailableBytes = availableMemory,
            DiskUsagePercent = diskUsage,
            MotherboardTemperatureC = motherboardTemp,
            DiskTemperatureC = diskTemp,
            CpuFrequencyGHz = cpuFreqGHz,
            BatteryPercent = batteryPct,
            SystemVolumePercent = systemVolumePercent,
            SystemVolumeMuted = systemVolumeMuted,
            BluetoothDevices = bluetoothDevices,
            TodayUploadBytes = _todayUploadBytes,
            TodayDownloadBytes = _todayDownloadBytes,
            LocalIpAddress = localIp,
            SensorDriverActive = driverActive,
            SensorStatusMessage = sensorStatus,
            TopProcesses = topProcesses,
            AvailableDisks = availableDisks,
            AvailableCpuTempSensors = availableCpuSensors,
            AvailableNetworkInterfaces = availableNetworkInterfaces,
        };
    }

    public void RestoreTodayTraffic(string? date, double uploadBytes, double downloadBytes)
    {
        if (DateTime.TryParse(date, out var parsed) && parsed.Date == DateTime.Today)
        {
            _todayUploadBytes = Math.Max(0, uploadBytes);
            _todayDownloadBytes = Math.Max(0, downloadBytes);
        }
    }

    private static void ReadLibreHardwareSensors(
        Computer computer,
        string preferredDiskName,
        string preferredCpuSensor,
        List<string> availableDisks,
        List<string> availableCpuSensors,
        ref double? cpuUsage,
        ref double? gpuUsage,
        ref double? cpuTemp,
        ref double? gpuTemp,
        ref double? diskUsage,
        ref double? motherboardTemp,
        ref double? diskTemp,
        ref double? cpuFreqGHz,
        List<string> readErrors)
    {
        var cpuClockSumMHz = 0.0;
        var cpuClockCount = 0;
        var cpuTempCandidates = new List<(string Name, double Value)>();
        var hasPreferredDisk = computer.Hardware.Any(hardware =>
            hardware.HardwareType == HardwareType.Storage &&
            !string.IsNullOrWhiteSpace(preferredDiskName) &&
            hardware.Name.Contains(preferredDiskName, StringComparison.OrdinalIgnoreCase));

        foreach (var hardware in computer.Hardware)
        {
            if (hardware.HardwareType == HardwareType.Storage &&
                !availableDisks.Contains(hardware.Name, StringComparer.OrdinalIgnoreCase))
            {
                availableDisks.Add(hardware.Name);
            }

            try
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
                            if (sensor.SensorType == SensorType.Temperature)
                            {
                                availableCpuSensors.Add(sensor.Name);
                                if (sensor.Value.HasValue && sensor.Value.Value > 0 && sensor.Value.Value < 120)
                                {
                                    cpuTempCandidates.Add((sensor.Name, sensor.Value.Value));
                                }

                                continue;
                            }

                            if (!sensor.Value.HasValue)
                            {
                                continue;
                            }

                            if (sensor.SensorType == SensorType.Load &&
                                     (cpuUsage is null || sensor.Name.Contains("Total", StringComparison.OrdinalIgnoreCase)))
                            {
                                cpuUsage = sensor.Value.Value;
                            }
                            else if (sensor.SensorType == SensorType.Clock &&
                                     sensor.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                            {
                                cpuClockSumMHz += sensor.Value.Value;
                                cpuClockCount++;
                            }
                        }

                        if (cpuTempCandidates.Count > 0)
                        {
                            var exact = cpuTempCandidates.FirstOrDefault(item =>
                                !string.IsNullOrWhiteSpace(preferredCpuSensor) &&
                                item.Name.Contains(preferredCpuSensor, StringComparison.OrdinalIgnoreCase));
                            if (!string.IsNullOrEmpty(exact.Name))
                            {
                                cpuTemp = exact.Value;
                            }
                            else
                            {
                                var preferred = cpuTempCandidates.FirstOrDefault(item =>
                                    item.Name.Contains("Average", StringComparison.OrdinalIgnoreCase) ||
                                    item.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                                    item.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase));
                                cpuTemp = !string.IsNullOrEmpty(preferred.Name) ? preferred.Value : cpuTempCandidates[0].Value;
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
                        foreach (var sensor in hardware.Sensors)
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
                        var isFirstDisk = availableDisks.Count > 0 &&
                                          hardware.Name.Equals(availableDisks[0], StringComparison.OrdinalIgnoreCase);
                        var isPreferredDisk = !string.IsNullOrWhiteSpace(preferredDiskName) &&
                                              hardware.Name.Contains(preferredDiskName, StringComparison.OrdinalIgnoreCase);
                        var useDisk = isPreferredDisk || (!hasPreferredDisk && isFirstDisk);
                        foreach (var sensor in hardware.Sensors)
                        {
                            if (!sensor.Value.HasValue)
                            {
                                continue;
                            }

                            if (sensor.SensorType == SensorType.Temperature && useDisk)
                            {
                                diskTemp = sensor.Value.Value;
                            }
                            else if (sensor.SensorType == SensorType.Load &&
                                     sensor.Name.Contains("Total Activity", StringComparison.OrdinalIgnoreCase) &&
                                     useDisk)
                            {
                                diskUsage = sensor.Value.Value;
                            }
                        }

                        break;
                }
            }
            catch (Exception ex)
            {
                readErrors.Add($"{hardware.Name}: {ex.Message}");
            }
        }

        if (!cpuFreqGHz.HasValue && cpuClockCount > 0)
        {
            cpuFreqGHz = (cpuClockSumMHz / cpuClockCount) / 1000.0;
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

                if (!_monitorSettings.MonitorAllNetworkInterfaces &&
                    !_monitorSettings.SelectedNetworkInterfaceNames.Contains(nic.Name) &&
                    !_monitorSettings.SelectedNetworkInterfaceNames.Contains(nic.Description))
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
        if (_trafficDay != DateTime.Today)
        {
            _trafficDay = DateTime.Today;
            _todayUploadBytes = 0;
            _todayDownloadBytes = 0;
        }

        if (_prevNetSampleUtc == DateTimeOffset.MinValue)
        {
            _prevNetSampleUtc = now;
            _prevBytesSent = sent;
            _prevBytesReceived = received;
            return (0, 0, localIp);
        }

        var seconds = Math.Max(0.2, (now - _prevNetSampleUtc).TotalSeconds);
        var sentDelta = Math.Max(0, sent - _prevBytesSent);
        var receivedDelta = Math.Max(0, received - _prevBytesReceived);
        var up = sentDelta / seconds;
        var down = receivedDelta / seconds;
        _todayUploadBytes += sentDelta;
        _todayDownloadBytes += receivedDelta;
        _prevNetSampleUtc = now;
        _prevBytesSent = sent;
        _prevBytesReceived = received;
        return (up, down, localIp);
    }

    private double SampleCpuUsage(CpuUsageAcquireMethod method)
    {
        if (method != CpuUsageAcquireMethod.SystemTimes)
        {
            if (_cpuUtilityCounter.TryGetValue(out var utility) ||
                _cpuTimeCounter.TryGetValue(out utility))
            {
                return Math.Clamp(utility, 0, 100);
            }
        }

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

    private static (double UsagePercent, double TotalBytes, double UsedBytes, double AvailableBytes) SampleMemoryUsage()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
        {
            return (0, 0, 0, 0);
        }

        var used = status.TotalPhys - status.AvailPhys;
        return (status.MemoryLoad, status.TotalPhys, used, status.AvailPhys);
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
        _cpuFrequency.Dispose();
        _cpuUtilityCounter.Dispose();
        _cpuTimeCounter.Dispose();
        _diskActivityCounter.Dispose();
        lock (_sensorLock)
        {
            CloseComputerLocked();
        }
    }

    private static ulong FileTimeToUInt64(System.Runtime.InteropServices.ComTypes.FILETIME ft) =>
        ((ulong)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;

    private static (double? VolumePercent, bool Muted) SampleSystemVolume()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var endpoint = device.AudioEndpointVolume;
            return (Math.Round(Math.Clamp(endpoint.MasterVolumeLevelScalar * 100.0, 0.0, 100.0)), endpoint.Mute);
        }
        catch
        {
            return (null, false);
        }
    }

    private IReadOnlyList<BluetoothBatterySample> SampleBluetoothDevices()
    {
        var now = DateTimeOffset.UtcNow;
        if ((now - _lastBluetoothSampleUtc).TotalSeconds < 5)
        {
            return _cachedBluetoothDevices;
        }

        _lastBluetoothSampleUtc = now;
        _cachedBluetoothDevices = BluetoothBatteryReader.ReadPresentDevices();
        return _cachedBluetoothDevices;
    }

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
