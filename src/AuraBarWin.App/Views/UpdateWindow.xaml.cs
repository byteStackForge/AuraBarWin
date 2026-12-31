using System.Diagnostics;
using System.Windows;
using AuraBarWin.Core;
using AuraBarWin.Core.Updates;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views;

public partial class UpdateWindow : Window
{
    private readonly UpdateReleaseInfo _release;
    private readonly InAppWindowsUpdater _updater;
    private readonly Action<string> _onSkipVersion;
    private readonly Action _onRequestShutdownForRestart;
    private CancellationTokenSource? _downloadCts;
    private bool _isUpdating;

    public UpdateWindow(
        UpdateReleaseInfo release,
        InAppWindowsUpdater updater,
        Action<string> onSkipVersion,
        Action onRequestShutdownForRestart)
    {
        InitializeComponent();
        _release = release;
        _updater = updater;
        _onSkipVersion = onSkipVersion;
        _onRequestShutdownForRestart = onRequestShutdownForRestart;

        TitleText.Text = $"发现 AuraBarWin 新版本 v{release.Version}";
        VersionLineText.Text = $"当前版本 v{AppMetadata.Version} → 新版本 v{release.Version}";
        SourceBadgeText.Text = release.SourceName == "Gitee" ? "Gitee 镜像" : "GitHub";
        ReleaseNotesText.Text = string.IsNullOrWhiteSpace(release.ReleaseNotes)
            ? "点击「立即更新」后将在应用内自动下载、校验 SHA-256、解压替换并重启应用。"
            : release.ReleaseNotes.Trim();
    }

    private async void UpdateNowButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isUpdating)
        {
            return;
        }

        _isUpdating = true;
        _downloadCts = new CancellationTokenSource();
        ProgressSection.Visibility = Visibility.Visible;
        UpdateNowButton.IsEnabled = false;
        SkipVersionButton.IsEnabled = false;
        OpenPageButton.Visibility = Visibility.Collapsed;
        LaterButton.Content = "取消";

        var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
        var progress = new Progress<UpdateProgressReport>(report =>
        {
            DownloadProgressBar.Value = Math.Clamp(report.ProgressFraction * 100.0, 0, 100);
            ProgressStatusText.Text = report.StatusMessage;
        });

        try
        {
            var (success, error) = await _updater.DownloadAndStageUpdateAsync(_release, exePath, progress, _downloadCts.Token);
            if (success)
            {
                _onRequestShutdownForRestart();
                return;
            }

            ProgressStatusText.Text = error ?? "更新失败，请重试或前往发布页手动下载。";
            OpenPageButton.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException)
        {
            ProgressStatusText.Text = "已取消下载。";
        }
        finally
        {
            _isUpdating = false;
            UpdateNowButton.IsEnabled = true;
            SkipVersionButton.IsEnabled = true;
            LaterButton.Content = "稍后提醒";
            _downloadCts?.Dispose();
            _downloadCts = null;
        }
    }

    private void SkipVersionButton_Click(object sender, RoutedEventArgs e)
    {
        _onSkipVersion(_release.Version);
        Close();
    }

    private void LaterButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isUpdating)
        {
            _downloadCts?.Cancel();
            return;
        }

        Close();
    }

    private void OpenPageButton_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo(_release.ReleasePageUrl) { UseShellExecute = true });
    }

    protected override void OnClosed(EventArgs e)
    {
        _downloadCts?.Cancel();
        base.OnClosed(e);
    }
}
