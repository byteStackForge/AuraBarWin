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
        TaskbarInterop.SetAeroPeekButtonVisible(true);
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
        _reapplyTimer ??= new Timer(_ => ApplyCurrentState(), null, 150, 150);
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
        var cls = TaskbarInterop.GetWindowClassName(fg);
        var proc = TaskbarInterop.GetWindowProcessName(fg);
        var isMaximized = fg != IntPtr.Zero && TaskbarInterop.IsZoomed(fg);
        var aeroPeekActive = _settings.RegularOnAeroPeek && TaskbarInterop.IsCursorOverAeroPeekButton();

        TaskbarAccentMode mode = _settings.NormalState;
        string colorHex = _settings.NormalColorHex;
        int opacity = _settings.NormalOpacity;

        if (_settings.TaskViewOpen.Enabled && cls.Equals("MultitaskingViewFrame", StringComparison.OrdinalIgnoreCase))
        {
            mode = _settings.TaskViewOpen.Mode;
            colorHex = _settings.TaskViewOpen.ColorHex;
            opacity = _settings.TaskViewOpen.Opacity;
        }
        else if (_settings.StartMenuOpen.Enabled && proc.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase))
        {
            mode = _settings.StartMenuOpen.Mode;
            colorHex = _settings.StartMenuOpen.ColorHex;
            opacity = _settings.StartMenuOpen.Opacity;
        }
        else if (_settings.SearchOpen.Enabled &&
                 (proc.Equals("SearchApp", StringComparison.OrdinalIgnoreCase) ||
                  proc.Equals("SearchUI", StringComparison.OrdinalIgnoreCase) ||
                  proc.Equals("SearchHost", StringComparison.OrdinalIgnoreCase)))
        {
            mode = _settings.SearchOpen.Mode;
            colorHex = _settings.SearchOpen.ColorHex;
            opacity = _settings.SearchOpen.Opacity;
        }
        else if (_settings.MaximizedWindow.Enabled && isMaximized && !aeroPeekActive)
        {
            mode = _settings.MaximizedWindow.Mode;
            colorHex = _settings.MaximizedWindow.ColorHex;
            opacity = _settings.MaximizedWindow.Opacity;
        }

        var state = MapMode(mode);
        var abgr = mode == TaskbarAccentMode.Clear
            ? 0x00000000u
            : TaskbarInterop.ComposeAbgrColor(colorHex, mode == TaskbarAccentMode.Opaque ? 255 : opacity);

        foreach (var hwnd in TaskbarInterop.EnumerateTaskbarHandles(_settings.ApplyToSecondaryMonitors))
        {
            TaskbarInterop.ApplyAccent(hwnd, state, abgr);
        }

        var showPeek = _settings.PeekButtonMode switch
        {
            AeroPeekButtonMode.Always => true,
            AeroPeekButtonMode.Never => false,
            _ => mode != TaskbarAccentMode.Clear,
        };
        TaskbarInterop.SetAeroPeekButtonVisible(showPeek);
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
