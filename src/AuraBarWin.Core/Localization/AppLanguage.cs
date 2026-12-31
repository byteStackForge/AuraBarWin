using System.Globalization;

namespace AuraBarWin.Core.Localization;

public enum AppLanguage
{
    FollowSystem = 0,
    SimplifiedChinese = 1,
    English = 2,
}

public static class AppLanguageResolver
{
    public static string ResolveCultureCode(AppLanguage language, CultureInfo? systemCulture = null)
    {
        return language switch
        {
            AppLanguage.SimplifiedChinese => "zh-CN",
            AppLanguage.English => "en-US",
            _ => ResolveFromSystem(systemCulture ?? CultureInfo.CurrentUICulture),
        };
    }

    private static string ResolveFromSystem(CultureInfo culture)
    {
        return culture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)
            ? "zh-CN"
            : "en-US";
    }
}
