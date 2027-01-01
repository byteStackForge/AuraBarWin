using System.Runtime.InteropServices;
using AuraBarWin.Core.Settings;
using AuraBarWin.Native.Win32;

namespace AuraBarWin.Native.Services;

public sealed class TaskbarIconCenteringService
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

    private TaskbarIconSettings _settings = new();
    private IntPtr _rebar;
    private IntPtr _taskListContainer;
    private IntPtr _taskList;
    private bool _hasOriginalLayout;
    private int _originalClientX;
    private int _originalClientY;
    private int _originalTaskListOffsetFromTaskbar;
    private bool _isAnimating;
    private int _animationStartX;
    private int _animationTargetX;
    private int _animationTargetY;
    private double _animationDurationMs;
    private DateTimeOffset _animationStartedUtc;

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
        if (!_settings.DynamicCentering)
        {
            return false;
        }

        if (!TryGetPrimaryLayout(out var layout) || layout.Taskbar.Width < layout.Taskbar.Height)
        {
            _isAnimating = false;
            RestoreOriginalPosition();
            return false;
        }

        EnsureOriginalLayout(layout);
        var dpiScale = layout.Dpi / 96.0;
        var nativeLeft = layout.Taskbar.Left + _originalTaskListOffsetFromTaskbar;
        var nativeRight = layout.TrayBounds.Width > 0 ? layout.TrayBounds.Left : layout.Taskbar.Right;
        var iconContentWidth = TaskbarAccessibility.TryGetTaskListContentWidth(layout.TaskList, out var accessibilityWidth)
            ? accessibilityWidth
            : layout.TaskListBounds.Width;
        var targetTaskListLeft = TaskbarIconCenteringPolicy.ResolveCenteredIconLeft(
            nativeLeft,
            nativeRight,
            layout.Taskbar.Top,
            layout.Taskbar.Bottom,
            iconContentWidth,
            _settings.HorizontalOffset * dpiScale,
            obstacles,
            Math.Round(8 * dpiScale));
        if (targetTaskListLeft is null)
        {
            _isAnimating = false;
            RestoreOriginalPosition();
            return false;
        }

        var targetClientX = (int)Math.Round(targetTaskListLeft.Value - layout.ContainerBounds.Left);
        var currentClientX = layout.TaskListBounds.Left - layout.ContainerBounds.Left;
        var targetClientY = layout.TaskListBounds.Top - layout.ContainerBounds.Top;

        if (_isAnimating && _settings.SmoothAnimation && targetClientX == _animationTargetX)
        {
            return true;
        }

        _animationTargetY = targetClientY;
        if (!_settings.SmoothAnimation || Math.Abs(currentClientX - targetClientX) <= 1)
        {
            _isAnimating = false;
            if (Math.Abs(currentClientX - targetClientX) > 0)
            {
                MoveTaskList(targetClientX, targetClientY);
            }

            return false;
        }

        _animationStartX = currentClientX;
        _animationTargetX = targetClientX;
        _animationDurationMs = Math.Clamp(_settings.AnimationDurationMs, 80, 400);
        _animationStartedUtc = DateTimeOffset.UtcNow;
        _isAnimating = true;
        return true;
    }

    public bool TickAnimation()
    {
        if (!_isAnimating || _taskList == IntPtr.Zero)
        {
            return false;
        }

        var elapsed = (DateTimeOffset.UtcNow - _animationStartedUtc).TotalMilliseconds;
        var progress = Math.Clamp(elapsed / Math.Max(1, _animationDurationMs), 0, 1);
        var eased = 1 - Math.Pow(1 - progress, 3);
        var currentX = (int)Math.Round(_animationStartX + (_animationTargetX - _animationStartX) * eased);
        MoveTaskList(currentX, _animationTargetY);

        if (progress >= 1)
        {
            _isAnimating = false;
            MoveTaskList(_animationTargetX, _animationTargetY);
        }

        return _isAnimating;
    }

    public void Restore()
    {
        _isAnimating = false;
        RestoreOriginalPosition();
        _rebar = IntPtr.Zero;
        _taskListContainer = IntPtr.Zero;
        _taskList = IntPtr.Zero;
        _hasOriginalLayout = false;
        _originalTaskListOffsetFromTaskbar = 0;
    }

    private void EnsureOriginalLayout(NativeLayout layout)
    {
        if (_hasOriginalLayout && _rebar == layout.Rebar && _taskListContainer == layout.TaskListContainer && _taskList == layout.TaskList)
        {
            return;
        }

        RestoreOriginalPosition();
        _rebar = layout.Rebar;
        _taskListContainer = layout.TaskListContainer;
        _taskList = layout.TaskList;
        _originalClientX = layout.TaskListBounds.Left - layout.ContainerBounds.Left;
        _originalClientY = layout.TaskListBounds.Top - layout.ContainerBounds.Top;
        _originalTaskListOffsetFromTaskbar = layout.TaskListBounds.Left - layout.Taskbar.Left;
        _hasOriginalLayout = true;
        _isAnimating = false;
    }

    private void RestoreOriginalPosition()
    {
        _isAnimating = false;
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
        if (_taskList == IntPtr.Zero)
        {
            return;
        }

        TaskbarInterop.SetWindowPos(
            _taskList,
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
