using System.Security.Cryptography;

namespace AuraBarWin.Core.Updates;

public enum DistributionKind
{
    PortableZip = 0,
    InstalledSetup = 1,
}

public sealed record UpdateReleaseInfo(
    string Version,
    string TagName,
    string Title,
    string ReleaseNotes,
    string ReleasePageUrl,
    string SourceName,
    string? PortableAssetName = null,
    string? PrimaryPortableUrl = null,
    string? FallbackPortableUrl = null,
    string? PrimaryPortableChecksumUrl = null,
    string? FallbackPortableChecksumUrl = null,
    string? SetupAssetName = null,
    string? PrimarySetupUrl = null,
    string? FallbackSetupUrl = null,
    string? PrimarySetupChecksumUrl = null,
    string? FallbackSetupChecksumUrl = null);

public sealed record UpdateChannelCheckResult(
    string SourceName,
    UpdateReleaseInfo? Release,
    string? ErrorMessage);

public enum UpdateInstallStage
{
    Idle,
    Downloading,
    VerifyingChecksum,
    Extracting,
    Restarting,
    Failed,
}

public sealed record UpdateProgressReport(
    UpdateInstallStage Stage,
    double ProgressFraction,
    string StatusMessage);

public static class UpdateDownloadPlanner
{
    public static IReadOnlyList<(string ChannelName, string Url)> BuildCandidateAssetUrls(
        UpdateReleaseInfo release,
        string githubSlug,
        string giteeSlug,
        DistributionKind distributionKind = DistributionKind.PortableZip)
    {
        var assetName = distributionKind == DistributionKind.InstalledSetup
            ? release.SetupAssetName ?? release.PortableAssetName
            : release.PortableAssetName ?? release.SetupAssetName;
        var primaryUrl = distributionKind == DistributionKind.InstalledSetup
            ? release.PrimarySetupUrl ?? release.PrimaryPortableUrl
            : release.PrimaryPortableUrl ?? release.PrimarySetupUrl;
        var fallbackUrl = distributionKind == DistributionKind.InstalledSetup
            ? release.FallbackSetupUrl ?? release.FallbackPortableUrl
            : release.FallbackPortableUrl ?? release.FallbackSetupUrl;

        var list = new List<(string, string)>();
        void AddUnique(string channel, string? url)
        {
            if (!string.IsNullOrWhiteSpace(url) && !list.Any(item => string.Equals(item.Item2, url, StringComparison.OrdinalIgnoreCase)))
            {
                list.Add((channel, url));
            }
        }

        string? synthesizedGiteeUrl = null;
        string? synthesizedGitHubUrl = null;
        if (!string.IsNullOrWhiteSpace(assetName) && !string.IsNullOrWhiteSpace(release.TagName))
        {
            var encodedTag = Uri.EscapeDataString(release.TagName);
            var encodedAsset = Uri.EscapeDataString(assetName);
            synthesizedGiteeUrl = $"https://gitee.com/{giteeSlug}/releases/download/{encodedTag}/{encodedAsset}";
            synthesizedGitHubUrl = $"https://github.com/{githubSlug}/releases/download/{encodedTag}/{encodedAsset}";
        }

        if (release.SourceName == "Gitee")
        {
            AddUnique("Gitee", primaryUrl);
            AddUnique("Gitee", synthesizedGiteeUrl);
            AddUnique("GitHub", fallbackUrl);
            AddUnique("GitHub", synthesizedGitHubUrl);
        }
        else
        {
            AddUnique("GitHub", primaryUrl);
            AddUnique("GitHub", synthesizedGitHubUrl);
            AddUnique("Gitee", fallbackUrl);
            AddUnique("Gitee", synthesizedGiteeUrl);
        }

        return list;
    }

    public static string? ParseExpectedSha256(string checksumFileContent)
    {
        if (string.IsNullOrWhiteSpace(checksumFileContent))
        {
            return null;
        }

        var firstToken = checksumFileContent
            .Trim()
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();

        if (firstToken is null || firstToken.Length != 64 || !firstToken.All(Uri.IsHexDigit))
        {
            return null;
        }

        return firstToken.ToLowerInvariant();
    }

    public static bool VerifySha256(byte[] payload, string expectedHex)
    {
        var normalized = ParseExpectedSha256(expectedHex);
        if (normalized is null)
        {
            return false;
        }

        var actual = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        return string.Equals(actual, normalized, StringComparison.Ordinal);
    }
}

public enum UpdateDecision
{
    UpToDate,
    SkippedByUser,
    DeferredDueToFullscreen,
    PromptUser,
}

public sealed class UpdateCheckPolicy
{
    public static readonly TimeSpan AutomaticCheckInterval = TimeSpan.FromHours(24);
    public static readonly TimeSpan StartupCheckDelay = TimeSpan.FromSeconds(20);

    public bool ShouldRunAutomaticCheck(bool autoCheckEnabled, DateTimeOffset? lastCheckUtc, DateTimeOffset nowUtc)
    {
        if (!autoCheckEnabled)
        {
            return false;
        }

        if (lastCheckUtc is null)
        {
            return true;
        }

        return nowUtc - lastCheckUtc.Value >= AutomaticCheckInterval;
    }

    public UpdateDecision EvaluateRelease(
        string currentVersion,
        UpdateReleaseInfo candidate,
        string? skippedVersion,
        bool isFullscreenFocused,
        bool deferInFullscreen,
        bool isManualCheck)
    {
        if (!IsNewerVersion(currentVersion, candidate.Version))
        {
            return UpdateDecision.UpToDate;
        }

        if (!isManualCheck &&
            !string.IsNullOrWhiteSpace(skippedVersion) &&
            NormalizeVersion(skippedVersion) == NormalizeVersion(candidate.Version))
        {
            return UpdateDecision.SkippedByUser;
        }

        if (!isManualCheck && deferInFullscreen && isFullscreenFocused)
        {
            return UpdateDecision.DeferredDueToFullscreen;
        }

        return UpdateDecision.PromptUser;
    }

    public static bool IsNewerVersion(string currentVersion, string candidateVersion)
    {
        return Version.TryParse(NormalizeVersion(currentVersion), out var current) &&
               Version.TryParse(NormalizeVersion(candidateVersion), out var candidate) &&
               candidate > current;
    }

    public static string NormalizeVersion(string rawVersion)
    {
        var cleaned = (rawVersion ?? string.Empty).Trim().TrimStart('v', 'V');
        var dashIndex = cleaned.IndexOf('-');
        if (dashIndex >= 0)
        {
            cleaned = cleaned[..dashIndex];
        }

        return cleaned;
    }
}
