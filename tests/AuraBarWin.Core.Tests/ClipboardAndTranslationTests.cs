using AuraBarWin.Core.Clipboard;
using AuraBarWin.Core.Settings;
using AuraBarWin.Core.Translation;
using Xunit;

namespace AuraBarWin.Core.Tests;

public sealed class ClipboardAndTranslationTests
{
    [Fact]
    public void ClipboardHistoryPolicy_PrunesByRetentionAndDiskLimitWhileProtectingPinnedAndFavorites()
    {
        var now = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
        var settings = new ClipboardSettings
        {
            RetentionPeriod = ClipboardRetentionPeriod.Week,
            DiskSpaceLimitMb = 64,
            ProtectPinnedAndFavoritesFromCleanup = true,
        };

        var oldNormal = new ClipboardItem { Id = "old-normal", LastUsedAtUtc = now.AddDays(-10), SizeBytes = 100 };
        var oldFavorite = new ClipboardItem { Id = "old-fav", LastUsedAtUtc = now.AddDays(-30), IsFavorite = true, SizeBytes = 100 };
        var oldImage = new ClipboardItem { Id = "old-img", Kind = ClipboardItemKind.Image, LastUsedAtUtc = now.AddDays(-2), SizeBytes = 50L * 1024 * 1024 };
        var recentText = new ClipboardItem { Id = "recent-txt", Kind = ClipboardItemKind.Text, LastUsedAtUtc = now.AddHours(-1), SizeBytes = 25L * 1024 * 1024 };

        var (kept, removed) = ClipboardHistoryPolicy.Prune([oldNormal, oldFavorite, oldImage, recentText], settings, now);

        Assert.Contains(kept, item => item.Id == "old-fav");
        Assert.Contains(kept, item => item.Id == "recent-txt");
        Assert.Contains(removed, item => item.Id == "old-normal");
        Assert.Contains(removed, item => item.Id == "old-img");
    }

    [Fact]
    public void ClipboardHistoryPolicy_QuickReplyCsvRoundTrip_PreservesGroupsAndMultilineContent()
    {
        var groups = new List<QuickReplyGroup>
        {
            new() { Id = "g1", Name = "客服", SortOrder = 0 },
        };
        var items = new List<QuickReplyItem>
        {
            new() { Id = "i1", GroupId = "g1", Title = "问候", Content = "您好，请问有什么可以帮您？\n请提供订单号。", SortOrder = 0 },
        };

        var csv = ClipboardHistoryPolicy.ExportQuickRepliesToCsv(groups, items);
        var (importedGroups, importedItems) = ClipboardHistoryPolicy.ImportQuickRepliesFromCsv(csv, [], []);

        Assert.Single(importedGroups);
        Assert.Equal("客服", importedGroups[0].Name);
        Assert.Single(importedItems);
        Assert.Equal("问候", importedItems[0].Title);
        Assert.Contains("请提供订单号", importedItems[0].Content);
    }

    [Fact]
    public void ClipboardHistoryPolicy_BlacklistNormalizesExeSuffix()
    {
        Assert.True(ClipboardHistoryPolicy.IsProcessBlacklisted("1Password.exe", ["1password"]));
        Assert.True(ClipboardHistoryPolicy.IsProcessBlacklisted("KeePass", ["keepass.exe"]));
        Assert.False(ClipboardHistoryPolicy.IsProcessBlacklisted("notepad", ["1Password"]));
    }

    [Fact]
    public void ClipboardStackManager_SupportsFifoLifoAndLockModes()
    {
        var stack = new ClipboardStackManager();
        stack.Enqueue(new ClipboardItem { Id = "1", ContentHash = "h1", TextContent = "first" });
        stack.Enqueue(new ClipboardItem { Id = "2", ContentHash = "h2", TextContent = "second" });
        stack.Enqueue(new ClipboardItem { Id = "dup", ContentHash = "h2", TextContent = "second" });

        Assert.Equal(2, stack.Items.Count);
        Assert.Equal("1", stack.TakeNext()?.Id);
        Assert.Single(stack.Items);

        stack.Enqueue(new ClipboardItem { Id = "3", ContentHash = "h3", TextContent = "third" });
        stack.ReverseOrder = true;
        stack.IsLocked = true;

        Assert.Equal("3", stack.TakeNext()?.Id);
        Assert.Equal(2, stack.Items.Count);
    }

    [Fact]
    public void TranslationTextProcessor_HandlesLanguageDetectionCommentsAndCaseConversions()
    {
        Assert.Equal("zh-Hans", TranslationTextProcessor.DetectLanguage("你好世界"));
        Assert.Equal("en", TranslationTextProcessor.DetectLanguage("Hello world"));
        Assert.Equal("ja", TranslationTextProcessor.DetectLanguage("こんにちは世界"));

        var (src, dst) = TranslationTextProcessor.ResolveLanguagePair("任务栏透明", "auto", "auto");
        Assert.Equal("zh-Hans", src);
        Assert.Equal("en", dst);

        var cleaned = TranslationTextProcessor.PreprocessInput("// hello\n// world", replaceNewlinesWithSpace: true, stripCodeComments: true);
        Assert.Equal("hello world", cleaned);

        Assert.Equal("userProfileSettings", TranslationTextProcessor.ToCamelCase("User profile settings"));
        Assert.Equal("user_profile_settings", TranslationTextProcessor.ToSnakeCase("User profile settings"));
        Assert.Equal("UserProfileSettings", TranslationTextProcessor.ToPascalCase("user_profile_settings"));

        var ocr = TranslationTextProcessor.FormatOcrLines(["Hello", "world.", "Next paragraph"], OcrTypesettingMode.SmartParagraph);
        Assert.Equal($"Hello world.{Environment.NewLine}Next paragraph", ocr);
    }

    [Fact]
    public void SettingsTransferDocument_RoundTripsClipboardAndTranslationSettings()
    {
        var original = PortableSettingsSnapshot.CreateDefault() with
        {
            Clipboard = new ClipboardSettings
            {
                Enabled = true,
                DoubleTapModifier = ClipboardDoubleTapModifier.Ctrl,
                TogglePanelHotkey = "Alt+V",
                PanelStyle = ClipboardPanelStyle.Horizontal,
                WindowPosition = ClipboardWindowPositionMode.CustomCoordinates,
                CustomPositionX = 420,
                CustomPositionY = 180,
                RetentionPeriod = ClipboardRetentionPeriod.Month,
                DiskSpaceLimitMb = 2048,
                CustomGroups = [new ClipboardCustomGroup { Id = "work", Name = "工作" }],
                QuickReplyItems = [new QuickReplyItem { Id = "qr1", GroupId = "common", Title = "地址", Content = "北京市朝阳区" }],
                CaptureBlacklistProcesses = ["1Password", "Bitwarden"],
            },
            Translation = new TranslationSettings
            {
                Enabled = true,
                SelectionTranslateHotkey = "Alt+Q",
                WindowWidthPx = 460,
                SelectionAndSnipWindowLocation = TranslationWindowLocationMode.CustomCoordinates,
                CustomWindowX = 330,
                CustomWindowY = 210,
                ShowCamelCaseButtonForEnglish = true,
                ShowSnakeCaseButtonForEnglish = true,
                Services =
                [
                    new TranslationServiceConfig
                    {
                        Id = "llm-1",
                        Name = "DeepSeek",
                        Kind = TranslationProviderKind.OpenAiCompatible,
                        Enabled = true,
                        ApiKey = "sk-test-export",
                        EndpointUrl = "https://api.deepseek.com/v1/chat/completions",
                        ModelName = "deepseek-chat",
                    },
                ],
                Favorites =
                [
                    new TranslationFavoriteRecord { Id = "fav-1", QueryText = "resilient", PrimaryResultText = "有韧性的" },
                ],
            },
        };

        var json = SettingsTransferDocument.CreateFrom(original, "1.4.0").ToJson();
        var restored = SettingsTransferDocument.FromJson(json).Preferences;

        Assert.Equal(ClipboardDoubleTapModifier.Ctrl, restored.Clipboard.DoubleTapModifier);
        Assert.Equal("Alt+V", restored.Clipboard.TogglePanelHotkey);
        Assert.Equal(ClipboardPanelStyle.Horizontal, restored.Clipboard.PanelStyle);
        Assert.Equal(ClipboardWindowPositionMode.CustomCoordinates, restored.Clipboard.WindowPosition);
        Assert.Equal(420, restored.Clipboard.CustomPositionX);
        Assert.Equal(ClipboardRetentionPeriod.Month, restored.Clipboard.RetentionPeriod);
        Assert.Single(restored.Clipboard.CustomGroups);
        Assert.Equal("地址", restored.Clipboard.QuickReplyItems[0].Title);

        Assert.Equal("Alt+Q", restored.Translation.SelectionTranslateHotkey);
        Assert.Equal(460, restored.Translation.WindowWidthPx);
        Assert.Equal(TranslationWindowLocationMode.CustomCoordinates, restored.Translation.SelectionAndSnipWindowLocation);
        Assert.Equal(330, restored.Translation.CustomWindowX);
        Assert.Single(restored.Translation.Services);
        Assert.Equal("sk-test-export", restored.Translation.Services[0].ApiKey);
        Assert.Single(restored.Translation.Favorites);
        Assert.Equal("resilient", restored.Translation.Favorites[0].QueryText);

        var resetClipboard = DesktopModuleResetPolicy.Reset(restored, "Clipboard");
        Assert.Equal(ClipboardPanelStyle.Vertical, resetClipboard.Clipboard.PanelStyle);
        Assert.Equal(460, resetClipboard.Translation.WindowWidthPx);

        var resetTranslation = DesktopModuleResetPolicy.Reset(restored, "Translation");
        Assert.Equal(400, resetTranslation.Translation.WindowWidthPx);
        Assert.Equal(ClipboardPanelStyle.Horizontal, resetTranslation.Clipboard.PanelStyle);
    }
}
