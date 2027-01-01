using System.Diagnostics;
using System.Runtime.InteropServices;
using AuraBarWin.Core.Modules;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Theme;
using Microsoft.Win32;

namespace AuraBarWin.Native.Services;

public sealed class WindowsThemeSwitchService(IFullscreenDetector? fullscreenDetector = null) : IDisposable
{
    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string DwmKeyPath = @"Software\Microsoft\Windows\DWM";
    private const string ColorFilterKeyPath = @"Software\Microsoft\ColorFiltering";

    private const int HwndBroadcast = 0xFFFF;
    private const uint WmSettingChange = 0x001A;
    private const uint SmtoAbortIfHung = 0x0002;
    private const uint SpiSetDeskWallpaper = 0x0014;
    private const uint SpifUpdateIniFile = 0x01;
    private const uint SpifSendChange = 0x02;

    private ThemeSwitchSettings _settings = new();
    private ResolvedThemeState? _lastApplied;
    private DateTimeOffset? _deferredUntilUtc;
    private Timer? _scheduleTimer;
    private bool _disposed;

    public event Action<bool>? ThemeSwitched;

    public DateTimeOffset? DeferredUntilUtc => _deferredUntilUtc;

    public void DeferForMinutes(int minutes)
    {
        _deferredUntilUtc = minutes <= 0 ? null : DateTimeOffset.UtcNow.AddMinutes(minutes);
    }

    public void Apply(ThemeSwitchSettings settings, bool forceApply = false)
    {
        _settings = settings;
        if (!settings.Enabled)
        {
            StopTimer();
            return;
        }

        _ = Task.Run(() => EvaluateAndApply(forceApply));
        EnsureTimerRunning();
    }

    public ResolvedThemeState ReadCurrentSystemState()
    {
        var systemLight = ReadDword(PersonalizeKeyPath, "SystemUsesLightTheme", 1) == 1;
        var appsLight = ReadDword(PersonalizeKeyPath, "AppsUseLightTheme", 1) == 1;
        var titleAccent = ReadDword(DwmKeyPath, "ColorPrevalence", 0) == 1;
        var taskbarAccent = ReadDword(PersonalizeKeyPath, "ColorPrevalence", 0) == 1;
        var colorFilter = ReadDword(ColorFilterKeyPath, "Active", 0) == 1;
        return new ResolvedThemeState(systemLight, appsLight, titleAccent, taskbarAccent, colorFilter);
    }

    private void EvaluateAndApply(bool forceApply)
    {
        if (_disposed || !_settings.Enabled)
        {
            return;
        }

        if (!forceApply && _deferredUntilUtc.HasValue && DateTimeOffset.UtcNow < _deferredUntilUtc.Value)
        {
            return;
        }

        if (!forceApply && _settings.SkipWhenGamingFullscreen && fullscreenDetector?.IsFullscreenAppActive() == true)
        {
            return;
        }

        if (!forceApply && IsAnyBlockedProcessRunning(_settings.BlockedProcessNames))
        {
            return;
        }

        if (!forceApply && _lastApplied is not null && _settings.IdleSwitchEnabled && !IsSystemIdle(_settings.IdleThresholdMinutes))
        {
            return;
        }

        var now = TimeOnly.FromDateTime(DateTime.Now);
        var desired = ThemeScheduleResolver.Resolve(_settings, now, TryReadWindowsNightLightState());
        if ((_settings.DarkThemeOnBattery && IsBatteryDischarging()) ||
            (_settings.DarkThemeOnEnergySaver && IsEnergySaverEnabled()))
        {
            desired = desired with { SystemUsesLightTheme = false, AppsUseLightTheme = false };
        }

        if (!forceApply && desired == _lastApplied)
        {
            return;
        }

        var current = ReadCurrentSystemState();
        var themePath = desired.SystemUsesLightTheme ? _settings.LightThemePath : _settings.DarkThemePath;
        if (_settings.UseWindowsThemeFiles)
        {
            WindowsPersonalization.ApplyThemeFile(themePath);
        }

        WriteDword(PersonalizeKeyPath, "SystemUsesLightTheme", desired.SystemUsesLightTheme ? 1 : 0);
        WriteDword(PersonalizeKeyPath, "AppsUseLightTheme", desired.AppsUseLightTheme ? 1 : 0);
        WriteDword(DwmKeyPath, "ColorPrevalence", desired.AccentOnTitleBars ? 1 : 0);
        WriteDword(PersonalizeKeyPath, "ColorPrevalence", desired.AccentOnTaskbar ? 1 : 0);

        if (_settings.ThemeColorEnabled)
        {
            WindowsPersonalization.ApplyAccentColor(desired.SystemUsesLightTheme ? _settings.LightAccentColorHex : _settings.DarkAccentColorHex);
        }

        if (_settings.CursorSwitchEnabled)
        {
            WindowsPersonalization.ApplyCursorScheme(desired.SystemUsesLightTheme ? _settings.LightCursorScheme : _settings.DarkCursorScheme);
        }

        if (current.ColorFilterEnabled != desired.ColorFilterEnabled)
        {
            ToggleColorFilter(desired.ColorFilterEnabled);
        }

        if (_settings.WallpaperMode == ThemeWallpaperMode.SolidColor)
        {
            WindowsPersonalization.ApplySolidColor(desired.SystemUsesLightTheme ? _settings.LightWallpaperSolidColorHex : _settings.DarkWallpaperSolidColorHex);
        }
        else
        {
            WindowsPersonalization.SetWallpaperPosition(_settings.WallpaperPosition);
            var targetWallpaper = desired.SystemUsesLightTheme ? _settings.LightWallpaperPath : _settings.DarkWallpaperPath;
            if (!string.IsNullOrWhiteSpace(targetWallpaper) && File.Exists(targetWallpaper))
            {
                SystemParametersInfo(SpiSetDeskWallpaper, 0, targetWallpaper, SpifUpdateIniFile | SpifSendChange);
            }
        }

        BroadcastThemeChanged();
        var themeChanged = _lastApplied is not null && _lastApplied.SystemUsesLightTheme != desired.SystemUsesLightTheme;
        _lastApplied = desired;
        if (themeChanged && _settings.NotifyOnSwitch)
        {
            ThemeSwitched?.Invoke(desired.SystemUsesLightTheme);
        }
    }

    private static bool IsAnyBlockedProcessRunning(string rawCsv)
    {
        if (string.IsNullOrWhiteSpace(rawCsv))
        {
            return false;
        }

        var blocked = rawCsv
            .Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (blocked.Count == 0)
        {
            return false;
        }

        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (blocked.Contains(proc.ProcessName))
                    {
                        return true;
                    }
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch
        {
        }

        return false;
    }

    private static bool? TryReadWindowsNightLightState()
    {
        const string keyPath = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
            if (key?.GetValue("Data") is not byte[] data || data.Length <= 18)
            {
                return null;
            }

            return data[18] switch
            {
                0x15 => true,
                0x13 => false,
                _ => null,
            };
        }
        catch
        {
            return null;
        }
    }

    private static bool IsSystemIdle(int thresholdMinutes)
    {
        var input = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref input))
        {
            return false;
        }

        var idleTicks = unchecked((uint)Environment.TickCount - input.Time);
        return TimeSpan.FromMilliseconds(idleTicks).TotalMinutes >= Math.Max(1, thresholdMinutes);
    }

    private static bool IsBatteryDischarging()
    {
        return GetSystemPowerStatus(out var status) && status.ACLineStatus == 0 && (status.BatteryFlag & 128) == 0;
    }

    private static bool IsEnergySaverEnabled()
    {
        return GetSystemPowerStatus(out var status) && status.SystemStatusFlag == 1;
    }

    private static void ToggleColorFilter(bool enabled)
    {
        WriteDword(ColorFilterKeyPath, "HotkeyEnabled", 1);
        SendWinCtrlC();
    }

    private static void BroadcastThemeChanged()
    {
        SendMessageTimeout((IntPtr)HwndBroadcast, WmSettingChange, IntPtr.Zero, "ImmersiveColorSet", SmtoAbortIfHung, 500, out _);
        SendMessageTimeout((IntPtr)HwndBroadcast, WmSettingChange, IntPtr.Zero, "WindowsThemeElement", SmtoAbortIfHung, 500, out _);
    }

    private static void SendWinCtrlC()
    {
        const byte vkLWin = 0x5B;
        const byte vkControl = 0x11;
        const byte vkC = 0x43;
        const uint keyEventKeyUp = 0x0002;

        keybd_event(vkLWin, 0, 0, UIntPtr.Zero);
        keybd_event(vkControl, 0, 0, UIntPtr.Zero);
        keybd_event(vkC, 0, 0, UIntPtr.Zero);
        keybd_event(vkC, 0, keyEventKeyUp, UIntPtr.Zero);
        keybd_event(vkControl, 0, keyEventKeyUp, UIntPtr.Zero);
        keybd_event(vkLWin, 0, keyEventKeyUp, UIntPtr.Zero);
    }

    private static int ReadDword(string subKey, string valueName, int fallback)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKey, writable: false);
            return key?.GetValue(valueName) is int val ? val : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static void WriteDword(string subKey, string valueName, int value)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKey, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(subKey);
            key?.SetValue(valueName, value, RegistryValueKind.DWord);
        }
        catch
        {
        }
    }

    private void EnsureTimerRunning()
    {
        _scheduleTimer ??= new Timer(_ => EvaluateAndApply(forceApply: false), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    private void StopTimer()
    {
        _scheduleTimer?.Dispose();
        _scheduleTimer = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopTimer();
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

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo input);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus powerStatus);

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }
}
