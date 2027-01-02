using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using AuraBarWin.Core.Optimization;
using Microsoft.Win32;

namespace AuraBarWin.Native.Services;

public sealed record TweakOperationResult(bool Success, string Message);

public sealed class Win10SystemOptimizerService
{
    private const int HwndBroadcast = 0xFFFF;
    private const uint WmSettingChange = 0x001A;
    private const uint SmtoAbortIfHung = 0x0002;

    public bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public IReadOnlyList<SystemTweakState> InspectAll()
    {
        return SystemTweakCatalog.AllTweaks.Select(InspectOne).ToList();
    }

    public SystemTweakState InspectOne(SystemTweakDefinition definition)
    {
        var optimized = definition.Id switch
        {
            "disable-wsearch" => IsServiceDisabled("WSearch"),
            "disable-sysmain" => IsServiceDisabled("SysMain") && ReadLMDword(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "EnablePrefetcher", 3) == 0,
            "disable-defrag-task" => IsScheduledDefragDisabled(),
            "enable-ssd-trim" => RunCommand("fsutil", "behavior query DisableDeleteNotify").Output.Contains("= 0", StringComparison.OrdinalIgnoreCase),
            "disable-hibernation" => !File.Exists(@"C:\hiberfil.sys") && ReadLMDword(@"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1) == 0,
            "enable-fast-startup" => ReadLMDword(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0) == 1,
            "disable-pcasvc" => IsServiceDisabled("PcaSvc"),
            "disable-proxy-autodetect" => ReadCUDword(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", "AutoDetect", 1) == 0,
            "disable-onedrive" => ReadLMDword(@"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 0) == 1,
            "fast-shutdown" => string.Equals(ReadCUString(@"Control Panel\Desktop", "AutoEndTasks", "0"), "1", StringComparison.Ordinal),
            "disable-fade-effects" => string.Equals(ReadCUString(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", "1"), "0", StringComparison.Ordinal),
            "show-taskbar-seconds" => ReadCUDword(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSecondsInSystemClock", 0) == 1,
            "unlock-netplwiz-autologon" => ReadLMDword(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device", "DevicePasswordLessBuildVersion", 2) == 0,
            "disable-windows-update" => IsServiceDisabled("wuauserv") && ReadLMDword(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate", 0) == 1,
            "disable-firewall-profiles" => IsFirewallOff(),
            _ => false,
        };

        var statusText = optimized ? "已开启" : "已关闭";
        return new SystemTweakState(definition, optimized, statusText);
    }

    public TweakOperationResult ApplyTweak(string tweakId, bool enableOptimization)
    {
        var def = SystemTweakCatalog.AllTweaks.FirstOrDefault(item => item.Id == tweakId);
        if (def is null)
        {
            return new TweakOperationResult(false, "未知优化项。");
        }

        if (def.RequiresAdmin && !IsAdministrator())
        {
            return new TweakOperationResult(false, "此项需要管理员权限，请点击顶部「以管理员权限重启」后再操作。");
        }

        try
        {
            return tweakId switch
            {
                "disable-wsearch" => ConfigureService("WSearch", enableOptimization ? "disabled" : "delayed-auto", stopWhenDisabled: enableOptimization),
                "disable-sysmain" => ApplySysMainAndPrefetch(enableOptimization),
                "disable-defrag-task" => RunResult("schtasks", $@"/Change /TN ""\Microsoft\Windows\Defrag\ScheduledDefrag"" {(enableOptimization ? "/DISABLE" : "/ENABLE")}"),
                "enable-ssd-trim" => RunResult("fsutil", $"behavior set DisableDeleteNotify {(enableOptimization ? "0" : "1")}"),
                "disable-hibernation" => RunResult("powercfg", enableOptimization ? "/h off" : "/h on"),
                "enable-fast-startup" => WriteLMDwordResult(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", enableOptimization ? 1 : 0),
                "disable-pcasvc" => ConfigureService("PcaSvc", enableOptimization ? "disabled" : "demand", stopWhenDisabled: enableOptimization),
                "disable-proxy-autodetect" => WriteCUDwordResult(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", "AutoDetect", enableOptimization ? 0 : 1),
                "disable-onedrive" => WriteLMDwordResult(@"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", enableOptimization ? 1 : 0),
                "fast-shutdown" => WriteCUStringResult(@"Control Panel\Desktop", "AutoEndTasks", enableOptimization ? "1" : "0"),
                "disable-fade-effects" => WriteCUStringResult(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", enableOptimization ? "0" : "1"),
                "show-taskbar-seconds" => ApplyTaskbarClockSeconds(enableOptimization),
                "unlock-netplwiz-autologon" => WriteLMDwordResult(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device", "DevicePasswordLessBuildVersion", enableOptimization ? 0 : 2),
                "disable-windows-update" => ApplyWindowsUpdatePolicy(enableOptimization),
                "disable-firewall-profiles" => RunResult("netsh", $"advfirewall set allprofiles state {(enableOptimization ? "off" : "on")}"),
                _ => new TweakOperationResult(false, "未实现的优化项。"),
            };
        }
        catch (Exception ex)
        {
            return new TweakOperationResult(false, ex.Message);
        }
    }

    public TweakOperationResult ConfigureAutoLogon(string username, string password, bool enabled)
    {
        if (!IsAdministrator())
        {
            return new TweakOperationResult(false, "配置自动登录需要管理员权限，请先以管理员身份重启 AuraBarWin。");
        }

        const string winlogonKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(winlogonKey, writable: true);
            if (key is null)
            {
                return new TweakOperationResult(false, "无法打开 Winlogon 注册表项。");
            }

            if (!enabled)
            {
                key.SetValue("AutoAdminLogon", "0", RegistryValueKind.String);
                key.DeleteValue("DefaultPassword", throwOnMissingValue: false);
                return new TweakOperationResult(true, "已关闭自动登录并清除已保存密码。");
            }

            if (string.IsNullOrWhiteSpace(username))
            {
                return new TweakOperationResult(false, "请输入要自动登录的 Windows 用户名。");
            }

            WriteLMDword(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device", "DevicePasswordLessBuildVersion", 0);
            key.SetValue("AutoAdminLogon", "1", RegistryValueKind.String);
            key.SetValue("DefaultUserName", username.Trim(), RegistryValueKind.String);
            key.SetValue("DefaultPassword", password ?? string.Empty, RegistryValueKind.String);
            return new TweakOperationResult(true, $"已为账户 {username.Trim()} 启用开机自动登录（重启生效）。");
        }
        catch (Exception ex)
        {
            return new TweakOperationResult(false, ex.Message);
        }
    }

    public string QueryWindowsActivationStatus()
    {
        var xpr = RunCommand("cscript.exe", @"//Nologo C:\Windows\System32\slmgr.vbs -xpr");
        var dlv = RunCommand("cscript.exe", @"//Nologo C:\Windows\System32\slmgr.vbs -dlv");
        var summary = string.IsNullOrWhiteSpace(xpr.Output) ? "未获取到激活状态输出。" : xpr.Output.Trim();
        var detailLines = (dlv.Output ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(10);
        return $"{summary}\n\n--- 详细信息 (slmgr -dlv) ---\n{string.Join("\n", detailLines)}";
    }

    public void LaunchNetplwiz() => Process.Start(new ProcessStartInfo("netplwiz.exe") { UseShellExecute = true });

    public void LaunchDiskCleanup() => Process.Start(new ProcessStartInfo("cleanmgr.exe", "/d C") { UseShellExecute = true });

    public TweakOperationResult RestartWindowsExplorer()
    {
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/c taskkill /f /im explorer.exe & timeout /t 1 /nobreak >nul & start \"\" explorer.exe")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            return new TweakOperationResult(true, "正在重启 Windows 资源管理器，任务栏和桌面将在几秒后恢复。");
        }
        catch (Exception ex)
        {
            return new TweakOperationResult(false, $"重启 Windows 资源管理器失败：{ex.Message}");
        }
    }

    public bool RestartAsAdministrator(string executablePath, string? arguments = null)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(executablePath, arguments ?? string.Empty)
            {
                UseShellExecute = true,
                Verb = "runas",
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static TweakOperationResult ApplySysMainAndPrefetch(bool disable)
    {
        var svcResult = ConfigureService("SysMain", disable ? "disabled" : "auto", stopWhenDisabled: disable);
        const string prefetchKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters";
        WriteLMDword(prefetchKey, "EnablePrefetcher", disable ? 0 : 3);
        WriteLMDword(prefetchKey, "EnableSuperfetch", disable ? 0 : 3);
        return svcResult.Success
            ? new TweakOperationResult(true, disable ? "已禁用 SysMain 并关闭注册表预取（重启生效）。" : "已恢复 SysMain 与默认预取设置。")
            : svcResult;
    }

    private static TweakOperationResult ApplyWindowsUpdatePolicy(bool disable)
    {
        WriteLMDword(
            @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU",
            "NoAutoUpdate",
            disable ? 1 : 0);
        var serviceResult = ConfigureService("wuauserv", disable ? "disabled" : "demand", stopWhenDisabled: disable);
        if (!serviceResult.Success)
        {
            return serviceResult;
        }

        return new TweakOperationResult(
            true,
            disable
                ? "已禁用 Windows Update 服务并关闭自动更新策略。恢复系统更新时请关闭此开关。"
                : "已恢复 Windows Update 服务与自动更新策略。");
    }

    private static TweakOperationResult ConfigureService(string serviceName, string startMode, bool stopWhenDisabled)
    {
        var config = RunCommand("sc.exe", $"config {serviceName} start= {startMode}");
        if (stopWhenDisabled)
        {
            RunCommand("sc.exe", $"stop {serviceName}");
        }
        else
        {
            RunCommand("sc.exe", $"start {serviceName}");
        }

        return config.ExitCode == 0
            ? new TweakOperationResult(true, $"服务 {serviceName} 已更新为 {startMode}。")
            : new TweakOperationResult(false, string.IsNullOrWhiteSpace(config.Output) ? $"修改服务 {serviceName} 失败。" : config.Output.Trim());
    }

    private static bool IsServiceDisabled(string serviceName)
    {
        return ReadLMDword($@"SYSTEM\CurrentControlSet\Services\{serviceName}", "Start", 2) == 4;
    }

    private static bool IsScheduledDefragDisabled()
    {
        var result = RunCommand("schtasks", @"/Query /TN ""\Microsoft\Windows\Defrag\ScheduledDefrag"" /XML");
        return result.ExitCode == 0 && ScheduledTaskStatusParser.IsDisabled(result.Output);
    }

    private static bool IsFirewallOff()
    {
        var domain = ReadLMDword(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\DomainProfile", "EnableFirewall", 1);
        var std = ReadLMDword(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\StandardProfile", "EnableFirewall", 1);
        var pub = ReadLMDword(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\PublicProfile", "EnableFirewall", 1);
        return domain == 0 && std == 0 && pub == 0;
    }

    private static TweakOperationResult RunResult(string fileName, string arguments)
    {
        var (code, output) = RunCommand(fileName, arguments);
        return code == 0
            ? new TweakOperationResult(true, string.IsNullOrWhiteSpace(output) ? "操作成功。" : output.Trim())
            : new TweakOperationResult(false, string.IsNullOrWhiteSpace(output) ? $"命令退出码：{code}" : output.Trim());
    }

    private static (int ExitCode, string Output) RunCommand(string fileName, string arguments)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                },
            };
            process.Start();
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();
            process.WaitForExit(8000);
            return (process.ExitCode, string.IsNullOrWhiteSpace(stdout) ? stderr : stdout);
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }

    private static int ReadLMDword(string path, string name, int fallback)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path, writable: false);
            return key?.GetValue(name) is int value ? value : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static void WriteLMDword(string path, string name, int value)
    {
        using var key = Registry.LocalMachine.OpenSubKey(path, writable: true) ?? Registry.LocalMachine.CreateSubKey(path);
        key?.SetValue(name, value, RegistryValueKind.DWord);
    }

    private static TweakOperationResult WriteLMDwordResult(string path, string name, int value)
    {
        WriteLMDword(path, name, value);
        return new TweakOperationResult(true, "已写入注册表并生效。");
    }

    private static int ReadCUDword(string path, string name, int fallback)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(path, writable: false);
            return key?.GetValue(name) is int value ? value : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static TweakOperationResult WriteCUDwordResult(string path, string name, int value)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path, writable: true) ?? Registry.CurrentUser.CreateSubKey(path);
        key?.SetValue(name, value, RegistryValueKind.DWord);
        return new TweakOperationResult(true, "已更新当前用户注册表。");
    }

    private static string ReadCUString(string path, string name, string fallback)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(path, writable: false);
            return key?.GetValue(name) as string ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static TweakOperationResult WriteCUStringResult(string path, string name, string value)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path, writable: true) ?? Registry.CurrentUser.CreateSubKey(path);
        key?.SetValue(name, value, RegistryValueKind.String);
        return new TweakOperationResult(true, "已更新当前用户配置。");
    }

    private static TweakOperationResult ApplyTaskbarClockSeconds(bool showSeconds)
    {
        var result = WriteCUDwordResult(
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
            "ShowSecondsInSystemClock",
            showSeconds ? 1 : 0);
        SendMessageTimeout((IntPtr)HwndBroadcast, WmSettingChange, IntPtr.Zero, "TraySettings", SmtoAbortIfHung, 500, out _);
        return result with
        {
            Message = showSeconds ? "已开启任务栏时钟秒数。" : "已关闭任务栏时钟秒数。",
        };
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        string lParam,
        uint fuFlags,
        uint uTimeout,
        out IntPtr lpdwResult);
}
