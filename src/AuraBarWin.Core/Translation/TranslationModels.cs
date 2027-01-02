namespace AuraBarWin.Core.Translation;

public sealed record LanguageOption(string Code, string DisplayName, string YoudaoCode, string BaiduCode, string GoogleCode, string DeepLCode);

public static class TranslationLanguages
{
    public static readonly IReadOnlyList<LanguageOption> All =
    [
        new("auto", "自动检测", "auto", "auto", "auto", ""),
        new("zh-Hans", "简体中文", "zh-CHS", "zh", "zh-CN", "ZH"),
        new("zh-Hant", "繁体中文", "zh-CHT", "cht", "zh-TW", "ZH"),
        new("en", "英语", "en", "en", "en", "EN"),
        new("ja", "日语", "ja", "jp", "ja", "JA"),
        new("ko", "韩语", "ko", "kor", "ko", "KO"),
        new("fr", "法语", "fr", "fra", "fr", "FR"),
        new("de", "德语", "de", "de", "de", "DE"),
        new("es", "西班牙语", "es", "spa", "es", "ES"),
        new("ru", "俄语", "ru", "ru", "ru", "RU"),
        new("pt", "葡萄牙语", "pt", "pt", "pt", "PT"),
        new("it", "意大利语", "it", "it", "it", "IT"),
    ];

    public static LanguageOption Find(string? code)
    {
        return All.FirstOrDefault(item => string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase))
               ?? All[0];
    }
}

public sealed record WordPhonetic(string Label, string Symbol, string? AudioUrl);

public sealed record WordPartDefinition(string PartOfSpeech, IReadOnlyList<string> Meanings);

public sealed record WordExchange(string Label, IReadOnlyList<string> Words);

public sealed record DictionaryEntry
{
    public string Word { get; init; } = string.Empty;
    public List<WordPhonetic> Phonetics { get; init; } = [];
    public List<WordPartDefinition> Parts { get; init; } = [];
    public List<WordExchange> Exchanges { get; init; } = [];
    public List<string> RelatedPhrases { get; init; } = [];
}

public sealed record TranslationServiceResult
{
    public string ServiceId { get; init; } = string.Empty;
    public string ServiceName { get; init; } = string.Empty;
    public TranslationProviderKind ProviderKind { get; init; }
    public bool Success { get; init; }
    public string DetectedFromLanguage { get; init; } = "auto";
    public string TargetLanguage { get; init; } = "zh-Hans";
    public List<string> Paragraphs { get; init; } = [];
    public DictionaryEntry? Dictionary { get; init; }
    public string? ErrorMessage { get; init; }
    public long ElapsedMs { get; init; }

    public string JoinedText => string.Join(Environment.NewLine, Paragraphs.Where(line => !string.IsNullOrWhiteSpace(line)));
}

public sealed record TranslationHistoryRecord
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string QueryText { get; init; } = string.Empty;
    public string SourceLanguage { get; init; } = "auto";
    public string TargetLanguage { get; init; } = "zh-Hans";
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public bool IsFavorite { get; init; }
    public List<TranslationServiceResult> Results { get; init; } = [];
}

public sealed record TranslationFavoriteRecord
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string QueryText { get; init; } = string.Empty;
    public string PrimaryResultText { get; init; } = string.Empty;
    public string SourceLanguage { get; init; } = "auto";
    public string TargetLanguage { get; init; } = "zh-Hans";
    public DateTimeOffset FavoritedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}

public sealed record OcrRecognitionResult
{
    public bool Success { get; init; }
    public string ProviderName { get; init; } = string.Empty;
    public List<string> Lines { get; init; } = [];
    public string FormattedText { get; init; } = string.Empty;
    public string? DetectedQrCodeText { get; init; }
    public string? ErrorMessage { get; init; }
    public long ElapsedMs { get; init; }
}
