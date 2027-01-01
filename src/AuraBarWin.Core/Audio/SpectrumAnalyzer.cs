using System.Numerics;

namespace AuraBarWin.Core.Audio;

public sealed class SpectrumAnalyzer
{
    private readonly int _fftSize;
    private readonly int _sampleWindowSize;
    private readonly float[] _window;
    private readonly Complex[] _fftBuffer;
    private readonly double[] _filteredPower;
    private readonly Queue<float[]> _delayedBands = new();
    private float[] _bandFrequencies;
    private float[] _bandOutput;
    private float[] _lastBands;
    private int _barCount;
    private double _sampleRate = 48000;
    private double _minFrequency = 20;
    private double _maxFrequency = 20000;
    private DateTimeOffset? _silenceStartedUtc;

    public bool IsSilentSuspended { get; private set; }

    public SpectrumAnalyzer(int fftSize = 1024, int barCount = 64, int sampleWindowSize = 0)
    {
        if (fftSize < 64 || (fftSize & (fftSize - 1)) != 0)
        {
            throw new ArgumentException("FFT size must be a power of two >= 64.", nameof(fftSize));
        }

        _fftSize = fftSize;
        _sampleWindowSize = sampleWindowSize > 0 ? Math.Min(sampleWindowSize, fftSize) : fftSize;
        _barCount = Math.Clamp(barCount, 2, 480);
        _window = BuildHannWindow(_sampleWindowSize);
        _fftBuffer = new Complex[fftSize];
        _filteredPower = new double[fftSize / 2 + 1];
        _bandFrequencies = BuildBandFrequencies(_barCount, _minFrequency, _maxFrequency);
        _bandOutput = new float[_barCount];
        _lastBands = new float[_barCount];
    }

    public void SetBarCount(int barCount)
    {
        var clamped = Math.Clamp(barCount, 2, 480);
        if (clamped == _barCount)
        {
            return;
        }

        _barCount = clamped;
        _bandFrequencies = BuildBandFrequencies(_barCount, _minFrequency, _maxFrequency);
        _bandOutput = new float[_barCount];
        _lastBands = new float[_barCount];
        _delayedBands.Clear();
    }

    public float[] ProcessSamples(
        ReadOnlySpan<float> monoSamples,
        double sensitivity,
        double attackFactor,
        double decayFactor,
        int idleSuspendMs,
        DateTimeOffset nowUtc,
        bool mirror = false,
        double sampleRate = 48000,
        double minFrequency = 20,
        double maxFrequency = 20000,
        int averageSize = 0)
    {
        ConfigureFrequencyScale(sampleRate, minFrequency, maxFrequency);
        var sampleCount = Math.Min(monoSamples.Length, _sampleWindowSize);
        var peak = 0f;
        for (var index = 0; index < sampleCount; index++)
        {
            var absolute = MathF.Abs(monoSamples[index]);
            if (absolute > peak)
            {
                peak = absolute;
            }
        }

        if (peak < 0.0005f)
        {
            _silenceStartedUtc ??= nowUtc;
            var elapsedMs = (nowUtc - _silenceStartedUtc.Value).TotalMilliseconds;
            if (elapsedMs >= Math.Max(200, idleSuspendMs))
            {
                IsSilentSuspended = true;
                Array.Clear(_lastBands);
                _delayedBands.Clear();
                return (float[])_lastBands.Clone();
            }
        }
        else
        {
            _silenceStartedUtc = null;
            IsSilentSuspended = false;
        }

        Array.Clear(_fftBuffer);
        for (var index = 0; index < sampleCount; index++)
        {
            _fftBuffer[index] = new Complex(monoSamples[index] * _window[index], 0);
        }

        ComputeFftInPlace(_fftBuffer);
        FilterFftPower(attackFactor, decayFactor);
        IntegrateFrequencyBands();

        var sensitivityDb = Math.Clamp(sensitivity, 1.0, 100.0);
        var current = new float[_barCount];
        for (var band = 0; band < _barCount; band++)
        {
            var power = Math.Clamp(_bandOutput[band], 0.0, 1.0);
            var normalized = power > 0
                ? Math.Max(0, 10.0 / sensitivityDb * Math.Log10(power) + 1.0)
                : 0;
            current[band] = (float)Math.Clamp(normalized, 0.0, 1.0);
        }

        var delayedCount = Math.Clamp(averageSize, 0, 6);
        _delayedBands.Enqueue(current);
        while (_delayedBands.Count > delayedCount + 1)
        {
            _delayedBands.Dequeue();
        }

        for (var band = 0; band < _barCount; band++)
        {
            var sum = 0f;
            foreach (var delayed in _delayedBands)
            {
                sum += delayed[band];
            }

            _lastBands[band] = sum / _delayedBands.Count;
        }

        var output = (float[])_lastBands.Clone();
        if (mirror)
        {
            Array.Reverse(output);
        }

        return output;
    }

    private void ConfigureFrequencyScale(double sampleRate, double minFrequency, double maxFrequency)
    {
        var validSampleRate = Math.Clamp(sampleRate, 8000, 384000);
        var validMin = Math.Clamp(minFrequency, 1, validSampleRate / 2.0 - 1);
        var validMax = Math.Clamp(maxFrequency, validMin + 1, validSampleRate / 2.0);
        if (Math.Abs(_sampleRate - validSampleRate) < 0.01 &&
            Math.Abs(_minFrequency - validMin) < 0.0001 &&
            Math.Abs(_maxFrequency - validMax) < 0.0001)
        {
            return;
        }

        _sampleRate = validSampleRate;
        _minFrequency = validMin;
        _maxFrequency = validMax;
        _bandFrequencies = BuildBandFrequencies(_barCount, _minFrequency, _maxFrequency);
        Array.Clear(_bandOutput);
    }

    private void FilterFftPower(double attackFactor, double decayFactor)
    {
        var attack = Math.Clamp(attackFactor, 0.0, 0.999999);
        var decay = Math.Clamp(decayFactor, 0.0, 0.999999);
        var scalar = 1.0 / Math.Sqrt(_fftSize);
        for (var bin = 0; bin < _filteredPower.Length; bin++)
        {
            var real = _fftBuffer[bin].Real;
            var imaginary = _fftBuffer[bin].Imaginary;
            var current = (real * real + imaginary * imaginary) * scalar;
            var previous = _filteredPower[bin];
            var coefficient = current < previous ? decay : attack;
            _filteredPower[bin] = current + coefficient * (previous - current);
        }
    }

    private void IntegrateFrequencyBands()
    {
        Array.Clear(_bandOutput);
        var binWidth = _sampleRate / _fftSize;
        var bandScalar = 2.0 / _sampleRate;
        var bin = (int)Math.Round(_minFrequency / binWidth);
        var band = 0;
        var previousFrequency = (float)_minFrequency;

        while (bin <= _fftSize / 2 && band < _barCount)
        {
            var linearBoundary = (float)((bin + 0.5) * binWidth);
            var logarithmicBoundary = _bandFrequencies[band];
            var power = _filteredPower[bin];
            if (linearBoundary <= logarithmicBoundary)
            {
                _bandOutput[band] += (float)((linearBoundary - previousFrequency) * power * bandScalar);
                previousFrequency = linearBoundary;
                bin++;
            }
            else
            {
                _bandOutput[band] += (float)((logarithmicBoundary - previousFrequency) * power * bandScalar);
                previousFrequency = logarithmicBoundary;
                band++;
            }
        }
    }

    private static float[] BuildBandFrequencies(int barCount, double minFrequency, double maxFrequency)
    {
        var result = new float[barCount];
        var step = Math.Log(maxFrequency / Math.Max(0.001, minFrequency)) / barCount / Math.Log(2.0);
        result[0] = (float)(minFrequency * Math.Pow(2.0, step / 2.0));
        for (var band = 1; band < barCount; band++)
        {
            result[band] = (float)(result[band - 1] * Math.Pow(2.0, step));
        }

        return result;
    }

    private static float[] BuildHannWindow(int size)
    {
        var window = new float[size];
        for (var index = 0; index < size; index++)
        {
            window[index] = 0.5f * (1f - MathF.Cos(2f * MathF.PI * index / (size - 1)));
        }

        return window;
    }

    private static void ComputeFftInPlace(Complex[] buffer)
    {
        var size = buffer.Length;
        var bits = (int)Math.Log2(size);
        for (var index = 0; index < size; index++)
        {
            var reversed = ReverseBits(index, bits);
            if (reversed > index)
            {
                (buffer[index], buffer[reversed]) = (buffer[reversed], buffer[index]);
            }
        }

        for (var length = 2; length <= size; length <<= 1)
        {
            var angle = -2.0 * Math.PI / length;
            var lengthTwiddle = new Complex(Math.Cos(angle), Math.Sin(angle));
            var halfLength = length >> 1;
            for (var start = 0; start < size; start += length)
            {
                var twiddle = Complex.One;
                for (var offset = 0; offset < halfLength; offset++)
                {
                    var even = buffer[start + offset];
                    var odd = buffer[start + offset + halfLength] * twiddle;
                    buffer[start + offset] = even + odd;
                    buffer[start + offset + halfLength] = even - odd;
                    twiddle *= lengthTwiddle;
                }
            }
        }
    }

    private static int ReverseBits(int value, int bitCount)
    {
        var result = 0;
        for (var index = 0; index < bitCount; index++)
        {
            result = (result << 1) | (value & 1);
            value >>= 1;
        }

        return result;
    }
}
