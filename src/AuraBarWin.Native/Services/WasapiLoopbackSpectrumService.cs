using AuraBarWin.Core.Audio;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Settings;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AuraBarWin.Native.Services;

public sealed class WasapiLoopbackSpectrumService(IFullscreenDetector fullscreenDetector) : IAudioSpectrumService
{
    private readonly object _sync = new();
    private SpectrumAnalyzer _analyzer = new(8192, 120, 2048);
    private float[] _ringBuffer = new float[2048];
    private float[] _orderedSamples = new float[2048];
    private AudioSpectrumSettings _settings = new();
    private int? _dynamicBarCountOverride;
    private bool _analyzerInitialized;
    private WasapiCapture? _capture;
    private MMDevice? _captureDevice;
    private AudioEndpointVolume? _endpointVolume;
    private Timer? _renderTimer;
    private int _ringWritePos;
    private int _processingTick;
    private int _captureSampleRate = 48000;
    private bool _running;
    private bool _fullscreenPaused;
    private volatile bool _endpointMuted;
    private volatile float _endpointVolumeScalar = 1.0f;
    private DateTimeOffset _lastVolumePollUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastProcessUtc = DateTimeOffset.MinValue;

    public bool IsSuspendedForSilence => _analyzer.IsSilentSuspended;

    public event Action<float[]>? BandsUpdated;
    public event Action<bool>? SilenceStateChanged;

    private sealed class LowLatencyWasapiLoopbackCapture(MMDevice captureDevice)
        : WasapiCapture(captureDevice, useEventSync: true, audioBufferMillisecondsLength: 20)
    {
        protected override AudioClientStreamFlags GetAudioClientStreamFlags() =>
            AudioClientStreamFlags.Loopback | base.GetAudioClientStreamFlags();
    }

    public void Configure(AudioSpectrumSettings settings)
    {
        var normalized = NormalizeSettings(settings);
        lock (_sync)
        {
            var effectiveBarCount = Math.Clamp(_dynamicBarCountOverride ?? normalized.BarCount, 2, 480);
            var rebuildAnalyzer = !_analyzerInitialized ||
                                  _settings.FftSize != normalized.FftSize ||
                                  _settings.FftBufferSize != normalized.FftBufferSize;
            _settings = normalized;
            if (rebuildAnalyzer)
            {
                _analyzer = new SpectrumAnalyzer(normalized.FftBufferSize, effectiveBarCount, normalized.FftSize);
                _ringBuffer = new float[normalized.FftSize];
                _orderedSamples = new float[normalized.FftSize];
                _ringWritePos = 0;
                _analyzerInitialized = true;
            }
            else
            {
                _analyzer.SetBarCount(effectiveBarCount);
            }
        }

        if (normalized.Enabled && !_running)
        {
            Start();
        }
        else if (!normalized.Enabled && _running)
        {
            Stop();
        }
    }

    public void SetDynamicBarCount(int? barCount)
    {
        lock (_sync)
        {
            var clamped = barCount.HasValue ? Math.Clamp(barCount.Value, 2, 480) : (int?)null;
            if (_dynamicBarCountOverride == clamped)
            {
                return;
            }

            _dynamicBarCountOverride = clamped;
            if (_analyzerInitialized)
            {
                var effectiveBarCount = Math.Clamp(_dynamicBarCountOverride ?? _settings.BarCount, 2, 480);
                _analyzer.SetBarCount(effectiveBarCount);
            }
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
                var device = WasapiLoopbackCapture.GetDefaultLoopbackCaptureDevice();
                StartCaptureLocked(new LowLatencyWasapiLoopbackCapture(device), device);
            }
            catch
            {
                CleanupCaptureLocked();
                StopRenderTimerLocked();
                try
                {
                    var device = WasapiLoopbackCapture.GetDefaultLoopbackCaptureDevice();
                    StartCaptureLocked(new WasapiLoopbackCapture(device), device);
                }
                catch
                {
                    CleanupCaptureLocked();
                    StopRenderTimerLocked();
                }
            }
        }
    }

    private void StartCaptureLocked(WasapiCapture capture, MMDevice? device)
    {
        _capture = capture;
        _captureDevice = device;
        _captureSampleRate = capture.WaveFormat.SampleRate;
        AttachEndpointVolumeLocked(device);
        capture.DataAvailable += OnAudioDataAvailable;
        capture.RecordingStopped += OnRecordingStopped;
        capture.StartRecording();
        _running = true;
        _lastProcessUtc = DateTimeOffset.UtcNow;
        _renderTimer = new Timer(_ => ProcessSpectrumTick(), null, 0, 16);
    }

    public void Stop()
    {
        lock (_sync)
        {
            _running = false;
            CleanupCaptureLocked();
            StopRenderTimerLocked();
            Array.Clear(_ringBuffer);
            _ringWritePos = 0;
        }

        BandsUpdated?.Invoke(new float[Math.Clamp(_settings.BarCount, 2, 480)]);
    }

    private void OnAudioDataAvailable(object? sender, WaveInEventArgs args)
    {
        lock (_sync)
        {
            if (!_running || _capture is null)
            {
                return;
            }

            var format = _capture.WaveFormat;
            var channels = Math.Max(1, format.Channels);
            var bytesPerSample = Math.Max(2, format.BitsPerSample / 8);
            var frameSize = channels * bytesPerSample;
            var frameCount = args.BytesRecorded / frameSize;
            var selectedChannel = _settings.Channel == SpectrumChannel.Sum ? -1 : (int)_settings.Channel - 1;
            if (selectedChannel >= channels)
            {
                selectedChannel = -1;
            }

            for (var frame = 0; frame < frameCount; frame++)
            {
                var frameOffset = frame * frameSize;
                float sample;
                if (selectedChannel >= 0)
                {
                    sample = ReadSample(args.Buffer, frameOffset + selectedChannel * bytesPerSample, format, bytesPerSample);
                }
                else
                {
                    sample = 0;
                    var summedChannels = Math.Min(2, channels);
                    for (var channel = 0; channel < summedChannels; channel++)
                    {
                        sample += ReadSample(args.Buffer, frameOffset + channel * bytesPerSample, format, bytesPerSample);
                    }

                    sample /= summedChannels;
                }

                _ringBuffer[_ringWritePos] = sample;
                _ringWritePos = (_ringWritePos + 1) % _ringBuffer.Length;
            }
        }
    }

    private void ProcessSpectrumTick()
    {
        if (Interlocked.Exchange(ref _processingTick, 1) != 0)
        {
            return;
        }

        try
        {
            AudioSpectrumSettings settings;
            float[] bands;
            bool wasSuspended;
            bool isSuspended;
            var now = DateTimeOffset.UtcNow;
            lock (_sync)
            {
                if (!_running || _capture is null)
                {
                    return;
                }

                settings = _settings;
                if (settings.PauseInFullscreen && fullscreenDetector.IsFullscreenAppActive())
                {
                    if (!_fullscreenPaused)
                    {
                        _fullscreenPaused = true;
                        bands = new float[settings.BarCount];
                        wasSuspended = false;
                        isSuspended = false;
                    }
                    else
                    {
                        return;
                    }
                }
                else
                {
                    _fullscreenPaused = false;
                    if (settings.LinkWithSystemVolume &&
                        (now - _lastVolumePollUtc).TotalMilliseconds >= 500)
                    {
                        _lastVolumePollUtc = now;
                        RefreshEndpointVolumeSnapshotLocked();
                    }

                    var volumeGain = SpectrumVolumeGainPolicy.ResolveGain(
                        settings.LinkWithSystemVolume,
                        _endpointMuted,
                        _endpointVolumeScalar);
                    for (var index = 0; index < _orderedSamples.Length; index++)
                    {
                        _orderedSamples[index] = _ringBuffer[(_ringWritePos + index) % _ringBuffer.Length] * volumeGain;
                    }

                    var elapsedMs = _lastProcessUtc == DateTimeOffset.MinValue
                        ? 16.0
                        : Math.Clamp((now - _lastProcessUtc).TotalMilliseconds, 1, 250);
                    _lastProcessUtc = now;
                    wasSuspended = _analyzer.IsSilentSuspended;
                    bands = _analyzer.ProcessSamples(
                        _orderedSamples,
                        settings.SensitivityDb,
                        FilterCoefficient(settings.AttackMs, elapsedMs),
                        FilterCoefficient(settings.DecayMs, elapsedMs),
                        settings.IdleSuspendMs,
                        now,
                        settings.Mirror,
                        _captureSampleRate,
                        settings.MinFrequency,
                        settings.MaxFrequency,
                        settings.AverageSize);
                    isSuspended = _analyzer.IsSilentSuspended;
                }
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
        finally
        {
            Interlocked.Exchange(ref _processingTick, 0);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs args)
    {
        lock (_sync)
        {
            if (!_running)
            {
                return;
            }

            _running = false;
            CleanupCaptureLocked();
            StopRenderTimerLocked();
        }

        Task.Run(async () =>
        {
            await Task.Delay(1000).ConfigureAwait(false);
            Start();
        });
    }

    private void CleanupCaptureLocked()
    {
        DetachEndpointVolumeLocked();
        if (_capture is null)
        {
            _captureDevice?.Dispose();
            _captureDevice = null;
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
            try
            {
                _captureDevice?.Dispose();
            }
            catch
            {
            }
            finally
            {
                _captureDevice = null;
            }
        }
    }

    private void AttachEndpointVolumeLocked(MMDevice? device)
    {
        DetachEndpointVolumeLocked();
        if (device is null)
        {
            _endpointMuted = false;
            _endpointVolumeScalar = 1.0f;
            return;
        }

        try
        {
            var volume = device.AudioEndpointVolume;
            _endpointVolume = volume;
            _endpointMuted = volume.Mute;
            _endpointVolumeScalar = volume.MasterVolumeLevelScalar;
            volume.OnVolumeNotification += OnEndpointVolumeNotification;
        }
        catch
        {
            _endpointVolume = null;
            _endpointMuted = false;
            _endpointVolumeScalar = 1.0f;
        }
    }

    private void RefreshEndpointVolumeSnapshotLocked()
    {
        if (_endpointVolume is null)
        {
            return;
        }

        try
        {
            _endpointMuted = _endpointVolume.Mute;
            _endpointVolumeScalar = _endpointVolume.MasterVolumeLevelScalar;
        }
        catch
        {
        }
    }

    private void OnEndpointVolumeNotification(AudioVolumeNotificationData data)
    {
        _endpointMuted = data.Muted;
        _endpointVolumeScalar = data.MasterVolume;
    }

    private void DetachEndpointVolumeLocked()
    {
        if (_endpointVolume is not null)
        {
            try
            {
                _endpointVolume.OnVolumeNotification -= OnEndpointVolumeNotification;
            }
            catch
            {
            }
            finally
            {
                _endpointVolume = null;
            }
        }
    }

    private void StopRenderTimerLocked()
    {
        _renderTimer?.Dispose();
        _renderTimer = null;
    }

    public void Dispose() => Stop();

    private static float ReadSample(byte[] buffer, int offset, WaveFormat format, int bytesPerSample)
    {
        if (format.Encoding == WaveFormatEncoding.IeeeFloat && bytesPerSample == 4)
        {
            return BitConverter.ToSingle(buffer, offset);
        }

        if (bytesPerSample == 2)
        {
            return BitConverter.ToInt16(buffer, offset) / 32768f;
        }

        if (bytesPerSample == 3)
        {
            var value = buffer[offset] | buffer[offset + 1] << 8 | buffer[offset + 2] << 16;
            if ((value & 0x800000) != 0)
            {
                value |= unchecked((int)0xFF000000);
            }

            return value / 8388608f;
        }

        if (bytesPerSample == 4)
        {
            return BitConverter.ToInt32(buffer, offset) / 2147483648f;
        }

        return 0;
    }

    private static double FilterCoefficient(double durationMs, double elapsedMs) =>
        durationMs <= 0 ? 0 : Math.Pow(0.01, elapsedMs / durationMs);

    private static AudioSpectrumSettings NormalizeSettings(AudioSpectrumSettings settings)
    {
        var fftBufferSize = NormalizePowerOfTwo(settings.FftBufferSize, 8192);
        return settings with
        {
            BarCount = Math.Clamp(settings.BarCount, 2, 480),
            FftBufferSize = fftBufferSize,
            FftSize = Math.Clamp(settings.FftSize, 256, fftBufferSize),
            MinFrequency = Math.Max(0, settings.MinFrequency),
            MaxFrequency = Math.Max(settings.MinFrequency + 1, settings.MaxFrequency),
            SensitivityDb = Math.Clamp(settings.SensitivityDb, 1, 100),
            AverageSize = Math.Clamp(settings.AverageSize, 0, 6),
            AttackMs = Math.Clamp(settings.AttackMs, 0, 1000),
            DecayMs = Math.Clamp(settings.DecayMs, 0, 1000),
        };
    }

    private static int NormalizePowerOfTwo(int value, int fallback)
    {
        if (value < 256)
        {
            return fallback;
        }

        var normalized = 256;
        while (normalized < value && normalized < 32768)
        {
            normalized <<= 1;
        }

        return normalized;
    }
}
