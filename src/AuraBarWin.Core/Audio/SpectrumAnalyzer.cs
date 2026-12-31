using System.Numerics;

namespace AuraBarWin.Core.Audio;

public sealed class SpectrumAnalyzer
{
    private readonly int _fftSize;
    private readonly float[] _window;
    private readonly Complex[] _fftBuffer;
    private float[] _smoothedBands;
    private int _barCount;
    private DateTimeOffset? _silenceStartedUtc;

    public bool IsSilentSuspended { get; private set; }

    public SpectrumAnalyzer(int fftSize = 1024, int barCount = 64)
    {
        if (fftSize < 64 || (fftSize & (fftSize - 1)) != 0)
        {
            throw new ArgumentException("FFT size must be a power of two >= 64.", nameof(fftSize));
        }

        _fftSize = fftSize;
        _barCount = Math.Clamp(barCount, 8, 160);
        _window = BuildHannWindow(fftSize);
        _fftBuffer = new Complex[fftSize];
        _smoothedBands = new float[_barCount];
    }

    public void SetBarCount(int barCount)
    {
        var clamped = Math.Clamp(barCount, 8, 160);
        if (clamped == _barCount)
        {
            return;
        }

        _barCount = clamped;
        _smoothedBands = new float[_barCount];
    }

    public float[] ProcessSamples(
        ReadOnlySpan<float> monoSamples,
        double sensitivity,
        double attackFactor,
        double decayFactor,
        int idleSuspendMs,
        DateTimeOffset nowUtc,
        bool mirror = false)
    {
        var peak = 0f;
        var sampleCount = Math.Min(monoSamples.Length, _fftSize);
        for (var i = 0; i < sampleCount; i++)
        {
            var abs = MathF.Abs(monoSamples[i]);
            if (abs > peak)
            {
                peak = abs;
            }
        }

        if (peak < 0.0005f)
        {
            _silenceStartedUtc ??= nowUtc;
            var elapsedMs = (nowUtc - _silenceStartedUtc.Value).TotalMilliseconds;
            if (elapsedMs >= Math.Max(200, idleSuspendMs))
            {
                IsSilentSuspended = true;
                Array.Clear(_smoothedBands);
                return (float[])_smoothedBands.Clone();
            }
        }
        else
        {
            _silenceStartedUtc = null;
            IsSilentSuspended = false;
        }

        for (var i = 0; i < _fftSize; i++)
        {
            var value = i < sampleCount ? monoSamples[i] : 0f;
            _fftBuffer[i] = new Complex(value * _window[i], 0);
        }

        ComputeFftInPlace(_fftBuffer);

        var usableBins = _fftSize / 2;
        var attack = (float)Math.Clamp(attackFactor, 0.10, 0.95);
        var decay = (float)Math.Clamp(decayFactor, 0.10, 0.95);
        var gain = (float)Math.Clamp(sensitivity, 0.2, 4.0);

        for (var band = 0; band < _barCount; band++)
        {
            var lowBin = MapBandToBin(band, _barCount, usableBins);
            var highBin = Math.Max(lowBin + 1, MapBandToBin(band + 1, _barCount, usableBins));
            highBin = Math.Min(highBin, usableBins);

            var sum = 0.0;
            for (var bin = lowBin; bin < highBin; bin++)
            {
                sum += _fftBuffer[bin].Magnitude;
            }

            var avgMag = sum / Math.Max(1, highBin - lowBin);
            var normalized = (float)Math.Clamp(Math.Log10(1.0 + avgMag * 12.0 * gain) / 1.6, 0.0, 1.0);

            var prev = _smoothedBands[band];
            if (normalized > prev)
            {
                _smoothedBands[band] = prev + (normalized - prev) * attack;
            }
            else
            {
                _smoothedBands[band] = prev * (1f - decay) + normalized * decay;
            }
        }

        var output = (float[])_smoothedBands.Clone();
        if (mirror)
        {
            Array.Reverse(output);
        }

        return output;
    }

    private static int MapBandToBin(int bandIndex, int totalBands, int maxBin)
    {
        var ratio = (double)bandIndex / totalBands;
        var logScaled = Math.Pow(maxBin, ratio);
        return Math.Clamp((int)Math.Floor(logScaled), 1, maxBin - 1);
    }

    private static float[] BuildHannWindow(int size)
    {
        var window = new float[size];
        for (var i = 0; i < size; i++)
        {
            window[i] = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / (size - 1)));
        }

        return window;
    }

    private static void ComputeFftInPlace(Complex[] buffer)
    {
        var n = buffer.Length;
        var bits = (int)Math.Log2(n);
        for (var i = 0; i < n; i++)
        {
            var j = ReverseBits(i, bits);
            if (j > i)
            {
                (buffer[i], buffer[j]) = (buffer[j], buffer[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var angle = -2.0 * Math.PI / len;
            var wLen = new Complex(Math.Cos(angle), Math.Sin(angle));
            var halfLen = len >> 1;
            for (var start = 0; start < n; start += len)
            {
                var w = Complex.One;
                for (var k = 0; k < halfLen; k++)
                {
                    var u = buffer[start + k];
                    var v = buffer[start + k + halfLen] * w;
                    buffer[start + k] = u + v;
                    buffer[start + k + halfLen] = u - v;
                    w *= wLen;
                }
            }
        }
    }

    private static int ReverseBits(int value, int bitCount)
    {
        var result = 0;
        for (var i = 0; i < bitCount; i++)
        {
            result = (result << 1) | (value & 1);
            value >>= 1;
        }

        return result;
    }
}
