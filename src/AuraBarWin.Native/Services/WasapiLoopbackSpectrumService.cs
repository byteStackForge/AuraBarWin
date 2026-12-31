using AuraBarWin.Core.Audio;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Settings;
using NAudio.Wave;

namespace AuraBarWin.Native.Services;

public sealed class WasapiLoopbackSpectrumService(IFullscreenDetector fullscreenDetector) : IAudioSpectrumService
{
    private const int FftSize = 1024;
    private readonly object _sync = new();
    private readonly SpectrumAnalyzer _analyzer = new(FftSize, 120);
    private readonly float[] _ringBuffer = new float[FftSize];
    private AudioSpectrumSettings _settings = new();
    private WasapiLoopbackCapture? _capture;
    private int _ringWritePos;
    private bool _running;
    private DateTimeOffset _lastEmitUtc = DateTimeOffset.MinValue;

    public bool IsSuspendedForSilence => _analyzer.IsSilentSuspended;

    public event Action<float[]>? BandsUpdated;
    public event Action<bool>? SilenceStateChanged;

    public void Configure(AudioSpectrumSettings settings)
    {
        lock (_sync)
        {
            _settings = settings;
            _analyzer.SetBarCount(settings.BarCount);
        }

        if (settings.Enabled && !_running)
        {
            Start();
        }
        else if (!settings.Enabled && _running)
        {
            Stop();
        }
    }

    public void Start()
    {
        lock (_sync)
        {
            if (_running || !_settings.Enabled)
            {
                return;
            }

            try
            {
                _capture = new WasapiLoopbackCapture();
                _capture.DataAvailable += OnAudioDataAvailable;
                _capture.RecordingStopped += OnRecordingStopped;
                _capture.StartRecording();
                _running = true;
            }
            catch
            {
                CleanupCaptureLocked();
            }
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            _running = false;
            CleanupCaptureLocked();
        }

        BandsUpdated?.Invoke(new float[Math.Clamp(_settings.BarCount, 8, 128)]);
    }

    private void OnAudioDataAvailable(object? sender, WaveInEventArgs e)
    {
        AudioSpectrumSettings settings;
        lock (_sync)
        {
            if (!_running || _capture is null)
            {
                return;
            }

            settings = _settings;
            var format = _capture.WaveFormat;
            var channels = Math.Max(1, format.Channels);
            var bytesPerSample = Math.Max(2, format.BitsPerSample / 8);
            var frameSize = channels * bytesPerSample;
            var frameCount = e.BytesRecorded / frameSize;

            for (var frame = 0; frame < frameCount; frame++)
            {
                var offset = frame * frameSize;
                float mono = 0f;
                if (format.Encoding == WaveFormatEncoding.IeeeFloat && bytesPerSample == 4)
                {
                    for (var ch = 0; ch < channels; ch++)
                    {
                        mono += BitConverter.ToSingle(e.Buffer, offset + ch * 4);
                    }

                    mono /= channels;
                }
                else if (bytesPerSample == 2)
                {
                    for (var ch = 0; ch < channels; ch++)
                    {
                        mono += BitConverter.ToInt16(e.Buffer, offset + ch * 2) / 32768f;
                    }

                    mono /= channels;
                }

                _ringBuffer[_ringWritePos] = mono;
                _ringWritePos = (_ringWritePos + 1) % FftSize;
            }
        }

        var now = DateTimeOffset.UtcNow;
        if ((now - _lastEmitUtc).TotalMilliseconds < 33)
        {
            return;
        }

        _lastEmitUtc = now;

        if (settings.PauseInFullscreen && fullscreenDetector.IsFullscreenAppActive())
        {
            return;
        }

        var ordered = new float[FftSize];
        bool wasSuspended;
        float[] bands;
        bool isSuspended;
        lock (_sync)
        {
            for (var i = 0; i < FftSize; i++)
            {
                ordered[i] = _ringBuffer[(_ringWritePos + i) % FftSize];
            }

            wasSuspended = _analyzer.IsSilentSuspended;
            var attackFactor = settings.AttackRate switch
            {
                SpectrumRatePreset.Fast => 0.85,
                SpectrumRatePreset.Slow => 0.28,
                _ => 0.55,
            };
            var decayFactor = settings.DecayRate switch
            {
                SpectrumRatePreset.Fast => 0.48,
                SpectrumRatePreset.Slow => 0.12,
                _ => 0.25,
            };
            bands = _analyzer.ProcessSamples(
                ordered,
                settings.Sensitivity,
                attackFactor,
                decayFactor,
                settings.IdleSuspendMs,
                now,
                settings.Mirror);
            isSuspended = _analyzer.IsSilentSuspended;
        }

        if (wasSuspended != isSuspended)
        {
            SilenceStateChanged?.Invoke(isSuspended && settings.FadeOutOnIdle);
        }

        if (!isSuspended || !wasSuspended)
        {
            BandsUpdated?.Invoke(bands);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        lock (_sync)
        {
            if (!_running)
            {
                return;
            }
        }

        Task.Run(async () =>
        {
            await Task.Delay(1000).ConfigureAwait(false);
            lock (_sync)
            {
                if (!_running)
                {
                    return;
                }

                CleanupCaptureLocked();
                _running = false;
            }

            Start();
        });
    }

    private void CleanupCaptureLocked()
    {
        if (_capture is null)
        {
            return;
        }

        try
        {
            _capture.DataAvailable -= OnAudioDataAvailable;
            _capture.RecordingStopped -= OnRecordingStopped;
            _capture.StopRecording();
            _capture.Dispose();
        }
        catch
        {
        }
        finally
        {
            _capture = null;
        }
    }

    public void Dispose()
    {
        Stop();
    }
}
