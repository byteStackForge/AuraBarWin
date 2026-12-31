using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Settings;
using AuraBarWin.Native.Win32;

namespace AuraBarWin.Native.Services;

public sealed class Win10TaskbarAppearanceService : ITaskbarAppearanceService
{
    private TaskbarAppearanceSettings _settings = new();
    private Timer? _reapplyTimer;
    private bool _disposed;

    public void Apply(TaskbarAppearanceSettings settings)
    {
        _settings = settings;
        if (!settings.Enabled)
        {
            StopTimer();
            _ = Task.Run(RestoreDefault);
            return;
        }

        _ = Task.Run(ApplyCurrentState);
        EnsureTimerRunning();
    }

    public void RestoreDefault()
    {
        foreach (var hwnd in TaskbarInterop.EnumerateTaskbarHandles(_settings.ApplyToSecondaryMonitors))
        {
            TaskbarInterop.ApplyAccent(hwnd, TaskbarInterop.AccentState.AccentDisabled, 0);
            TaskbarInterop.SendMessage(hwnd, TaskbarInterop.WmDwmCompositionChanged, (IntPtr)1, IntPtr.Zero);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopTimer();
        RestoreDefault();
    }

    private void EnsureTimerRunning()
    {
        _reapplyTimer ??= new Timer(_ => ApplyCurrentState(), null, 300, 300);
    }

    private void StopTimer()
    {
        _reapplyTimer?.Dispose();
        _reapplyTimer = null;
    }

    private void ApplyCurrentState()
    {
        if (_disposed || !_settings.Enabled)
        {
            return;
        }

        var fg = TaskbarInterop.GetForegroundWindow();
        var isMaximized = fg != IntPtr.Zero && TaskbarInterop.IsZoomed(fg);
        var mode = isMaximized ? _settings.MaximizedWindowState : _settings.NormalState;
        var state = MapMode(mode);
        var color = mode == TaskbarAccentMode.Clear
            ? 0x00000000u
            : TaskbarInterop.ParseArgbHexToAbgr(_settings.TintHex);

        foreach (var hwnd in TaskbarInterop.EnumerateTaskbarHandles(_settings.ApplyToSecondaryMonitors))
        {
            TaskbarInterop.ApplyAccent(hwnd, state, color);
        }
    }

    private static TaskbarInterop.AccentState MapMode(TaskbarAccentMode mode) => mode switch
    {
        TaskbarAccentMode.Clear => TaskbarInterop.AccentState.AccentEnableTransparentGradient,
        TaskbarAccentMode.Blur => TaskbarInterop.AccentState.AccentEnableBlurBehind,
        TaskbarAccentMode.Acrylic => TaskbarInterop.AccentState.AccentEnableAcrylicBlurBehind,
        TaskbarAccentMode.Opaque => TaskbarInterop.AccentState.AccentEnableGradient,
        _ => TaskbarInterop.AccentState.AccentDisabled,
    };
}
