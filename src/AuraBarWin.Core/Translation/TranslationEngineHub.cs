using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AuraBarWin.Core.Translation;

public sealed class TranslationEngineHub
{
    private readonly HttpClient _httpClient;

    public TranslationEngineHub(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? CreateDefaultHttpClient();
    }

    private static HttpClient CreateDefaultHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AuraBarWin/1.4");
        return client;
    }

    public async Task<TranslationServiceResult> TranslateSingleAsync(
        TranslationServiceConfig service,
        string queryText,
        string requestedFrom,
        string requestedTo,
        string primaryLanguage,
        string secondaryLanguage,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var (source, target) = TranslationTextProcessor.ResolveLanguagePair(
            queryText,
            requestedFrom,
            requestedTo,
            primaryLanguage,
            secondaryLanguage);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(service.TimeoutSeconds, 3, 60)));

        try
        {
            var result = service.Kind switch
            {
                TranslationProviderKind.YoudaoWebDict => await QueryYoudaoWebDictAsync(service, queryText, source, target, timeoutCts.Token),
                TranslationProviderKind.YoudaoApi => await QueryYoudaoApiAsync(service, queryText, source, target, timeoutCts.Token),
                TranslationProviderKind.BaiduApi => await QueryBaiduApiAsync(service, queryText, source, target, timeoutCts.Token),
                TranslationProviderKind.IcibaDict => await QueryIcibaAsync(service, queryText, source, target, timeoutCts.Token),
                TranslationProviderKind.GoogleFree => await QueryGoogleFreeAsync(service, queryText, source, target, timeoutCts.Token),
                TranslationProviderKind.DeepLApi => await QueryDeepLApiAsync(service, queryText, source, target, timeoutCts.Token),
                TranslationProviderKind.OpenAiCompatible => await QueryOpenAiCompatibleAsync(service, queryText, source, target, timeoutCts.Token),
                TranslationProviderKind.TencentApi => await QueryTencentApiAsync(service, queryText, source, target, timeoutCts.Token),
                TranslationProviderKind.CustomHttp => await QueryCustomHttpAsync(service, queryText, source, target, timeoutCts.Token),
                _ => throw new NotSupportedException($"暂不支持的翻译服务类型：{service.Kind}"),
            };

            stopwatch.Stop();
            return result with { ElapsedMs = stopwatch.ElapsedMilliseconds };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            return Failed(service, source, target, $"请求超时（>{service.TimeoutSeconds}s）", stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return Failed(service, source, target, ex.Message, stopwatch.ElapsedMilliseconds);
        }
    }

    public Task<TranslationServiceResult> TestServiceAsync(
        TranslationServiceConfig service,
        CancellationToken cancellationToken = default)
    {
        return TranslateSingleAsync(service, "hello world", "en", "zh-Hans", "zh-Hans", "en", cancellationToken);
    }

    private async Task<TranslationServiceResult> QueryYoudaoWebDictAsync(
        TranslationServiceConfig service,
        string queryText,
        string source,
        string target,
        CancellationToken ct)
    {
        var isSingleWord = !queryText.Contains('\n') && queryText.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 3;
        DictionaryEntry? dict = null;
        var paragraphs = new List<string>();

        if (isSingleWord)
        {
            try
            {
                var dictUrl = $"https://dict.youdao.com/jsonapi?q={Uri.EscapeDataString(queryText.Trim())}";
                using var resp = await _httpClient.GetAsync(dictUrl, ct);
                if (resp.IsSuccessStatusCode)
                {
                    var json = await resp.Content.ReadAsStringAsync(ct);
                    dict = ParseYoudaoJsonApiDictionary(queryText.Trim(), json, paragraphs);
                }
            }
            catch
            {
            }
        }

        if (paragraphs.Count == 0)
        {
            var fanyiUrl = $"https://fanyi.youdao.com/translate?&doctype=json&type=AUTO&i={Uri.EscapeDataString(queryText)}";
            using var resp = await _httpClient.GetAsync(fanyiUrl, ct);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("translateResult", out var resultRows) &&
                resultRows.ValueKind == JsonValueKind.Array)
            {
                foreach (var row in resultRows.EnumerateArray())
                {
                    if (row.ValueKind != JsonValueKind.Array) continue;
                    var lineBuilder = new StringBuilder();
                    foreach (var seg in row.EnumerateArray())
                    {
                        if (seg.TryGetProperty("tgt", out var tgt))
                        {
                            lineBuilder.Append(tgt.GetString());
                        }
                    }

                    var line = lineBuilder.ToString().Trim();
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        paragraphs.Add(line);
                    }
                }
            }
        }

        if (paragraphs.Count == 0 && dict is null)
        {
            return Failed(service, source, target, "有道词典未返回有效译文", 0);
        }

        return new TranslationServiceResult
        {
            ServiceId = service.Id,
            ServiceName = service.Name,
            ProviderKind = service.Kind,
            Success = true,
            DetectedFromLanguage = source,
            TargetLanguage = target,
            Paragraphs = paragraphs,
            Dictionary = dict,
        };
    }

    private static DictionaryEntry? ParseYoudaoJsonApiDictionary(string word, string json, List<string> fallbackParagraphs)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var phonetics = new List<WordPhonetic>();
        var parts = new List<WordPartDefinition>();
        var exchanges = new List<WordExchange>();
        var phrases = new List<string>();

        if (root.TryGetProperty("ec", out var ec) &&
            ec.TryGetProperty("word", out var ecWords) &&
            ecWords.ValueKind == JsonValueKind.Array &&
            ecWords.GetArrayLength() > 0)
        {
            var w = ecWords[0];
            if (w.TryGetProperty("ukphone", out var uk) && !string.IsNullOrWhiteSpace(uk.GetString()))
            {
                phonetics.Add(new WordPhonetic("英", $"/{uk.GetString()}/", $"https://dict.youdao.com/dictvoice?audio={Uri.EscapeDataString(word)}&type=1"));
            }

            if (w.TryGetProperty("usphone", out var us) && !string.IsNullOrWhiteSpace(us.GetString()))
            {
                phonetics.Add(new WordPhonetic("美", $"/{us.GetString()}/", $"https://dict.youdao.com/dictvoice?audio={Uri.EscapeDataString(word)}&type=2"));
            }

            if (w.TryGetProperty("trs", out var trs) && trs.ValueKind == JsonValueKind.Array)
            {
                foreach (var trEntry in trs.EnumerateArray())
                {
                    if (!trEntry.TryGetProperty("tr", out var innerTr) || innerTr.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    foreach (var item in innerTr.EnumerateArray())
                    {
                        if (!item.TryGetProperty("l", out var lObj) ||
                            !lObj.TryGetProperty("i", out var iArr) ||
                            iArr.ValueKind != JsonValueKind.Array)
                        {
                            continue;
                        }

                        foreach (var meaning in iArr.EnumerateArray())
                        {
                            var text = meaning.GetString()?.Trim();
                            if (string.IsNullOrWhiteSpace(text)) continue;
                            var dotIdx = text.IndexOf('.');
                            if (dotIdx is > 0 and <= 6)
                            {
                                var pos = text[..(dotIdx + 1)].Trim();
                                var body = text[(dotIdx + 1)..].Trim();
                                parts.Add(new WordPartDefinition(pos, [body]));
                            }
                            else
                            {
                                parts.Add(new WordPartDefinition(string.Empty, [text]));
                            }
                        }
                    }
                }
            }

            if (w.TryGetProperty("wfs", out var wfs) && wfs.ValueKind == JsonValueKind.Array)
            {
                foreach (var wfEntry in wfs.EnumerateArray())
                {
                    if (wfEntry.TryGetProperty("wf", out var wf) &&
                        wf.TryGetProperty("name", out var wfName) &&
                        wf.TryGetProperty("value", out var wfVal))
                    {
                        var label = wfName.GetString() ?? string.Empty;
                        var value = wfVal.GetString() ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(label) && !string.IsNullOrWhiteSpace(value))
                        {
                            exchanges.Add(new WordExchange(label, [value]));
                        }
                    }
                }
            }
        }

        if (root.TryGetProperty("fanyi", out var fanyi) &&
            fanyi.TryGetProperty("tran", out var tran) &&
            !string.IsNullOrWhiteSpace(tran.GetString()))
        {
            fallbackParagraphs.Add(tran.GetString()!.Trim());
        }

        if (root.TryGetProperty("web_trans", out var webTrans) &&
            webTrans.TryGetProperty("web-translation", out var webArr) &&
            webArr.ValueKind == JsonValueKind.Array)
        {
            var count = 0;
            foreach (var entry in webArr.EnumerateArray())
            {
                if (count >= 4) break;
                var key = entry.TryGetProperty("key", out var kProp) ? kProp.GetString() : null;
                if (entry.TryGetProperty("trans", out var transArr) && transArr.ValueKind == JsonValueKind.Array && transArr.GetArrayLength() > 0)
                {
                    var val = transArr[0].TryGetProperty("value", out var vProp) ? vProp.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(val))
                    {
                        phrases.Add($"{key}：{val}");
                        count++;
                    }
                }
            }
        }

        if (phonetics.Count == 0 && parts.Count == 0 && phrases.Count == 0)
        {
            return null;
        }

        if (fallbackParagraphs.Count == 0 && parts.Count > 0)
        {
            fallbackParagraphs.Add(parts[0].Meanings[0]);
        }

        return new DictionaryEntry
        {
            Word = word,
            Phonetics = phonetics,
            Parts = parts,
            Exchanges = exchanges,
            RelatedPhrases = phrases,
        };
    }

    private async Task<TranslationServiceResult> QueryYoudaoApiAsync(
        TranslationServiceConfig service,
        string queryText,
        string source,
        string target,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(service.ApiKey) || string.IsNullOrWhiteSpace(service.ApiSecret))
        {
            return Failed(service, source, target, "请先在服务设置中填写有道应用 ID（AppKey）与应用密钥（AppSecret）。", 0);
        }

        var salt = Guid.NewGuid().ToString("N");
        var curtime = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var input = queryText.Length <= 20
            ? queryText
            : $"{queryText[..10]}{queryText.Length}{queryText[^10..]}";
        var sign = Sha256Hex($"{service.ApiKey}{input}{salt}{curtime}{service.ApiSecret}");
        var fromLang = TranslationLanguages.Find(source).YoudaoCode;
        var toLang = TranslationLanguages.Find(target).YoudaoCode;

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["q"] = queryText,
            ["from"] = fromLang,
            ["to"] = toLang,
            ["appKey"] = service.ApiKey.Trim(),
            ["salt"] = salt,
            ["sign"] = sign,
            ["signType"] = "v3",
            ["curtime"] = curtime,
        });

        using var resp = await _httpClient.PostAsync("https://openapi.youdao.com/api", content, ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var errorCode = root.TryGetProperty("errorCode", out var codeProp) ? codeProp.GetString() : "unknown";
        if (!string.Equals(errorCode, "0", StringComparison.Ordinal))
        {
            return Failed(service, source, target, $"有道 API 返回错误码：{errorCode}", 0);
        }

        var paragraphs = new List<string>();
        if (root.TryGetProperty("translation", out var transArr) && transArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in transArr.EnumerateArray())
            {
                var line = item.GetString();
                if (!string.IsNullOrWhiteSpace(line))
                {
                    paragraphs.Add(line);
                }
            }
        }

        DictionaryEntry? dict = null;
        if (root.TryGetProperty("basic", out var basic) && basic.ValueKind == JsonValueKind.Object)
        {
            var phonetics = new List<WordPhonetic>();
            var parts = new List<WordPartDefinition>();
            if (basic.TryGetProperty("uk-phonetic", out var uk) && !string.IsNullOrWhiteSpace(uk.GetString()))
            {
                var ukSpeech = basic.TryGetProperty("uk-speech", out var uks) ? uks.GetString() : null;
                phonetics.Add(new WordPhonetic("英", $"/{uk.GetString()}/", ukSpeech));
            }

            if (basic.TryGetProperty("us-phonetic", out var us) && !string.IsNullOrWhiteSpace(us.GetString()))
            {
                var usSpeech = basic.TryGetProperty("us-speech", out var uss) ? uss.GetString() : null;
                phonetics.Add(new WordPhonetic("美", $"/{us.GetString()}/", usSpeech));
            }

            if (basic.TryGetProperty("explains", out var explains) && explains.ValueKind == JsonValueKind.Array)
            {
                foreach (var explain in explains.EnumerateArray())
                {
                    var text = explain.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        parts.Add(new WordPartDefinition(string.Empty, [text]));
                    }
                }
            }

            if (phonetics.Count > 0 || parts.Count > 0)
            {
                dict = new DictionaryEntry { Word = queryText.Trim(), Phonetics = phonetics, Parts = parts };
            }
        }

        return new TranslationServiceResult
        {
            ServiceId = service.Id,
            ServiceName = service.Name,
            ProviderKind = service.Kind,
            Success = true,
            DetectedFromLanguage = source,
            TargetLanguage = target,
            Paragraphs = paragraphs,
            Dictionary = dict,
        };
    }

    private async Task<TranslationServiceResult> QueryBaiduApiAsync(
        TranslationServiceConfig service,
        string queryText,
        string source,
        string target,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(service.ApiKey) || string.IsNullOrWhiteSpace(service.ApiSecret))
        {
            return Failed(service, source, target, "请先在服务设置中填写百度翻译 APP ID 与密钥。", 0);
        }

        var salt = Random.Shared.Next(100000, 999999).ToString();
        var sign = Md5Hex($"{service.ApiKey.Trim()}{queryText}{salt}{service.ApiSecret.Trim()}");
        var fromLang = TranslationLanguages.Find(source).BaiduCode;
        var toLang = TranslationLanguages.Find(target).BaiduCode;

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["q"] = queryText,
            ["from"] = fromLang,
            ["to"] = toLang,
            ["appid"] = service.ApiKey.Trim(),
            ["salt"] = salt,
            ["sign"] = sign,
        });

        using var resp = await _httpClient.PostAsync("https://fanyi-api.baidu.com/api/trans/vip/translate", content, ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("error_code", out var errCode))
        {
            var errMsg = root.TryGetProperty("error_msg", out var msgProp) ? msgProp.GetString() : string.Empty;
            return Failed(service, source, target, $"百度翻译错误 {errCode.GetString()}：{errMsg}", 0);
        }

        var paragraphs = new List<string>();
        if (root.TryGetProperty("trans_result", out var results) && results.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in results.EnumerateArray())
            {
                if (item.TryGetProperty("dst", out var dst) && !string.IsNullOrWhiteSpace(dst.GetString()))
                {
                    paragraphs.Add(dst.GetString()!);
                }
            }
        }

        return new TranslationServiceResult
        {
            ServiceId = service.Id,
            ServiceName = service.Name,
            ProviderKind = service.Kind,
            Success = paragraphs.Count > 0,
            DetectedFromLanguage = source,
            TargetLanguage = target,
            Paragraphs = paragraphs,
            ErrorMessage = paragraphs.Count == 0 ? "百度翻译未返回译文" : null,
        };
    }

    private async Task<TranslationServiceResult> QueryIcibaAsync(
        TranslationServiceConfig service,
        string queryText,
        string source,
        string target,
        CancellationToken ct)
    {
        var url = $"https://dict-co.iciba.com/api/dictionary.php?w={Uri.EscapeDataString(queryText.Trim())}&type=json&key=0EAE08A016D6688F64AB3EBB2337BFB0";
        using var resp = await _httpClient.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var phonetics = new List<WordPhonetic>();
        var parts = new List<WordPartDefinition>();
        var paragraphs = new List<string>();

        if (root.TryGetProperty("symbols", out var symbols) && symbols.ValueKind == JsonValueKind.Array && symbols.GetArrayLength() > 0)
        {
            var sym = symbols[0];
            if (sym.TryGetProperty("ph_en", out var phEn) && !string.IsNullOrWhiteSpace(phEn.GetString()))
            {
                var audio = sym.TryGetProperty("ph_en_mp3", out var mp3) ? mp3.GetString() : null;
                phonetics.Add(new WordPhonetic("英", $"/{phEn.GetString()}/", audio));
            }

            if (sym.TryGetProperty("ph_am", out var phAm) && !string.IsNullOrWhiteSpace(phAm.GetString()))
            {
                var audio = sym.TryGetProperty("ph_am_mp3", out var mp3) ? mp3.GetString() : null;
                phonetics.Add(new WordPhonetic("美", $"/{phAm.GetString()}/", audio));
            }

            if (sym.TryGetProperty("parts", out var partsArr) && partsArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in partsArr.EnumerateArray())
                {
                    var pos = p.TryGetProperty("part", out var partProp) ? partProp.GetString() ?? string.Empty : string.Empty;
                    var means = new List<string>();
                    if (p.TryGetProperty("means", out var meansArr) && meansArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var m in meansArr.EnumerateArray())
                        {
                            var value = m.ValueKind == JsonValueKind.String
                                ? m.GetString()
                                : (m.TryGetProperty("word_mean", out var wm) ? wm.GetString() : null);
                            if (!string.IsNullOrWhiteSpace(value))
                            {
                                means.Add(value.Trim());
                            }
                        }
                    }

                    if (means.Count > 0)
                    {
                        parts.Add(new WordPartDefinition(pos, means));
                        paragraphs.Add(string.IsNullOrEmpty(pos) ? string.Join("；", means) : $"{pos} {string.Join("；", means)}");
                    }
                }
            }
        }

        if (paragraphs.Count == 0)
        {
            return Failed(service, source, target, "金山词霸未查到该词条（适合单词/短语查询）", 0);
        }

        return new TranslationServiceResult
        {
            ServiceId = service.Id,
            ServiceName = service.Name,
            ProviderKind = service.Kind,
            Success = true,
            DetectedFromLanguage = source,
            TargetLanguage = target,
            Paragraphs = paragraphs,
            Dictionary = new DictionaryEntry
            {
                Word = queryText.Trim(),
                Phonetics = phonetics,
                Parts = parts,
            },
        };
    }

    private async Task<TranslationServiceResult> QueryGoogleFreeAsync(
        TranslationServiceConfig service,
        string queryText,
        string source,
        string target,
        CancellationToken ct)
    {
        var baseUrl = string.IsNullOrWhiteSpace(service.EndpointUrl)
            ? "https://translate.googleapis.com"
            : service.EndpointUrl.TrimEnd('/');
        var sl = TranslationLanguages.Find(source).GoogleCode;
        var tl = TranslationLanguages.Find(target).GoogleCode;
        var url = $"{baseUrl}/translate_a/single?client=gtx&sl={Uri.EscapeDataString(sl)}&tl={Uri.EscapeDataString(tl)}&dt=t&dt=bd&q={Uri.EscapeDataString(queryText)}";

        using var resp = await _httpClient.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var translatedBuilder = new StringBuilder();
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0 && root[0].ValueKind == JsonValueKind.Array)
        {
            foreach (var seg in root[0].EnumerateArray())
            {
                if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                {
                    translatedBuilder.Append(seg[0].GetString());
                }
            }
        }

        var parts = new List<WordPartDefinition>();
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 1 && root[1].ValueKind == JsonValueKind.Array)
        {
            foreach (var posItem in root[1].EnumerateArray())
            {
                if (posItem.ValueKind == JsonValueKind.Array && posItem.GetArrayLength() >= 2)
                {
                    var pos = posItem[0].GetString() ?? string.Empty;
                    var meanings = new List<string>();
                    if (posItem[1].ValueKind == JsonValueKind.Array)
                    {
                        foreach (var m in posItem[1].EnumerateArray().Take(6))
                        {
                            var value = m.GetString();
                            if (!string.IsNullOrWhiteSpace(value))
                            {
                                meanings.Add(value);
                            }
                        }
                    }

                    if (meanings.Count > 0)
                    {
                        parts.Add(new WordPartDefinition(pos, meanings));
                    }
                }
            }
        }

        var finalText = translatedBuilder.ToString().Trim();
        if (string.IsNullOrWhiteSpace(finalText))
        {
            return Failed(service, source, target, "Google 翻译未返回有效结果", 0);
        }

        return new TranslationServiceResult
        {
            ServiceId = service.Id,
            ServiceName = service.Name,
            ProviderKind = service.Kind,
            Success = true,
            DetectedFromLanguage = source,
            TargetLanguage = target,
            Paragraphs = finalText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).ToList(),
            Dictionary = parts.Count > 0 ? new DictionaryEntry { Word = queryText.Trim(), Parts = parts } : null,
        };
    }

    private async Task<TranslationServiceResult> QueryDeepLApiAsync(
        TranslationServiceConfig service,
        string queryText,
        string source,
        string target,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(service.ApiKey))
        {
            return Failed(service, source, target, "请先填写 DeepL Auth Key。", 0);
        }

        var endpoint = string.IsNullOrWhiteSpace(service.EndpointUrl)
            ? (service.ApiKey.Trim().EndsWith(":fx", StringComparison.OrdinalIgnoreCase)
                ? "https://api-free.deepl.com/v2/translate"
                : "https://api.deepl.com/v2/translate")
            : service.EndpointUrl.Trim();
        var targetCode = TranslationLanguages.Find(target).DeepLCode;
        if (string.IsNullOrWhiteSpace(targetCode))
        {
            targetCode = "ZH";
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
        req.Headers.TryAddWithoutValidation("Authorization", $"DeepL-Auth-Key {service.ApiKey.Trim()}");
        var payload = JsonSerializer.Serialize(new { text = new[] { queryText }, target_lang = targetCode });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var paragraphs = new List<string>();
        if (doc.RootElement.TryGetProperty("translations", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                if (item.TryGetProperty("text", out var txt) && !string.IsNullOrWhiteSpace(txt.GetString()))
                {
                    paragraphs.AddRange(txt.GetString()!.Split('\n'));
                }
            }
        }

        return new TranslationServiceResult
        {
            ServiceId = service.Id,
            ServiceName = service.Name,
            ProviderKind = service.Kind,
            Success = paragraphs.Count > 0,
            DetectedFromLanguage = source,
            TargetLanguage = target,
            Paragraphs = paragraphs,
            ErrorMessage = paragraphs.Count == 0 ? "DeepL 未返回有效结果" : null,
        };
    }

    private async Task<TranslationServiceResult> QueryOpenAiCompatibleAsync(
        TranslationServiceConfig service,
        string queryText,
        string source,
        string target,
        CancellationToken ct)
    {
        var endpoint = string.IsNullOrWhiteSpace(service.EndpointUrl)
            ? "https://api.openai.com/v1/chat/completions"
            : service.EndpointUrl.Trim();
        var model = string.IsNullOrWhiteSpace(service.ModelName) ? "gpt-4o-mini" : service.ModelName.Trim();
        var targetName = TranslationLanguages.Find(target).DisplayName;
        var systemPrompt = string.IsNullOrWhiteSpace(service.CustomSystemPrompt)
            ? $"你是专业翻译专家。请将用户输入精准、自然地翻译为{targetName}，只输出最终译文，不要附加解释。"
            : $"{service.CustomSystemPrompt}\n目标语言：{targetName}";

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
        if (!string.IsNullOrWhiteSpace(service.ApiKey))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", service.ApiKey.Trim());
        }

        var body = JsonSerializer.Serialize(new
        {
            model,
            temperature = Math.Clamp(service.Temperature, 0, 1.5),
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = queryText },
            },
        });
        req.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            return Failed(service, source, target, $"HTTP {(int)resp.StatusCode}：{raw[..Math.Min(200, raw.Length)]}", 0);
        }

        using var doc = JsonDocument.Parse(raw);
        var text = string.Empty;
        if (doc.RootElement.TryGetProperty("choices", out var choices) &&
            choices.ValueKind == JsonValueKind.Array &&
            choices.GetArrayLength() > 0 &&
            choices[0].TryGetProperty("message", out var msg) &&
            msg.TryGetProperty("content", out var contentProp))
        {
            text = contentProp.GetString()?.Trim() ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return Failed(service, source, target, "大模型接口返回内容为空", 0);
        }

        return new TranslationServiceResult
        {
            ServiceId = service.Id,
            ServiceName = service.Name,
            ProviderKind = service.Kind,
            Success = true,
            DetectedFromLanguage = source,
            TargetLanguage = target,
            Paragraphs = text.Split('\n').Select(line => line.TrimEnd()).ToList(),
        };
    }

    private async Task<TranslationServiceResult> QueryTencentApiAsync(
        TranslationServiceConfig service,
        string queryText,
        string source,
        string target,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(service.ApiKey) || string.IsNullOrWhiteSpace(service.ApiSecret))
        {
            return Failed(service, source, target, "请先填写腾讯云 SecretId 与 SecretKey。", 0);
        }

        const string host = "tmt.tencentcloudapi.com";
        const string serviceName = "tmt";
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var date = DateTimeOffset.FromUnixTimeSeconds(timestamp).UtcDateTime.ToString("yyyy-MM-dd");
        var sourceCode = source.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh" : source;
        var targetCode = target.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh" : target;

        var payload = JsonSerializer.Serialize(new
        {
            SourceText = queryText,
            Source = sourceCode,
            Target = targetCode,
            ProjectId = 0,
        });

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
        req.Headers.TryAddWithoutValidation("X-TC-Action", "TextTranslate");
        req.Headers.TryAddWithoutValidation("X-TC-Version", "2018-03-21");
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
                return Failed(service, source, target, $"腾讯翻译错误：{msg}", 0);
            }

            if (response.TryGetProperty("TargetText", out var targetText) && !string.IsNullOrWhiteSpace(targetText.GetString()))
            {
                return new TranslationServiceResult
                {
                    ServiceId = service.Id,
                    ServiceName = service.Name,
                    ProviderKind = service.Kind,
                    Success = true,
                    DetectedFromLanguage = source,
                    TargetLanguage = target,
                    Paragraphs = targetText.GetString()!.Split('\n').ToList(),
                };
            }
        }

        return Failed(service, source, target, "腾讯翻译未返回有效译文", 0);
    }

    private async Task<TranslationServiceResult> QueryCustomHttpAsync(
        TranslationServiceConfig service,
        string queryText,
        string source,
        string target,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(service.EndpointUrl))
        {
            return Failed(service, source, target, "请先填写自定义接口 URL。", 0);
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, service.EndpointUrl.Trim());
        if (!string.IsNullOrWhiteSpace(service.ApiKey))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", service.ApiKey.Trim());
        }

        var payload = JsonSerializer.Serialize(new { text = queryText, from = source, to = target });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var resp = await _httpClient.SendAsync(req, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            return Failed(service, source, target, $"HTTP {(int)resp.StatusCode}：{raw[..Math.Min(180, raw.Length)]}", 0);
        }

        var text = raw.Trim();
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var key in new[] { "text", "result", "translation", "data" })
                {
                    if (doc.RootElement.TryGetProperty(key, out var prop) && prop.ValueKind == JsonValueKind.String)
                    {
                        text = prop.GetString() ?? text;
                        break;
                    }
                }
            }
        }
        catch
        {
        }

        return new TranslationServiceResult
        {
            ServiceId = service.Id,
            ServiceName = service.Name,
            ProviderKind = service.Kind,
            Success = !string.IsNullOrWhiteSpace(text),
            DetectedFromLanguage = source,
            TargetLanguage = target,
            Paragraphs = text.Split('\n').ToList(),
        };
    }

    private static TranslationServiceResult Failed(
        TranslationServiceConfig service,
        string source,
        string target,
        string message,
        long elapsedMs) => new()
    {
        ServiceId = service.Id,
        ServiceName = service.Name,
        ProviderKind = service.Kind,
        Success = false,
        DetectedFromLanguage = source,
        TargetLanguage = target,
        ErrorMessage = message,
        ElapsedMs = elapsedMs,
    };

    private static string Sha256Hex(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string Md5Hex(string value)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static byte[] HmacSha256(byte[] key, string value)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(value));
    }
}
