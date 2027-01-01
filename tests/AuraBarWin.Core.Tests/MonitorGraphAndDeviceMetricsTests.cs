using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class MonitorGraphAndDeviceMetricsTests
{
    [Fact]
    public void MonitorGraphColorPolicy_AppliesOpacityAndThresholdRanges()
    {
        var settings = new TaskbarMonitorBarSettings
        {
            GraphColorHex = "#336699",
            GraphOpacityPercent = 50,
            GraphThresholdColorEnabled = true,
            GraphWarningThreshold = 60,
            GraphCriticalThreshold = 85,
            GraphWarningColorHex = "#F59E0B",
            GraphCriticalColorHex = "#EF4444",
        };

        Assert.Equal("#80336699", MonitorGraphColorPolicy.ResolveColorHex(40, settings));
        Assert.Equal("#80F59E0B", MonitorGraphColorPolicy.ResolveColorHex(65, settings));
        Assert.Equal("#80EF4444", MonitorGraphColorPolicy.ResolveColorHex(90, settings));
    }

    [Fact]
    public void MonitorGraphColorPolicy_UsesBaseColorWhenThresholdDisabled()
    {
        var settings = new TaskbarMonitorBarSettings
        {
            GraphColorHex = "#665A5A5A",
            GraphOpacityPercent = 80,
            GraphThresholdColorEnabled = false,
            GraphWarningThreshold = 60,
            GraphCriticalThreshold = 85,
        };

        Assert.Equal("#CC5A5A5A", MonitorGraphColorPolicy.ResolveColorHex(95, settings));
    }

    [Fact]
    public void HardwareSnapshot_FormatsSystemVolumeAndBluetoothBattery()
    {
        var snapshot = new HardwareSnapshot
        {
            SystemVolumePercent = 64,
            SystemVolumeMuted = false,
            BluetoothDevices =
            [
                new BluetoothBatterySample("BTH\\MOUSE_1", "无线鼠标", 82),
                new BluetoothBatterySample("BTH\\KB_1", "无线键盘", 45),
            ],
        };
        var settings = new TaskbarMonitorBarSettings { SeparateValueAndUnitWithSpace = false };

        var volumeCell = new MonitorCellConfig { Kind = MetricKind.SystemVolume };
        var mouseCell = new MonitorCellConfig { Kind = MetricKind.BluetoothBattery, DeviceId = "BTH\\MOUSE_1" };
        var kbCell = new MonitorCellConfig { Kind = MetricKind.BluetoothBattery, DeviceId = "BTH\\KB_1" };
        var missingCell = new MonitorCellConfig { Kind = MetricKind.BluetoothBattery, DeviceId = "BTH\\OFFLINE" };

        Assert.Equal("64%", snapshot.FormatMetric(volumeCell, settings).Text);
        Assert.Equal("82%", snapshot.FormatMetric(mouseCell, settings).Text);
        Assert.Equal("45%", snapshot.FormatMetric(kbCell, settings).Text);
        Assert.Equal("--%", snapshot.FormatMetric(missingCell, settings).Text);
        Assert.Equal(82, snapshot.GetGraphPercent(mouseCell, settings));
        Assert.Equal(64, snapshot.GetGraphPercent(volumeCell, settings));

        var mutedSnapshot = snapshot with { SystemVolumeMuted = true };
        Assert.Equal("静音", mutedSnapshot.FormatMetric(volumeCell, settings).Text);
        Assert.Equal(0, mutedSnapshot.GetGraphPercent(volumeCell, settings));
    }
}
