namespace AuraBarWin.Core.Translation;

public enum TranslationWindowLocationMode
{
    LastClosed = 0,
    NearMouseCursor = 1,
    ScreenCenter = 2,
    ScreenTopRight = 3,
    ScreenBottomRight = 4,
    CustomCoordinates = 5,
}

public enum TranslationInputBoxBehavior
{
    AlwaysShow = 0,
    CollapseOnSelectionOrSnip = 1,
    AlwaysCollapse = 2,
}

public enum TranslationSelectionMode
{
    AutoUiaThenClipboard = 0,
    ClipboardOnly = 1,
    UiaOnly = 2,
}

public enum TranslationProviderKind
{
    YoudaoWebDict = 0,
    YoudaoApi = 1,
    BaiduApi = 2,
    IcibaDict = 3,
    GoogleFree = 4,
    DeepLApi = 5,
    OpenAiCompatible = 6,
    TencentApi = 7,
    CustomHttp = 8,
}

public enum OcrProviderKind
{
    WindowsOfflineOcr = 0,
    BaiduOcrApi = 1,
    OpenAiVisionOcr = 2,
    YoudaoOcrApi = 3,
    TencentOcrApi = 4,
    CustomHttpOcr = 5,
}

public enum OcrTypesettingMode
{
    SmartParagraph = 0,
    PreserveLineBreaks = 1,
    SingleLine = 2,
}

public enum TtsProviderKind
{
    WindowsSystemSpeech = 0,
    YoudaoAudio = 1,
}

public sealed record TranslationServiceConfig
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = string.Empty;
    public TranslationProviderKind Kind { get; init; } = TranslationProviderKind.YoudaoWebDict;
    public bool Enabled { get; init; } = true;
    public bool CollapsedByDefault { get; init; } = false;
    public string ApiKey { get; init; } = string.Empty;
    public string ApiSecret { get; init; } = string.Empty;
    public string EndpointUrl { get; init; } = string.Empty;
    public string ModelName { get; init; } = string.Empty;
    public string CustomSystemPrompt { get; init; } = string.Empty;
    public double Temperature { get; init; } = 0.2;
    public int TimeoutSeconds { get; init; } = 15;
}

public sealed record OcrServiceConfig
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = string.Empty;
    public OcrProviderKind Kind { get; init; } = OcrProviderKind.WindowsOfflineOcr;
    public bool Enabled { get; init; } = true;
    public string ApiKey { get; init; } = string.Empty;
    public string ApiSecret { get; init; } = string.Empty;
    public string EndpointUrl { get; init; } = string.Empty;
    public string ModelName { get; init; } = string.Empty;
    public string CustomSystemPrompt { get; init; } = string.Empty;
    public string LanguageTag { get; init; } = "auto";
    public bool UseHighAccuracy { get; init; } = true;
    public bool UpscaleSmallImages { get; init; } = true;
    public int TimeoutSeconds { get; init; } = 20;
}

public sealed record TranslationSettings
{
    public bool Enabled { get; init; } = true;

    public string SelectionTranslateHotkey { get; init; } = "Alt+D";
    public string SnipTranslateHotkey { get; init; } = "Alt+S";
    public string InputTranslateHotkey { get; init; } = "Alt+A";
    public string SnipOcrHotkey { get; init; } = "Alt+Shift+S";
    public string SilentOcrHotkey { get; init; } = "Alt+Shift+C";

    public string DefaultSourceLanguage { get; init; } = "auto";
    public string DefaultTargetLanguage { get; init; } = "auto";
    public string PrimaryLanguage { get; init; } = "zh-Hans";
    public string SecondaryLanguage { get; init; } = "en";

    public int WindowWidthPx { get; init; } = 400;
    public int MaxScreenHeightPercent { get; init; } = 80;
    public int InputBoxMaxHeightPx { get; init; } = 200;
    public double FontSize { get; init; } = 13.5;
    public double WindowOpacityPercent { get; init; } = 98;
    public TranslationWindowLocationMode InputWindowLocation { get; init; } = TranslationWindowLocationMode.LastClosed;
    public TranslationWindowLocationMode SelectionAndSnipWindowLocation { get; init; } = TranslationWindowLocationMode.NearMouseCursor;
    public double CustomWindowX { get; init; } = 280;
    public double CustomWindowY { get; init; } = 140;
    public double? LastTranslateWindowX { get; init; }
    public double? LastTranslateWindowY { get; init; }
    public bool ClampToCurrentMonitor { get; init; } = true;
    public bool PinWindowByDefault { get; init; } = false;
    public bool CloseOnDeactivateWhenUnpinned { get; init; } = true;
    public bool KeepTranslateViewState { get; init; } = false;
    public TranslationInputBoxBehavior InputBoxBehavior { get; init; } = TranslationInputBoxBehavior.AlwaysShow;
    public bool ShowInputBoxCollapseButton { get; init; } = true;
    public bool HideLanguageSwitchBar { get; init; } = false;

    public TranslationSelectionMode SelectionMode { get; init; } = TranslationSelectionMode.AutoUiaThenClipboard;
    public bool ReplaceSelectionNewlineWithSpace { get; init; } = false;
    public bool StripCodeComments { get; init; } = false;
    public bool AutoCopyFirstTranslateResult { get; init; } = false;
    public bool ShowCamelCaseButtonForEnglish { get; init; } = true;
    public bool ShowSnakeCaseButtonForEnglish { get; init; } = true;
    public bool ShowPascalCaseButtonForEnglish { get; init; } = false;
    public bool EnableHistory { get; init; } = true;
    public int HistoryLimit { get; init; } = 100;

    public TranslationWindowLocationMode OcrWindowLocation { get; init; } = TranslationWindowLocationMode.NearMouseCursor;
    public double? LastOcrWindowX { get; init; }
    public double? LastOcrWindowY { get; init; }
    public int OcrWindowWidthPx { get; init; } = 680;
    public int OcrWindowHeightPx { get; init; } = 420;
    public bool OcrShowImageByDefault { get; init; } = true;
    public bool OcrPinWindowByDefault { get; init; } = false;
    public bool OcrAutoCopyResult { get; init; } = true;
    public bool OcrAutoDetectQrCode { get; init; } = true;
    public OcrTypesettingMode OcrTypesetting { get; init; } = OcrTypesettingMode.SmartParagraph;
    public string OcrLanguageTag { get; init; } = "auto";

    public TtsProviderKind TtsProvider { get; init; } = TtsProviderKind.YoudaoAudio;
    public int TtsSpeechRate { get; init; } = 0;

    public List<TranslationServiceConfig> Services { get; init; } = CreateDefaultServices();
    public List<OcrServiceConfig> OcrServices { get; init; } = CreateDefaultOcrServices();
    public List<TranslationFavoriteRecord> Favorites { get; init; } = [];

    public static List<TranslationServiceConfig> CreateDefaultServices() =>
    [
        new TranslationServiceConfig
        {
            Id = "svc-youdao-api",
            Name = "有道翻译（官方 API）",
            Kind = TranslationProviderKind.YoudaoApi,
            Enabled = false,
        },
        new TranslationServiceConfig
        {
            Id = "svc-youdao-web",
            Name = "有道词典（免密钥体验版）",
            Kind = TranslationProviderKind.YoudaoWebDict,
            Enabled = true,
        },
        new TranslationServiceConfig
        {
            Id = "svc-google-free",
            Name = "Google 翻译",
            Kind = TranslationProviderKind.GoogleFree,
            Enabled = true,
            EndpointUrl = "https://translate.googleapis.com",
        },
        new TranslationServiceConfig
        {
            Id = "svc-iciba",
            Name = "金山词霸",
            Kind = TranslationProviderKind.IcibaDict,
            Enabled = false,
        },
        new TranslationServiceConfig
        {
            Id = "svc-baidu-api",
            Name = "百度翻译 API",
            Kind = TranslationProviderKind.BaiduApi,
            Enabled = false,
        },
        new TranslationServiceConfig
        {
            Id = "svc-openai",
            Name = "AI 大模型翻译（OpenAI / DeepSeek）",
            Kind = TranslationProviderKind.OpenAiCompatible,
            Enabled = false,
            EndpointUrl = "https://api.deepseek.com/v1/chat/completions",
            ModelName = "deepseek-chat",
            CustomSystemPrompt = "你是一个专业翻译助手。请将用户输入准确、自然地翻译为目标语言，只输出译文，不要附加解释。",
        },
    ];

    public static List<OcrServiceConfig> CreateDefaultOcrServices() =>
    [
        new OcrServiceConfig
        {
            Id = "ocr-win-native",
            Name = "Windows 离线文本识别",
            Kind = OcrProviderKind.WindowsOfflineOcr,
            Enabled = true,
            UpscaleSmallImages = true,
        },
        new OcrServiceConfig
        {
            Id = "ocr-youdao",
            Name = "有道智云 OCR",
            Kind = OcrProviderKind.YoudaoOcrApi,
            Enabled = false,
        },
        new OcrServiceConfig
        {
            Id = "ocr-baidu",
            Name = "百度智能云高精度 OCR",
            Kind = OcrProviderKind.BaiduOcrApi,
            Enabled = false,
            UseHighAccuracy = true,
        },
        new OcrServiceConfig
        {
            Id = "ocr-vision",
            Name = "多模态大模型 OCR（OpenAI / 通义千问 / 豆包）",
            Kind = OcrProviderKind.OpenAiVisionOcr,
            Enabled = false,
            EndpointUrl = "https://api.openai.com/v1/chat/completions",
            ModelName = "gpt-4o-mini",
            CustomSystemPrompt = "请准确识别图片中的全部文字，按原文顺序输出，不要附加任何解释或 Markdown 包裹。",
        },
    ];
}
