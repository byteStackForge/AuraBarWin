using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using AuraBarWin.Core;
using AuraBarWin.Core.Updates;

namespace AuraBarWin.Native.Services;

public sealed class InAppWindowsUpdater(HttpClient? httpClient = null)
{
    public const string InstalledMarkerFileName = "installed.marker";
    private readonly HttpClient _httpClient = httpClient ?? CreateClient();

    public static DistributionKind DetectDistributionKind(string currentExecutablePath)
    {
        var dir = Path.GetDirectoryName(currentExecutablePath);
        if (!string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, InstalledMarkerFileName)))
        {
            return DistributionKind.InstalledSetup;
        }

        return DistributionKind.PortableZip;
    }

    public async Task<(bool Success, string? ErrorMessage)> DownloadAndStageUpdateAsync(
        UpdateReleaseInfo release,
        string currentExecutablePath,
        IProgress<UpdateProgressReport>? progress = null,
        CancellationToken cancellationToken = default,
        bool runAsAdministrator = false)
    {
        var distributionKind = DetectDistributionKind(currentExecutablePath);
        var useSetupInstaller = distributionKind == DistributionKind.InstalledSetup &&
                                !string.IsNullOrWhiteSpace(release.SetupAssetName);
        var effectiveKind = useSetupInstaller ? DistributionKind.InstalledSetup : DistributionKind.PortableZip;
        var candidates = UpdateDownloadPlanner.BuildCandidateAssetUrls(release, AppMetadata.GitHubSlug, AppMetadata.GiteeSlug, effectiveKind);
        if (candidates.Count == 0)
        {
            return (false, "该版本未附带可用的 Windows 更新资产，请点击前往发布页手动下载。");
        }

        var installDir = Path.GetDirectoryName(currentExecutablePath);
        if (string.IsNullOrWhiteSpace(installDir))
        {
            return (false, "无法识别当前应用安装目录。");
        }

        var workDir = Path.Combine(Path.GetTempPath(), $"AuraBarWin-Update-{release.Version}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDir);
        var defaultFileName = useSetupInstaller
            ? $"AuraBarWin-{release.Version}-Setup-win-x64.exe"
            : $"AuraBarWin-{release.Version}-Portable-win-x64.zip";
        var assetPath = Path.Combine(workDir, (useSetupInstaller ? release.SetupAssetName : release.PortableAssetName) ?? defaultFileName);

        var downloaded = false;
        string? lastError = null;
        var attemptedChannels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (channelName, url) in candidates)
        {
            var usingFallback = attemptedChannels.Count > 0 && !attemptedChannels.Contains(channelName);
            attemptedChannels.Add(channelName);
            progress?.Report(new UpdateProgressReport(
                UpdateInstallStage.Downloading,
                0.02,
                usingFallback ? $"上一通道下载失败，正在使用 {channelName} 兜底..." : $"正在从 {channelName} 下载更新包..."));
            var (ok, err) = await TryDownloadFileAsync(url, assetPath, channelName, usingFallback, progress, cancellationToken).ConfigureAwait(false);
            if (ok)
            {
                downloaded = true;
                break;
            }

            lastError = $"{channelName}: {err}";
        }

        if (!downloaded)
        {
            return (false, $"GitHub 与 Gitee 通道均下载失败：{lastError}");
        }

        progress?.Report(new UpdateProgressReport(UpdateInstallStage.VerifyingChecksum, 0.82, "正在校验更新包 SHA-256 完整性..."));
        var expectedHash = await TryFetchExpectedChecksumAsync(release, useSetupInstaller, cancellationToken).ConfigureAwait(false);
        if (expectedHash is not null)
        {
            await using var stream = File.OpenRead(assetPath);
            var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false)).ToLowerInvariant();
            if (!string.Equals(actualHash, expectedHash, StringComparison.Ordinal))
            {
                return (false, "更新包 SHA-256 校验未通过，已中止安装以保证安全。");
            }
        }

        if (useSetupInstaller)
        {
            progress?.Report(new UpdateProgressReport(UpdateInstallStage.Restarting, 0.96, "正在启动安装程序静默升级并重启 AuraBarWin..."));
            var setupStartInfo = new ProcessStartInfo(assetPath, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS")
            {
                UseShellExecute = true,
            };
            if (runAsAdministrator)
            {
                setupStartInfo.Verb = "runas";
            }

            Process.Start(setupStartInfo);
            return (true, null);
        }

        var extractDir = Path.Combine(workDir, "extracted");
        progress?.Report(new UpdateProgressReport(UpdateInstallStage.Extracting, 0.90, "正在解压新版本文件..."));
        try
        {
            Directory.CreateDirectory(extractDir);
            ZipFile.ExtractToDirectory(assetPath, extractDir, overwriteFiles: true);
        }
        catch (Exception ex)
        {
            return (false, $"解压更新包失败：{ex.Message}");
        }

        var payloadRoot = ResolvePayloadRoot(extractDir);
        var exeName = Path.GetFileName(currentExecutablePath);
        var newExeCandidate = Path.Combine(payloadRoot, exeName);
        if (!File.Exists(newExeCandidate))
        {
            return (false, $"更新包内未找到主程序 {exeName}，已取消替换。");
        }

        progress?.Report(new UpdateProgressReport(UpdateInstallStage.Restarting, 0.98, "准备替换文件并重启 AuraBarWin..."));
        var scriptPath = Path.Combine(workDir, "apply-update.cmd");
        var pid = Environment.ProcessId;
        var script = $"""
        @echo off
        setlocal
        :waitloop
        tasklist /FI "PID eq {pid}" 2>nul | find "{pid}" >nul
        if not errorlevel 1 (
          timeout /t 1 /nobreak >nul
          goto waitloop
        )
        xcopy "{payloadRoot}\*" "{installDir}\" /E /H /C /I /Y >nul
        start "" "{currentExecutablePath}"
        rmdir /S /Q "{workDir}" >nul 2>&1
        """;
        await File.WriteAllTextAsync(scriptPath, script, cancellationToken).ConfigureAwait(false);

        var scriptStartInfo = runAsAdministrator
            ? new ProcessStartInfo("cmd.exe", $"/c \"\"{scriptPath}\"\"")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            }
            : new ProcessStartInfo("cmd.exe", $"/c \"\"{scriptPath}\"\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
        Process.Start(scriptStartInfo);

        return (true, null);
    }

    private static string ResolvePayloadRoot(string extractDir)
    {
        if (File.Exists(Path.Combine(extractDir, "AuraBarWin.exe")))
        {
            return extractDir;
        }

        var subDirs = Directory.GetDirectories(extractDir);
        if (subDirs.Length == 1 && File.Exists(Path.Combine(subDirs[0], "AuraBarWin.exe")))
        {
            return subDirs[0];
        }

        return extractDir;
    }

    private async Task<string?> TryFetchExpectedChecksumAsync(UpdateReleaseInfo release, bool useSetupInstaller, CancellationToken cancellationToken)
    {
        string?[] urls = useSetupInstaller
            ? [release.PrimarySetupChecksumUrl, release.FallbackSetupChecksumUrl]
            : [release.PrimaryPortableChecksumUrl, release.FallbackPortableChecksumUrl];
        foreach (var url in urls)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                continue;
            }

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(8));
                var text = await _httpClient.GetStringAsync(url, cts.Token).ConfigureAwait(false);
                var parsed = UpdateDownloadPlanner.ParseExpectedSha256(text);
                if (parsed is not null)
                {
                    return parsed;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    private async Task<(bool Success, string? Error)> TryDownloadFileAsync(
        string url,
        string destinationPath,
        string channelName,
        bool usingFallback,
        IProgress<UpdateProgressReport>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return (false, $"HTTP {(int)response.StatusCode}");
            }

            var totalBytes = response.Content.Headers.ContentLength;
            await using var networkStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var fileStream = File.Create(destinationPath);

            var buffer = new byte[64 * 1024];
            long downloadedBytes = 0;
            int bytesRead;
            while ((bytesRead = await networkStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
                downloadedBytes += bytesRead;
                if (totalBytes is > 0)
                {
                    var fraction = Math.Clamp(downloadedBytes / (double)totalBytes.Value * 0.78, 0.02, 0.80);
                    var mbDone = downloadedBytes / (1024.0 * 1024.0);
                    var mbTotal = totalBytes.Value / (1024.0 * 1024.0);
                    progress?.Report(new UpdateProgressReport(
                        UpdateInstallStage.Downloading,
                        fraction,
                        usingFallback
                            ? $"正在通过 {channelName} 兜底下载 ({mbDone:0.0} / {mbTotal:0.0} MB)..."
                            : $"正在从 {channelName} 下载 ({mbDone:0.0} / {mbTotal:0.0} MB)..."));
                }
            }

            return (true, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(AppMetadata.AppName, AppMetadata.Version));
        return client;
    }
}
