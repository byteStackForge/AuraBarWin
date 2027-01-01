namespace AuraBarWin.Core.Audio;

public sealed class SpectrumPeakCapTracker
{
    private double[] _peaks = [];
    private double[] _holdRemainingMs = [];
    private double[] _fallVelocities = [];

    public double[] Update(
        ReadOnlySpan<float> bands,
        double deltaTimeMs,
        double fallDurationMs,
        double holdDurationMs = 120.0)
    {
        var count = bands.Length;
        if (_peaks.Length != count)
        {
            _peaks = new double[count];
            _holdRemainingMs = new double[count];
            _fallVelocities = new double[count];
        }

        var dtMs = Math.Clamp(deltaTimeMs, 0.0, 250.0);
        var dtSeconds = dtMs / 1000.0;
        var fallSeconds = Math.Clamp(fallDurationMs, 100.0, 5000.0) / 1000.0;
        // Constant-acceleration gravity calibrated so a full 1.0 -> 0.0 fall takes fallDurationMs.
        var gravity = 2.0 / (fallSeconds * fallSeconds);
        var effectiveHoldMs = Math.Clamp(holdDurationMs, 0.0, 1000.0);

        for (var i = 0; i < count; i++)
        {
            var level = Math.Clamp(bands[i], 0f, 1f);
            if (level >= _peaks[i])
            {
                _peaks[i] = level;
                _holdRemainingMs[i] = effectiveHoldMs;
                _fallVelocities[i] = 0.0;
                continue;
            }

            if (_holdRemainingMs[i] > 0.0)
            {
                _holdRemainingMs[i] = Math.Max(0.0, _holdRemainingMs[i] - dtMs);
                continue;
            }

            _fallVelocities[i] += gravity * dtSeconds;
            var nextPeak = _peaks[i] - _fallVelocities[i] * dtSeconds;
            if (nextPeak <= level)
            {
                _peaks[i] = level;
                _fallVelocities[i] = 0.0;
            }
            else
            {
                _peaks[i] = nextPeak;
            }
        }

        return _peaks;
    }

    public void Reset()
    {
        Array.Clear(_peaks);
        Array.Clear(_holdRemainingMs);
        Array.Clear(_fallVelocities);
    }
}
