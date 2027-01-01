using System.Runtime.InteropServices;

namespace AuraBarWin.Native.Services;

internal sealed class PdhCounter : IDisposable
{
    private const uint PdhFmtDouble = 0x00000200;
    private readonly string _counterPath;
    private IntPtr _query;
    private IntPtr _counter;
    private bool _initialized;

    public PdhCounter(string counterPath)
    {
        _counterPath = counterPath;
        Initialize();
    }

    public bool TryGetValue(out double value)
    {
        value = 0;
        if (!_initialized || PdhCollectQueryData(_query) != 0)
        {
            return false;
        }

        var status = PdhGetFormattedCounterValue(_counter, PdhFmtDouble, out _, out var counterValue);
        if (status != 0 || counterValue.CStatus != 0 || double.IsNaN(counterValue.DoubleValue) || double.IsInfinity(counterValue.DoubleValue))
        {
            return false;
        }

        value = counterValue.DoubleValue;
        return true;
    }

    private void Initialize()
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0)
        {
            return;
        }

        var status = PdhAddCounter(_query, _counterPath, IntPtr.Zero, out _counter);
        if (status != 0)
        {
            status = PdhAddEnglishCounter(_query, _counterPath, IntPtr.Zero, out _counter);
        }

        if (status != 0)
        {
            PdhCloseQuery(_query);
            _query = IntPtr.Zero;
            return;
        }

        PdhCollectQueryData(_query);
        _initialized = true;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero)
        {
            PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }

        _initialized = false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValue
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddCounter(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint counterType, out PdhFmtCounterValue value);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}

internal sealed class WindowsCpuFrequency : IDisposable
{
    private readonly PdhCounter _performanceCounter = new(@"\Processor Information(_Total)\% Processor Performance");
    private readonly double _maxFrequencyGHz;

    public WindowsCpuFrequency()
    {
        var information = ReadProcessorPowerInformation();
        _maxFrequencyGHz = information.Length > 0 ? information.Max(item => item.MaxMhz) / 1000.0 : 0;
    }

    public double? GetFrequencyGHz()
    {
        if (_maxFrequencyGHz > 0 && _performanceCounter.TryGetValue(out var performance))
        {
            return Math.Max(0, performance / 100.0 * _maxFrequencyGHz);
        }

        var information = ReadProcessorPowerInformation()
            .Where(item => item.CurrentMhz > 0)
            .ToList();
        return information.Count > 0 ? information.Average(item => item.CurrentMhz) / 1000.0 : null;
    }

    public void Dispose() => _performanceCounter.Dispose();

    private static ProcessorPowerInformation[] ReadProcessorPowerInformation()
    {
        var information = new ProcessorPowerInformation[Math.Max(1, Environment.ProcessorCount)];
        var size = Marshal.SizeOf<ProcessorPowerInformation>() * information.Length;
        return CallNtPowerInformation(11, IntPtr.Zero, 0, information, size) == 0 ? information : [];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessorPowerInformation
    {
        public uint Number;
        public uint MaxMhz;
        public uint CurrentMhz;
        public uint MhzLimit;
        public uint MaxIdleState;
        public uint CurrentIdleState;
    }

    [DllImport("powrprof.dll")]
    private static extern uint CallNtPowerInformation(
        int informationLevel,
        IntPtr inputBuffer,
        int inputBufferLength,
        [Out] ProcessorPowerInformation[] outputBuffer,
        int outputBufferLength);
}
