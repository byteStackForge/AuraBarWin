using AuraBarWin.Core.Settings;

namespace AuraBarWin.Core.Modules;

public static class TaskbarShellStatePolicy
{
    public static bool ResolveShellExperienceOpen(bool? isVisible, bool isForeground)
    {
        return isVisible ?? isForeground;
    }

    public static bool ShouldInvalidateAppliedStates(bool refreshRequested, TaskbarAccentMode targetMode)
    {
        return refreshRequested && targetMode != TaskbarAccentMode.Clear;
    }
}
