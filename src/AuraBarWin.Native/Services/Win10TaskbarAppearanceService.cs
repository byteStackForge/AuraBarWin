using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Settings;
using AuraBarWin.Native.Win32;

namespace AuraBarWin.Native.Services;

public sealed class Win10TaskbarAppearanceService : ITaskbarAppearanceService
{
    private readonly object _sync = new();
    private readonly Dictionary<IntPtr, (TaskbarInterop.AccentState State, uint Color)> _appliedStates = [];
    private readonly TaskbarRefreshTracker _refreshTracker = new();
    private TaskbarAppearanceSettings _settings = new();
    private Timer? _reapplyTimer;
    private bool? _peekVisible;
    private bool _disposed;

    public void Apply(TaskbarAppearanceSettings settings)
    {
        lock (_sync)
        {
            _settings = settings;
            _appliedStates.Clear();
            _refreshTracker.Invalidate();
            _peekVisible = null;
        }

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
        lock (_sync)
        {
            TaskbarInterop.SetAeroPeekButtonVisible(true);
            foreach (var hwnd in TaskbarInterop.EnumerateTaskbarHandles(includeSecondary: true))
            {
                TaskbarInterop.ApplyAccent(hwnd, TaskbarInterop.AccentState.AccentDisabled, 0);
                TaskbarInterop.SendMessage(hwnd, TaskbarInterop.WmDwmCompositionChanged, (IntPtr)1, IntPtr.Zero);
            }

            _appliedStates.Clear();
            _refreshTracker.Invalidate();
            _peekVisible = true;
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
        _reapplyTimer ??= new Timer(_ => ApplyCurrentState(), null, 50, 50);
    }

    private void StopTimer()
    {
        _reapplyTimer?.Dispose();
        _reapplyTimer = null;
    }

    private void ApplyCurrentState()
    {
        lock (_sync)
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
            var shellVisibility = TaskbarInterop.GetStartAndSearchVisibility();
            var startMenuOpen = TaskbarShellStatePolicy.ResolveShellExperienceOpen(
                shellVisibility.StartMenuOpen,
                proc.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase));
            var searchOpen = TaskbarShellStatePolicy.ResolveShellExperienceOpen(
                shellVisibility.SearchOpen,
                proc.Equals("SearchApp", StringComparison.OrdinalIgnoreCase) ||
                proc.Equals("SearchUI", StringComparison.OrdinalIgnoreCase) ||
                proc.Equals("SearchHost", StringComparison.OrdinalIgnoreCase));
            var shellState = $"{fg.ToInt64():X}|{cls}|{proc}|{isMaximized}|{aeroPeekActive}|{startMenuOpen}|{searchOpen}";
            var refreshRequested = _refreshTracker.ShouldForceReapply(shellState);

            TaskbarAccentMode mode = _settings.NormalState;
            string colorHex = _settings.NormalColorHex;
            int opacity = _settings.NormalOpacity;

            if (_settings.TaskViewOpen.Enabled && cls.Equals("MultitaskingViewFrame", StringComparison.OrdinalIgnoreCase))
            {
                mode = _settings.TaskViewOpen.Mode;
                colorHex = _settings.TaskViewOpen.ColorHex;
                opacity = _settings.TaskViewOpen.Opacity;
            }
            else if (_settings.StartMenuOpen.Enabled && startMenuOpen)
            {
                mode = _settings.StartMenuOpen.Mode;
                colorHex = _settings.StartMenuOpen.ColorHex;
                opacity = _settings.StartMenuOpen.Opacity;
            }
            else if (_settings.SearchOpen.Enabled && searchOpen)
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

            if (TaskbarShellStatePolicy.ShouldInvalidateAppliedStates(refreshRequested, mode))
            {
                _appliedStates.Clear();
            }

            var state = MapMode(mode);
            var abgr = mode == TaskbarAccentMode.Clear
                ? 0x00000000u
                : TaskbarInterop.ComposeAbgrColor(colorHex, mode == TaskbarAccentMode.Opaque ? 255 : opacity);

            foreach (var hwnd in TaskbarInterop.EnumerateTaskbarHandles(_settings.ApplyToSecondaryMonitors))
            {
                if (_appliedStates.TryGetValue(hwnd, out var applied) && applied.State == state && applied.Color == abgr)
                {
                    var isCurrent = state == TaskbarInterop.AccentState.AccentEnableTransparentGradient
                        ? TaskbarInterop.IsAccentCurrent(hwnd, state, abgr)
                        : null;
                    if (isCurrent != false)
                    {
                        continue;
                    }
                }

                if (TaskbarInterop.ApplyAccent(hwnd, state, abgr))
                {
                    _appliedStates[hwnd] = (state, abgr);
                }
            }

            var showPeek = _settings.PeekButtonMode switch
            {
                AeroPeekButtonMode.Always => true,
                AeroPeekButtonMode.Never => false,
                _ => mode != TaskbarAccentMode.Clear,
            };
            if (_peekVisible != showPeek)
            {
                TaskbarInterop.SetAeroPeekButtonVisible(showPeek);
                _peekVisible = showPeek;
            }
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
