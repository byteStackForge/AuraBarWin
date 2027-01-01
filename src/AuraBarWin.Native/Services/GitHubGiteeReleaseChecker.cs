using System.Net.Http.Headers;
using System.Text.Json;
using AuraBarWin.Core;
using AuraBarWin.Core.Updates;

namespace AuraBarWin.Native.Services;

public sealed class GitHubGiteeReleaseChecker(HttpClient? httpClient = null)
{
    private readonly HttpClient _httpClient = httpClient ?? CreateDefaultClient();

    public async Task<UpdateReleaseInfo?> FetchLatestReleaseAsync(CancellationToken cancellationToken = default)
    {
        var giteeResult = await FetchChannelAsync("Gitee", cancellationToken).ConfigureAwait(false);
        if (giteeResult.Release is not null)
        {
            return giteeResult.Release;
        }

        var githubResult = await FetchChannelAsync("GitHub", cancellationToken).ConfigureAwait(false);
        return githubResult.Release;
    }

    public async Task<IReadOnlyList<UpdateChannelCheckResult>> FetchLatestReleasesAsync(CancellationToken cancellationToken = default)
    {
        var giteeResult = await FetchChannelAsync("Gitee", cancellationToken).ConfigureAwait(false);
        var githubResult = await FetchChannelAsync("GitHub", cancellationToken).ConfigureAwait(false);
        return [giteeResult, githubResult];
    }

    private Task<UpdateChannelCheckResult> FetchChannelAsync(string sourceName, CancellationToken cancellationToken)
    {
        var url = sourceName == "Gitee"
            ? AppMetadata.GiteeLatestReleaseApiUrl
            : AppMetadata.GitHubLatestReleaseApiUrl;
        return TryFetchEndpointAsync(url, sourceName, cancellationToken);
    }

    private async Task<UpdateChannelCheckResult> TryFetchEndpointAsync(string url, string sourceName, CancellationToken cancellationToken)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));
            using var response = await _httpClient.GetAsync(url, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                var error = response.StatusCode == System.Net.HttpStatusCode.NotFound && sourceName == "Gitee"
                    ? "未获取到 Release，仓库可能未公开或接口暂不可用"
                    : $"接口返回 HTTP {(int)response.StatusCode}";
                return new UpdateChannelCheckResult(sourceName, null, error);
            }

            var payload = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(tag))
            {
                return new UpdateChannelCheckResult(sourceName, null, "Release 中缺少版本号");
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

                    if (name.StartsWith("AuraBarWin-", StringComparison.OrdinalIgnoreCase) &&
                        name.EndsWith("-Portable-win-x64.zip", StringComparison.OrdinalIgnoreCase) &&
                        primaryPortableUrl is null)
                    {
                        portableAssetName = name;
                        primaryPortableUrl = dlUrl;
                    }
                    else if (name.StartsWith("AuraBarWin-", StringComparison.OrdinalIgnoreCase) &&
                             name.EndsWith("-Portable-win-x64.zip.sha256", StringComparison.OrdinalIgnoreCase) &&
                             primaryPortableChecksumUrl is null)
                    {
                        primaryPortableChecksumUrl = dlUrl;
                    }
                    else if (name.StartsWith("AuraBarWin-", StringComparison.OrdinalIgnoreCase) &&
                             name.EndsWith("-Setup-win-x64.exe", StringComparison.OrdinalIgnoreCase) &&
                             primarySetupUrl is null)
                    {
                        setupAssetName = name;
                        primarySetupUrl = dlUrl;
                    }
                    else if (name.StartsWith("AuraBarWin-", StringComparison.OrdinalIgnoreCase) &&
                             name.EndsWith("-Setup-win-x64.exe.sha256", StringComparison.OrdinalIgnoreCase) &&
                             primarySetupChecksumUrl is null)
                    {
                        primarySetupChecksumUrl = dlUrl;
                    }
                }
            }

            if (portableAssetName is null && setupAssetName is null)
            {
                return new UpdateChannelCheckResult(sourceName, null, $"v{UpdateCheckPolicy.NormalizeVersion(tag)} 没有可用的 Windows 更新包");
            }

            var fallbackPortableUrl = BuildMirrorUrl(sourceName, tag, portableAssetName);
            var fallbackPortableChecksumUrl = BuildMirrorUrl(sourceName, tag, portableAssetName is null ? null : $"{portableAssetName}.sha256");
            var fallbackSetupUrl = BuildMirrorUrl(sourceName, tag, setupAssetName);
            var fallbackSetupChecksumUrl = BuildMirrorUrl(sourceName, tag, setupAssetName is null ? null : $"{setupAssetName}.sha256");

            var release = new UpdateReleaseInfo(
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
            return new UpdateChannelCheckResult(sourceName, release, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new UpdateChannelCheckResult(sourceName, null, $"连接失败：{ex.Message}");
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
