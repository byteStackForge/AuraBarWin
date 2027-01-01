using System.Runtime.InteropServices;
using Accessibility;

namespace AuraBarWin.Native.Win32;

public static class TaskbarAccessibility
{
    private static readonly Guid AccessibleInterfaceId = new("618736E0-3C3D-11CF-810C-00AA00389B71");

    public static bool TryGetTaskListContentWidth(IntPtr taskList, out int contentWidth)
    {
        contentWidth = 0;
        IAccessible? taskListAccessible = null;
        IAccessible? toolbarAccessible = null;
        try
        {
            taskListAccessible = GetAccessibleObjectFromWindow(taskList);
            if (taskListAccessible is null || !TryGetAccessibleLocation(taskListAccessible, 0, out var taskListBounds))
            {
                return false;
            }

            foreach (var child in GetAccessibleChildren(taskListAccessible))
            {
                if (child is not IAccessible accessibleChild)
                {
                    continue;
                }

                var isToolbar = Convert.ToInt32(accessibleChild.accRole[0]) == 22;
                if (isToolbar && toolbarAccessible is null)
                {
                    toolbarAccessible = accessibleChild;
                }
                else
                {
                    ReleaseComObject(accessibleChild);
                }
            }

            if (toolbarAccessible is null)
            {
                return false;
            }

            var childCount = toolbarAccessible.accChildCount;
            var maxRight = taskListBounds.Left;
            for (var childId = 1; childId <= childCount; childId++)
            {
                var state = Convert.ToInt32(toolbarAccessible.accState[childId]);
                if ((state & 0x18000) != 0)
                {
                    continue;
                }

                if (TryGetAccessibleLocation(toolbarAccessible, childId, out var childBounds) && childBounds.Width > 0)
                {
                    maxRight = Math.Max(maxRight, childBounds.Right);
                }
            }

            contentWidth = maxRight - taskListBounds.Left;
            return contentWidth > 0;
        }
        catch
        {
            contentWidth = 0;
            return false;
        }
        finally
        {
            ReleaseComObject(toolbarAccessible);
            ReleaseComObject(taskListAccessible);
        }
    }

    private static IAccessible? GetAccessibleObjectFromWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        var guid = AccessibleInterfaceId;
        return AccessibleObjectFromWindow(hwnd, 0, ref guid, out var accessible) == 0
            ? accessible as IAccessible
            : null;
    }

    private static object?[] GetAccessibleChildren(IAccessible accessible)
    {
        var childCount = accessible.accChildCount;
        if (childCount <= 0)
        {
            return [];
        }

        var children = new object?[childCount];
        return AccessibleChildren(accessible, 0, childCount, children, out _) == 0 ? children : [];
    }

    private static bool TryGetAccessibleLocation(IAccessible accessible, int childId, out TaskbarInterop.Rect bounds)
    {
        bounds = default;
        try
        {
            accessible.accLocation(out var left, out var top, out var width, out var height, childId);
            bounds = new TaskbarInterop.Rect
            {
                Left = left,
                Top = top,
                Right = left + width,
                Bottom = top + height,
            };
            return width > 0 && height > 0;
        }
        catch
        {
            return false;
        }
    }

    private static void ReleaseComObject(object? accessible)
    {
        if (accessible is not null && Marshal.IsComObject(accessible))
        {
            Marshal.FinalReleaseComObject(accessible);
        }
    }

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(
        IntPtr hwnd,
        uint objectId,
        ref Guid interfaceId,
        [MarshalAs(UnmanagedType.IUnknown)] out object? accessible);

    [DllImport("oleacc.dll")]
    private static extern int AccessibleChildren(
        IAccessible accessible,
        int childStart,
        int childCount,
        [Out] object?[] children,
        out int obtained);
}
