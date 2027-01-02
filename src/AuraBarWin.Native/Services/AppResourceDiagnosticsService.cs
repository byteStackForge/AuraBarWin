using System.Diagnostics;
using System.Runtime.InteropServices;
using AuraBarWin.Core.Diagnostics;

namespace AuraBarWin.Native.Services;

public sealed class AppResourceDiagnosticsService
{
    private const uint GrGdiObjects = 0;
    private const uint GrUserObjects = 1;

    private TimeSpan _previousCpuTime;
    private long _previousTimestamp;
    private bool _hasBaseline;

    public void ResetBaseline()
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        _previousCpuTime = process.TotalProcessorTime;
        _previousTimestamp = Stopwatch.GetTimestamp();
        _hasBaseline = true;
    }

    public AppResourceSample Sample()
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();

        var nowTimestamp = Stopwatch.GetTimestamp();
        var currentCpuTime = process.TotalProcessorTime;
        var logicalCores = Math.Max(1, Environment.ProcessorCount);
        var cpuPercent = 0.0;

        if (_hasBaseline)
        {
            var elapsedMs = (nowTimestamp - _previousTimestamp) * 1000.0 / Stopwatch.Frequency;
            if (elapsedMs >= 50)
            {
                var cpuDeltaMs = Math.Max(0.0, (currentCpuTime - _previousCpuTime).TotalMilliseconds);
                cpuPercent = Math.Clamp(cpuDeltaMs / (elapsedMs * logicalCores) * 100.0, 0.0, 100.0);
            }
        }

        _previousCpuTime = currentCpuTime;
        _previousTimestamp = nowTimestamp;
        _hasBaseline = true;

        var workingSetMb = process.WorkingSet64 / (1024.0 * 1024.0);
        var privateMemoryMb = process.PrivateMemorySize64 / (1024.0 * 1024.0);
        var managedHeapMb = GC.GetTotalMemory(forceFullCollection: false) / (1024.0 * 1024.0);
        var handleCount = SafeRead(() => process.HandleCount);
        var threadCount = SafeRead(() => process.Threads.Count);
        var gdiObjects = SafeRead(() => (int)GetGuiResources(process.Handle, GrGdiObjects));
        var userObjects = SafeRead(() => (int)GetGuiResources(process.Handle, GrUserObjects));
        var (totalSystemMemoryGb, systemMemoryUsedPercent) = ReadSystemMemoryStatus();

        return new AppResourceSample(
            DateTimeOffset.UtcNow,
            Math.Round(cpuPercent, 2),
            Math.Round(workingSetMb, 1),
            Math.Round(privateMemoryMb, 1),
            Math.Round(managedHeapMb, 1),
            threadCount,
            handleCount,
            gdiObjects,
            userObjects,
            logicalCores,
            Math.Round(totalSystemMemoryGb, 1),
            Math.Round(systemMemoryUsedPercent, 1));
    }

    private static int SafeRead(Func<int> reader)
    {
        try
        {
            return reader();
        }
        catch
        {
            return 0;
        }
    }

    private static (double TotalGb, double UsedPercent) ReadSystemMemoryStatus()
    {
        try
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref status) && status.TotalPhys > 0)
            {
                var totalGb = status.TotalPhys / (1024.0 * 1024.0 * 1024.0);
                var usedPercent = (status.TotalPhys - status.AvailPhys) * 100.0 / status.TotalPhys;
                return (totalGb, Math.Clamp(usedPercent, 0.0, 100.0));
            }
        }
        catch
        {
        }

        return (0.0, 0.0);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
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

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);
}
