using System.Windows;
using System.Windows.Media;

namespace AuraBarWin.App.Services;

public static class UiThemeManager
{
    private static readonly IReadOnlyDictionary<string, (string Light, string Dark)> Palette =
        new Dictionary<string, (string Light, string Dark)>
        {
            ["SidebarBackgroundBrush"] = ("#F4F5F7", "#1C1C1E"),
            ["ContentBackgroundBrush"] = ("#F8F9FB", "#141415"),
            ["CardBackgroundBrush"] = ("#FFFFFF", "#252527"),
            ["CardBorderBrush"] = ("#E6E8EC", "#3D3D42"),
            ["DividerBrush"] = ("#EEF0F3", "#3A3A3E"),
            ["PrimaryTextBrush"] = ("#1D1D1F", "#F5F5F7"),
            ["SecondaryTextBrush"] = ("#6E6E73", "#B5B5BA"),
            ["MutedTextBrush"] = ("#8E8E93", "#8E8E93"),
            ["AccentBlueBrush"] = ("#007AFF", "#0A84FF"),
            ["AccentBlueSoftBrush"] = ("#EAF3FF", "#17344D"),
            ["AccentGreenBrush"] = ("#34C759", "#30D158"),
            ["PillBackgroundBrush"] = ("#EFEFF4", "#353538"),
            ["EditionBadgeBgBrush"] = ("#FFF2E0", "#3A2D1D"),
            ["EditionBadgeFgBrush"] = ("#E67E22", "#FFB65C"),
            ["HeaderBackgroundBrush"] = ("#FBFCFD", "#1C1C1E"),
            ["InputBackgroundBrush"] = ("#FFFFFF", "#2C2C2E"),
            ["InputBorderBrush"] = ("#D6D9DF", "#4B4B50"),
            ["SidebarHoverBrush"] = ("#EAECEF", "#343437"),
            ["ToggleTrackBrush"] = ("#D1D1D6", "#5A5A5F"),
            ["AccentIconBorderBrush"] = ("#CFE5FF", "#285676"),
            ["ProgressTrackBrush"] = ("#E5E5EA", "#454549"),
        };

    public static void Apply(ResourceDictionary applicationResources, bool useLightTheme)
    {
        var theme = applicationResources.MergedDictionaries.FirstOrDefault(dictionary =>
            dictionary.Source?.OriginalString.Contains("AuraTheme.xaml", StringComparison.OrdinalIgnoreCase) == true);
        if (theme is null)
        {
            return;
        }

        foreach (var (key, colors) in Palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(useLightTheme ? colors.Light : colors.Dark);
            if (theme[key] is SolidColorBrush brush && !brush.IsFrozen)
            {
                brush.Color = color;
            }
            else
            {
                theme[key] = new SolidColorBrush(color);
            }
        }
    }
}
