using System.Windows;
using System.Windows.Controls;
using AuraBarWin.Core.Settings;
using AuraBarWin.Native.Services;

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
            CreateTextRow("theme.longitude", "地理经度", "仅日出日落模式使用，例如北京 116.4074。", (_, _) => ApplyThemeSettings(), 130),
            CreateTextRow("theme.sunrise.offset", "日出偏移（分钟）", "支持正负数，与 Auto Dark Mode 的 Sunrise offset 一致。", (_, _) => ApplyThemeSettings(), 130),
            CreateTextRow("theme.sunset.offset", "日落偏移（分钟）", "支持正负数，与 Auto Dark Mode 的 Sunset offset 一致。", (_, _) => ApplyThemeSettings(), 130)));

        page.Children.Add(CreateCard(
            CreateNote("应用程序外观：与 Auto Dark Mode 的标题栏、任务栏和颜色滤镜开关保持一致。"),
            CreateToggleRow("theme.accent.title", "在标题栏和窗口边框上显示强调色", "同步 Windows DWM ColorPrevalence。", (_, _) => ApplyThemeSettings()),
            CreateToggleRow("theme.accent.taskbar", "深色模式下在任务栏显示强调色", "浅色模式自动关闭任务栏强调色。", (_, _) => ApplyThemeSettings()),
            CreateToggleRow("theme.colorfilter", "颜色滤镜（Win + Ctrl + C）", "切换 Windows 辅助功能颜色滤镜。", (_, _) => ApplyThemeSettings())));

        page.Children.Add(CreateCard(
            CreateNote("个性化壁纸：深浅主题切换时自动应用对应壁纸，留空则保持不变。"),
            CreateComboRow("theme.wallpaper.mode", "背景类型", "图片或纯色背景。", [
                ("Image", "图片壁纸"),
                ("SolidColor", "纯色背景"),
            ], (_, _) => ApplyThemeSettings()),
            CreateComboRow("theme.wallpaper.position", "壁纸填充方式", "与 Windows 桌面背景设置一致。", [
                ("Fill", "填充"),
                ("Fit", "适应"),
                ("Stretch", "拉伸"),
                ("Tile", "平铺"),
                ("Center", "居中"),
                ("Span", "跨区"),
            ], (_, _) => ApplyThemeSettings()),
            CreateWallpaperRow("theme.wallpaper.light", "浅色模式壁纸", isLight: true),
            CreateWallpaperRow("theme.wallpaper.dark", "深色模式壁纸", isLight: false),
            CreateTextRow("theme.wallpaper.color.light", "浅色模式背景色", "纯色模式使用，例如 FFFFFF。", (_, _) => ApplyThemeSettings(), 140),
            CreateTextRow("theme.wallpaper.color.dark", "深色模式背景色", "纯色模式使用，例如 000000。", (_, _) => ApplyThemeSettings(), 140)));

        page.Children.Add(CreateCard(
            CreateNote("条件与推迟控制：游戏、指定进程运行时可跳过自动切换。"),
            CreateToggleRow("theme.skip.games", "玩游戏时不进行切换", "检测到全屏游戏或演示时推迟自动主题切换。", (_, _) => ApplyThemeSettings()),
            CreateTextRow("theme.blocked.processes", "指定进程运行时不切换", "多个进程用英文逗号分隔，例如 game.exe,photoshop.exe。", (_, _) => ApplyThemeSettings(), 270),
            CreateToggleRow("theme.battery", "使用电池供电时切换到深色", "电源状态恢复后继续按当前计划解析主题。", (_, _) => ApplyThemeSettings()),
            CreateToggleRow("theme.energysaver", "启用节能模式时切换到深色", "读取 Windows 10 系统电源状态。", (_, _) => ApplyThemeSettings()),
            CreateToggleRow("theme.idle", "仅在系统空闲时切换", "有键鼠输入时推迟，首次启动和手动应用不受限制。", (_, _) => ApplyThemeSettings()),
            CreateTextRow("theme.idle.minutes", "空闲阈值（分钟）", "默认 5 分钟。", (_, _) => ApplyThemeSettings(), 100),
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
        page.Children.Add(CreateCard(
            CreateNote("主题色与鼠标光标：分别配置浅色和深色模式，留空光标方案则不修改。"),
            CreateToggleRow("theme.color.enabled", "启用主题色切换", "写入 Windows DWM 与 Explorer 强调色。", (_, _) => ApplyThemeSettings()),
            CreateTextRow("theme.color.light", "浅色模式主题色", "RGB 或 ARGB 十六进制。", (_, _) => ApplyThemeSettings(), 140),
            CreateTextRow("theme.color.dark", "深色模式主题色", "RGB 或 ARGB 十六进制。", (_, _) => ApplyThemeSettings(), 140),
            CreateToggleRow("theme.cursor.enabled", "启用鼠标光标切换", "应用 Windows 已安装的光标方案并立即刷新。", (_, _) => ApplyThemeSettings()),
            CreateComboRow("theme.cursor.light", "浅色模式光标方案", string.Empty, BuildCursorOptions(_store.Portable.ThemeSwitch.LightCursorScheme), (_, _) => ApplyThemeSettings(), 260),
            CreateComboRow("theme.cursor.dark", "深色模式光标方案", string.Empty, BuildCursorOptions(_store.Portable.ThemeSwitch.DarkCursorScheme), (_, _) => ApplyThemeSettings(), 260)));

        page.Children.Add(CreateCard(
            CreateNote("让 Windows 管理我的主题：通过 IThemeManager2 静默应用 .theme 文件，无需打开控制面板。"),
            CreateToggleRow("theme.files.enabled", "使用 Windows 主题文件", "启用后每次深浅切换会应用对应 .theme 文件。", (_, _) => ApplyThemeSettings()),
            CreateThemeFileRow("theme.files.light", "浅色模式 .theme 文件", isLight: true),
            CreateThemeFileRow("theme.files.dark", "深色模式 .theme 文件", isLight: false)));
        return page;
    }

    private static IEnumerable<(string Tag, string Text)> BuildCursorOptions(string current)
    {
        yield return (string.Empty, "不修改");
        var addedCurrent = string.IsNullOrWhiteSpace(current);
        foreach (var scheme in WindowsPersonalization.GetAvailableCursorSchemes())
        {
            yield return (scheme, scheme);
            addedCurrent |= scheme == current;
        }

        if (!addedCurrent)
        {
            yield return (current, current);
        }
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
        SetText("theme.sunrise.offset", settings.SunriseOffsetMinutes.ToString());
        SetText("theme.sunset.offset", settings.SunsetOffsetMinutes.ToString());
        SetToggle("theme.accent.title", settings.AccentColorOnTitleBars);
        SetToggle("theme.accent.taskbar", settings.AccentColorOnTaskbarInDarkMode);
        SetToggle("theme.colorfilter", settings.ColorFilterEnabled);
        SetText("theme.wallpaper.light", settings.LightWallpaperPath);
        SetText("theme.wallpaper.dark", settings.DarkWallpaperPath);
        SetCombo("theme.wallpaper.mode", settings.WallpaperMode.ToString());
        SetCombo("theme.wallpaper.position", settings.WallpaperPosition.ToString());
        SetText("theme.wallpaper.color.light", settings.LightWallpaperSolidColorHex);
        SetText("theme.wallpaper.color.dark", settings.DarkWallpaperSolidColorHex);
        SetToggle("theme.color.enabled", settings.ThemeColorEnabled);
        SetText("theme.color.light", settings.LightAccentColorHex);
        SetText("theme.color.dark", settings.DarkAccentColorHex);
        SetToggle("theme.cursor.enabled", settings.CursorSwitchEnabled);
        SetCombo("theme.cursor.light", settings.LightCursorScheme);
        SetCombo("theme.cursor.dark", settings.DarkCursorScheme);
        SetToggle("theme.files.enabled", settings.UseWindowsThemeFiles);
        SetText("theme.files.light", settings.LightThemePath);
        SetText("theme.files.dark", settings.DarkThemePath);
        SetToggle("theme.skip.games", settings.SkipWhenGamingFullscreen);
        SetText("theme.blocked.processes", settings.BlockedProcessNames);
        SetToggle("theme.battery", settings.DarkThemeOnBattery);
        SetToggle("theme.energysaver", settings.DarkThemeOnEnergySaver);
        SetToggle("theme.idle", settings.IdleSwitchEnabled);
        SetText("theme.idle.minutes", settings.IdleThresholdMinutes.ToString());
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
                SunriseOffsetMinutes = ParseInt(GetText("theme.sunrise.offset"), current.SunriseOffsetMinutes),
                SunsetOffsetMinutes = ParseInt(GetText("theme.sunset.offset"), current.SunsetOffsetMinutes),
                AccentColorOnTitleBars = GetToggle("theme.accent.title"),
                AccentColorOnTaskbarInDarkMode = GetToggle("theme.accent.taskbar"),
                ColorFilterEnabled = GetToggle("theme.colorfilter"),
                LightWallpaperPath = GetText("theme.wallpaper.light"),
                DarkWallpaperPath = GetText("theme.wallpaper.dark"),
                WallpaperMode = Enum.Parse<ThemeWallpaperMode>(GetCombo("theme.wallpaper.mode") ?? current.WallpaperMode.ToString()),
                WallpaperPosition = Enum.Parse<WallpaperPositionMode>(GetCombo("theme.wallpaper.position") ?? current.WallpaperPosition.ToString()),
                LightWallpaperSolidColorHex = GetText("theme.wallpaper.color.light"),
                DarkWallpaperSolidColorHex = GetText("theme.wallpaper.color.dark"),
                ThemeColorEnabled = GetToggle("theme.color.enabled"),
                LightAccentColorHex = GetText("theme.color.light"),
                DarkAccentColorHex = GetText("theme.color.dark"),
                CursorSwitchEnabled = GetToggle("theme.cursor.enabled"),
                LightCursorScheme = GetCombo("theme.cursor.light") ?? string.Empty,
                DarkCursorScheme = GetCombo("theme.cursor.dark") ?? string.Empty,
                UseWindowsThemeFiles = GetToggle("theme.files.enabled"),
                LightThemePath = GetText("theme.files.light"),
                DarkThemePath = GetText("theme.files.dark"),
                SkipWhenGamingFullscreen = GetToggle("theme.skip.games"),
                BlockedProcessNames = GetText("theme.blocked.processes"),
                DarkThemeOnBattery = GetToggle("theme.battery"),
                DarkThemeOnEnergySaver = GetToggle("theme.energysaver"),
                IdleSwitchEnabled = GetToggle("theme.idle"),
                IdleThresholdMinutes = Math.Max(1, ParseInt(GetText("theme.idle.minutes"), current.IdleThresholdMinutes)),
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

    private DockPanel CreateThemeFileRow(string key, string title, bool isLight)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var host = new StackPanel { Orientation = Orientation.Horizontal };
        var box = Register(key, new TextBox { Width = 300, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        box.LostFocus += (_, _) => ApplyThemeSettings();
        var browse = CreateButton("浏览", (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Windows 主题|*.theme" };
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
        row.Children.Add(CreateLabel(title, isLight ? "切换到浅色主题时静默应用。" : "切换到深色主题时静默应用。"));
        return row;
    }
}
