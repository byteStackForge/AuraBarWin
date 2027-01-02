using System.Globalization;
using AuraBarWin.Core.Localization;
using AuraBarWin.Core.Monitoring;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Updates;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class UpdateAndMonitoringPolicyTests
{
    [Fact]
    public void UpdatePolicy_DefersDuringFullscreen_UnlessManualCheck()
    {
        var policy = new UpdateCheckPolicy();
        var release = new UpdateReleaseInfo("0.2.0", "v0.2.0", "0.2.0", "Notes", "https://example.com", "GitHub");

        var autoDecision = policy.EvaluateRelease(
            currentVersion: "0.1.0",
            candidate: release,
            skippedVersion: null,
            isFullscreenFocused: true,
            deferInFullscreen: true,
            isManualCheck: false);
        Assert.Equal(UpdateDecision.DeferredDueToFullscreen, autoDecision);

        var manualDecision = policy.EvaluateRelease(
            currentVersion: "0.1.0",
            candidate: release,
            skippedVersion: "0.2.0",
            isFullscreenFocused: true,
            deferInFullscreen: true,
            isManualCheck: true);
        Assert.Equal(UpdateDecision.PromptUser, manualDecision);
    }

    [Fact]
    public void UpdatePolicy_Respects24HourCadenceAndSkippedVersion()
    {
        var policy = new UpdateCheckPolicy();
        var now = DateTimeOffset.UtcNow;

        Assert.False(policy.ShouldRunAutomaticCheck(true, now.AddHours(-12), now));
        Assert.True(policy.ShouldRunAutomaticCheck(true, now.AddHours(-25), now));
        Assert.False(policy.ShouldRunAutomaticCheck(false, null, now));

        var release = new UpdateReleaseInfo("0.2.0", "v0.2.0", "0.2.0", "", "", "Gitee");
        var skipped = policy.EvaluateRelease("0.1.0", release, "0.2.0", false, true, false);
        Assert.Equal(UpdateDecision.SkippedByUser, skipped);
    }

    [Fact]
    public void UpdateDownloadPlanner_BuildsGitHubAndGiteeFallbackAndVerifiesSha256()
    {
        var release = new UpdateReleaseInfo(
            Version: "1.0.1",
            TagName: "1.0.1",
            Title: "1.0.1",
            ReleaseNotes: "notes",
            ReleasePageUrl: "https://github.com/byteStackForge/AuraBarWin/releases/tag/1.0.1",
            SourceName: "GitHub",
            PortableAssetName: "AuraBarWin-1.0.1-Portable-win-x64.zip",
            PrimaryPortableUrl: "https://github.com/byteStackForge/AuraBarWin/releases/download/1.0.1/AuraBarWin-1.0.1-Portable-win-x64.zip",
            SetupAssetName: "AuraBarWin-1.0.1-Setup-win-x64.exe",
            PrimarySetupUrl: "https://github.com/byteStackForge/AuraBarWin/releases/download/1.0.1/AuraBarWin-1.0.1-Setup-win-x64.exe");

        var portableUrls = UpdateDownloadPlanner.BuildCandidateAssetUrls(release, AppMetadata.GitHubSlug, AppMetadata.GiteeSlug, DistributionKind.PortableZip);
        Assert.Equal(2, portableUrls.Count);
        Assert.Equal("GitHub", portableUrls[0].ChannelName);
        Assert.Equal("Gitee", portableUrls[1].ChannelName);
        Assert.Contains("github.com/byteStackForge/AuraBarWin/releases/download/1.0.1/AuraBarWin-1.0.1-Portable-win-x64.zip", portableUrls[0].Url);

        var setupUrls = UpdateDownloadPlanner.BuildCandidateAssetUrls(release, AppMetadata.GitHubSlug, AppMetadata.GiteeSlug, DistributionKind.InstalledSetup);
        Assert.Equal(2, setupUrls.Count);
        Assert.Equal("GitHub", setupUrls[0].ChannelName);
        Assert.Contains("github.com/byteStackForge/AuraBarWin/releases/download/1.0.1/AuraBarWin-1.0.1-Setup-win-x64.exe", setupUrls[0].Url);
        Assert.Contains("gitee.com/Engineer-Shuaishuai/AuraBarWin/releases/download/1.0.1/AuraBarWin-1.0.1-Setup-win-x64.exe", setupUrls[1].Url);

        var giteeRelease = release with
        {
            SourceName = "Gitee",
            PrimaryPortableUrl = portableUrls[1].Url,
            FallbackPortableUrl = portableUrls[0].Url,
        };
        var giteeFirstUrls = UpdateDownloadPlanner.BuildCandidateAssetUrls(giteeRelease, AppMetadata.GitHubSlug, AppMetadata.GiteeSlug, DistributionKind.PortableZip);
        Assert.Equal("Gitee", giteeFirstUrls[0].ChannelName);
        Assert.Equal("GitHub", giteeFirstUrls[1].ChannelName);

        var payload = "AuraBarWin"u8.ToArray();
        var expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant();
        Assert.True(UpdateDownloadPlanner.VerifySha256(payload, $"{expected}  AuraBarWin-1.0.1-Portable-win-x64.zip\n"));
        Assert.False(UpdateDownloadPlanner.VerifySha256(payload, new string('0', 64)));
    }

    [Fact]
    public void UpdateOperationLifetime_StartsInstallingAfterCheckingSourceIsDisposed()
    {
        var lifetime = new UpdateOperationLifetime();
        var checking = new CancellationTokenSource();
        lifetime.BeginChecking(checking);
        checking.Dispose();

        var installing = lifetime.BeginInstalling();

        Assert.False(installing.IsCancellationRequested);
        lifetime.CompleteInstalling(installing);
    }

    [Fact]
    public void UpdateOperationLifetime_DetachesCheckingSourceAfterManualCheckCompletes()
    {
        var lifetime = new UpdateOperationLifetime();
        var checking = new CancellationTokenSource();
        lifetime.BeginChecking(checking);
        lifetime.CompleteChecking(checking);
        checking.Dispose();

        var installing = lifetime.BeginInstalling();

        Assert.False(installing.IsCancellationRequested);
        lifetime.CompleteInstalling(installing);
    }

    [Fact]
    public void MonitoringThresholdAndOnDemandTier_WorkAsExpected()
    {
        var rule = new ThresholdRule { Enabled = true, WarningThreshold = 75, CriticalThreshold = 85 };
        Assert.Equal(ThresholdSeverity.Normal, rule.Evaluate(60));
        Assert.Equal(ThresholdSeverity.Warning, rule.Evaluate(75));
        Assert.Equal(ThresholdSeverity.Critical, rule.Evaluate(90));

        var coordinator = new OnDemandSamplingCoordinator();
        Assert.Equal(SamplingTier.PanelExpanded, coordinator.ResolveTier(false, true, true, true));
        Assert.Equal(SamplingTier.FullscreenThrottled, coordinator.ResolveTier(true, false, true, true));
        Assert.Equal(SamplingTier.TaskbarOnly, coordinator.ResolveTier(true, false, false, true));
        Assert.False(coordinator.ShouldSamplePanelDetails(SamplingTier.TaskbarOnly));
    }

    [Fact]
    public void LanguageResolverAndPortableDefaults_MatchExpectedBehavior()
    {
        Assert.Equal("zh-CN", AppLanguageResolver.ResolveCultureCode(AppLanguage.FollowSystem, new CultureInfo("zh-CN")));
        Assert.Equal("en-US", AppLanguageResolver.ResolveCultureCode(AppLanguage.FollowSystem, new CultureInfo("en-US")));

        var defaults = PortableSettingsSnapshot.CreateDefault();
        Assert.Equal(120, defaults.AudioSpectrum.BarCount);
        Assert.Equal(20, defaults.ThemeSwitch.DarkStartHour);
        Assert.Equal(MonitorBarClickAction.None, defaults.MonitorBar.ClickAction);
        Assert.Equal(MonitorBarClickAction.None, defaults.MonitorBar.ResolveRightClickAction());
        Assert.False(defaults.MonitorBar.HasAnyClickAction());
        Assert.Equal(TrayRightClickAction.ShowContextMenu, defaults.TrayRightClickAction);
    }

    [Fact]
    public void MonitorBarClickActions_ResolveLegacyAndCustomRoundTrip()
    {
        var legacyEnabled = new TaskbarMonitorBarSettings { RightClickOpensSettings = true };
        Assert.Equal(MonitorBarClickAction.OpenSettings, legacyEnabled.ResolveRightClickAction());
        Assert.True(legacyEnabled.HasAnyClickAction());

        var custom = new TaskbarMonitorBarSettings
        {
            ClickAction = MonitorBarClickAction.OpenTaskManager,
            RightClickAction = MonitorBarClickAction.ShowContextMenu,
            RightClickOpensSettings = false,
        };
        Assert.Equal(MonitorBarClickAction.ShowContextMenu, custom.ResolveRightClickAction());
        Assert.True(custom.HasAnyClickAction());

        var snapshot = PortableSettingsSnapshot.CreateDefault() with { MonitorBar = custom };
        var json = SettingsTransferDocument.CreateFrom(snapshot, "1.4.5").ToJson();
        var imported = SettingsTransferDocument.FromJson(json);
        Assert.Equal(MonitorBarClickAction.OpenTaskManager, imported.Preferences.MonitorBar.ClickAction);
        Assert.Equal(MonitorBarClickAction.ShowContextMenu, imported.Preferences.MonitorBar.ResolveRightClickAction());
    }
}
