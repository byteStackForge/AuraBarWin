namespace AuraBarWin.Core.Clipboard;

public enum ClipboardDoubleTapModifier
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 3,
}

public enum ClipboardNumberModifier
{
    None = 0,
    Alt = 1,
    Ctrl = 2,
    Shift = 3,
    CtrlAlt = 4,
}

public enum ClipboardItemAction
{
    InputContent = 0,
    CopyOnly = 1,
    InputPlainText = 2,
    CopyPlainText = 3,
}

public enum ClipboardPanelStyle
{
    Horizontal = 0,
    Vertical = 1,
}

public enum ClipboardHorizontalHeight
{
    Compact = 0,
    Default = 1,
    Tall = 2,
    Custom = 3,
}

public enum ClipboardWindowPositionMode
{
    LastClosed = 0,
    FollowMouseCursor = 1,
    FollowInputCaret = 2,
    ScreenCenter = 3,
    ScreenBottomCenter = 4,
    ScreenRightEdge = 5,
    CustomCoordinates = 6,
}

public enum ClipboardTextPreviewMode
{
    RichText = 0,
    PlainText = 1,
}

public enum ClipboardDefaultFocusMode
{
    FirstItem = 0,
    SearchBox = 1,
}

public enum ClipboardDefaultGroupMode
{
    All = 0,
    LastExitGroup = 1,
    Favorite = 2,
    Text = 3,
    Image = 4,
    File = 5,
}

public enum ClipboardThemeStyle
{
    FollowApp = 0,
    FrostedLight = 1,
    FrostedDark = 2,
    SolidLight = 3,
    SolidDark = 4,
    ColorfulLight = 5,
    DeepDark = 6,
}

public enum ClipboardRetentionPeriod
{
    Day = 0,
    Week = 1,
    Month = 2,
    Quarter = 3,
    HalfYear = 4,
    Year = 5,
    Unlimited = 6,
}

public sealed record ClipboardCustomGroup
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = string.Empty;
    public string ColorHex { get; init; } = "#007AFF";
}

public sealed record QuickReplyGroup
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "默认分组";
    public int SortOrder { get; init; }
}

public sealed record QuickReplyItem
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string GroupId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public int SortOrder { get; init; }
}

public sealed record ClipboardSettings
{
    public bool Enabled { get; init; } = true;

    public ClipboardDoubleTapModifier DoubleTapModifier { get; init; } = ClipboardDoubleTapModifier.None;
    public string TogglePanelHotkey { get; init; } = "Ctrl+Shift+V";
    public string ToggleQuickReplyHotkey { get; init; } = "Ctrl+Alt+R";

    public string ToggleStackHotkey { get; init; } = "Ctrl+Shift+C";
    public string StackSinglePasteHotkey { get; init; } = "Ctrl+Alt+V";
    public bool StackReverseOrder { get; init; } = false;
    public bool StackLockItems { get; init; } = false;

    public ClipboardNumberModifier NumberShortcutModifier { get; init; } = ClipboardNumberModifier.Alt;
    public ClipboardItemAction NumberShortcutAction { get; init; } = ClipboardItemAction.InputContent;
    public ClipboardItemAction DoubleClickOrEnterAction { get; init; } = ClipboardItemAction.InputContent;
    public bool AutoCloseAfterOperation { get; init; } = true;
    public bool CloseOnDeactivate { get; init; } = true;
    public bool HoverToSwitchGroup { get; init; } = false;
    public bool PasteAsPlainTextByDefault { get; init; } = false;
    public bool EnableSoundEffect { get; init; } = true;
    public bool ConfirmBeforeDelete { get; init; } = false;
    public int PasteRestoreDelayMs { get; init; } = 60;

    public ClipboardPanelStyle PanelStyle { get; init; } = ClipboardPanelStyle.Vertical;
    public ClipboardHorizontalHeight HorizontalHeightMode { get; init; } = ClipboardHorizontalHeight.Default;
    public int CustomHorizontalHeightPx { get; init; } = 280;
    public int VerticalPanelWidthPx { get; init; } = 390;
    public int VerticalPanelHeightPx { get; init; } = 560;
    public ClipboardWindowPositionMode WindowPosition { get; init; } = ClipboardWindowPositionMode.LastClosed;
    public bool RememberWindowSize { get; init; } = true;
    public bool ClampToCurrentMonitor { get; init; } = true;
    public double CustomPositionX { get; init; } = 240;
    public double CustomPositionY { get; init; } = 160;
    public double? LastClosedX { get; init; }
    public double? LastClosedY { get; init; }
    public double PanelOpacityPercent { get; init; } = 96;
    public ClipboardThemeStyle ThemeStyle { get; init; } = ClipboardThemeStyle.FollowApp;
    public ClipboardTextPreviewMode TextPreviewMode { get; init; } = ClipboardTextPreviewMode.RichText;
    public ClipboardDefaultFocusMode DefaultFocus { get; init; } = ClipboardDefaultFocusMode.FirstItem;
    public ClipboardDefaultGroupMode DefaultOpenGroup { get; init; } = ClipboardDefaultGroupMode.All;
    public string LastExitGroupKey { get; init; } = "all";
    public bool ShowSourceAppIcon { get; init; } = true;
    public bool ShowCharacterCount { get; init; } = true;
    public bool ShowPreviewCardShadows { get; init; } = true;
    public int MaxPreviewLines { get; init; } = 4;

    public int DiskSpaceLimitMb { get; init; } = 1024;
    public ClipboardRetentionPeriod RetentionPeriod { get; init; } = ClipboardRetentionPeriod.Week;
    public int MaxHistoryCount { get; init; } = 2000;
    public bool ProtectPinnedAndFavoritesFromCleanup { get; init; } = true;

    public List<ClipboardCustomGroup> CustomGroups { get; init; } = [];
    public List<QuickReplyGroup> QuickReplyGroups { get; init; } = CreateDefaultQuickReplyGroups();
    public List<QuickReplyItem> QuickReplyItems { get; init; } = CreateDefaultQuickReplyItems();
    public ClipboardItemAction QuickReplyClickAction { get; init; } = ClipboardItemAction.InputContent;
    public bool QuickReplyAutoClose { get; init; } = true;
    public List<string> CaptureBlacklistProcesses { get; init; } = ["KeePass", "1Password", "Bitwarden", "Enpass"];
    public List<string> HotkeyBlacklistProcesses { get; init; } = [];

    public string BackupDirectory { get; init; } = string.Empty;

    public static List<QuickReplyGroup> CreateDefaultQuickReplyGroups() =>
    [
        new QuickReplyGroup { Id = "common", Name = "常用", SortOrder = 0 },
    ];

    public static List<QuickReplyItem> CreateDefaultQuickReplyItems() =>
    [
        new QuickReplyItem
        {
            Id = "sample-thanks",
            GroupId = "common",
            Title = "收到确认",
            Content = "好的，收到，我这边马上处理。",
            SortOrder = 0,
        },
    ];
}
