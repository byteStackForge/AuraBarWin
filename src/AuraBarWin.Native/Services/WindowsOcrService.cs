using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using AuraBarWin.Core.Translation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace AuraBarWin.Native.Services;

public sealed class WindowsOcrService
{
    private readonly HttpClient _httpClient;

    public WindowsOcrService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
    }

    public static Bitmap CaptureVirtualScreen(out Rectangle virtualBounds)
    {
        virtualBounds = SystemInformation.VirtualScreen;
        var bitmap = new Bitmap(Math.Max(1, virtualBounds.Width), Math.Max(1, virtualBounds.Height), PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.CopyFromScreen(virtualBounds.Left, virtualBounds.Top, 0, 0, virtualBounds.Size, CopyPixelOperation.SourceCopy);
        return bitmap;
    }

    public async Task<OcrRecognitionResult> RecognizeAsync(
        byte[] pngBytes,
        TranslationSettings settings,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var activeProvider = settings.OcrServices.FirstOrDefault(svc => svc.Enabled)
                             ?? new OcrServiceConfig { Name = "Windows 离线文本识别", Kind = OcrProviderKind.WindowsOfflineOcr, Enabled = true };

        try
        {
            var lines = activeProvider.Kind switch
            {
                OcrProviderKind.BaiduOcrApi => await RecognizeViaBaiduAsync(pngBytes, activeProvider, cancellationToken),
                OcrProviderKind.OpenAiVisionOcr => await RecognizeViaOpenAiVisionAsync(pngBytes, activeProvider, cancellationToken),
                _ => await RecognizeViaWindowsNativeAsync(pngBytes, settings.OcrLanguageTag),
            };

            stopwatch.Stop();
            var formatted = TranslationTextProcessor.FormatOcrLines(lines, settings.OcrTypesetting);
            return new OcrRecognitionResult
            {
                Success = true,
                ProviderName = activeProvider.Name,
                Lines = lines,
                FormattedText = formatted,
                ElapsedMs = stopwatch.ElapsedMilliseconds,
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return new OcrRecognitionResult
            {
                Success = false,
                ProviderName = activeProvider.Name,
                ErrorMessage = ex.Message,
                ElapsedMs = stopwatch.ElapsedMilliseconds,
            };
        }
    }

    private static async Task<List<string>> RecognizeViaWindowsNativeAsync(byte[] pngBytes, string languageTag)
    {
        OcrEngine? engine = null;
        if (!string.IsNullOrWhiteSpace(languageTag) && !languageTag.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var lang = new Language(languageTag);
                if (OcrEngine.IsLanguageSupported(lang))
                {
                    engine = OcrEngine.TryCreateFromLanguage(lang);
                }
            }
            catch
            {
            }
        }

        engine ??= OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null && OcrEngine.AvailableRecognizerLanguages.Count > 0)
        {
            engine = OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]);
        }

        if (engine is null)
        {
            throw new InvalidOperationException("当前 Windows 系统未安装可用的 OCR 语言包，请在 Windows 设置 → 时间和语言 中安装中文/英文语言包，或切换至在线 OCR 服务。");
        }

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(pngBytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
        }

        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync();
        var ocrResult = await engine.RecognizeAsync(softwareBitmap);
        return ocrResult.Lines
            .Select(line => line.Text.Trim())
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .ToList();
    }

    private async Task<List<string>> RecognizeViaBaiduAsync(byte[] pngBytes, OcrServiceConfig service, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(service.ApiKey) || string.IsNullOrWhiteSpace(service.ApiSecret))
        {
            throw new InvalidOperationException("请先在 OCR 服务设置中填写百度智能云 API Key 与 Secret Key。");
        }

        var tokenUrl = $"https://aip.baidubce.com/oauth/2.0/token?grant_type=client_credentials&client_id={Uri.EscapeDataString(service.ApiKey.Trim())}&client_secret={Uri.EscapeDataString(service.ApiSecret.Trim())}";
        using var tokenResp = await _httpClient.PostAsync(tokenUrl, null, ct);
        tokenResp.EnsureSuccessStatusCode();
        var tokenJson = await tokenResp.Content.ReadAsStringAsync(ct);
        using var tokenDoc = JsonDocument.Parse(tokenJson);
        var accessToken = tokenDoc.RootElement.TryGetProperty("access_token", out var tokProp) ? tokProp.GetString() : null;
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException("获取百度 OCR AccessToken 失败，请检查密钥。");
        }

        var ocrUrl = $"https://aip.baidubce.com/rest/2.0/ocr/v1/general_basic?access_token={Uri.EscapeDataString(accessToken)}";
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["image"] = Convert.ToBase64String(pngBytes),
        });
        using var ocrResp = await _httpClient.PostAsync(ocrUrl, content, ct);
        ocrResp.EnsureSuccessStatusCode();
        var raw = await ocrResp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(raw);
        if (doc.RootElement.TryGetProperty("error_msg", out var err))
        {
            throw new InvalidOperationException($"百度 OCR 错误：{err.GetString()}");
        }

        var lines = new List<string>();
        if (doc.RootElement.TryGetProperty("words_result", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                if (item.TryGetProperty("words", out var w) && !string.IsNullOrWhiteSpace(w.GetString()))
                {
                    lines.Add(w.GetString()!.Trim());
                }
            }
        }

        return lines;
    }

    private async Task<List<string>> RecognizeViaOpenAiVisionAsync(byte[] pngBytes, OcrServiceConfig service, CancellationToken ct)
    {
        var endpoint = string.IsNullOrWhiteSpace(service.EndpointUrl)
            ? "https://api.openai.com/v1/chat/completions"
            : service.EndpointUrl.Trim();
        var model = string.IsNullOrWhiteSpace(service.ModelName) ? "gpt-4o-mini" : service.ModelName.Trim();
        var dataUrl = $"data:image/png;base64,{Convert.ToBase64String(pngBytes)}";

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
        if (!string.IsNullOrWhiteSpace(service.ApiKey))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", service.ApiKey.Trim());
        }

        var payload = JsonSerializer.Serialize(new
        {
            model,
            temperature = 0.0,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = "请准确识别图片中的全部文字，按原文顺序输出，不要附加解释。" },
                        new { type = "image_url", image_url = new { url = dataUrl } },
                    },
                },
            },
        });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"多模态 OCR HTTP {(int)resp.StatusCode}：{raw[..Math.Min(200, raw.Length)]}");
        }

        using var doc = JsonDocument.Parse(raw);
        var contentText = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? string.Empty;
        return contentText.Split('\n').Select(line => line.Trim()).Where(line => !string.IsNullOrWhiteSpace(line)).ToList();
    }

    public static IReadOnlyList<string> GetAvailableNativeLanguages()
    {
        try
        {
            return OcrEngine.AvailableRecognizerLanguages.Select(lang => lang.LanguageTag).ToList();
        }
        catch
        {
            return [];
        }
    }
}
