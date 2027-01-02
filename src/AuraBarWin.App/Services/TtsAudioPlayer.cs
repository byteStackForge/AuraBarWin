using System.Windows.Media;

namespace AuraBarWin.App.Services;

public sealed class TtsAudioPlayer
{
    private MediaPlayer? _player;

    public void Speak(string text, string languageCode, string? directAudioUrl = null)
    {
        var url = !string.IsNullOrWhiteSpace(directAudioUrl)
            ? directAudioUrl
            : BuildYoudaoAudioUrl(text, languageCode);
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            _player?.Stop();
            _player?.Close();
            _player = new MediaPlayer();
            _player.Open(new Uri(url, UriKind.Absolute));
            _player.Play();
        }
        catch
        {
        }
    }

    public void Stop()
    {
        try
        {
            _player?.Stop();
            _player?.Close();
        }
        catch
        {
        }
    }

    private static string BuildYoudaoAudioUrl(string text, string languageCode)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return string.Empty;
        }

        if (trimmed.Length > 200)
        {
            trimmed = trimmed[..200];
        }

        var le = languageCode.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? "zh"
            : languageCode switch
            {
                "ja" => "jap",
                "ko" => "ko",
                "fr" => "fr",
                _ => "en",
            };
        return $"https://dict.youdao.com/dictvoice?audio={Uri.EscapeDataString(trimmed)}&le={le}&type=2";
    }
}
