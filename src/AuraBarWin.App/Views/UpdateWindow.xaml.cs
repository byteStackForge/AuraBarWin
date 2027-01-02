using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using AuraBarWin.App.Services;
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
    private readonly bool _isAdministrator;
    private readonly bool _defaultRunAsAdministrator;
    private readonly Action<bool> _onSetDefaultRunAsAdministrator;
    private readonly Action<string> _onSkipVersion;
    private readonly Action _onRequestShutdownForRestart;
    private readonly UpdateOperationLifetime _operations = new();
    private UpdateReleaseInfo? _release;
    private IReadOnlyList<UpdateChannelCheckResult> _channels = Array.Empty<UpdateChannelCheckResult>();
    private bool _isAutomaticPrompt;
    private UpdateDialogPhase _phase;

    public bool IsInstalling => _phase == UpdateDialogPhase.Installing;

    public UpdateWindow(
        InAppWindowsUpdater updater,
        bool isAdministrator,
        bool defaultRunAsAdministrator,
        Action<bool> onSetDefaultRunAsAdministrator,
        Action<string> onSkipVersion,
        Action onRequestShutdownForRestart)
    {
        InitializeComponent();
        _updater = updater;
        _isAdministrator = isAdministrator;
        _defaultRunAsAdministrator = defaultRunAsAdministrator;
        _onSetDefaultRunAsAdministrator = onSetDefaultRunAsAdministrator;
        _onSkipVersion = onSkipVersion;
        _onRequestShutdownForRestart = onRequestShutdownForRestart;
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
    }

    public void ShowChecking(CancellationTokenSource checkCts)
    {
        _operations.BeginChecking(checkCts);
        _phase = UpdateDialogPhase.Checking;
        _release = null;
        _channels = Array.Empty<UpdateChannelCheckResult>();

        TitleText.Text = "正在检查更新…";
        SubtitleText.Text = "正在优先连接 Gitee 镜像（超时自动切换 GitHub）";
        SourceBadgeBorder.Visibility = Visibility.Collapsed;
        ChannelSection.Visibility = Visibility.Collapsed;
        ReleaseNotesCard.Visibility = Visibility.Collapsed;
        AdminPrivilegeCard.Visibility = Visibility.Collapsed;
        ProgressSection.Visibility = Visibility.Visible;
        DownloadProgressBar.IsIndeterminate = true;
        SetVisibleFooter(CheckingFooter);
        PlayPhaseTransition();
    }

    public void ShowUpToDate(UpdateReleaseInfo? release, IReadOnlyList<UpdateChannelCheckResult>? channels = null)
    {
        _release = release;
        _channels = channels ?? Array.Empty<UpdateChannelCheckResult>();
        _phase = UpdateDialogPhase.UpToDate;

        var sourceLabel = release?.SourceName == "Gitee" ? "Gitee 镜像" : "GitHub";
        TitleText.Text = "当前已是最新版本";
        SubtitleText.Text = release is null
            ? $"当前版本 v{AppMetadata.Version} 已是最新。"
            : $"当前版本 v{AppMetadata.Version} 已是最新（{sourceLabel} 最新版本：v{release.Version}）。";
        SourceBadgeBorder.Visibility = release is null ? Visibility.Collapsed : Visibility.Visible;
        SourceBadgeText.Text = sourceLabel;
        RenderChannels(selectedSourceName: null);
        ReleaseNotesCard.Visibility = Visibility.Collapsed;
        RenderUpToDateAdminNotice();
        ProgressSection.Visibility = Visibility.Collapsed;
        SetVisibleFooter(UpToDateFooter);
        PlayPhaseTransition();
    }

    public void ShowUpdateAvailable(
        UpdateReleaseInfo release,
        bool isAutomatic,
        IReadOnlyList<UpdateChannelCheckResult>? channels = null)
    {
        _release = release;
        _channels = channels ?? Array.Empty<UpdateChannelCheckResult>();
        _isAutomaticPrompt = isAutomatic;
        _phase = UpdateDialogPhase.UpdateAvailable;
        RenderChannels(release.SourceName);
        RenderSelectedRelease();
        RenderAdminPrivilegeNotice();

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
        ChannelSection.IsHitTestVisible = true;
        ReleaseNotesCard.Visibility = Visibility.Collapsed;
        AdminPrivilegeCard.Visibility = Visibility.Collapsed;
        ProgressSection.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = allowRetry && _release is not null ? Visibility.Visible : Visibility.Collapsed;
        SetVisibleFooter(FailedFooter);
        PlayPhaseTransition();
    }

    private void RenderSelectedRelease()
    {
        if (_release is null)
        {
            return;
        }

        var sourceLabel = _release.SourceName == "Gitee" ? "Gitee 镜像" : "GitHub";
        TitleText.Text = $"发现新版本 v{_release.Version}";
        SubtitleText.Text = $"当前 v{AppMetadata.Version} → 最新 v{_release.Version} · 下载通道：{sourceLabel}";
        SourceBadgeBorder.Visibility = Visibility.Visible;
        SourceBadgeText.Text = sourceLabel;
        ReleaseNotesText.Text = string.IsNullOrWhiteSpace(_release.ReleaseNotes)
            ? "点击「立即更新」后将在应用内自动下载、校验 SHA-256、安装并重启应用。"
            : _release.ReleaseNotes.Trim();
        ReleaseNotesCard.Visibility = Visibility.Visible;
    }

    private void RenderAdminPrivilegeNotice()
    {
        AdminPrivilegeCard.Visibility = Visibility.Visible;
        AuthorizeAdminNowButton.Visibility = Visibility.Collapsed;
        if (_isAdministrator)
        {
            RunAsAdminAfterUpdateCheckBox.Visibility = Visibility.Collapsed;
            AdminPrivilegeCard.Background = (System.Windows.Media.Brush)FindResource("CardBackgroundBrush");
            AdminPrivilegeHintText.Margin = new Thickness(0);
            AdminPrivilegeHintText.Foreground = (System.Windows.Media.Brush)FindResource("AccentGreenBrush");
            AdminPrivilegeHintText.Text = "✓ 当前已以管理员身份运行，本次更新完成后将自动保持管理员权限重启，无需再次手动提权。";
        }
        else
        {
            RunAsAdminAfterUpdateCheckBox.Visibility = Visibility.Visible;
            RunAsAdminAfterUpdateCheckBox.IsChecked = true;
            AdminPrivilegeCard.Background = (System.Windows.Media.Brush)FindResource("EditionBadgeBgBrush");
            AdminPrivilegeHintText.Margin = new Thickness(20, 4, 0, 0);
            AdminPrivilegeHintText.Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush");
            AdminPrivilegeHintText.Text = _defaultRunAsAdministrator
                ? "勾选后本次更新将通过一次授权完成提权，升级后直接以管理员身份启动（可正常读取硬件温度及执行装机优化），后续更新无需再重启。"
                : "提示：当前未以管理员运行，硬件温度读取与部分装机优化受限；勾选后本次更新授权一次即可默认以管理员运行，后续更新自动保留管理员权限。";
        }
    }

    private void RenderUpToDateAdminNotice()
    {
        if (_isAdministrator)
        {
            AdminPrivilegeCard.Visibility = Visibility.Collapsed;
            return;
        }

        AdminPrivilegeCard.Visibility = Visibility.Visible;
        RunAsAdminAfterUpdateCheckBox.Visibility = Visibility.Collapsed;
        AuthorizeAdminNowButton.Visibility = Visibility.Visible;
        AdminPrivilegeCard.Background = (System.Windows.Media.Brush)FindResource("EditionBadgeBgBrush");
        AdminPrivilegeHintText.Margin = new Thickness(0);
        AdminPrivilegeHintText.Foreground = (System.Windows.Media.Brush)FindResource("SecondaryTextBrush");
        AdminPrivilegeHintText.Text = "提示：当前未以管理员身份运行，CPU/主板/硬盘温度与部分装机优化不可用。点击下方按钮授权一次后将默认以管理员方式启动，后续检查更新与升级无需再手动重启。";
    }

    private void AuthorizeAdminNowButton_Click(object sender, RoutedEventArgs e)
    {
        _onSetDefaultRunAsAdministrator(true);
        var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exePath, "--no-auto-elevate --elevated-restart")
            {
                UseShellExecute = true,
                Verb = "runas",
            });
            _onRequestShutdownForRestart();
        }
        catch
        {
        }
    }

    private void RenderChannels(string? selectedSourceName)
    {
        ChannelSection.IsHitTestVisible = true;
        ChannelSection.Visibility = _channels.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_channels.Count == 0)
        {
            return;
        }

        var gitee = _channels.FirstOrDefault(channel => channel.SourceName == "Gitee")
                    ?? new UpdateChannelCheckResult("Gitee", null, "没有返回检查结果");
        var github = _channels.FirstOrDefault(channel => channel.SourceName == "GitHub")
                     ?? new UpdateChannelCheckResult("GitHub", null, "没有返回检查结果");
        ConfigureChannel(GiteeChannelRadio, GiteeChannelStatusText, gitee);
        ConfigureChannel(GitHubChannelRadio, GitHubChannelStatusText, github);

        var selected = new[] { gitee, github }.FirstOrDefault(channel =>
                           channel.SourceName == selectedSourceName && IsSelectable(channel))
                       ?? new[] { gitee, github }.FirstOrDefault(IsSelectable);
        GiteeChannelRadio.IsChecked = selected?.SourceName == "Gitee";
        GitHubChannelRadio.IsChecked = selected?.SourceName == "GitHub";
        if (selected?.Release is not null)
        {
            _release = selected.Release;
        }
    }

    private static void ConfigureChannel(
        RadioButton radio,
        TextBlock statusText,
        UpdateChannelCheckResult channel)
    {
        radio.Tag = channel;
        radio.IsEnabled = IsSelectable(channel);
        statusText.Text = GetChannelStatus(channel);
        radio.ToolTip = statusText.Text;
    }

    private static bool IsSelectable(UpdateChannelCheckResult channel)
    {
        return channel.Release is not null &&
               UpdateCheckPolicy.IsNewerVersion(AppMetadata.Version, channel.Release.Version);
    }

    private static string GetChannelStatus(UpdateChannelCheckResult channel)
    {
        if (channel.Release is null)
        {
            return string.IsNullOrWhiteSpace(channel.ErrorMessage) ? "没有可更新版本" : channel.ErrorMessage;
        }

        return IsSelectable(channel)
            ? $"可更新至 v{channel.Release.Version}"
            : $"当前已是最新 v{channel.Release.Version}";
    }

    private void ChannelRadio_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: UpdateChannelCheckResult channel } ||
            channel.Release is null ||
            !IsSelectable(channel))
        {
            return;
        }

        if (_phase == UpdateDialogPhase.Failed)
        {
            ShowUpdateAvailable(channel.Release, _isAutomaticPrompt, _channels);
            return;
        }

        if (_phase != UpdateDialogPhase.UpdateAvailable)
        {
            return;
        }

        _release = channel.Release;
        RenderSelectedRelease();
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
        ChannelSection.IsHitTestVisible = false;
        var installCts = _operations.BeginInstalling();

        TitleText.Text = $"正在更新 {AppMetadata.AppName} 到 v{_release.Version}";
        SubtitleText.Text = $"正在连接 {_release.SourceName} 准备下载…";
        ReleaseNotesCard.Visibility = Visibility.Collapsed;
        AdminPrivilegeCard.Visibility = Visibility.Collapsed;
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
            var runElevated = _isAdministrator || RunAsAdminAfterUpdateCheckBox.IsChecked == true;
            if (runElevated)
            {
                _onSetDefaultRunAsAdministrator(true);
            }

            var (success, error) = await _updater.DownloadAndStageUpdateAsync(
                _release,
                exePath,
                progress,
                installCts.Token,
                runAsAdministrator: runElevated && !_isAdministrator);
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
                ShowUpdateAvailable(_release, _isAutomaticPrompt, _channels);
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
