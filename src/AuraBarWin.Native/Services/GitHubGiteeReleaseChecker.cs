using System.Net.Http.Headers;
using System.Text.Json;
using AuraBarWin.Core;
using AuraBarWin.Core.Updates;

namespace AuraBarWin.Native.Services;

public sealed class GitHubGiteeReleaseChecker(HttpClient? httpClient = null)
{
    private readonly HttpClient _httpClient = httpClient ?? CreateDefaultClient();
    private static readonly TimeSpan StaggerDelay = TimeSpan.FromMilliseconds(1500);

    public async Task<UpdateReleaseInfo?> FetchLatestReleaseAsync(CancellationToken cancellationToken = default)
    {
        using var raceCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var githubTask = TryFetchEndpointAsync(AppMetadata.GitHubLatestReleaseApiUrl, "GitHub", raceCts.Token);

        var headStart = Task.Delay(StaggerDelay, raceCts.Token);
        var first = await Task.WhenAny(githubTask, headStart).ConfigureAwait(false);
        if (first == githubTask)
        {
            var githubResult = await githubTask.ConfigureAwait(false);
            if (githubResult is not null)
            {
                return githubResult;
            }

            return await TryFetchEndpointAsync(AppMetadata.GiteeLatestReleaseApiUrl, "Gitee", raceCts.Token).ConfigureAwait(false);
        }

        var giteeTask = TryFetchEndpointAsync(AppMetadata.GiteeLatestReleaseApiUrl, "Gitee", raceCts.Token);
        var winner = await Task.WhenAny(githubTask, giteeTask).ConfigureAwait(false);
        var winnerResult = await winner.ConfigureAwait(false);
        if (winnerResult is not null)
        {
            raceCts.Cancel();
            return winnerResult;
        }

        var remainingTask = winner == githubTask ? giteeTask : githubTask;
        return await remainingTask.ConfigureAwait(false);
    }

    private async Task<UpdateReleaseInfo?> TryFetchEndpointAsync(string url, string sourceName, CancellationToken cancellationToken)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));
            using var response = await _httpClient.GetAsync(url, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var payload = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(tag))
            {
                return null;
            }

            var title = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? tag : tag;
            var body = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? string.Empty : string.Empty;
            var htmlUrl = root.TryGetProperty("html_url", out var urlProp)
                ? urlProp.GetString() ?? AppMetadata.GitHubReleasesUrl
                : (sourceName == "Gitee" ? AppMetadata.GiteeReleasesUrl : AppMetadata.GitHubReleasesUrl);

            string? portableAssetName = null;
            string? primaryPortableUrl = null;
            string? primaryPortableChecksumUrl = null;
            string? setupAssetName = null;
            string? primarySetupUrl = null;
            string? primarySetupChecksumUrl = null;

            if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsProp.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var nProp) ? nProp.GetString() : null;
                    var dlUrl = asset.TryGetProperty("browser_download_url", out var dProp) ? dProp.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dlUrl))
                    {
                        continue;
                    }

                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && primaryPortableUrl is null)
                    {
                        portableAssetName = name;
                        primaryPortableUrl = dlUrl;
                    }
                    else if (name.EndsWith(".zip.sha256", StringComparison.OrdinalIgnoreCase) && primaryPortableChecksumUrl is null)
                    {
                        primaryPortableChecksumUrl = dlUrl;
                    }
                    else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && primarySetupUrl is null)
                    {
                        setupAssetName = name;
                        primarySetupUrl = dlUrl;
                    }
                    else if (name.EndsWith(".exe.sha256", StringComparison.OrdinalIgnoreCase) && primarySetupChecksumUrl is null)
                    {
                        primarySetupChecksumUrl = dlUrl;
                    }
                }
            }

            var fallbackPortableUrl = BuildMirrorUrl(sourceName, tag, portableAssetName);
            var fallbackPortableChecksumUrl = BuildMirrorUrl(sourceName, tag, portableAssetName is null ? null : $"{portableAssetName}.sha256");
            var fallbackSetupUrl = BuildMirrorUrl(sourceName, tag, setupAssetName);
            var fallbackSetupChecksumUrl = BuildMirrorUrl(sourceName, tag, setupAssetName is null ? null : $"{setupAssetName}.sha256");

            return new UpdateReleaseInfo(
                Version: UpdateCheckPolicy.NormalizeVersion(tag),
                TagName: tag,
                Title: title,
                ReleaseNotes: body,
                ReleasePageUrl: htmlUrl,
                SourceName: sourceName,
                PortableAssetName: portableAssetName,
                PrimaryPortableUrl: primaryPortableUrl,
                FallbackPortableUrl: fallbackPortableUrl,
                PrimaryPortableChecksumUrl: primaryPortableChecksumUrl,
                FallbackPortableChecksumUrl: fallbackPortableChecksumUrl,
                SetupAssetName: setupAssetName,
                PrimarySetupUrl: primarySetupUrl,
                FallbackSetupUrl: fallbackSetupUrl,
                PrimarySetupChecksumUrl: primarySetupChecksumUrl,
                FallbackSetupChecksumUrl: fallbackSetupChecksumUrl);
        }
        catch
        {
            return null;
        }
    }

    private static string? BuildMirrorUrl(string primarySource, string tag, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var encodedTag = Uri.EscapeDataString(tag);
        var encodedName = Uri.EscapeDataString(fileName);
        return primarySource == "Gitee"
            ? $"https://github.com/{AppMetadata.GitHubSlug}/releases/download/{encodedTag}/{encodedName}"
            : $"https://gitee.com/{AppMetadata.GiteeSlug}/releases/download/{encodedTag}/{encodedName}";
    }

    private static HttpClient CreateDefaultClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(AppMetadata.AppName, AppMetadata.Version));
        return client;
    }
}
