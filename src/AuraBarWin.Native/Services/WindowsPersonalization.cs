using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using AuraBarWin.Core.Settings;
using Microsoft.Win32;

namespace AuraBarWin.Native.Services;

public static class WindowsPersonalization
{
    public static IReadOnlyList<string> GetAvailableCursorSchemes()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var user = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors\Schemes");
            using var system = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes");
            foreach (var name in user?.GetValueNames() ?? [])
            {
                names.Add(name);
            }

            foreach (var name in system?.GetValueNames() ?? [])
            {
                names.Add(name);
            }
        }
        catch
        {
        }

        return names.ToList();
    }

    public static void ApplyAccentColor(string hex)
    {
        if (!TryParseArgb(hex, out var argb))
        {
            return;
        }

        try
        {
            using var dwm = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM", writable: true);
            dwm?.SetValue("ColorizationColor", unchecked((int)argb), RegistryValueKind.DWord);
            dwm?.SetValue("AutoColorization", 0, RegistryValueKind.DWord);
            using var accent = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", writable: true)
                               ?? Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            accent?.SetValue("AccentColorMenu", unchecked((int)argb), RegistryValueKind.DWord);
            accent?.SetValue("StartColorMenu", unchecked((int)argb), RegistryValueKind.DWord);
            accent?.SetValue("AccentColor", unchecked((int)argb), RegistryValueKind.DWord);
        }
        catch
        {
        }
    }

    public static void ApplyCursorScheme(string schemeName)
    {
        if (string.IsNullOrWhiteSpace(schemeName))
        {
            return;
        }

        try
        {
            using var userSchemes = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors\Schemes");
            using var systemSchemes = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes");
            var raw = userSchemes?.GetValue(schemeName) as string ?? systemSchemes?.GetValue(schemeName) as string;
            if (raw is null)
            {
                return;
            }

            var paths = raw.Split(',');
            string[] valueNames =
            [
                "Arrow", "Help", "AppStarting", "Wait", "Crosshair", "IBeam", "NWPen", "No",
                "SizeNS", "SizeWE", "SizeNWSE", "SizeNESW", "SizeAll", "UpArrow", "Hand", "Pin", "Person",
            ];
            using var cursors = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors", writable: true)
                                ?? Registry.CurrentUser.CreateSubKey(@"Control Panel\Cursors");
            for (var index = 0; index < valueNames.Length && index < paths.Length; index++)
            {
                if (!string.IsNullOrWhiteSpace(paths[index]))
                {
                    cursors?.SetValue(valueNames[index], paths[index], RegistryValueKind.String);
                }
            }

            cursors?.SetValue(string.Empty, schemeName, RegistryValueKind.String);
            using var themes = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes", writable: true);
            themes?.SetValue("ThemeChangesMousePointers", 1, RegistryValueKind.DWord);
            SystemParametersInfo(0x0057, 0, null, 1 | 2);
        }
        catch
        {
        }
    }

    public static void ApplySolidColor(string hex)
    {
        if (!TryParseArgb(hex, out var argb))
        {
            return;
        }

        try
        {
            var red = (argb >> 16) & 0xFF;
            var green = (argb >> 8) & 0xFF;
            var blue = argb & 0xFF;
            using var colors = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors", writable: true);
            colors?.SetValue("Background", $"{red} {green} {blue}", RegistryValueKind.String);
            using var desktop = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true);
            desktop?.SetValue("Wallpaper", string.Empty, RegistryValueKind.String);
            SystemParametersInfo(0x0014, 0, null, 1 | 2);
        }
        catch
        {
        }
    }

    public static void SetWallpaperPosition(WallpaperPositionMode position)
    {
        try
        {
            using var desktop = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true);
            var style = position switch
            {
                WallpaperPositionMode.Fill => "10",
                WallpaperPositionMode.Fit => "6",
                WallpaperPositionMode.Stretch => "2",
                WallpaperPositionMode.Span => "22",
                _ => "0",
            };
            desktop?.SetValue("WallpaperStyle", style, RegistryValueKind.String);
            desktop?.SetValue("TileWallpaper", position == WallpaperPositionMode.Tile ? "1" : "0", RegistryValueKind.String);
        }
        catch
        {
        }
    }

    public static bool ApplyThemeFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || !path.EndsWith(".theme", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var succeeded = false;
        var thread = new Thread(() =>
        {
            IThemeManager2? manager = null;
            try
            {
                var classId = Guid.Parse("9324da94-50ec-4a14-a770-e90ca03e7c8f");
                var interfaceId = typeof(IThemeManager2).GUID;
                var result = CoCreateInstance(classId, IntPtr.Zero, 0x17, interfaceId, out var instance);
                if (result != 0 || instance is null)
                {
                    return;
                }

                manager = (IThemeManager2)instance;
                manager.Init(0);
                succeeded = manager.AddAndSelectTheme(IntPtr.Zero, path, 0x100, 0x4) == 0;
            }
            catch
            {
            }
            finally
            {
                if (manager is not null)
                {
                    Marshal.ReleaseComObject(manager);
                }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(15));
        return succeeded;
    }

    private static bool TryParseArgb(string hex, out uint argb)
    {
        var raw = (hex ?? string.Empty).Trim().TrimStart('#');
        if (raw.Length == 6)
        {
            raw = "FF" + raw;
        }

        return uint.TryParse(raw, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out argb) && raw.Length == 8;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, string? value, uint flags);

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(
        [In, MarshalAs(UnmanagedType.LPStruct)] Guid classId,
        IntPtr outer,
        uint context,
        [In, MarshalAs(UnmanagedType.LPStruct)] Guid interfaceId,
        [MarshalAs(UnmanagedType.IUnknown)] out object instance);

    [Guid("c1e8c83e-845d-4d95-81db-e283fdffc000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IThemeManager2
    {
        void Init(int flags);
        void InitAsync(IntPtr hwnd, int unknown);
        void Refresh();
        void RefreshAsync(IntPtr hwnd, int unknown);
        void RefreshComplete();
        int GetThemeCount(out int count);
        void GetTheme(int index, out IntPtr theme);
        void IsThemeDisabled(int index, out int disabled);
        void GetCurrentTheme(out int index);
        int SetCurrentTheme(IntPtr parent, int themeIndex, int applyNow, int applyFlags, int packFlags);
        void GetCustomTheme(out int index);
        void GetDefaultTheme(out int index);
        void CreateThemePack(IntPtr hwnd, string unknown, int packFlags);
        void CloneAndSetCurrentTheme(IntPtr hwnd, string unknown, out string result);
        void InstallThemePack(IntPtr hwnd, string unknown, int flags, int packFlags, out string path, out IntPtr theme);
        void DeleteTheme(string path);
        int OpenTheme(IntPtr hwnd, string path, int packFlags);
        int AddAndSelectTheme(IntPtr hwnd, string path, int applyFlags, int packFlags);
        void SQMCurrentTheme();
        void ExportRoamingThemeToStream(IStream stream, int unknown);
        void ImportRoamingThemeFromStream(IStream stream, int unknown);
        void UpdateColorSettingsForLogonUI();
        void GetDefaultThemeId(out Guid guid);
        void UpdateCustomTheme();
    }
}
