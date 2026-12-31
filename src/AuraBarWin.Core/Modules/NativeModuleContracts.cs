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

public sealed record DisplayBrightnessInfo(
    string DeviceId,
    string FriendlyName,
    int BrightnessPercent,
    bool IsInternalPanel,
    string CommunicationMethod = "DDC/CI",
    bool IsSupported = true);

public interface IDisplayBrightnessService : IDisposable
{
    IReadOnlyList<DisplayBrightnessInfo> GetDisplays();
    Task SetBrightnessAsync(string deviceId, int percent, CancellationToken cancellationToken = default);
    void TurnOffDisplays();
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
