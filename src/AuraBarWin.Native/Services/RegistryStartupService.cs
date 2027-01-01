using AuraBarWin.Core.Modules;
using Microsoft.Win32;

namespace AuraBarWin.Native.Services;

public sealed class RegistryStartupService(string appName, string executablePath) : IStartupRegistrationService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string AutostartArgument = "--autostart";

    public bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        var value = key?.GetValue(appName) as string;
        return !string.IsNullOrWhiteSpace(value);
    }

    public void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
        if (key is null)
        {
            return;
        }

        if (enabled)
        {
            key.SetValue(appName, BuildCommandLine(executablePath));
        }
        else
        {
            key.DeleteValue(appName, throwOnMissingValue: false);
        }
    }

    public void EnsureAutostartArgument()
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return;
        }

        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        if (key?.GetValue(appName) is string currentValue &&
            !string.IsNullOrWhiteSpace(currentValue) &&
            !currentValue.Contains(AutostartArgument, StringComparison.OrdinalIgnoreCase))
        {
            key.SetValue(appName, BuildCommandLine(executablePath));
        }
    }

    public static string BuildCommandLine(string path) => $"\"{path}\" {AutostartArgument}";
}
