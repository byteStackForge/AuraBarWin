using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using AuraBarWin.Core;
using AuraBarWin.Core.Optimization;
using Microsoft.Win32;

namespace AuraBarWin.Native.Services;

public sealed record TweakOperationResult(bool Success, string Message);

public sealed class Win10SystemOptimizerService
{
    private const int HwndBroadcast = 0xFFFF;
    private const uint WmSettingChange = 0x001A;
    private const uint SmtoAbortIfHung = 0x0002;
    private const uint SpifUpdateIniFile = 0x0001;
    private const uint SpifSendWinIniChange = 0x0002;
    private const uint SpiSetAnimation = 0x0049;
    private const uint SpiSetMenuAnimation = 0x1003;
    private const uint SpiSetMenuFade = 0x1013;
    private const uint SpiSetSelectionFade = 0x1015;
    private const uint SpiSetClientAreaAnimation = 0x1043;
    private const uint SpiSetMouse = 0x0004;
    private const uint ShcneAssocChanged = 0x08000000;
    private const string ExplorerAdvancedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string UltimatePerformanceGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    private const string BalancedPowerPlanGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    private static readonly string[] DesktopIconClsids =
    [
        "{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
        "{645FF040-5081-101B-9F08-00AA002F954E}",
        "{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}",
    ];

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
            "enable-ssd-trim" => TrimStatusParser.IsNtfsTrimEnabled(RunCommand("fsutil", "behavior query DisableDeleteNotify").Output),
            "disable-hibernation" => !File.Exists(@"C:\hiberfil.sys") && ReadLMDword(@"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1) == 0,
            "enable-fast-startup" => ReadLMDword(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0) == 1 &&
                                     ReadLMDword(@"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1) != 0,
            "disable-pcasvc" => IsServiceDisabled("PcaSvc"),
            "disable-proxy-autodetect" => ReadCUDword(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", "AutoDetect", 1) == 0,
            "disable-onedrive" => ReadLMDword(@"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 0) == 1,
            "fast-shutdown" => string.Equals(ReadCUString(@"Control Panel\Desktop", "AutoEndTasks", "0"), "1", StringComparison.Ordinal),
            "disable-fade-effects" => string.Equals(ReadCUString(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", "1"), "0", StringComparison.Ordinal),
            "show-taskbar-seconds" => ReadCUDword(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSecondsInSystemClock", 0) == 1,
            "unlock-netplwiz-autologon" => ReadLMDword(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device", "DevicePasswordLessBuildVersion", 2) == 0,
            "disable-windows-update" => IsServiceDisabled("wuauserv") && ReadLMDword(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate", 0) == 1,
            "disable-firewall-profiles" => IsFirewallOff(),
            "show-file-extensions" => ReadCUDword(ExplorerAdvancedKey, "HideFileExt", 1) == 0,
            "show-hidden-files" => ReadCUDword(ExplorerAdvancedKey, "Hidden", 2) == 1,
            "explorer-open-this-pc" => ReadCUDword(ExplorerAdvancedKey, "LaunchTo", 0) == 1,
            "show-desktop-system-icons" => AreDesktopSystemIconsVisible(),
            "restore-classic-context-menu" => IsWindows11() && IsClassicContextMenuEnabled(),
            "remove-shortcut-arrows" => IsShortcutArrowOverrideEnabled(),
            "disable-shortcut-suffix" => IsShortcutSuffixDisabled(),
            "disable-start-bing-search" => ReadCUDword(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 0) == 1,
            "disable-windows-ads" => AreWindowsAdsDisabled(),
            "disable-taskbar-widgets" => AreTaskbarWidgetsDisabled(),
            "disable-sticky-keys-prompt" => StickyKeysFlagsParser.IsPromptDisabled(ReadCUString(@"Control Panel\Accessibility\StickyKeys", "Flags", "510")),
            "disable-mouse-acceleration" => IsMouseAccelerationDisabled(),
            "enable-long-paths" => ReadLMDword(@"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", 0) == 1,
            "disable-update-auto-restart" => ReadLMDword(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 0) == 1,
            "enable-ultimate-performance" => IsUltimatePerformanceActive(),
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
            string? linkedMessage = null;
            if (enableOptimization && !string.IsNullOrWhiteSpace(def.MutuallyExclusiveTweakId))
            {
                var linkedResult = ApplyTweakCore(def.MutuallyExclusiveTweakId, false);
                if (!linkedResult.Success)
                {
                    return new TweakOperationResult(false, $"处理互斥项失败：{linkedResult.Message}");
                }

                var linkedDefinition = SystemTweakCatalog.AllTweaks.First(item => item.Id == def.MutuallyExclusiveTweakId);
                linkedMessage = $"已同时关闭「{linkedDefinition.TitleZh}」。";
            }

            var result = ApplyTweakCore(tweakId, enableOptimization);
            return result.Success && linkedMessage is not null
                ? result with { Message = $"{linkedMessage}{result.Message}" }
                : result;
        }
        catch (Exception ex)
        {
            return new TweakOperationResult(false, ex.Message);
        }
    }

    private static TweakOperationResult ApplyTweakCore(string tweakId, bool enableOptimization)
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
                "disable-fade-effects" => ApplyFadeEffects(enableOptimization),
                "show-taskbar-seconds" => ApplyTaskbarClockSeconds(enableOptimization),
                "unlock-netplwiz-autologon" => WriteLMDwordResult(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device", "DevicePasswordLessBuildVersion", enableOptimization ? 0 : 2),
                "disable-windows-update" => ApplyWindowsUpdatePolicy(enableOptimization),
                "disable-firewall-profiles" => RunResult("netsh", $"advfirewall set allprofiles state {(enableOptimization ? "off" : "on")}"),
                "show-file-extensions" => ApplyExplorerAdvancedDword("HideFileExt", enableOptimization ? 0 : 1),
                "show-hidden-files" => ApplyExplorerAdvancedDword("Hidden", enableOptimization ? 1 : 2),
                "explorer-open-this-pc" => ApplyExplorerAdvancedDword("LaunchTo", enableOptimization ? 1 : 0),
                "show-desktop-system-icons" => ApplyDesktopSystemIcons(enableOptimization),
                "restore-classic-context-menu" => ApplyClassicContextMenu(enableOptimization),
                "remove-shortcut-arrows" => ApplyShortcutArrowOverride(enableOptimization),
                "disable-shortcut-suffix" => ApplyShortcutSuffix(enableOptimization),
                "disable-start-bing-search" => ApplyStartBingSearch(enableOptimization),
                "disable-windows-ads" => ApplyWindowsAds(enableOptimization),
                "disable-taskbar-widgets" => ApplyTaskbarWidgets(enableOptimization),
                "disable-sticky-keys-prompt" => ApplyStickyKeysPrompt(enableOptimization),
                "disable-mouse-acceleration" => ApplyMouseAcceleration(enableOptimization),
                "enable-long-paths" => WriteLMDwordResult(@"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", enableOptimization ? 1 : 0),
                "disable-update-auto-restart" => WriteLMDwordResult(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", enableOptimization ? 1 : 0),
                "enable-ultimate-performance" => ApplyUltimatePerformance(enableOptimization),
                _ => new TweakOperationResult(false, "未实现的优化项。"),
            };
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

    private static TweakOperationResult ApplyExplorerAdvancedDword(string name, int value)
    {
        var result = WriteCUDwordResult(ExplorerAdvancedKey, name, value);
        NotifyShellSettingsChanged();
        return result with { Message = "资源管理器设置已更新。" };
    }

    private static bool AreDesktopSystemIconsVisible()
    {
        const string path = @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel";
        return DesktopIconClsids.All(clsid => ReadCUDword(path, clsid, 1) == 0);
    }

    private static TweakOperationResult ApplyDesktopSystemIcons(bool visible)
    {
        string[] paths =
        [
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel",
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\ClassicStartMenu",
        ];
        foreach (var path in paths)
        {
            foreach (var clsid in DesktopIconClsids)
            {
                WriteCUDword(path, clsid, visible ? 0 : 1);
            }
        }

        NotifyShellSettingsChanged();
        return new TweakOperationResult(true, visible ? "已显示常用桌面系统图标。" : "已隐藏常用桌面系统图标。");
    }

    private static bool IsWindows11() => Environment.OSVersion.Version.Build >= 22000;

    private static bool IsClassicContextMenuEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32");
        return key is not null;
    }

    private static TweakOperationResult ApplyClassicContextMenu(bool enabled)
    {
        if (!IsWindows11())
        {
            return new TweakOperationResult(false, "此选项仅适用于 Windows 11。");
        }

        const string path = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32";
        if (enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(path);
            key?.SetValue("", string.Empty, RegistryValueKind.String);
        }
        else
        {
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", throwOnMissingSubKey: false);
        }

        NotifyShellSettingsChanged();
        return new TweakOperationResult(true, "右键菜单设置已更新，重启资源管理器后生效。");
    }

    private static bool IsShortcutArrowOverrideEnabled()
    {
        var value = ReadLMString(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons", "29", string.Empty);
        return value.Contains("transparent.ico", StringComparison.OrdinalIgnoreCase);
    }

    private static TweakOperationResult ApplyShortcutArrowOverride(bool enabled)
    {
        const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons";
        if (enabled)
        {
            var iconPath = EnsureTransparentIcon();
            WriteLMString(path, "29", $"\"{iconPath}\",0");
        }
        else
        {
            using var key = Registry.LocalMachine.OpenSubKey(path, writable: true);
            key?.DeleteValue("29", throwOnMissingValue: false);
        }

        NotifyShellSettingsChanged();
        return new TweakOperationResult(true, "快捷方式箭头设置已更新，重启资源管理器后生效。");
    }

    private static string EnsureTransparentIcon()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), AppMetadata.AppName);
        Directory.CreateDirectory(directory);
        var iconPath = Path.Combine(directory, "transparent.ico");
        using var stream = File.Create(iconPath);
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: false);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)1);
        writer.Write((byte)1);
        writer.Write((byte)1);
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(48);
        writer.Write(22);
        writer.Write(40);
        writer.Write(1);
        writer.Write(2);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0);
        writer.Write(8);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0L);
        return iconPath;
    }

    private static bool IsShortcutSuffixDisabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer");
            return key?.GetValue("link") is byte[] value && value.Length >= 4 && value.Take(4).All(item => item == 0);
        }
        catch
        {
            return false;
        }
    }

    private static TweakOperationResult ApplyShortcutSuffix(bool disabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer");
        key?.SetValue("link", disabled ? new byte[] { 0, 0, 0, 0 } : new byte[] { 0x1e, 0, 0, 0 }, RegistryValueKind.Binary);
        NotifyShellSettingsChanged();
        return new TweakOperationResult(true, "快捷方式命名设置已更新。");
    }

    private static TweakOperationResult ApplyStartBingSearch(bool disabled)
    {
        WriteCUDword(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", disabled ? 1 : 0);
        WriteCUDword(@"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", disabled ? 0 : 1);
        NotifyShellSettingsChanged();
        return new TweakOperationResult(true, disabled ? "已关闭开始菜单联网搜索建议。" : "已恢复开始菜单联网搜索建议。");
    }

    private static bool AreWindowsAdsDisabled()
    {
        const string contentKey = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        string[] contentValues =
        [
            "SystemPaneSuggestionsEnabled",
            "SilentInstalledAppsEnabled",
            "RotatingLockScreenEnabled",
            "RotatingLockScreenOverlayEnabled",
        ];
        return contentValues.All(name => ReadCUDword(contentKey, name, 1) == 0) &&
               ReadCUDword(ExplorerAdvancedKey, "ShowSyncProviderNotifications", 1) == 0;
    }

    private static TweakOperationResult ApplyWindowsAds(bool disabled)
    {
        const string contentKey = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        string[] contentValues =
        [
            "SystemPaneSuggestionsEnabled",
            "SilentInstalledAppsEnabled",
            "RotatingLockScreenEnabled",
            "RotatingLockScreenOverlayEnabled",
        ];
        foreach (var name in contentValues)
        {
            WriteCUDword(contentKey, name, disabled ? 0 : 1);
        }

        WriteCUDword(ExplorerAdvancedKey, "ShowSyncProviderNotifications", disabled ? 0 : 1);
        NotifyShellSettingsChanged();
        return new TweakOperationResult(true, "系统推荐与推广内容设置已更新。");
    }

    private static bool AreTaskbarWidgetsDisabled()
    {
        return IsWindows11()
            ? ReadCUDword(ExplorerAdvancedKey, "TaskbarDa", 1) == 0
            : ReadCUDword(@"Software\Microsoft\Windows\CurrentVersion\Feeds", "ShellFeedsTaskbarViewMode", 0) == 2;
    }

    private static TweakOperationResult ApplyTaskbarWidgets(bool disabled)
    {
        if (IsWindows11())
        {
            WriteCUDword(ExplorerAdvancedKey, "TaskbarDa", disabled ? 0 : 1);
        }
        else
        {
            WriteCUDword(@"Software\Microsoft\Windows\CurrentVersion\Feeds", "ShellFeedsTaskbarViewMode", disabled ? 2 : 0);
        }

        NotifyShellSettingsChanged();
        return new TweakOperationResult(true, "任务栏资讯入口设置已更新，必要时可重启资源管理器刷新。");
    }

    private static TweakOperationResult ApplyStickyKeysPrompt(bool disabled)
    {
        const string path = @"Control Panel\Accessibility\StickyKeys";
        var current = ReadCUString(path, "Flags", "510");
        var result = WriteCUStringResult(path, "Flags", StickyKeysFlagsParser.SetPromptDisabled(current, disabled));
        SendMessageTimeout((IntPtr)HwndBroadcast, WmSettingChange, IntPtr.Zero, "Windows", SmtoAbortIfHung, 500, out _);
        return result with { Message = "粘滞键快捷键提示设置已更新。" };
    }

    private static bool IsMouseAccelerationDisabled()
    {
        const string path = @"Control Panel\Mouse";
        return ReadCUString(path, "MouseSpeed", "1") == "0" &&
               ReadCUString(path, "MouseThreshold1", "6") == "0" &&
               ReadCUString(path, "MouseThreshold2", "10") == "0";
    }

    private static TweakOperationResult ApplyMouseAcceleration(bool disabled)
    {
        const string path = @"Control Panel\Mouse";
        WriteCUString(path, "MouseSpeed", disabled ? "0" : "1");
        WriteCUString(path, "MouseThreshold1", disabled ? "0" : "6");
        WriteCUString(path, "MouseThreshold2", disabled ? "0" : "10");
        SystemParametersInfo(SpiSetMouse, 0, disabled ? new[] { 0, 0, 0 } : new[] { 6, 10, 1 }, SpifUpdateIniFile | SpifSendWinIniChange);
        return new TweakOperationResult(true, disabled ? "已关闭鼠标加速。" : "已恢复鼠标加速。");
    }

    private static bool IsUltimatePerformanceActive()
    {
        var ultimateGuid = PowerPlanParser.FindUltimatePerformanceGuid(RunCommand("powercfg", "/list").Output);
        var activeGuid = PowerPlanParser.GetActiveSchemeGuid(RunCommand("powercfg", "/getactivescheme").Output);
        return ultimateGuid is not null && string.Equals(ultimateGuid, activeGuid, StringComparison.OrdinalIgnoreCase);
    }

    private static TweakOperationResult ApplyUltimatePerformance(bool enabled)
    {
        if (!enabled)
        {
            return RunResult("powercfg", $"/setactive {BalancedPowerPlanGuid}");
        }

        var ultimateGuid = PowerPlanParser.FindUltimatePerformanceGuid(RunCommand("powercfg", "/list").Output);
        if (ultimateGuid is null)
        {
            var duplicateResult = RunResult("powercfg", $"/duplicatescheme {UltimatePerformanceGuid}");
            if (!duplicateResult.Success)
            {
                return duplicateResult;
            }

            ultimateGuid = PowerPlanParser.FindUltimatePerformanceGuid(RunCommand("powercfg", "/list").Output);
        }

        return ultimateGuid is null
            ? new TweakOperationResult(false, "未能在电源计划列表中找到卓越性能。")
            : RunResult("powercfg", $"/setactive {ultimateGuid}");
    }

    private static TweakOperationResult ApplyFadeEffects(bool disabled)
    {
        WriteCUString(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", disabled ? "0" : "1");
        var enabledValue = new IntPtr(disabled ? 0 : 1);
        SystemParametersInfo(SpiSetMenuAnimation, 0, enabledValue, SpifUpdateIniFile | SpifSendWinIniChange);
        SystemParametersInfo(SpiSetMenuFade, 0, enabledValue, SpifUpdateIniFile | SpifSendWinIniChange);
        SystemParametersInfo(SpiSetSelectionFade, 0, enabledValue, SpifUpdateIniFile | SpifSendWinIniChange);
        SystemParametersInfo(SpiSetClientAreaAnimation, 0, enabledValue, SpifUpdateIniFile | SpifSendWinIniChange);
        var animation = new AnimationInfo { Size = (uint)Marshal.SizeOf<AnimationInfo>(), MinAnimate = disabled ? 0 : 1 };
        SystemParametersInfo(SpiSetAnimation, animation.Size, ref animation, SpifUpdateIniFile | SpifSendWinIniChange);
        return new TweakOperationResult(true, disabled ? "已关闭窗口与菜单动画。" : "已恢复窗口与菜单动画。");
    }

    private static void NotifyShellSettingsChanged()
    {
        SendMessageTimeout((IntPtr)HwndBroadcast, WmSettingChange, IntPtr.Zero, "TraySettings", SmtoAbortIfHung, 500, out _);
        SHChangeNotify(ShcneAssocChanged, 0, IntPtr.Zero, IntPtr.Zero);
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

    private static string ReadLMString(string path, string name, string fallback)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path, writable: false);
            return key?.GetValue(name) as string ?? fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static void WriteLMString(string path, string name, string value)
    {
        using var key = Registry.LocalMachine.OpenSubKey(path, writable: true) ?? Registry.LocalMachine.CreateSubKey(path);
        key?.SetValue(name, value, RegistryValueKind.String);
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

    private static void WriteCUDword(string path, string name, int value)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path, writable: true) ?? Registry.CurrentUser.CreateSubKey(path);
        key?.SetValue(name, value, RegistryValueKind.DWord);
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

    private static void WriteCUString(string path, string name, string value)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path, writable: true) ?? Registry.CurrentUser.CreateSubKey(path);
        key?.SetValue(name, value, RegistryValueKind.String);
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

    [StructLayout(LayoutKind.Sequential)]
    private struct AnimationInfo
    {
        public uint Size;
        public int MinAnimate;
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

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, IntPtr value, uint updateFlags);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, int[] value, uint updateFlags);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, ref AnimationInfo value, uint updateFlags);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}
