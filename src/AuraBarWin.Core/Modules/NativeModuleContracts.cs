using AuraBarWin.Core.Settings;

namespace AuraBarWin.Core.Modules;

public interface ITaskbarAppearanceService : IDisposable
{
    void Apply(TaskbarAppearanceSettings settings);
    void RestoreDefault();
}

public interface IAudioSpectrumService : IDisposable
{
    bool IsSuspendedForSilence { get; }
    void Configure(AudioSpectrumSettings settings);
    void Start();
    void Stop();
}

public interface ITaskbarMonitorBarService : IDisposable
{
    void Configure(TaskbarMonitorBarSettings settings);
    void AttachToTaskbar();
    void DetachFromTaskbar();
}

public sealed record AudioEndpointInfo(string Id, string FriendlyName, bool IsDefault, int VolumePercent, bool IsMuted);

public sealed record AudioSessionInfo(int ProcessId, string DisplayName, int VolumePercent, bool IsMuted);

public interface IAudioControlService : IDisposable
{
    IReadOnlyList<AudioEndpointInfo> GetOutputDevices();
    void SetDefaultOutputDevice(string deviceId);
    void SetMasterVolume(int percent);
    void SetMasterMute(bool muted);
    IReadOnlyList<AudioSessionInfo> GetActiveSessions();
    void SetSessionVolume(int processId, int percent);
}

public sealed record DisplayBrightnessInfo(string DeviceId, string FriendlyName, int BrightnessPercent, bool IsInternalPanel);

public interface IDisplayBrightnessService : IDisposable
{
    IReadOnlyList<DisplayBrightnessInfo> GetDisplays();
    Task SetBrightnessAsync(string deviceId, int percent, CancellationToken cancellationToken = default);
}

public interface IFullscreenDetector
{
    bool IsFullscreenAppActive();
}

public interface IStartupRegistrationService
{
    bool IsEnabled();
    void SetEnabled(bool enabled);
}
