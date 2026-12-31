using System.Runtime.InteropServices;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Theme;
using Microsoft.Win32;

namespace AuraBarWin.Native.Services;

public sealed class WindowsThemeSwitchService : IDisposable
{
    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string DwmKeyPath = @"Software\Microsoft\Windows\DWM";
    private const string ColorFilterKeyPath = @"Software\Microsoft\ColorFiltering";

    private const int HwndBroadcast = 0xFFFF;
    private const uint WmSettingChange = 0x001A;
    private const uint SmtoAbortIfHung = 0x0002;

    private ThemeSwitchSettings _settings = new();
    private ResolvedThemeState? _lastApplied;
    private Timer? _scheduleTimer;
    private bool _disposed;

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

        var now = TimeOnly.FromDateTime(DateTime.Now);
        var desired = ThemeScheduleResolver.Resolve(_settings, now);
        if (!forceApply && desired == _lastApplied)
        {
            return;
        }

        var current = ReadCurrentSystemState();
        WriteDword(PersonalizeKeyPath, "SystemUsesLightTheme", desired.SystemUsesLightTheme ? 1 : 0);
        WriteDword(PersonalizeKeyPath, "AppsUseLightTheme", desired.AppsUseLightTheme ? 1 : 0);
        WriteDword(DwmKeyPath, "ColorPrevalence", desired.AccentOnTitleBars ? 1 : 0);
        WriteDword(PersonalizeKeyPath, "ColorPrevalence", desired.AccentOnTaskbar ? 1 : 0);

        if (current.ColorFilterEnabled != desired.ColorFilterEnabled)
        {
            ToggleColorFilter(desired.ColorFilterEnabled);
        }

        BroadcastThemeChanged();
        _lastApplied = desired;
    }

    private static void ToggleColorFilter(bool enabled)
    {
        WriteDword(ColorFilterKeyPath, "Active", enabled ? 1 : 0);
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
}
