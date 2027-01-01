using System.Runtime.InteropServices;
using System.Text;
using AuraBarWin.Core.Monitoring;

namespace AuraBarWin.Native.Services;

public static class BluetoothBatteryReader
{
    private const uint DigcfPresent = 0x00000002;
    private const uint DigcfAllClasses = 0x00000004;
    private const uint DevPropTypeByte = 0x00000003;
    private const uint DevPropTypeUint32 = 0x00000007;
    private const uint DevPropTypeString = 0x00000012;

    // DEVPKEY_Bluetooth_Battery = {104EA319-6EE2-4701-BD47-8DDBF425BBE5}, 2
    private static readonly DevPropKey DevpkeyBluetoothBattery = new(
        new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"),
        2);

    // DEVPKEY_Device_FriendlyName = {A45C254E-DF1C-4EFD-8020-67D146A850E0}, 14
    private static readonly DevPropKey DevpkeyDeviceFriendlyName = new(
        new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        14);

    // DEVPKEY_NAME = {B725F130-47EF-101A-A5F1-02608C9EEBAC}, 10
    private static readonly DevPropKey DevpkeyName = new(
        new Guid("B725F130-47EF-101A-A5F1-02608C9EEBAC"),
        10);

    // DEVPKEY_Device_InstanceId = {78C34FC8-104A-4ACA-9EA4-524D52996E57}, 256
    private static readonly DevPropKey DevpkeyDeviceInstanceId = new(
        new Guid("78C34FC8-104A-4ACA-9EA4-524D52996E57"),
        256);

    public static IReadOnlyList<BluetoothBatterySample> ReadPresentDevices()
    {
        var results = new List<BluetoothBatterySample>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var deviceInfoSet = IntPtr.Zero;

        try
        {
            deviceInfoSet = SetupDiGetClassDevs(IntPtr.Zero, "BTHENUM", IntPtr.Zero, DigcfPresent | DigcfAllClasses);
            ReadFromDeviceInfoSet(deviceInfoSet, results, seenIds);
            if (deviceInfoSet != IntPtr.Zero && deviceInfoSet != new IntPtr(-1))
            {
                SetupDiDestroyDeviceInfoList(deviceInfoSet);
            }

            deviceInfoSet = SetupDiGetClassDevs(IntPtr.Zero, "BTHLE", IntPtr.Zero, DigcfPresent | DigcfAllClasses);
            ReadFromDeviceInfoSet(deviceInfoSet, results, seenIds);
            if (deviceInfoSet != IntPtr.Zero && deviceInfoSet != new IntPtr(-1))
            {
                SetupDiDestroyDeviceInfoList(deviceInfoSet);
            }

            deviceInfoSet = SetupDiGetClassDevs(IntPtr.Zero, "BTHLEDevice", IntPtr.Zero, DigcfPresent | DigcfAllClasses);
            ReadFromDeviceInfoSet(deviceInfoSet, results, seenIds);
        }
        catch
        {
        }
        finally
        {
            if (deviceInfoSet != IntPtr.Zero && deviceInfoSet != new IntPtr(-1))
            {
                SetupDiDestroyDeviceInfoList(deviceInfoSet);
            }
        }

        return results
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static void ReadFromDeviceInfoSet(
        IntPtr deviceInfoSet,
        List<BluetoothBatterySample> results,
        HashSet<string> seenIds)
    {
        if (deviceInfoSet == IntPtr.Zero || deviceInfoSet == new IntPtr(-1))
        {
            return;
        }

        var deviceData = new SpDevinfoData { Size = Marshal.SizeOf<SpDevinfoData>() };
        uint index = 0;
        while (SetupDiEnumDeviceInfo(deviceInfoSet, index++, ref deviceData))
        {
            if (!TryGetBatteryPercent(deviceInfoSet, ref deviceData, out var battery))
            {
                continue;
            }

            var id = TryGetStringProperty(deviceInfoSet, ref deviceData, DevpkeyDeviceInstanceId);
            if (string.IsNullOrWhiteSpace(id) || !seenIds.Add(id))
            {
                continue;
            }

            var name = TryGetStringProperty(deviceInfoSet, ref deviceData, DevpkeyDeviceFriendlyName);
            if (string.IsNullOrWhiteSpace(name))
            {
                name = TryGetStringProperty(deviceInfoSet, ref deviceData, DevpkeyName);
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                name = id;
            }

            results.Add(new BluetoothBatterySample(id, name.Trim(), Math.Clamp(battery, 0, 100)));
        }
    }

    private static bool TryGetBatteryPercent(IntPtr deviceInfoSet, ref SpDevinfoData deviceData, out int battery)
    {
        battery = 0;
        var key = DevpkeyBluetoothBattery;
        var buffer = new byte[8];
        if (!SetupDiGetDeviceProperty(deviceInfoSet, ref deviceData, ref key, out var propType, buffer, buffer.Length, out var requiredSize, 0) ||
            requiredSize <= 0)
        {
            return false;
        }

        if (propType == DevPropTypeByte)
        {
            battery = buffer[0];
            return battery <= 100;
        }

        if (propType == DevPropTypeUint32 && requiredSize >= 4)
        {
            var value = BitConverter.ToUInt32(buffer, 0);
            if (value <= 100)
            {
                battery = (int)value;
                return true;
            }
        }

        return false;
    }

    private static string TryGetStringProperty(IntPtr deviceInfoSet, ref SpDevinfoData deviceData, DevPropKey key)
    {
        var buffer = new byte[512];
        if (!SetupDiGetDeviceProperty(deviceInfoSet, ref deviceData, ref key, out var propType, buffer, buffer.Length, out var requiredSize, 0) ||
            propType != DevPropTypeString ||
            requiredSize <= 2)
        {
            return string.Empty;
        }

        var length = Math.Min(buffer.Length, requiredSize);
        return Encoding.Unicode.GetString(buffer, 0, length).TrimEnd('\0');
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey(Guid fmtid, uint pid)
    {
        public Guid FmtId = fmtid;
        public uint Pid = pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDevinfoData
    {
        public int Size;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SpDevinfoData deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceProperty(
        IntPtr deviceInfoSet,
        ref SpDevinfoData deviceInfoData,
        ref DevPropKey propertyKey,
        out uint propertyType,
        [Out] byte[] propertyBuffer,
        int propertyBufferSize,
        out int requiredSize,
        uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);
}
