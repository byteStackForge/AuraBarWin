using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http.Headers;
using System.Security.Cryptography;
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
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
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

        return await RecognizeWithServiceAsync(pngBytes, activeProvider, settings.OcrTypesetting, settings.OcrLanguageTag, cancellationToken);
    }

    public async Task<OcrRecognitionResult> RecognizeWithServiceAsync(
        byte[] pngBytes,
        OcrServiceConfig provider,
        OcrTypesettingMode typesettingMode,
        string fallbackLanguageTag = "auto",
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(provider.TimeoutSeconds, 5, 60)));

        try
        {
            var effectiveLang = !string.IsNullOrWhiteSpace(provider.LanguageTag) && !provider.LanguageTag.Equals("auto", StringComparison.OrdinalIgnoreCase)
                ? provider.LanguageTag
                : fallbackLanguageTag;

            var lines = provider.Kind switch
            {
                OcrProviderKind.BaiduOcrApi => await RecognizeViaBaiduAsync(pngBytes, provider, timeoutCts.Token),
                OcrProviderKind.YoudaoOcrApi => await RecognizeViaYoudaoAsync(pngBytes, provider, timeoutCts.Token),
                OcrProviderKind.TencentOcrApi => await RecognizeViaTencentAsync(pngBytes, provider, timeoutCts.Token),
                OcrProviderKind.OpenAiVisionOcr => await RecognizeViaOpenAiVisionAsync(pngBytes, provider, timeoutCts.Token),
                OcrProviderKind.CustomHttpOcr => await RecognizeViaCustomHttpAsync(pngBytes, provider, timeoutCts.Token),
                _ => await RecognizeViaWindowsNativeAsync(pngBytes, effectiveLang, provider.UpscaleSmallImages),
            };

            stopwatch.Stop();
            var formatted = TranslationTextProcessor.FormatOcrLines(lines, typesettingMode);
            return new OcrRecognitionResult
            {
                Success = true,
                ProviderName = provider.Name,
                Lines = lines,
                FormattedText = formatted,
                ElapsedMs = stopwatch.ElapsedMilliseconds,
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            return new OcrRecognitionResult
            {
                Success = false,
                ProviderName = provider.Name,
                ErrorMessage = $"OCR 请求超时（>{provider.TimeoutSeconds}s）",
                ElapsedMs = stopwatch.ElapsedMilliseconds,
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return new OcrRecognitionResult
            {
                Success = false,
                ProviderName = provider.Name,
                ErrorMessage = ex.Message,
                ElapsedMs = stopwatch.ElapsedMilliseconds,
            };
        }
    }

    public Task<OcrRecognitionResult> TestServiceAsync(
        OcrServiceConfig provider,
        CancellationToken cancellationToken = default)
    {
        var samplePng = CreateTestSamplePng();
        return RecognizeWithServiceAsync(samplePng, provider, OcrTypesettingMode.SmartParagraph, "auto", cancellationToken);
    }

    private static byte[] CreateTestSamplePng()
    {
        using var bmp = new Bitmap(420, 120, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var font = new Font("Microsoft YaHei UI", 24, FontStyle.Regular, GraphicsUnit.Pixel);
        g.DrawString("Hello World", font, Brushes.Black, new PointF(28, 22));
        g.DrawString("你好世界 2027", font, Brushes.Black, new PointF(28, 66));
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    private static byte[] PrepareNativeOcrImage(byte[] pngBytes, bool upscaleSmallImages)
    {
        if (!upscaleSmallImages)
        {
            return pngBytes;
        }

        try
        {
            using var inputStream = new MemoryStream(pngBytes);
            using var src = new Bitmap(inputStream);
            var scale = 1.0;
            if (src.Height < 80 || src.Width < 200)
            {
                scale = 2.5;
            }
            else if (src.Height < 160 || src.Width < 400)
            {
                scale = 1.8;
            }

            var pad = 20;
            var targetW = Math.Min(3200, (int)Math.Round(src.Width * scale) + pad * 2);
            var targetH = Math.Min(3200, (int)Math.Round(src.Height * scale) + pad * 2);
            using var dest = new Bitmap(targetW, targetH, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dest))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(pad, pad, targetW - pad * 2, targetH - pad * 2));
            }

            using var outputStream = new MemoryStream();
            dest.Save(outputStream, ImageFormat.Png);
            return outputStream.ToArray();
        }
        catch
        {
            return pngBytes;
        }
    }

    private static async Task<List<string>> RecognizeViaWindowsNativeAsync(byte[] pngBytes, string languageTag, bool upscaleSmallImages)
    {
        var candidateEngines = new List<OcrEngine>();
        if (!string.IsNullOrWhiteSpace(languageTag) && !languageTag.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var lang = new Language(languageTag);
                if (OcrEngine.IsLanguageSupported(lang))
                {
                    var eng = OcrEngine.TryCreateFromLanguage(lang);
                    if (eng is not null) candidateEngines.Add(eng);
                }
            }
            catch
            {
            }
        }

        var userProfileEngine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (userProfileEngine is not null)
        {
            candidateEngines.Add(userProfileEngine);
        }

        foreach (var avail in OcrEngine.AvailableRecognizerLanguages)
        {
            if (candidateEngines.All(e => !string.Equals(e.RecognizerLanguage.LanguageTag, avail.LanguageTag, StringComparison.OrdinalIgnoreCase)))
            {
                var fallback = OcrEngine.TryCreateFromLanguage(avail);
                if (fallback is not null) candidateEngines.Add(fallback);
            }
        }

        if (candidateEngines.Count == 0)
        {
            throw new InvalidOperationException("当前 Windows 系统未安装可用的 OCR 语言包，请在 Windows 设置 → 时间和语言 中安装中文/英文语言包，或切换至在线 OCR 服务。");
        }

        var preparedBytes = PrepareNativeOcrImage(pngBytes, upscaleSmallImages);
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(preparedBytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
        }

        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied);

        foreach (var engine in candidateEngines)
        {
            var ocrResult = await engine.RecognizeAsync(softwareBitmap);
            var lines = ocrResult.Lines
                .Select(line => line.Text.Trim())
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .ToList();
            if (lines.Count > 0)
            {
                return lines;
            }
        }

        return [];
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

        var apiPath = service.UseHighAccuracy ? "accurate_basic" : "general_basic";
        var ocrUrl = $"https://aip.baidubce.com/rest/2.0/ocr/v1/{apiPath}?access_token={Uri.EscapeDataString(accessToken)}";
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

    private async Task<List<string>> RecognizeViaYoudaoAsync(byte[] pngBytes, OcrServiceConfig service, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(service.ApiKey) || string.IsNullOrWhiteSpace(service.ApiSecret))
        {
            throw new InvalidOperationException("请先在 OCR 服务设置中填写有道智云 APP Key 与 APP Secret。");
        }

        var base64 = Convert.ToBase64String(pngBytes);
        var salt = Guid.NewGuid().ToString("N");
        var curtime = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var input = base64.Length <= 20 ? base64 : $"{base64[..10]}{base64.Length}{base64[^10..]}";
        var sign = Sha256Hex($"{service.ApiKey.Trim()}{input}{salt}{curtime}{service.ApiSecret.Trim()}");

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["img"] = base64,
            ["langType"] = "auto",
            ["detectType"] = "10012",
            ["imageType"] = "1",
            ["appKey"] = service.ApiKey.Trim(),
            ["salt"] = salt,
            ["sign"] = sign,
            ["docType"] = "json",
            ["signType"] = "v3",
            ["curtime"] = curtime,
        });

        using var resp = await _httpClient.PostAsync("https://openapi.youdao.com/ocrapi", content, ct);
        resp.EnsureSuccessStatusCode();
        var raw = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        var errCode = root.TryGetProperty("errorCode", out var codeProp) ? codeProp.GetString() : "unknown";
        if (!string.Equals(errCode, "0", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"有道 OCR 返回错误码：{errCode}");
        }

        var lines = new List<string>();
        if (root.TryGetProperty("Result", out var resultObj) &&
            resultObj.TryGetProperty("regions", out var regions) &&
            regions.ValueKind == JsonValueKind.Array)
        {
            foreach (var region in regions.EnumerateArray())
            {
                if (!region.TryGetProperty("lines", out var lineArr) || lineArr.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var line in lineArr.EnumerateArray())
                {
                    if (line.TryGetProperty("text", out var txt) && !string.IsNullOrWhiteSpace(txt.GetString()))
                    {
                        lines.Add(txt.GetString()!.Trim());
                    }
                }
            }
        }

        return lines;
    }

    private async Task<List<string>> RecognizeViaTencentAsync(byte[] pngBytes, OcrServiceConfig service, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(service.ApiKey) || string.IsNullOrWhiteSpace(service.ApiSecret))
        {
            throw new InvalidOperationException("请先在 OCR 服务设置中填写腾讯云 SecretId 与 SecretKey。");
        }

        const string host = "ocr.tencentcloudapi.com";
        const string serviceName = "ocr";
        var action = service.UseHighAccuracy ? "GeneralAccurateOCR" : "GeneralBasicOCR";
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var date = DateTimeOffset.FromUnixTimeSeconds(timestamp).UtcDateTime.ToString("yyyy-MM-dd");

        var payload = JsonSerializer.Serialize(new { ImageBase64 = Convert.ToBase64String(pngBytes) });
        var hashedPayload = Sha256Hex(payload);
        var canonicalRequest = $"POST\n/\n\ncontent-type:application/json; charset=utf-8\nhost:{host}\n\ncontent-type;host\n{hashedPayload}";
        var credentialScope = $"{date}/{serviceName}/tc3_request";
        var stringToSign = $"TC3-HMAC-SHA256\n{timestamp}\n{credentialScope}\n{Sha256Hex(canonicalRequest)}";

        var secretDate = HmacSha256(Encoding.UTF8.GetBytes($"TC3{service.ApiSecret.Trim()}"), date);
        var secretService = HmacSha256(secretDate, serviceName);
        var secretSigning = HmacSha256(secretService, "tc3_request");
        var signature = Convert.ToHexString(HmacSha256(secretSigning, stringToSign)).ToLowerInvariant();
        var authorization = $"TC3-HMAC-SHA256 Credential={service.ApiKey.Trim()}/{credentialScope}, SignedHeaders=content-type;host, Signature={signature}";

        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://{host}");
        req.Headers.TryAddWithoutValidation("Authorization", authorization);
        req.Headers.TryAddWithoutValidation("X-TC-Action", action);
        req.Headers.TryAddWithoutValidation("X-TC-Version", "2018-11-19");
        req.Headers.TryAddWithoutValidation("X-TC-Region", "ap-beijing");
        req.Headers.TryAddWithoutValidation("X-TC-Timestamp", timestamp.ToString());
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(raw);
        if (doc.RootElement.TryGetProperty("Response", out var response))
        {
            if (response.TryGetProperty("Error", out var err))
            {
                var msg = err.TryGetProperty("Message", out var m) ? m.GetString() : "未知错误";
                throw new InvalidOperationException($"腾讯云 OCR 错误：{msg}");
            }

            var lines = new List<string>();
            if (response.TryGetProperty("TextDetections", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    if (item.TryGetProperty("DetectedText", out var t) && !string.IsNullOrWhiteSpace(t.GetString()))
                    {
                        lines.Add(t.GetString()!.Trim());
                    }
                }
            }

            return lines;
        }

        return [];
    }

    private async Task<List<string>> RecognizeViaOpenAiVisionAsync(byte[] pngBytes, OcrServiceConfig service, CancellationToken ct)
    {
        var endpoint = string.IsNullOrWhiteSpace(service.EndpointUrl)
            ? "https://api.openai.com/v1/chat/completions"
            : service.EndpointUrl.Trim();
        var model = string.IsNullOrWhiteSpace(service.ModelName) ? "gpt-4o-mini" : service.ModelName.Trim();
        var prompt = string.IsNullOrWhiteSpace(service.CustomSystemPrompt)
            ? "请准确识别图片中的全部文字，按原文顺序输出，不要附加解释。"
            : service.CustomSystemPrompt.Trim();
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
                        new { type = "text", text = prompt },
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

    private async Task<List<string>> RecognizeViaCustomHttpAsync(byte[] pngBytes, OcrServiceConfig service, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(service.EndpointUrl))
        {
            throw new InvalidOperationException("请先填写自定义 OCR 接口 URL。");
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, service.EndpointUrl.Trim());
        if (!string.IsNullOrWhiteSpace(service.ApiKey))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", service.ApiKey.Trim());
        }

        var payload = JsonSerializer.Serialize(new { image_base64 = Convert.ToBase64String(pngBytes) });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var resp = await _httpClient.SendAsync(req, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"自定义 OCR HTTP {(int)resp.StatusCode}：{raw[..Math.Min(200, raw.Length)]}");
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("lines", out var linesProp) && linesProp.ValueKind == JsonValueKind.Array)
                {
                    return linesProp.EnumerateArray().Select(e => e.GetString()?.Trim() ?? string.Empty).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
                }

                foreach (var key in new[] { "text", "result", "data" })
                {
                    if (root.TryGetProperty(key, out var prop) && prop.ValueKind == JsonValueKind.String)
                    {
                        return (prop.GetString() ?? string.Empty).Split('\n').Select(s => s.Trim()).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
                    }
                }
            }
        }
        catch
        {
        }

        return raw.Split('\n').Select(s => s.Trim()).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
    }

    private static string Sha256Hex(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static byte[] HmacSha256(byte[] key, string value)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(value));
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
