using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Animation;
using AuraBarWin.Core;
using AuraBarWin.Core.Updates;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views;

public enum UpdateDialogPhase
{
    Checking,
    UpdateAvailable,
    UpToDate,
    Installing,
    Failed,
}

public partial class UpdateWindow : Window
{
    private readonly InAppWindowsUpdater _updater;
    private readonly Action<string> _onSkipVersion;
    private readonly Action _onRequestShutdownForRestart;
    private readonly UpdateOperationLifetime _operations = new();
    private UpdateReleaseInfo? _release;
    private bool _isAutomaticPrompt;
    private UpdateDialogPhase _phase;

    public UpdateWindow(
        InAppWindowsUpdater updater,
        Action<string> onSkipVersion,
        Action onRequestShutdownForRestart)
    {
        InitializeComponent();
        _updater = updater;
        _onSkipVersion = onSkipVersion;
        _onRequestShutdownForRestart = onRequestShutdownForRestart;
    }

    public void ShowChecking(CancellationTokenSource checkCts)
    {
        _operations.BeginChecking(checkCts);
        _phase = UpdateDialogPhase.Checking;

        TitleText.Text = "正在检查更新…";
        SubtitleText.Text = "正在优先连接 Gitee 镜像（超时自动切换 GitHub）";
        SourceBadgeBorder.Visibility = Visibility.Collapsed;
        ReleaseNotesCard.Visibility = Visibility.Collapsed;
        ProgressSection.Visibility = Visibility.Visible;
        DownloadProgressBar.IsIndeterminate = true;
        SetVisibleFooter(CheckingFooter);
        PlayPhaseTransition();
    }

    public void ShowUpToDate(UpdateReleaseInfo? release)
    {
        _release = release;
        _phase = UpdateDialogPhase.UpToDate;

        var sourceLabel = release?.SourceName == "Gitee" ? "Gitee 镜像" : "GitHub";
        TitleText.Text = "当前已是最新版本";
        SubtitleText.Text = release is null
            ? $"当前版本 v{AppMetadata.Version} 已是最新。"
            : $"当前版本 v{AppMetadata.Version} 已是最新（{sourceLabel} 最新版本：v{release.Version}）。";
        SourceBadgeBorder.Visibility = release is null ? Visibility.Collapsed : Visibility.Visible;
        SourceBadgeText.Text = sourceLabel;
        ReleaseNotesCard.Visibility = Visibility.Collapsed;
        ProgressSection.Visibility = Visibility.Collapsed;
        SetVisibleFooter(UpToDateFooter);
        PlayPhaseTransition();
    }

    public void ShowUpdateAvailable(UpdateReleaseInfo release, bool isAutomatic)
    {
        _release = release;
        _isAutomaticPrompt = isAutomatic;
        _phase = UpdateDialogPhase.UpdateAvailable;

        var sourceLabel = release.SourceName == "Gitee" ? "Gitee 镜像" : "GitHub";
        TitleText.Text = $"发现新版本 v{release.Version}";
        SubtitleText.Text = $"当前 v{AppMetadata.Version} → 最新 v{release.Version} · 来源：{sourceLabel}";
        SourceBadgeBorder.Visibility = Visibility.Visible;
        SourceBadgeText.Text = sourceLabel;
        ReleaseNotesText.Text = string.IsNullOrWhiteSpace(release.ReleaseNotes)
            ? "点击「立即更新」后将在应用内自动下载、校验 SHA-256、解压替换并重启应用。"
            : release.ReleaseNotes.Trim();
        ReleaseNotesCard.Visibility = Visibility.Visible;
        ProgressSection.Visibility = Visibility.Collapsed;
        SkipVersionButton.Visibility = isAutomatic ? Visibility.Visible : Visibility.Collapsed;
        ViewReleaseButton.Visibility = isAutomatic ? Visibility.Collapsed : Visibility.Visible;
        UpdateNowButton.IsEnabled = true;
        UpdateNowButton.IsHitTestVisible = true;
        AvailableFooter.IsHitTestVisible = true;
        SetVisibleFooter(AvailableFooter);
        PlayPhaseTransition();
    }

    public void ShowFailed(string title, string message, bool allowRetry)
    {
        _phase = UpdateDialogPhase.Failed;
        TitleText.Text = title;
        SubtitleText.Text = message;
        ReleaseNotesCard.Visibility = Visibility.Collapsed;
        ProgressSection.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = allowRetry && _release is not null ? Visibility.Visible : Visibility.Collapsed;
        SetVisibleFooter(FailedFooter);
        PlayPhaseTransition();
    }

    private async void UpdateNowButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await StartInstallingAsync();
        }
        catch (Exception ex)
        {
            ShowFailed("无法启动更新", $"更新启动失败：{ex.Message}", allowRetry: true);
        }
    }

    private async void RetryButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await StartInstallingAsync();
        }
        catch (Exception ex)
        {
            ShowFailed("无法启动更新", $"更新启动失败：{ex.Message}", allowRetry: true);
        }
    }

    public void CompleteChecking(CancellationTokenSource checkCts)
    {
        _operations.CompleteChecking(checkCts);
    }

    private async Task StartInstallingAsync()
    {
        if (_phase == UpdateDialogPhase.Installing)
        {
            return;
        }

        if (_release is null)
        {
            ShowFailed("无法启动更新", "没有获取到可安装的版本信息，请关闭弹窗后重新检查更新。", allowRetry: false);
            return;
        }

        _phase = UpdateDialogPhase.Installing;
        UpdateNowButton.IsEnabled = false;
        var installCts = _operations.BeginInstalling();

        TitleText.Text = $"正在更新 {AppMetadata.AppName} 到 v{_release.Version}";
        SubtitleText.Text = "正在连接 Gitee 镜像准备下载…";
        ReleaseNotesCard.Visibility = Visibility.Collapsed;
        ProgressSection.Visibility = Visibility.Visible;
        DownloadProgressBar.IsIndeterminate = true;
        DownloadProgressBar.Value = 0;
        CancelInstallButton.IsEnabled = true;
        SetVisibleFooter(InstallingFooter);
        PlayPhaseTransition();

        var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
        var progress = new Progress<UpdateProgressReport>(report =>
        {
            SubtitleText.Text = report.StatusMessage;
            if (report.Stage == UpdateInstallStage.Downloading && report.ProgressFraction > 0.02)
            {
                DownloadProgressBar.IsIndeterminate = false;
                AnimateProgressTo(Math.Clamp(report.ProgressFraction * 100.0, 0, 100));
            }
            else if (report.Stage is UpdateInstallStage.VerifyingChecksum or UpdateInstallStage.Extracting or UpdateInstallStage.Restarting)
            {
                DownloadProgressBar.IsIndeterminate = false;
                AnimateProgressTo(Math.Clamp(report.ProgressFraction * 100.0, 0, 100));
                CancelInstallButton.IsEnabled = report.Stage != UpdateInstallStage.Restarting;
            }
        });

        try
        {
            var (success, error) = await _updater.DownloadAndStageUpdateAsync(_release, exePath, progress, installCts.Token);
            if (success)
            {
                _onRequestShutdownForRestart();
                return;
            }

            ShowFailed("更新下载失败", error ?? "请重试或前往发布页手动下载。", allowRetry: true);
        }
        catch (OperationCanceledException)
        {
            if (_release is not null && IsLoaded)
            {
                ShowUpdateAvailable(_release, _isAutomaticPrompt);
            }
        }
        catch (Exception ex)
        {
            ShowFailed("无法启动更新", $"更新启动或下载过程中发生错误：{ex.Message}", allowRetry: true);
        }
        finally
        {
            _operations.CompleteInstalling(installCts);
        }
    }

    private void AnimateProgressTo(double targetPercent)
    {
        var anim = new DoubleAnimation
        {
            To = targetPercent,
            Duration = TimeSpan.FromMilliseconds(180),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        DownloadProgressBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, anim);
    }

    private void PlayPhaseTransition()
    {
        var fade = new DoubleAnimation
        {
            From = 0.65,
            To = 1.0,
            Duration = TimeSpan.FromMilliseconds(160),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        RootContentBorder.BeginAnimation(OpacityProperty, fade);
    }

    private void SetVisibleFooter(UIElement activeFooter)
    {
        CheckingFooter.Visibility = ReferenceEquals(activeFooter, CheckingFooter) ? Visibility.Visible : Visibility.Collapsed;
        AvailableFooter.Visibility = ReferenceEquals(activeFooter, AvailableFooter) ? Visibility.Visible : Visibility.Collapsed;
        UpToDateFooter.Visibility = ReferenceEquals(activeFooter, UpToDateFooter) ? Visibility.Visible : Visibility.Collapsed;
        InstallingFooter.Visibility = ReferenceEquals(activeFooter, InstallingFooter) ? Visibility.Visible : Visibility.Collapsed;
        FailedFooter.Visibility = ReferenceEquals(activeFooter, FailedFooter) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SkipVersionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_release is not null)
        {
            _onSkipVersion(_release.Version);
        }

        Close();
    }

    private void CancelCheckingButton_Click(object sender, RoutedEventArgs e)
    {
        _operations.CancelActive();
        Close();
    }

    private void CancelInstallButton_Click(object sender, RoutedEventArgs e)
    {
        _operations.CancelActive();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenPageButton_Click(object sender, RoutedEventArgs e)
    {
        var url = _release?.ReleasePageUrl ?? AppMetadata.GiteeReleasesUrl;
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    protected override void OnClosed(EventArgs e)
    {
        _operations.CancelActive();
        base.OnClosed(e);
    }
}
