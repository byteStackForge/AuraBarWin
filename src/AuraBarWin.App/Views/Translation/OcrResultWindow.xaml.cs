using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AuraBarWin.App.Services;
using AuraBarWin.Core.Translation;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views.Translation;

public partial class OcrResultWindow : Window
{
    private readonly AppSettingsStore _settingsStore;
    private readonly ClipboardNativeService _clipboardNative;
    private readonly Action<string> _sendToTranslateAction;
    private readonly Action _resnipAction;

    private List<string> _rawLines = [];
    private bool _showImage = true;
    private bool _isPinned;
    private bool _isSyncingCombo;

    public OcrResultWindow(
        AppSettingsStore settingsStore,
        ClipboardNativeService clipboardNative,
        Action<string> sendToTranslateAction,
        Action resnipAction)
    {
        _settingsStore = settingsStore;
        _clipboardNative = clipboardNative;
        _sendToTranslateAction = sendToTranslateAction;
        _resnipAction = resnipAction;

        InitializeComponent();
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                HideAndSavePosition();
                e.Handled = true;
            }
        };
    }

    public void ShowResult(byte[] pngBytes, OcrRecognitionResult result)
    {
        var cfg = _settingsStore.Portable.Translation;
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        Width = Math.Clamp(cfg.OcrWindowWidthPx, 420, 1200);
        Height = Math.Clamp(cfg.OcrWindowHeightPx, 280, 900);
        _showImage = cfg.OcrShowImageByDefault;
        _isPinned = cfg.OcrPinWindowByDefault;
        UpdateLayoutModes();

        using (var ms = new MemoryStream(pngBytes))
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            CapturedImageView.Source = bmp;
        }

        _rawLines = result.Lines.ToList();
        _isSyncingCombo = true;
        foreach (ComboBoxItem item in TypesettingCombo.Items)
        {
            if (string.Equals(item.Tag as string, cfg.OcrTypesetting.ToString(), StringComparison.Ordinal))
            {
                TypesettingCombo.SelectedItem = item;
                break;
            }
        }

        _isSyncingCombo = false;

        if (result.Success)
        {
            OcrTextBox.Text = result.FormattedText;
            HeaderText.Text = $"文本识别 · {result.ProviderName}";
            StatusText.Text = $"识别 {result.Lines.Count} 行 · {result.FormattedText.Length} 字 · {result.ElapsedMs}ms" +
                              (cfg.OcrAutoCopyResult && !string.IsNullOrWhiteSpace(result.FormattedText) ? " · 已自动复制" : string.Empty);
            if (cfg.OcrAutoCopyResult && !string.IsNullOrWhiteSpace(result.FormattedText))
            {
                _clipboardNative.WritePlainTextSilent(result.FormattedText);
            }
        }
        else
        {
            OcrTextBox.Text = string.Empty;
            HeaderText.Text = $"识别失败 · {result.ProviderName}";
            StatusText.Text = result.ErrorMessage ?? "未知错误";
        }

        if (!IsVisible)
        {
            Show();
        }

        WindowPositionHelper.PositionTranslationWindow(
            this,
            cfg.OcrWindowLocation,
            cfg.LastOcrWindowX,
            cfg.LastOcrWindowY,
            cfg.CustomWindowX,
            cfg.CustomWindowY,
            cfg.ClampToCurrentMonitor,
            Width,
            Height);
        Activate();
    }

    private void HideAndSavePosition()
    {
        if (!IsVisible)
        {
            return;
        }

        var savedLeft = Left;
        var savedTop = Top;
        var savedW = (int)Math.Round(ActualWidth);
        var savedH = (int)Math.Round(ActualHeight);
        Hide();
        _settingsStore.UpdatePortable(current => current with
        {
            Translation = current.Translation with
            {
                LastOcrWindowX = savedLeft,
                LastOcrWindowY = savedTop,
                OcrWindowWidthPx = Math.Clamp(savedW, 420, 1200),
                OcrWindowHeightPx = Math.Clamp(savedH, 280, 900),
            },
        });
    }

    private void UpdateLayoutModes()
    {
        ImagePane.Visibility = _showImage ? Visibility.Visible : Visibility.Collapsed;
        ImageColumn.Width = _showImage ? new GridLength(0.9, GridUnitType.Star) : new GridLength(0);
        SplitterColumn.Width = _showImage ? new GridLength(10) : new GridLength(0);
        PinBtn.Foreground = _isPinned ? (Brush)FindResource("AccentBlueBrush") : (Brush)FindResource("PrimaryTextBrush");
    }

    private void TopBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void ToggleImageBtn_Click(object sender, RoutedEventArgs e)
    {
        _showImage = !_showImage;
        UpdateLayoutModes();
    }

    private void PinBtn_Click(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        UpdateLayoutModes();
    }

    private void TypesettingCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingCombo || _rawLines.Count == 0)
        {
            return;
        }

        var tag = (TypesettingCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        if (Enum.TryParse<OcrTypesettingMode>(tag, out var mode))
        {
            OcrTextBox.Text = TranslationTextProcessor.FormatOcrLines(_rawLines, mode);
        }
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        _clipboardNative.WritePlainTextSilent(OcrTextBox.Text);
        StatusText.Text = "已复制识别结果到剪贴板";
    }

    private void SendToTranslateBtn_Click(object sender, RoutedEventArgs e)
    {
        var text = OcrTextBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(text))
        {
            _sendToTranslateAction(text);
        }
    }

    private void ExportTxtBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "文本文件 (*.txt)|*.txt",
            FileName = $"ocr-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
        };
        if (dlg.ShowDialog(this) == true)
        {
            File.WriteAllText(dlg.FileName, OcrTextBox.Text);
        }
    }

    private void ResnipBtn_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _resnipAction();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => HideAndSavePosition();
}
