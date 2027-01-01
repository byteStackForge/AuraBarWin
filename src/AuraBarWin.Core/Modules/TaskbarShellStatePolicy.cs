namespace AuraBarWin.Core.Modules;

public static class TaskbarShellStatePolicy
{
    public static bool ResolveShellExperienceOpen(bool? isVisible, bool isForeground)
    {
        return isForeground || isVisible == true;
    }
}
