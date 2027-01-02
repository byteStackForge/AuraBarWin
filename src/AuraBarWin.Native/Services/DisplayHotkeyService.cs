using System.Runtime.InteropServices;
using System.Windows.Forms;
using AuraBarWin.Core.Brightness;

namespace AuraBarWin.Native.Services;

public sealed class DisplayHotkeyService : IDisposable
{
    private const int WmHotKey = 0x0312;
    private const int WmInput = 0x00FF;
    private const int RimTypeHid = 2;
    private const uint RidInput = 0x10000003;
    private const uint RidiPreparsedData = 0x20000005;
    private const uint RidevInputSink = 0x00000100;
    private const uint RidevRemove = 0x00000001;
    private const ushort HidUsagePageConsumer = 0x0C;
    private const ushort HidUsageConsumerControl = 0x01;
    private const ushort HidUsageBrightnessUp = 0x006F;
    private const ushort HidUsageBrightnessDown = 0x0070;
    private const int HidPInput = 0;
    private const int HidPStatusSuccess = 0x00110000;
    private const int ErrorHotkeyAlreadyRegistered = 1409;
    private const int ProbeHotkeyId = 0x7F00;

    private sealed class HotkeyMessageWindow(DisplayHotkeyService owner) : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotKey)
            {
                owner.HandleHotKeyMessage(m.WParam.ToInt32());
            }
            else if (m.Msg == WmInput)
            {
                owner.HandleRawInputMessage(m.LParam);
            }

            base.WndProc(ref m);
        }
    }

    private readonly HotkeyMessageWindow _window;
    private readonly Dictionary<int, string> _registeredHotkeys = [];
    private readonly Dictionary<string, string> _registrationConflicts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<IntPtr, HashSet<ushort>> _pressedConsumerUsages = [];
    private readonly Dictionary<ushort, DateTimeOffset> _lastNativeFireUtc = [];
    private bool _rawInputRegistered;
    private bool _wantRawInputForRules;
    private bool _nativeKeyCaptureMode;
    private bool _disposed;
    private int _nextHotkeyId = 1000;

    public event Action<string>? HotkeyTriggered;
    public event Action<string>? NativeBrightnessKeyCaptured;
    public IReadOnlyDictionary<string, string> RegistrationConflicts => _registrationConflicts;

    public DisplayHotkeyService()
    {
        _window = new HotkeyMessageWindow(this);
        _window.CreateHandle(new CreateParams
        {
            Caption = "AuraBarWin_BrightnessHotkeyHost",
            Parent = new IntPtr(-3),
        });
    }

    public void ApplySettings(DisplayBrightnessSettings settings)
    {
        if (_disposed)
        {
            return;
        }

        UnregisterAllCombos();
        _registrationConflicts.Clear();
        _wantRawInputForRules = settings.Enabled &&
            settings.Hotkeys.Any(r => r.Enabled && HotkeyStringParser.IsNativeBrightnessKey(r.Hotkey));
        SetRawInputEnabled(_wantRawInputForRules || _nativeKeyCaptureMode);

        if (!settings.Enabled)
        {
            return;
        }

        var seenCombos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in settings.Hotkeys)
        {
            if (!rule.Enabled || string.IsNullOrWhiteSpace(rule.Hotkey))
            {
                continue;
            }

            var normalized = HotkeyStringParser.Normalize(rule.Hotkey);
            if (HotkeyStringParser.IsNativeBrightnessKey(normalized) || !seenCombos.Add(normalized))
            {
                continue;
            }

            if (HotkeyStringParser.TryParseCombo(normalized, out var mods, out var vk))
            {
                var id = _nextHotkeyId++;
                if (RegisterHotKey(_window.Handle, id, mods, vk))
                {
                    _registeredHotkeys[id] = normalized;
                }
                else
                {
                    var errorCode = Marshal.GetLastWin32Error();
                    _registrationConflicts[normalized] = FormatRegistrationError(errorCode);
                }
            }
        }
    }

    public void SetNativeKeyCaptureMode(bool active)
    {
        if (_disposed)
        {
            return;
        }

        _nativeKeyCaptureMode = active;
        SetRawInputEnabled(_wantRawInputForRules || _nativeKeyCaptureMode);
    }

    public bool OwnsCombo(string? normalizedHotkey) =>
        !string.IsNullOrWhiteSpace(normalizedHotkey) &&
        _registeredHotkeys.Values.Any(v => string.Equals(v, normalizedHotkey, StringComparison.OrdinalIgnoreCase));

    public string? ProbeSystemConflict(string? rawHotkey, Func<string, bool>? ownedBySiblingService = null)
    {
        if (_disposed || string.IsNullOrWhiteSpace(rawHotkey))
        {
            return null;
        }

        var normalized = HotkeyStringParser.Normalize(rawHotkey);
        if (HotkeyStringParser.IsNativeBrightnessKey(normalized))
        {
            return null;
        }

        if (_registrationConflicts.TryGetValue(normalized, out var existingConflict))
        {
            return existingConflict;
        }

        if (OwnsCombo(normalized) || (ownedBySiblingService?.Invoke(normalized) ?? false))
        {
            return null;
        }

        if (!HotkeyStringParser.TryParseCombo(normalized, out var mods, out var vk))
        {
            return null;
        }

        if (RegisterHotKey(_window.Handle, ProbeHotkeyId, mods, vk))
        {
            UnregisterHotKey(_window.Handle, ProbeHotkeyId);
            return null;
        }

        var errorCode = Marshal.GetLastWin32Error();
        return FormatRegistrationError(errorCode);
    }

    private static string FormatRegistrationError(int errorCode) =>
        errorCode == ErrorHotkeyAlreadyRegistered
            ? "全局冲突：该快捷键已被 Windows 或其他正在运行的程序占用。"
            : $"全局热键注册失败（Win32 错误码 {errorCode}），可能已被系统或其他程序占用。";

    private void SetRawInputEnabled(bool enabled)
    {
        if (_rawInputRegistered == enabled)
        {
            return;
        }

        var devices = new[]
        {
            new RawInputDevice
            {
                UsagePage = HidUsagePageConsumer,
                Usage = HidUsageConsumerControl,
                Flags = enabled ? RidevInputSink : RidevRemove,
                Target = enabled ? _window.Handle : IntPtr.Zero,
            },
        };

        if (RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf<RawInputDevice>()))
        {
            _rawInputRegistered = enabled;
            if (!enabled)
            {
                _pressedConsumerUsages.Clear();
            }
        }
    }

    private void HandleHotKeyMessage(int hotkeyId)
    {
        if (_registeredHotkeys.TryGetValue(hotkeyId, out var normalized))
        {
            HotkeyTriggered?.Invoke(normalized);
        }
    }

    private void HandleRawInputMessage(IntPtr hRawInput)
    {
        if (!_rawInputRegistered)
        {
            return;
        }

        uint size = 0;
        var headerSize = (uint)Marshal.SizeOf<RawInputHeader>();
        if (GetRawInputData(hRawInput, RidInput, IntPtr.Zero, ref size, headerSize) != 0 || size < headerSize || size > 65536)
        {
            return;
        }

        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(hRawInput, RidInput, buffer, ref size, headerSize) != size)
            {
                return;
            }

            var header = Marshal.PtrToStructure<RawInputHeader>(buffer);
            if (header.Type != RimTypeHid)
            {
                return;
            }

            var hidOffset = Marshal.SizeOf<RawInputHeader>();
            var sizeHid = Marshal.ReadInt32(buffer, hidOffset);
            var count = Marshal.ReadInt32(buffer, hidOffset + 4);
            if (sizeHid <= 0 || count <= 0 || hidOffset + 8 + sizeHid * count > size)
            {
                return;
            }

            var activeUsages = ExtractConsumerUsages(header.Device, buffer + hidOffset + 8, sizeHid, count);
            if (!_pressedConsumerUsages.TryGetValue(header.Device, out var previous))
            {
                previous = [];
                _pressedConsumerUsages[header.Device] = previous;
            }

            var now = DateTimeOffset.UtcNow;
            foreach (var usage in activeUsages)
            {
                if (usage is not (HidUsageBrightnessDown or HidUsageBrightnessUp))
                {
                    continue;
                }

                var isFreshPress = !previous.Contains(usage);
                var repeatReady = !_lastNativeFireUtc.TryGetValue(usage, out var lastFire) ||
                                  (now - lastFire).TotalMilliseconds >= 110;
                if (isFreshPress || repeatReady)
                {
                    _lastNativeFireUtc[usage] = now;
                    var keyName = usage == HidUsageBrightnessUp
                        ? HotkeyStringParser.BrightnessUpKey
                        : HotkeyStringParser.BrightnessDownKey;
                    if (_nativeKeyCaptureMode)
                    {
                        if (isFreshPress)
                        {
                            NativeBrightnessKeyCaptured?.Invoke(keyName);
                        }
                    }
                    else
                    {
                        HotkeyTriggered?.Invoke(keyName);
                    }
                }
            }

            previous.Clear();
            foreach (var usage in activeUsages)
            {
                previous.Add(usage);
            }
        }
        catch
        {
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static HashSet<ushort> ExtractConsumerUsages(IntPtr hDevice, IntPtr rawReportsPtr, int sizeHid, int count)
    {
        var usages = new HashSet<ushort>();
        uint preparsedSize = 0;
        if (GetRawInputDeviceInfo(hDevice, RidiPreparsedData, IntPtr.Zero, ref preparsedSize) != 0 || preparsedSize == 0 || preparsedSize > 65536)
        {
            return usages;
        }

        var preparsedPtr = Marshal.AllocHGlobal((int)preparsedSize);
        try
        {
            if (GetRawInputDeviceInfo(hDevice, RidiPreparsedData, preparsedPtr, ref preparsedSize) == uint.MaxValue)
            {
                return usages;
            }

            if (HidP_GetCaps(preparsedPtr, out var caps) != HidPStatusSuccess || caps.UsagePage != HidUsagePageConsumer)
            {
                return usages;
            }

            var maxUsages = Math.Max(8u, HidP_MaxUsageListLength(HidPInput, HidUsagePageConsumer, preparsedPtr));
            var reportBytes = new byte[sizeHid];
            var usageList = new ushort[maxUsages];

            for (var i = 0; i < count; i++)
            {
                Marshal.Copy(rawReportsPtr + i * sizeHid, reportBytes, 0, sizeHid);
                var usageLength = maxUsages;
                if (HidP_GetUsages(HidPInput, HidUsagePageConsumer, 0, usageList, ref usageLength, preparsedPtr, reportBytes, (uint)sizeHid) == HidPStatusSuccess)
                {
                    for (var u = 0; u < usageLength; u++)
                    {
                        usages.Add(usageList[u]);
                    }
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(preparsedPtr);
        }

        return usages;
    }

    private void UnregisterAllCombos()
    {
        foreach (var id in _registeredHotkeys.Keys)
        {
            _ = UnregisterHotKey(_window.Handle, id);
        }

        _registeredHotkeys.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterAllCombos();
        SetRawInputEnabled(false);
        _window.DestroyHandle();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public IntPtr Device;
        public IntPtr WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HidPCaps
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(RawInputDevice[] pRawInputDevices, uint uiNumDevices, uint cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand, IntPtr pData, ref uint pcbSize);

    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(IntPtr preparsedData, out HidPCaps capabilities);

    [DllImport("hid.dll")]
    private static extern uint HidP_MaxUsageListLength(int reportType, ushort usagePage, IntPtr preparsedData);

    [DllImport("hid.dll")]
    private static extern int HidP_GetUsages(int reportType, ushort usagePage, ushort linkCollection, [Out] ushort[] usageList, ref uint usageLength, IntPtr preparsedData, [In] byte[] report, uint reportLength);
}
