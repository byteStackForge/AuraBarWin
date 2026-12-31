using System.Reflection;

namespace AuraBarWin.Core;

public sealed record ReleaseHighlight(string IconKey, string TitleKey, string DescriptionKey);

public sealed record CoreFeatureHighlight(string IconKey, string AccentHex, string TitleKey, string DescriptionKey);

public static class AppMetadata
{
    public const string AppName = "AuraBarWin";
    public static string Version { get; } = ResolveRuntimeVersion();
    public const string EditionBadge = "AcrylicGlass";

    private static string ResolveRuntimeVersion()
    {
        var info = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                   ?? typeof(AppMetadata).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                   ?? "0.1.0";
        var plusIndex = info.IndexOf('+');
        return plusIndex >= 0 ? info[..plusIndex] : info;
    }

    public const string GitHubOwner = "byteStackForge";
    public const string GitHubRepo = "AuraBarWin";
    public const string GitHubSlug = $"{GitHubOwner}/{GitHubRepo}";
    public const string GitHubRepositoryUrl = $"https://github.com/{GitHubOwner}/{GitHubRepo}";
    public const string GitHubReleasesUrl = $"{GitHubRepositoryUrl}/releases";
    public const string GitHubLatestReleaseApiUrl = $"https://api.github.com/repos/{GitHubOwner}/{GitHubRepo}/releases/latest";

    public const string GiteeOwner = "Engineer-Shuaishuai";
    public const string GiteeSlug = $"{GiteeOwner}/{GitHubRepo}";
    public const string GiteeRepositoryUrl = $"https://gitee.com/{GiteeOwner}/{GitHubRepo}";
    public const string GiteeReleasesUrl = $"{GiteeRepositoryUrl}/releases";
    public const string GiteeLatestReleaseApiUrl = $"https://gitee.com/api/v5/repos/{GiteeOwner}/{GitHubRepo}/releases/latest";

    public const string InspiredByProjectUrl = "https://github.com/byteStackForge/status-trio";

    public static IReadOnlyList<ReleaseHighlight> CurrentReleaseHighlights { get; } =
    [
        new("Layers", "About.Highlight.UnifiedArchitecture.Title", "About.Highlight.UnifiedArchitecture.Desc"),
        new("Profiles", "About.Highlight.PortableProfiles.Title", "About.Highlight.PortableProfiles.Desc"),
        new("Demand", "About.Highlight.OnDemandSampling.Title", "About.Highlight.OnDemandSampling.Desc"),
    ];

    public static IReadOnlyList<CoreFeatureHighlight> CoreFeatures { get; } =
    [
        new("Glass", "#0A84FF", "About.Feature.Glass.Title", "About.Feature.Glass.Desc"),
        new("Spectrum", "#34C759", "About.Feature.Spectrum.Title", "About.Feature.Spectrum.Desc"),
        new("Monitor", "#FF9500", "About.Feature.Monitor.Title", "About.Feature.Monitor.Desc"),
        new("Wheel", "#AF52DE", "About.Feature.Wheel.Title", "About.Feature.Wheel.Desc"),
    ];
}
