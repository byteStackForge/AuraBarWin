using System.Diagnostics;
using System.Runtime.InteropServices;
using AuraBarWin.Core.Settings;
using AuraBarWin.Native.Win32;

namespace AuraBarWin.Native.Services;

public sealed class TaskbarIconCenteringService : IDisposable
{
    private readonly record struct NativeLayout(
        IntPtr Rebar,
        IntPtr TaskListContainer,
        IntPtr TaskList,
        TaskbarInterop.Rect Taskbar,
        TaskbarInterop.Rect RebarBounds,
        TaskbarInterop.Rect ContainerBounds,
        TaskbarInterop.Rect TaskListBounds,
        TaskbarInterop.Rect TrayBounds,
        uint Dpi);

    private readonly object _animSync = new();
    private TaskbarIconSettings _settings = new();
    private IntPtr _rebar;
    private IntPtr _taskListContainer;
    private IntPtr _taskList;
    private bool _hasOriginalLayout;
    private bool _rebarRedrawSuppressed;
    private int _originalClientX;
    private int _originalClientY;
    private int _originalTaskListOffsetFromTaskbar;
    private bool _hasAppliedPosition;
    private int _lastAppliedClientX;
    private int _lastTrayWidth;
    private int _lastTrayLeft;
    private bool _isAnimating;
    private double _animationStartX;
    private double _animationCurrentX;
    private int _animationTargetX;
    private int _animationTargetY;
    private double _animationDurationMs;
    private long _animationStartedTimestamp;
    private int _animationVersion;
    private bool _disposed;

    public double LastIconContentWidthDip { get; private set; }

    public void Apply(TaskbarIconSettings settings)
    {
        _settings = settings;
        if (!settings.DynamicCentering)
        {
            Restore();
        }
    }

    public bool Refresh(IReadOnlyList<TaskbarOverlayBounds> obstacles)
    {
        if (_disposed || !_settings.DynamicCentering)
        {
            return false;
        }

        if (!TryGetPrimaryLayout(out var layout) || layout.Taskbar.Width < layout.Taskbar.Height)
        {
            StopAnimation();
            RestoreOriginalPosition();
            return false;
        }

        EnsureOriginalLayout(layout);
        EnsureRebarRedrawSuppressed();

        var dpiScale = layout.Dpi / 96.0;
        var nativeLeft = layout.Taskbar.Left + _originalTaskListOffsetFromTaskbar;
        var nativeRight = layout.TrayBounds.Width > 0 ? layout.TrayBounds.Left : layout.Taskbar.Right;

        var trayChanged = _lastTrayWidth > 0 &&
                          (layout.TrayBounds.Width != _lastTrayWidth || layout.TrayBounds.Left != _lastTrayLeft);
        _lastTrayWidth = layout.TrayBounds.Width;
        _lastTrayLeft = layout.TrayBounds.Left;

        var iconContentWidth = TaskbarAccessibility.TryGetTaskListContentWidth(layout.TaskList, out var accessibilityWidth)
            ? accessibilityWidth
            : layout.TaskListBounds.Width;
        LastIconContentWidthDip = dpiScale > 0 ? iconContentWidth / dpiScale : iconContentWidth;

        double? preferredCenterX = _settings.KeepVisualCenter
            ? layout.Taskbar.Left + layout.Taskbar.Width / 2.0
            : null;
        var targetTaskListLeft = TaskbarIconCenteringPolicy.ResolveCenteredIconLeft(
            nativeLeft,
            nativeRight,
            layout.Taskbar.Top,
            layout.Taskbar.Bottom,
            iconContentWidth,
            _settings.HorizontalOffset * dpiScale,
            obstacles,
            Math.Round(8 * dpiScale),
            preferredCenterX);
        if (targetTaskListLeft is null)
        {
            StopAnimation();
            RestoreOriginalPosition();
            return false;
        }

        var targetClientX = (int)Math.Round(targetTaskListLeft.Value - layout.ContainerBounds.Left);
        var actualClientX = layout.TaskListBounds.Left - layout.ContainerBounds.Left;
        var targetClientY = layout.TaskListBounds.Top - layout.ContainerBounds.Top;

        if (trayChanged && _hasAppliedPosition)
        {
            CommitTrayResizeWithoutFlash(targetClientX, targetClientY);
            _lastAppliedClientX = targetClientX;
            return false;
        }

        // If Explorer momentarily reset MSTaskListWClass back to original x=0, snap back immediately instead of animating from far left.
        var explorerResetDetected = _hasAppliedPosition &&
                                    Math.Abs(actualClientX - _originalClientX) <= 2 &&
                                    Math.Abs(_lastAppliedClientX - _originalClientX) > 10;
        if (explorerResetDetected)
        {
            if (Math.Abs(targetClientX - _lastAppliedClientX) <= 2)
            {
                StopAnimation();
                MoveTaskList(targetClientX, targetClientY);
                _lastAppliedClientX = targetClientX;
                return false;
            }

            MoveTaskList(_lastAppliedClientX, targetClientY);
            actualClientX = _lastAppliedClientX;
        }

        lock (_animSync)
        {
            if (_isAnimating)
            {
                if (!_settings.SmoothAnimation)
                {
                    _isAnimating = false;
                    _animationVersion++;
                    MoveTaskList(targetClientX, targetClientY);
                    _lastAppliedClientX = targetClientX;
                    _hasAppliedPosition = true;
                    return false;
                }

                if (Math.Abs(targetClientX - _animationTargetX) <= 2)
                {
                    _animationTargetY = targetClientY;
                    return true;
                }

                // Retarget smoothly from current interpolated position without restarting from 0 or jumping.
                _animationStartX = _animationCurrentX;
                _animationTargetX = targetClientX;
                _animationTargetY = targetClientY;
                _animationDurationMs = Math.Clamp(_settings.AnimationDurationMs, 80, 400);
                _animationStartedTimestamp = Stopwatch.GetTimestamp();
                return true;
            }
        }

        var startX = _hasAppliedPosition && Math.Abs(actualClientX - _lastAppliedClientX) <= 2
            ? _lastAppliedClientX
            : actualClientX;
        var delta = Math.Abs(startX - targetClientX);

        if (!_settings.SmoothAnimation || delta <= 2)
        {
            if (Math.Abs(actualClientX - targetClientX) > 0)
            {
                MoveTaskList(targetClientX, targetClientY);
            }

            _lastAppliedClientX = targetClientX;
            _hasAppliedPosition = true;
            return false;
        }

        StartSmoothAnimation(layout.TaskList, startX, targetClientX, targetClientY);
        return true;
    }

    public void Restore()
    {
        StopAnimation();
        RestoreOriginalPosition();
        RestoreRebarRedraw();
        _rebar = IntPtr.Zero;
        _taskListContainer = IntPtr.Zero;
        _taskList = IntPtr.Zero;
        _hasOriginalLayout = false;
        _hasAppliedPosition = false;
        _originalTaskListOffsetFromTaskbar = 0;
        _lastAppliedClientX = 0;
        _lastTrayWidth = 0;
        _lastTrayLeft = 0;
        LastIconContentWidthDip = 0;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Restore();
    }

    private void StartSmoothAnimation(IntPtr taskList, double startX, int targetX, int targetY)
    {
        int version;
        lock (_animSync)
        {
            _animationStartX = startX;
            _animationCurrentX = startX;
            _animationTargetX = targetX;
            _animationTargetY = targetY;
            _animationDurationMs = Math.Clamp(_settings.AnimationDurationMs, 80, 400);
            _animationStartedTimestamp = Stopwatch.GetTimestamp();
            _isAnimating = true;
            _hasAppliedPosition = true;
            version = ++_animationVersion;
        }

        ThreadPool.QueueUserWorkItem(_ => RunAnimationLoop(taskList, version));
    }

    private void RunAnimationLoop(IntPtr taskList, int version)
    {
        var ticksPerMs = Stopwatch.Frequency / 1000.0;
        var lastSentX = int.MinValue;
        while (!_disposed)
        {
            double nextX;
            int targetY;
            int finalTargetX;
            bool finished;
            lock (_animSync)
            {
                if (!_isAnimating || _animationVersion != version || _taskList != taskList)
                {
                    return;
                }

                var elapsedMs = (Stopwatch.GetTimestamp() - _animationStartedTimestamp) / ticksPerMs;
                var progress = Math.Clamp(elapsedMs / Math.Max(1.0, _animationDurationMs), 0.0, 1.0);
                var eased = 1.0 - Math.Pow(1.0 - progress, 3);
                nextX = _animationStartX + (_animationTargetX - _animationStartX) * eased;
                _animationCurrentX = nextX;
                targetY = _animationTargetY;
                finalTargetX = _animationTargetX;
                finished = progress >= 1.0;
                if (finished)
                {
                    _isAnimating = false;
                    _lastAppliedClientX = finalTargetX;
                }
            }

            var pixelX = finished ? finalTargetX : (int)Math.Round(nextX);
            if (pixelX != lastSentX)
            {
                MoveTaskListHandle(taskList, pixelX, targetY);
                lastSentX = pixelX;
                _lastAppliedClientX = pixelX;
            }

            if (finished)
            {
                return;
            }

            Thread.Sleep(6);
        }
    }

    private void StopAnimation()
    {
        lock (_animSync)
        {
            _isAnimating = false;
            _animationVersion++;
        }
    }

    private void EnsureRebarRedrawSuppressed()
    {
        if (_rebarRedrawSuppressed || _rebar == IntPtr.Zero)
        {
            return;
        }

        TaskbarInterop.SendMessage(_rebar, TaskbarInterop.WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
        _rebarRedrawSuppressed = true;
    }

    private void RestoreRebarRedraw()
    {
        if (!_rebarRedrawSuppressed || _rebar == IntPtr.Zero)
        {
            _rebarRedrawSuppressed = false;
            return;
        }

        TaskbarInterop.SendMessage(_rebar, TaskbarInterop.WmSetRedraw, (IntPtr)1, IntPtr.Zero);
        TaskbarInterop.RedrawWindow(
            _rebar,
            IntPtr.Zero,
            IntPtr.Zero,
            TaskbarInterop.RdwInvalidate | TaskbarInterop.RdwErase | TaskbarInterop.RdwFrame | TaskbarInterop.RdwAllChildren | TaskbarInterop.RdwUpdateNow);
        _rebarRedrawSuppressed = false;
    }

    private void CommitTrayResizeWithoutFlash(int holdX, int holdY)
    {
        if (_rebar == IntPtr.Zero || _taskList == IntPtr.Zero)
        {
            return;
        }

        StopAnimation();
        MoveTaskList(holdX, holdY);
        if (_rebarRedrawSuppressed)
        {
            TaskbarInterop.SendMessage(_rebar, TaskbarInterop.WmSetRedraw, (IntPtr)1, IntPtr.Zero);
            MoveTaskList(holdX, holdY);
            TaskbarInterop.SendMessage(_rebar, TaskbarInterop.WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
            MoveTaskList(holdX, holdY);
        }
    }

    private void EnsureOriginalLayout(NativeLayout layout)
    {
        if (_hasOriginalLayout && _rebar == layout.Rebar && _taskListContainer == layout.TaskListContainer && _taskList == layout.TaskList)
        {
            return;
        }

        StopAnimation();
        RestoreOriginalPosition();
        RestoreRebarRedraw();
        _rebar = layout.Rebar;
        _taskListContainer = layout.TaskListContainer;
        _taskList = layout.TaskList;
        _originalClientX = layout.TaskListBounds.Left - layout.ContainerBounds.Left;
        _originalClientY = layout.TaskListBounds.Top - layout.ContainerBounds.Top;
        _originalTaskListOffsetFromTaskbar = layout.TaskListBounds.Left - layout.Taskbar.Left;
        _hasOriginalLayout = true;
        _hasAppliedPosition = false;
        _lastAppliedClientX = _originalClientX;
        _lastTrayWidth = layout.TrayBounds.Width;
        _lastTrayLeft = layout.TrayBounds.Left;
    }

    private void RestoreOriginalPosition()
    {
        StopAnimation();
        if (!_hasOriginalLayout || _taskList == IntPtr.Zero || _taskListContainer == IntPtr.Zero)
        {
            return;
        }

        if (TaskbarInterop.GetWindowRect(_taskList, out var current) &&
            TaskbarInterop.GetWindowRect(_taskListContainer, out var container) &&
            current.Left - container.Left == _originalClientX &&
            current.Top - container.Top == _originalClientY)
        {
            return;
        }

        MoveTaskList(_originalClientX, _originalClientY);
    }

    private void MoveTaskList(int clientX, int clientY)
    {
        MoveTaskListHandle(_taskList, clientX, clientY);
    }

    private static void MoveTaskListHandle(IntPtr taskList, int clientX, int clientY)
    {
        if (taskList == IntPtr.Zero)
        {
            return;
        }

        TaskbarInterop.SetWindowPos(
            taskList,
            IntPtr.Zero,
            clientX,
            clientY,
            0,
            0,
            TaskbarInterop.SwpNoSize |
            TaskbarInterop.SwpNoZOrder |
            TaskbarInterop.SwpNoActivate |
            TaskbarInterop.SwpNoSendChanging |
            TaskbarInterop.SwpAsyncWindowPos);
    }

    private static bool TryGetPrimaryLayout(out NativeLayout layout)
    {
        layout = default;
        var taskbar = TaskbarInterop.FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero)
        {
            return false;
        }

        var rebar = TaskbarInterop.FindWindowEx(taskbar, IntPtr.Zero, "ReBarWindow32", null);
        var container = TaskbarInterop.FindWindowEx(rebar, IntPtr.Zero, "MSTaskSwWClass", null);
        var taskList = TaskbarInterop.FindWindowEx(container, IntPtr.Zero, "MSTaskListWClass", null);
        if (rebar == IntPtr.Zero || container == IntPtr.Zero || taskList == IntPtr.Zero)
        {
            return false;
        }

        if (!TaskbarInterop.GetWindowRect(taskbar, out var taskbarBounds) ||
            !TaskbarInterop.GetWindowRect(rebar, out var rebarBounds) ||
            !TaskbarInterop.GetWindowRect(container, out var containerBounds) ||
            !TaskbarInterop.GetWindowRect(taskList, out var taskListBounds) ||
            taskListBounds.Width <= 0)
        {
            return false;
        }

        var tray = TaskbarInterop.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        TaskbarInterop.GetWindowRect(tray, out var trayBounds);
        var dpi = GetDpiForWindow(taskbar);
        layout = new NativeLayout(
            rebar,
            container,
            taskList,
            taskbarBounds,
            rebarBounds,
            containerBounds,
            taskListBounds,
            trayBounds,
            dpi == 0 ? 96 : dpi);
        return true;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
