using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using AuraBarWin.Core.Brightness;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace AuraBarWin.Native.Services;

public sealed class WindowsDisplayBrightnessService : IDisposable
{
    private const byte VcpCodeBrightnessDefault = 0x10;
    private const byte VcpCodeContrast = 0x12;
    private const byte VcpCodeInputSource = 0x60;
    private const byte VcpCodeAudioVolume = 0x62;
    private const byte VcpCodePowerMode = 0xD6;

    private const int HwndBroadcast = 0xFFFF;
    private const uint WmSysCommand = 0x0112;
    private const int ScMonitorPower = 0xF170;

    private const uint IoctlVideoQueryDisplayBrightness = 0x00230498;
    private const uint IoctlVideoSetDisplayBrightness = 0x0023049C;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;

    private sealed record PendingWrite(string MonitorKey, byte VcpCode, int Value, bool IsInternal, bool UseHighLevelBrightness);

    private readonly object _monitorsSync = new();
    private readonly object _vcpIoSync = new();
    private readonly ConcurrentDictionary<string, int> _cachedBrightness = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _cachedContrast = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _cachedVolume = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, PendingWrite> _pendingWrites = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _writeSignal = new(0);
    private readonly CancellationTokenSource _workerCts = new();
    private readonly Task _writeWorkerTask;

    private DisplayBrightnessSettings _settings = new();
    private List<DisplayMonitorInfo> _monitors = [];
    private bool _disposed;

    public event Action<IReadOnlyList<DisplayMonitorInfo>>? DisplaysUpdated;
    public event Action<string, string, int>? BrightnessChanged;

    public WindowsDisplayBrightnessService()
    {
        _writeWorkerTask = Task.Run(ProcessWriteQueueAsync);
    }

    public void Configure(DisplayBrightnessSettings settings)
    {
        _settings = settings;
        foreach (var cfg in settings.Monitors)
        {
            if (!string.IsNullOrWhiteSpace(cfg.MonitorKey) && !_cachedBrightness.ContainsKey(cfg.MonitorKey))
            {
                _cachedBrightness[cfg.MonitorKey] = Math.Clamp(cfg.LastKnownBrightness, 0, 100);
            }
        }
    }

    public IReadOnlyList<DisplayMonitorInfo> GetCachedDisplays(bool includeHidden = false)
    {
        lock (_monitorsSync)
        {
            return ApplyDisplayOrderingAndVisibility(_monitors, includeHidden);
        }
    }

    public Task<IReadOnlyList<DisplayMonitorInfo>> RefreshDisplaysAsync(bool readCapabilities = true, CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<DisplayMonitorInfo>>(() =>
        {
            var discovered = EnumerateDisplaysInternal(readCapabilities);
            lock (_monitorsSync)
            {
                _monitors = discovered;
            }

            var visible = ApplyDisplayOrderingAndVisibility(discovered, includeHidden: false);
            DisplaysUpdated?.Invoke(visible);
            return discovered;
        }, cancellationToken);
    }

    public int SetBrightness(string monitorKey, int percent, bool notifyOsd = false)
    {
        var clamped = BrightnessValueMapper.ClampPercent(percent);
        var monitor = FindMonitor(monitorKey);
        if (monitor is null)
        {
            return clamped;
        }

        _cachedBrightness[monitor.MonitorKey] = clamped;
        UpdateCachedMonitorRecord(monitor.MonitorKey, m => m with { BrightnessPercent = clamped });

        var perMonitor = FindMonitorConfig(monitor.MonitorKey);
        var brightnessVcp = BrightnessValueMapper.ParseVcpCodeOrDefault(perMonitor?.BrightnessVcpCodeHex, VcpCodeBrightnessDefault);
        var useHighLevel = !monitor.IsInternalPanel && brightnessVcp == VcpCodeBrightnessDefault && !_settings.UseLegacyDdcDetection;
        EnqueueWrite(new PendingWrite(monitor.MonitorKey, brightnessVcp, clamped, monitor.IsInternalPanel, useHighLevel));

        if (perMonitor is not null && monitor.SupportsDdcCi)
        {
            if (perMonitor.ContrastEnabled && perMonitor.ContrastLinkedToBrightness)
            {
                var mappedContrast = BrightnessValueMapper.MapBrightnessToRange(clamped, perMonitor.ContrastMin, perMonitor.ContrastMax);
                SetContrast(monitor.MonitorKey, mappedContrast);
            }

            if (perMonitor.VolumeEnabled && perMonitor.VolumeLinkedToBrightness)
            {
                var mappedVolume = BrightnessValueMapper.MapBrightnessToRange(clamped, perMonitor.VolumeMin, perMonitor.VolumeMax);
                SetVolume(monitor.MonitorKey, mappedVolume);
            }
        }

        if (notifyOsd)
        {
            BrightnessChanged?.Invoke(monitor.MonitorKey, ResolveDisplayName(monitor), clamped);
        }

        return clamped;
    }

    public int AdjustBrightness(string monitorKey, int delta, bool notifyOsd = true)
    {
        var current = GetCurrentBrightness(monitorKey);
        return SetBrightness(monitorKey, current + delta, notifyOsd);
    }

    public IReadOnlyList<(string MonitorKey, string DisplayName, int NewValue)> AdjustAllDisplays(int delta, bool notifyOsd = true)
    {
        var displays = GetCachedDisplays(includeHidden: false);
        var results = new List<(string, string, int)>(displays.Count);
        foreach (var display in displays)
        {
            var updated = AdjustBrightness(display.MonitorKey, delta, notifyOsd: false);
            results.Add((display.MonitorKey, ResolveDisplayName(display), updated));
        }

        if (notifyOsd && results.Count > 0)
        {
            var first = results[0];
            var label = results.Count == 1 ? first.Item2 : $"所有显示器 ({results.Count})";
            BrightnessChanged?.Invoke(first.Item1, label, first.Item3);
        }

        return results;
    }

    public void SetContrast(string monitorKey, int percent)
    {
        var clamped = BrightnessValueMapper.ClampPercent(percent);
        var monitor = FindMonitor(monitorKey);
        if (monitor is null || !monitor.SupportsDdcCi)
        {
            return;
        }

        _cachedContrast[monitor.MonitorKey] = clamped;
        UpdateCachedMonitorRecord(monitor.MonitorKey, m => m with { ContrastPercent = clamped });
        EnqueueWrite(new PendingWrite(monitor.MonitorKey, VcpCodeContrast, clamped, IsInternal: false, UseHighLevelBrightness: false));
    }

    public void SetVolume(string monitorKey, int percent)
    {
        var clamped = BrightnessValueMapper.ClampPercent(percent);
        var monitor = FindMonitor(monitorKey);
        if (monitor is null || !monitor.SupportsDdcCi)
        {
            return;
        }

        _cachedVolume[monitor.MonitorKey] = clamped;
        UpdateCachedMonitorRecord(monitor.MonitorKey, m => m with { VolumePercent = clamped });
        EnqueueWrite(new PendingWrite(monitor.MonitorKey, VcpCodeAudioVolume, clamped, IsInternal: false, UseHighLevelBrightness: false));
    }

    public void SetInputSource(string monitorKey, byte vcpInputValue)
    {
        var monitor = FindMonitor(monitorKey);
        if (monitor is null || !monitor.SupportsDdcCi)
        {
            return;
        }

        UpdateCachedMonitorRecord(monitor.MonitorKey, m => m with { CurrentInputSource = vcpInputValue });
        EnqueueWrite(new PendingWrite(monitor.MonitorKey, VcpCodeInputSource, vcpInputValue, IsInternal: false, UseHighLevelBrightness: false));
    }

    public void SetCustomVcp(string monitorKey, byte vcpCode, int value)
    {
        var monitor = FindMonitor(monitorKey);
        if (monitor is null || !monitor.SupportsDdcCi)
        {
            return;
        }

        EnqueueWrite(new PendingWrite(monitor.MonitorKey, vcpCode, Math.Clamp(value, 0, 65535), IsInternal: false, UseHighLevelBrightness: false));
    }

    public void TurnOffDisplays(DisplayPowerOffBehavior behavior, string? targetMonitorKey = null)
    {
        if (behavior == DisplayPowerOffBehavior.SoftwareSignal)
        {
            PostMessage((IntPtr)HwndBroadcast, WmSysCommand, (IntPtr)ScMonitorPower, (IntPtr)2);
            return;
        }

        var vcpPowerValue = behavior == DisplayPowerOffBehavior.HardwareStandby ? 0x04 : 0x05;
        var targets = string.IsNullOrWhiteSpace(targetMonitorKey)
            ? GetCachedDisplays(includeHidden: false)
            : GetCachedDisplays(includeHidden: true).Where(m => string.Equals(m.MonitorKey, targetMonitorKey, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var target in targets)
        {
            if (target.SupportsDdcCi)
            {
                EnqueueWrite(new PendingWrite(target.MonitorKey, VcpCodePowerMode, vcpPowerValue, IsInternal: false, UseHighLevelBrightness: false));
            }
        }
    }

    public void ApplyKnownBrightnessToAll()
    {
        if (!_settings.Enabled || !_settings.AutoApplyBrightnessOnHardwareChange)
        {
            return;
        }

        foreach (var monitor in GetCachedDisplays(includeHidden: false))
        {
            var cfg = FindMonitorConfig(monitor.MonitorKey);
            if (cfg?.SkipAutoApply == true)
            {
                continue;
            }

            if (_cachedBrightness.TryGetValue(monitor.MonitorKey, out var level))
            {
                SetBrightness(monitor.MonitorKey, level, notifyOsd: false);
            }
        }
    }

    public int GetCurrentBrightness(string monitorKey)
    {
        if (_cachedBrightness.TryGetValue(monitorKey, out var cached))
        {
            return cached;
        }

        return FindMonitor(monitorKey)?.BrightnessPercent ?? 100;
    }

    public int GetCurrentContrast(string monitorKey)
    {
        if (_cachedContrast.TryGetValue(monitorKey, out var cached))
        {
            return cached;
        }

        return FindMonitor(monitorKey)?.ContrastPercent ?? 50;
    }

    public int GetCurrentVolume(string monitorKey)
    {
        if (_cachedVolume.TryGetValue(monitorKey, out var cached))
        {
            return cached;
        }

        return FindMonitor(monitorKey)?.VolumePercent ?? 50;
    }

    public string ResolveDisplayName(DisplayMonitorInfo monitor)
    {
        var cfg = FindMonitorConfig(monitor.MonitorKey);
        if (!string.IsNullOrWhiteSpace(cfg?.CustomName))
        {
            return cfg.CustomName;
        }

        return string.IsNullOrWhiteSpace(monitor.FriendlyName) ? monitor.DeviceName : monitor.FriendlyName;
    }

    public static double GetSystemIdleSeconds()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info))
        {
            return 0;
        }

        var idleMs = unchecked((uint)Environment.TickCount - info.Time);
        return idleMs / 1000.0;
    }

    public static bool IsAnyAudioSessionPlaying()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var sessions = device.AudioSessionManager.Sessions;
            for (var i = 0; i < sessions.Count; i++)
            {
                if (sessions[i].State == AudioSessionState.AudioSessionStateActive)
                {
                    return true;
                }
            }
        }
        catch
        {
        }

        return false;
    }

    private void EnqueueWrite(PendingWrite write)
    {
        var key = $"{write.MonitorKey}|0x{write.VcpCode:X2}";
        _pendingWrites[key] = write;
        _writeSignal.Release();
    }

    private async Task ProcessWriteQueueAsync()
    {
        var token = _workerCts.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                await _writeSignal.WaitAsync(token).ConfigureAwait(false);
                await Task.Delay(35, token).ConfigureAwait(false);

                while (_writeSignal.CurrentCount > 0)
                {
                    _writeSignal.Wait(0, token);
                }

                var keys = _pendingWrites.Keys.ToList();
                foreach (var key in keys)
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    if (_pendingWrites.TryRemove(key, out var write))
                    {
                        ExecuteWrite(write);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void ExecuteWrite(PendingWrite write)
    {
        lock (_vcpIoSync)
        {
            if (write.IsInternal)
            {
                TrySetInternalLcdBrightness((byte)Math.Clamp(write.Value, 0, 100));
                return;
            }

            var monitor = FindMonitor(write.MonitorKey);
            if (monitor is null)
            {
                return;
            }

            WithPhysicalMonitor(monitor.DeviceName, handle =>
            {
                if (write.UseHighLevelBrightness && write.VcpCode == VcpCodeBrightnessDefault)
                {
                    if (GetMonitorBrightness(handle, out var minB, out _, out var maxB) && maxB > minB)
                    {
                        var scaled = (uint)Math.Round(minB + (maxB - minB) * (Math.Clamp(write.Value, 0, 100) / 100.0));
                        if (SetMonitorBrightness(handle, scaled))
                        {
                            return;
                        }
                    }
                }

                var targetValue = (uint)Math.Clamp(write.Value, 0, 65535);
                if (write.VcpCode is VcpCodeBrightnessDefault or VcpCodeContrast or VcpCodeAudioVolume)
                {
                    if (GetVCPFeatureAndVCPFeatureReply(handle, write.VcpCode, out _, out _, out var maxVal) && maxVal > 0 && maxVal != 100)
                    {
                        targetValue = (uint)Math.Round(maxVal * (Math.Clamp(write.Value, 0, 100) / 100.0));
                    }
                }

                _ = SetVCPFeature(handle, write.VcpCode, targetValue);
            });
        }
    }

    private List<DisplayMonitorInfo> EnumerateDisplaysInternal(bool readCapabilities)
    {
        var result = new List<DisplayMonitorInfo>();
        var friendlyNames = QueryFriendlyMonitorNames();
        var adapterDescriptions = QueryAdapterDescriptions();

        if (_settings.EnableDdcCiDisplays)
        {
            var hMonitors = EnumerateHMonitors();
            foreach (var hMonitor in hMonitors)
            {
                var monitorInfo = new MonitorInfoEx { Size = (uint)Marshal.SizeOf<MonitorInfoEx>() };
                if (!GetMonitorInfo(hMonitor, ref monitorInfo))
                {
                    continue;
                }

                var gdiDevice = monitorInfo.DeviceName;
                adapterDescriptions.TryGetValue(gdiDevice, out var adapterDesc);
                friendlyNames.TryGetValue(gdiDevice, out var friendlyName);
                adapterDesc ??= string.Empty;
                friendlyName ??= string.Empty;

                var isVirtual = VirtualDisplayFilter.IsLikelyVirtualDisplay(friendlyName, adapterDesc, gdiDevice);
                if (_settings.IgnoreVirtualDisplays && isVirtual)
                {
                    continue;
                }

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
                    for (var idx = 0; idx < count; idx++)
                    {
                        var phys = physicalMonitors[idx];
                        var physDesc = phys.Description?.Trim() ?? string.Empty;
                        var effectiveName = !string.IsNullOrWhiteSpace(friendlyName)
                            ? friendlyName
                            : (!string.IsNullOrWhiteSpace(physDesc) ? physDesc : gdiDevice);

                        if (_settings.IgnoreVirtualDisplays &&
                            VirtualDisplayFilter.IsLikelyVirtualDisplay(effectiveName, adapterDesc, physDesc))
                        {
                            continue;
                        }

                        var monitorKey = count == 1 ? $"ddc:{gdiDevice}" : $"ddc:{gdiDevice}:{idx}";
                        var perMonitor = FindMonitorConfig(monitorKey);
                        var brightnessVcp = BrightnessValueMapper.ParseVcpCodeOrDefault(perMonitor?.BrightnessVcpCodeHex, VcpCodeBrightnessDefault);

                        lock (_vcpIoSync)
                        {
                            var supportsDdc = TryReadBrightnessPercent(phys.Handle, brightnessVcp, out var brightnessPercent);
                            if (!supportsDdc)
                            {
                                continue;
                            }

                            int? contrast = TryReadVcpPercent(phys.Handle, VcpCodeContrast, out var cVal) ? cVal : null;
                            int? volume = TryReadVcpPercent(phys.Handle, VcpCodeAudioVolume, out var vVal) ? vVal : null;
                            byte? input = GetVCPFeatureAndVCPFeatureReply(phys.Handle, VcpCodeInputSource, out _, out var curIn, out _)
                                ? (byte)(curIn & 0xFF)
                                : null;

                            var rawCaps = string.Empty;
                            ParsedVcpCapabilities parsedCaps;
                            if (readCapabilities && TryReadCapabilitiesString(phys.Handle, out rawCaps))
                            {
                                parsedCaps = VcpCapabilitiesParser.Parse(rawCaps);
                            }
                            else
                            {
                                parsedCaps = new ParsedVcpCapabilities([], VcpCapabilitiesParser.DefaultInputSources());
                            }

                            _cachedBrightness[monitorKey] = brightnessPercent;
                            if (contrast.HasValue) _cachedContrast[monitorKey] = contrast.Value;
                            if (volume.HasValue) _cachedVolume[monitorKey] = volume.Value;

                            result.Add(new DisplayMonitorInfo
                            {
                                MonitorKey = monitorKey,
                                FriendlyName = effectiveName,
                                DeviceName = gdiDevice,
                                AdapterDescription = adapterDesc,
                                IsInternalPanel = false,
                                IsVirtual = isVirtual,
                                SupportsDdcCi = true,
                                CommunicationMethod = "DDC/CI",
                                BrightnessPercent = brightnessPercent,
                                ContrastPercent = contrast,
                                VolumePercent = volume,
                                CurrentInputSource = input,
                                InputSources = parsedCaps.InputSources,
                                SupportedVcpCodes = parsedCaps.SupportedVcpCodes,
                                RawCapabilities = rawCaps,
                            });
                        }
                    }
                }
                finally
                {
                    DestroyPhysicalMonitors(count, physicalMonitors);
                }
            }
        }

        if (_settings.EnableWmiInternalDisplays &&
            TryQueryInternalLcdBrightness(out var internalBrightness))
        {
            const string internalKey = "internal:lcd0";
            _cachedBrightness[internalKey] = internalBrightness;
            result.Insert(0, new DisplayMonitorInfo
            {
                MonitorKey = internalKey,
                FriendlyName = "内置显示器",
                DeviceName = @"\\.\LCD",
                AdapterDescription = "Internal Panel",
                IsInternalPanel = true,
                IsVirtual = false,
                SupportsDdcCi = false,
                CommunicationMethod = "内置背光",
                BrightnessPercent = internalBrightness,
            });
        }

        return result;
    }

    private bool TryReadBrightnessPercent(IntPtr handle, byte brightnessVcp, out int percent)
    {
        percent = 100;
        if (brightnessVcp == VcpCodeBrightnessDefault && !_settings.UseLegacyDdcDetection &&
            GetMonitorBrightness(handle, out var minB, out var curB, out var maxB) &&
            maxB > minB)
        {
            percent = Math.Clamp((int)Math.Round((curB - minB) * 100.0 / (maxB - minB)), 0, 100);
            return true;
        }

        return TryReadVcpPercent(handle, brightnessVcp, out percent);
    }

    private static bool TryReadVcpPercent(IntPtr handle, byte vcpCode, out int percent)
    {
        percent = 0;
        if (!GetVCPFeatureAndVCPFeatureReply(handle, vcpCode, out _, out var current, out var max) || max == 0)
        {
            return false;
        }

        percent = Math.Clamp((int)Math.Round(current * 100.0 / max), 0, 100);
        return true;
    }

    private static bool TryReadCapabilitiesString(IntPtr handle, out string capabilities)
    {
        capabilities = string.Empty;
        try
        {
            if (!GetCapabilitiesStringLength(handle, out var length) || length is 0 or > 16384)
            {
                return false;
            }

            var buffer = new byte[length];
            if (!CapabilitiesRequestAndCapabilitiesReply(handle, buffer, length))
            {
                return false;
            }

            capabilities = Encoding.ASCII.GetString(buffer).TrimEnd('\0', ' ', '\r', '\n');
            return !string.IsNullOrWhiteSpace(capabilities);
        }
        catch
        {
            return false;
        }
    }

    private static void WithPhysicalMonitor(string gdiDeviceName, Action<IntPtr> action)
    {
        foreach (var hMonitor in EnumerateHMonitors())
        {
            var info = new MonitorInfoEx { Size = (uint)Marshal.SizeOf<MonitorInfoEx>() };
            if (!GetMonitorInfo(hMonitor, ref info) ||
                !string.Equals(info.DeviceName, gdiDeviceName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out var count) || count == 0)
            {
                return;
            }

            var monitors = new PhysicalMonitor[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
            {
                return;
            }

            try
            {
                action(monitors[0].Handle);
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }

            return;
        }
    }

    private IReadOnlyList<DisplayMonitorInfo> ApplyDisplayOrderingAndVisibility(List<DisplayMonitorInfo> source, bool includeHidden)
    {
        return source
            .Where(m => includeHidden || FindMonitorConfig(m.MonitorKey)?.Hidden != true)
            .OrderBy(m => FindMonitorConfig(m.MonitorKey)?.OrderIndex ?? 999)
            .ThenBy(m => m.FriendlyName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private DisplayMonitorInfo? FindMonitor(string monitorKey)
    {
        lock (_monitorsSync)
        {
            return _monitors.FirstOrDefault(m => string.Equals(m.MonitorKey, monitorKey, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void UpdateCachedMonitorRecord(string monitorKey, Func<DisplayMonitorInfo, DisplayMonitorInfo> mutator)
    {
        lock (_monitorsSync)
        {
            for (var i = 0; i < _monitors.Count; i++)
            {
                if (string.Equals(_monitors[i].MonitorKey, monitorKey, StringComparison.OrdinalIgnoreCase))
                {
                    _monitors[i] = mutator(_monitors[i]);
                    break;
                }
            }
        }
    }

    private PerMonitorDdcSettings? FindMonitorConfig(string monitorKey) =>
        _settings.Monitors.FirstOrDefault(m => string.Equals(m.MonitorKey, monitorKey, StringComparison.OrdinalIgnoreCase));

    private static Dictionary<string, string> QueryAdapterDescriptions()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            for (uint index = 0; index < 32; index++)
            {
                var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
                if (!EnumDisplayDevices(null, index, ref device, 0))
                {
                    break;
                }

                if (!string.IsNullOrWhiteSpace(device.DeviceName))
                {
                    map[device.DeviceName] = device.DeviceString ?? string.Empty;
                }
            }
        }
        catch
        {
        }

        return map;
    }

    private static Dictionary<string, string> QueryFriendlyMonitorNames()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            const uint QdcOnlyActivePaths = 0x00000002;
            if (GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out var pathCount, out var modeCount) != 0)
            {
                return map;
            }

            var paths = new DisplayConfigPathInfo[pathCount];
            var modes = new DisplayConfigModeInfo[modeCount];
            if (QueryDisplayConfig(QdcOnlyActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0)
            {
                return map;
            }

            for (var i = 0; i < pathCount; i++)
            {
                var sourceName = new DisplayConfigSourceDeviceName
                {
                    Header = new DisplayConfigDeviceInfoHeader
                    {
                        Type = 1,
                        Size = (uint)Marshal.SizeOf<DisplayConfigSourceDeviceName>(),
                        AdapterId = paths[i].SourceInfo.AdapterId,
                        Id = paths[i].SourceInfo.Id,
                    },
                };
                if (DisplayConfigGetDeviceInfo(ref sourceName) != 0 || string.IsNullOrWhiteSpace(sourceName.ViewGdiDeviceName))
                {
                    continue;
                }

                var targetName = new DisplayConfigTargetDeviceName
                {
                    Header = new DisplayConfigDeviceInfoHeader
                    {
                        Type = 2,
                        Size = (uint)Marshal.SizeOf<DisplayConfigTargetDeviceName>(),
                        AdapterId = paths[i].TargetInfo.AdapterId,
                        Id = paths[i].TargetInfo.Id,
                    },
                };
                if (DisplayConfigGetDeviceInfo(ref targetName) == 0 &&
                    !string.IsNullOrWhiteSpace(targetName.MonitorFriendlyDeviceName))
                {
                    map[sourceName.ViewGdiDeviceName] = targetName.MonitorFriendlyDeviceName.Trim();
                }
            }
        }
        catch
        {
        }

        return map;
    }

    private static bool TryQueryInternalLcdBrightness(out int percent)
    {
        percent = 100;
        try
        {
            var handle = CreateFile(@"\\.\LCD", GenericRead | GenericWrite, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                return false;
            }

            try
            {
                var brightness = new DisplayBrightnessIoctl();
                if (DeviceIoControl(handle, IoctlVideoQueryDisplayBrightness, IntPtr.Zero, 0, ref brightness, Marshal.SizeOf<DisplayBrightnessIoctl>(), out _, IntPtr.Zero))
                {
                    percent = Math.Clamp((int)brightness.AcBrightness, 0, 100);
                    return true;
                }
            }
            finally
            {
                CloseHandle(handle);
            }
        }
        catch
        {
        }

        return false;
    }

    private static void TrySetInternalLcdBrightness(byte percent)
    {
        try
        {
            var handle = CreateFile(@"\\.\LCD", GenericRead | GenericWrite, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                return;
            }

            try
            {
                var brightness = new DisplayBrightnessIoctl
                {
                    DisplayPolicy = 3,
                    AcBrightness = percent,
                    DcBrightness = percent,
                };
                _ = DeviceIoControl(handle, IoctlVideoSetDisplayBrightness, ref brightness, Marshal.SizeOf<DisplayBrightnessIoctl>(), IntPtr.Zero, 0, out _, IntPtr.Zero);
            }
            finally
            {
                CloseHandle(handle);
            }
        }
        catch
        {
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
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _workerCts.Cancel();
        try
        {
            _writeWorkerTask.Wait(500);
        }
        catch
        {
        }

        _writeSignal.Dispose();
        _workerCts.Dispose();
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, IntPtr lprcMonitor, IntPtr dwData);

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayBrightnessIoctl
    {
        public byte DisplayPolicy;
        public byte AcBrightness;
        public byte DcBrightness;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public IntPtr Handle;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceString;

        public uint StateFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceID;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathSourceInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigRational
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathTargetInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint OutputTechnology;
        public uint Rotation;
        public uint Scaling;
        public DisplayConfigRational RefreshRate;
        public uint ScanLineOrdering;
        [MarshalAs(UnmanagedType.Bool)]
        public bool TargetAvailable;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathInfo
    {
        public DisplayConfigPathSourceInfo SourceInfo;
        public DisplayConfigPathTargetInfo TargetInfo;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigModeInfo
    {
        public uint InfoType;
        public uint Id;
        public Luid AdapterId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)]
        public byte[] Padding;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigDeviceInfoHeader
    {
        public uint Type;
        public uint Size;
        public Luid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayConfigSourceDeviceName
    {
        public DisplayConfigDeviceInfoHeader Header;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string ViewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayConfigTargetDeviceName
    {
        public DisplayConfigDeviceInfoHeader Header;
        public uint Flags;
        public uint OutputTechnology;
        public ushort EdidManufactureId;
        public ushort EdidProductCodeId;
        public uint ConnectorInstance;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string MonitorFriendlyDeviceName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string MonitorDevicePath;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoEx lpmi);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string? lpDevice, uint iDevNum, ref DisplayDevice lpDisplayDevice, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint numPathArrayElements, [Out] DisplayConfigPathInfo[] pathArray, ref uint numModeInfoArrayElements, [Out] DisplayConfigModeInfo[] modeInfoArray, IntPtr currentTopologyId);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref DisplayConfigSourceDeviceName requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref DisplayConfigTargetDeviceName requestPacket);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

    [DllImport("dxva2.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PhysicalMonitor[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, [In] PhysicalMonitor[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr hMonitor, byte bVCPCode, out uint pvct, out uint pdwCurrentValue, out uint pdwMaximumValue);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetVCPFeature(IntPtr hMonitor, byte bVCPCode, uint dwNewValue);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCapabilitiesStringLength(IntPtr hMonitor, out uint pdwCapabilitiesStringLengthInCharacters);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr hMonitor, [Out] byte[] pszASCIICapabilitiesString, uint dwCapabilitiesStringLengthInCharacters);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo plii);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode, IntPtr lpInBuffer, int nInBufferSize, ref DisplayBrightnessIoctl lpOutBuffer, int nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode, ref DisplayBrightnessIoctl lpInBuffer, int nInBufferSize, IntPtr lpOutBuffer, int nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);
}
