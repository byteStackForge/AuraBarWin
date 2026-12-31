using System.Windows;
using System.Windows.Controls;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private UIElement BuildThemePage()
    {
        var page = CreatePage();
        page.Children.Add(CreateCard(
            CreateToggleRow("theme.enabled", "启用自动主题切换", "替代 Auto Dark Mode，支持固定主题、定时计划与切换条件。", (_, _) => ApplyThemeSettings()),
            CreateDivider(),
            CreateComboRow("theme.windows.mode", "Windows 模式", string.Empty, [
                ("AlwaysDark", "总是深色"),
                ("AlwaysLight", "总是浅色"),
                ("Scheduled", "按计划自动切换"),
            ], (_, _) => ApplyThemeSettings()),
            CreateComboRow("theme.app.mode", "应用模式", string.Empty, [
                ("FollowWindows", "跟随系统"),
                ("AlwaysDark", "总是深色"),
                ("AlwaysLight", "总是浅色"),
                ("Scheduled", "按计划自动切换"),
            ], (_, _) => ApplyThemeSettings()),
            CreateComboRow("theme.schedule.source", "计划来源", string.Empty, [
                ("CustomTime", "自定义时间"),
                ("GeoCoordinates", "日出至日落（根据地理坐标）"),
                ("FollowWindowsNightLight", "跟随 Windows 夜间模式设置"),
            ], (_, _) => ApplyThemeSettings()),
            CreateTextRow("theme.light.hour", "浅色开始时间（时）", "24 小时制，默认 07:00。", (_, _) => ApplyThemeSettings(), 100),
            CreateTextRow("theme.light.minute", "浅色开始时间（分）", "0–59。", (_, _) => ApplyThemeSettings(), 100),
            CreateTextRow("theme.dark.hour", "深色开始时间（时）", "24 小时制，默认 20:00。", (_, _) => ApplyThemeSettings(), 100),
            CreateTextRow("theme.dark.minute", "深色开始时间（分）", "0–59。", (_, _) => ApplyThemeSettings(), 100),
            CreateTextRow("theme.latitude", "地理纬度", "仅日出日落模式使用，例如北京 39.9042。", (_, _) => ApplyThemeSettings(), 130),
            CreateTextRow("theme.longitude", "地理经度", "仅日出日落模式使用，例如北京 116.4074。", (_, _) => ApplyThemeSettings(), 130)));

        page.Children.Add(CreateCard(
            CreateNote("应用程序外观：与 Auto Dark Mode 的标题栏、任务栏和颜色滤镜开关保持一致。"),
            CreateToggleRow("theme.accent.title", "在标题栏和窗口边框上显示强调色", "同步 Windows DWM ColorPrevalence。", (_, _) => ApplyThemeSettings()),
            CreateToggleRow("theme.accent.taskbar", "深色模式下在任务栏显示强调色", "浅色模式自动关闭任务栏强调色。", (_, _) => ApplyThemeSettings()),
            CreateToggleRow("theme.colorfilter", "颜色滤镜（Win + Ctrl + C）", "切换 Windows 辅助功能颜色滤镜。", (_, _) => ApplyThemeSettings())));

        page.Children.Add(CreateCard(
            CreateNote("个性化壁纸：深浅主题切换时自动应用对应壁纸，留空则保持不变。"),
            CreateWallpaperRow("theme.wallpaper.light", "浅色模式壁纸", isLight: true),
            CreateWallpaperRow("theme.wallpaper.dark", "深色模式壁纸", isLight: false)));

        page.Children.Add(CreateCard(
            CreateNote("条件与推迟控制：游戏、指定进程运行时可跳过自动切换。"),
            CreateToggleRow("theme.skip.games", "玩游戏时不进行切换", "检测到全屏游戏或演示时推迟自动主题切换。", (_, _) => ApplyThemeSettings()),
            CreateTextRow("theme.blocked.processes", "指定进程运行时不切换", "多个进程用英文逗号分隔，例如 game.exe,photoshop.exe。", (_, _) => ApplyThemeSettings(), 270),
            CreateToggleRow("theme.notify", "自动切换主题时提醒", "通过系统托盘通知切换结果。", (_, _) => ApplyThemeSettings()),
            CreateComboRow("theme.defer.minutes", "推迟自动切换", "选择时长后点击下方按钮生效。", [
                ("0", "取消推迟"),
                ("15", "15 分钟"),
                ("30", "30 分钟"),
                ("60", "60 分钟"),
            ], (_, _) => { }, 140)));

        var deferRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var deferButton = CreateButton("应用推迟", (_, _) => ApplyThemeDeferral(), primary: true);
        DockPanel.SetDock(deferButton, Dock.Right);
        deferRow.Children.Add(deferButton);
        var deferStatus = Register("theme.defer.status", new TextBlock
        {
            Text = "未推迟自动主题切换",
            FontSize = 11.5,
            Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        deferRow.Children.Add(deferStatus);
        ((StackPanel)((Border)page.Children[3]).Child).Children.Add(deferRow);
        return page;
    }

    private DockPanel CreateWallpaperRow(string key, string title, bool isLight)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var host = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        var box = Register(key, new TextBox { Width = 300, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        box.LostFocus += (_, _) => ApplyThemeSettings();
        var browse = CreateButton("浏览", (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "图片文件|*.jpg;*.jpeg;*.png;*.bmp|所有文件|*.*",
            };
            if (dialog.ShowDialog(this) == true)
            {
                box.Text = dialog.FileName;
                ApplyThemeSettings();
            }
        });
        DockPanel.SetDock(host, Dock.Right);
        host.Children.Add(box);
        host.Children.Add(browse);
        row.Children.Add(host);
        row.Children.Add(CreateLabel(title, isLight ? "切换到浅色主题时应用。" : "切换到深色主题时应用。"));
        return row;
    }

    private void SyncThemeControls()
    {
        var settings = _store.Portable.ThemeSwitch;
        SetToggle("theme.enabled", settings.Enabled);
        SetCombo("theme.windows.mode", settings.WindowsMode.ToString());
        SetCombo("theme.app.mode", settings.AppMode.ToString());
        SetCombo("theme.schedule.source", settings.ScheduleSource.ToString());
        SetText("theme.light.hour", settings.LightStartHour.ToString());
        SetText("theme.light.minute", settings.LightStartMinute.ToString("00"));
        SetText("theme.dark.hour", settings.DarkStartHour.ToString());
        SetText("theme.dark.minute", settings.DarkStartMinute.ToString("00"));
        SetText("theme.latitude", settings.Latitude.ToString("0.####"));
        SetText("theme.longitude", settings.Longitude.ToString("0.####"));
        SetToggle("theme.accent.title", settings.AccentColorOnTitleBars);
        SetToggle("theme.accent.taskbar", settings.AccentColorOnTaskbarInDarkMode);
        SetToggle("theme.colorfilter", settings.ColorFilterEnabled);
        SetText("theme.wallpaper.light", settings.LightWallpaperPath);
        SetText("theme.wallpaper.dark", settings.DarkWallpaperPath);
        SetToggle("theme.skip.games", settings.SkipWhenGamingFullscreen);
        SetText("theme.blocked.processes", settings.BlockedProcessNames);
        SetToggle("theme.notify", settings.NotifyOnSwitch);
        SetCombo("theme.defer.minutes", "0");
        UpdateThemeDeferralText();
    }

    private void ApplyThemeSettings()
    {
        if (_isInitializing)
        {
            return;
        }

        var current = _store.Portable.ThemeSwitch;
        _store.UpdatePortable(snapshot => snapshot with
        {
            ThemeSwitch = current with
            {
                Enabled = GetToggle("theme.enabled"),
                WindowsMode = Enum.Parse<ThemeModePolicy>(GetCombo("theme.windows.mode") ?? current.WindowsMode.ToString()),
                AppMode = Enum.Parse<AppThemeModePolicy>(GetCombo("theme.app.mode") ?? current.AppMode.ToString()),
                ScheduleSource = Enum.Parse<ThemeScheduleSource>(GetCombo("theme.schedule.source") ?? current.ScheduleSource.ToString()),
                LightStartHour = Math.Clamp(ParseInt(GetText("theme.light.hour"), current.LightStartHour), 0, 23),
                LightStartMinute = Math.Clamp(ParseInt(GetText("theme.light.minute"), current.LightStartMinute), 0, 59),
                DarkStartHour = Math.Clamp(ParseInt(GetText("theme.dark.hour"), current.DarkStartHour), 0, 23),
                DarkStartMinute = Math.Clamp(ParseInt(GetText("theme.dark.minute"), current.DarkStartMinute), 0, 59),
                Latitude = ParseDouble(GetText("theme.latitude"), current.Latitude),
                Longitude = ParseDouble(GetText("theme.longitude"), current.Longitude),
                AccentColorOnTitleBars = GetToggle("theme.accent.title"),
                AccentColorOnTaskbarInDarkMode = GetToggle("theme.accent.taskbar"),
                ColorFilterEnabled = GetToggle("theme.colorfilter"),
                LightWallpaperPath = GetText("theme.wallpaper.light"),
                DarkWallpaperPath = GetText("theme.wallpaper.dark"),
                SkipWhenGamingFullscreen = GetToggle("theme.skip.games"),
                BlockedProcessNames = GetText("theme.blocked.processes"),
                NotifyOnSwitch = GetToggle("theme.notify"),
            },
        });
    }

    private void ApplyThemeDeferral()
    {
        if (!int.TryParse(GetCombo("theme.defer.minutes"), out var minutes))
        {
            return;
        }

        _themeSwitchService.DeferForMinutes(minutes);
        UpdateThemeDeferralText();
    }

    private void UpdateThemeDeferralText()
    {
        if (!_controls.ContainsKey("theme.defer.status"))
        {
            return;
        }

        Control<TextBlock>("theme.defer.status").Text = _themeSwitchService.DeferredUntilUtc is { } until && until > DateTimeOffset.UtcNow
            ? $"已推迟至 {until.ToLocalTime():HH:mm}"
            : "未推迟自动主题切换";
    }

    private static double ParseDouble(string text, double fallback)
    {
        return double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;
    }
}
