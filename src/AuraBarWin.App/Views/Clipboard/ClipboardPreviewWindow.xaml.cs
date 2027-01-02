using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using AuraBarWin.App.Services;
using AuraBarWin.Core.Clipboard;

namespace AuraBarWin.App.Views.Clipboard;

public partial class ClipboardPreviewWindow : Window
{
    private readonly ClipboardItem _item;
    private readonly Action<string>? _onSaveText;
    private readonly Action<ClipboardItem>? _onCopy;

    public ClipboardPreviewWindow(
        ClipboardItem item,
        string imagesDirectory,
        Action<string>? onSaveText,
        Action<ClipboardItem>? onCopy)
    {
        _item = item;
        _onSaveText = onSaveText;
        _onCopy = onCopy;
        InitializeComponent();
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);

        TitleText.Text = string.IsNullOrWhiteSpace(item.SourceAppName) ? "剪贴板详情" : $"来自 {item.SourceAppName}";
        MetaText.Text = $"{ClipboardHistoryPolicy.FormatMetadataSummary(item)} · {item.LastUsedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}";

        if (item.Kind == ClipboardItemKind.Image && !string.IsNullOrWhiteSpace(item.ImageRelativePath))
        {
            var full = Path.Combine(imagesDirectory, item.ImageRelativePath);
            if (File.Exists(full))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(full, UriKind.Absolute);
                bmp.EndInit();
                PreviewImage.Source = bmp;
            }

            ImageViewer.Visibility = Visibility.Visible;
            SaveEditBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            EditorBox.Text = item.Kind == ClipboardItemKind.Files
                ? string.Join(Environment.NewLine, item.FilePaths)
                : item.TextContent;
            EditorBox.IsReadOnly = item.Kind == ClipboardItemKind.Files;
            EditorBox.Visibility = Visibility.Visible;
            SaveEditBtn.Visibility = item.Kind == ClipboardItemKind.Files ? Visibility.Collapsed : Visibility.Visible;
        }

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape || (e.Key == Key.Space && !EditorBox.IsKeyboardFocused))
            {
                Close();
                e.Handled = true;
            }
        };
    }

    private void SaveEditBtn_Click(object sender, RoutedEventArgs e)
    {
        _onSaveText?.Invoke(EditorBox.Text);
        Close();
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        _onCopy?.Invoke(_item);
        Close();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
}
