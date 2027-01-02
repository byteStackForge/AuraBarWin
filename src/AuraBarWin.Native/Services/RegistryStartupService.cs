using System.Diagnostics;
using System.Security.Principal;
using AuraBarWin.Core.Modules;
using Microsoft.Win32;

namespace AuraBarWin.Native.Services;

public sealed class RegistryStartupService(string appName, string executablePath) : IStartupRegistrationService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppConfigKeyPath = @"Software\AuraBarWin";
    private const string PreferAdminValueName = "PreferAdmin";
    public const string ElevatedTaskName = "AuraBarWin_AutoStart";
    public const string AutostartArgument = "--autostart";

    public bool IsEnabled()
    {
        if (IsRegistryRunEnabled())
        {
            return true;
        }

        return IsElevatedTaskPresent();
    }

    public void SetEnabled(bool enabled) => SetEnabled(enabled, runAsAdministrator: false);

    public void SetEnabled(bool enabled, bool runAsAdministrator)
    {
        if (!enabled)
        {
            DeleteRegistryRunValue();
            TryDeleteElevatedTask();
            return;
        }

        if (runAsAdministrator && IsCurrentProcessAdministrator())
        {
            if (TryCreateOrUpdateElevatedTask(executablePath))
            {
                DeleteRegistryRunValue();
                return;
            }
        }

        WriteRegistryRunValue(executablePath);
        if (!runAsAdministrator && IsCurrentProcessAdministrator())
        {
            TryDeleteElevatedTask();
        }
    }

    public void EnsureAutostartArgument(bool runAsAdministrator = false)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return;
        }

        if (runAsAdministrator && IsCurrentProcessAdministrator() && IsEnabled())
        {
            if (TryCreateOrUpdateElevatedTask(executablePath))
            {
                DeleteRegistryRunValue();
                return;
            }
        }

        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        if (key?.GetValue(appName) is string currentValue &&
            !string.IsNullOrWhiteSpace(currentValue) &&
            !currentValue.Contains(AutostartArgument, StringComparison.OrdinalIgnoreCase))
        {
            key.SetValue(appName, BuildCommandLine(executablePath));
        }
    }

    public static bool? ReadInstallerPreferAdmin()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(AppConfigKeyPath, writable: false);
            if (key?.GetValue(PreferAdminValueName) is int value)
            {
                return value != 0;
            }
        }
        catch
        {
        }

        return null;
    }

    public static void WriteInstallerPreferAdmin(bool preferAdmin)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(AppConfigKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(AppConfigKeyPath);
            key?.SetValue(PreferAdminValueName, preferAdmin ? 1 : 0, RegistryValueKind.DWord);
        }
        catch
        {
        }
    }

    public static string BuildCommandLine(string path) => $"\"{path}\" {AutostartArgument}";

    private bool IsRegistryRunEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        var value = key?.GetValue(appName) as string;
        return !string.IsNullOrWhiteSpace(value);
    }

    private void WriteRegistryRunValue(string path)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
        key?.SetValue(appName, BuildCommandLine(path));
    }

    private void DeleteRegistryRunValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(appName, throwOnMissingValue: false);
    }

    private static bool IsCurrentProcessAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsElevatedTaskPresent()
    {
        return RunSchtasks($"/Query /TN \"{ElevatedTaskName}\"") == 0;
    }

    private static bool TryCreateOrUpdateElevatedTask(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var command = $"\\\"{path}\\\" {AutostartArgument}";
        return RunSchtasks($"/Create /TN \"{ElevatedTaskName}\" /TR \"{command}\" /SC ONLOGON /RL HIGHEST /F") == 0;
    }

    private static void TryDeleteElevatedTask()
    {
        _ = RunSchtasks($"/Delete /TN \"{ElevatedTaskName}\" /F");
    }

    private static int RunSchtasks(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("schtasks.exe", arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process is null)
            {
                return -1;
            }

            process.WaitForExit(5000);
            return process.HasExited ? process.ExitCode : -1;
        }
        catch
        {
            return -1;
        }
    }
}
