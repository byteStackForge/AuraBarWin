namespace AuraBarWin.Core.Clipboard;

public enum ClipboardItemKind
{
    Text = 0,
    RichText = 1,
    Image = 2,
    Files = 3,
    Link = 4,
}

public sealed record ClipboardItem
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public ClipboardItemKind Kind { get; init; } = ClipboardItemKind.Text;
    public string TextContent { get; init; } = string.Empty;
    public string? RtfContent { get; init; }
    public string? HtmlContent { get; init; }
    public string? ImageRelativePath { get; init; }
    public int ImageWidth { get; init; }
    public int ImageHeight { get; init; }
    public List<string> FilePaths { get; init; } = [];
    public string ContentHash { get; init; } = string.Empty;
    public string SourceAppName { get; init; } = string.Empty;
    public string SourceProcessName { get; init; } = string.Empty;
    public string? SourceExecutablePath { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastUsedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public bool IsPinned { get; init; }
    public bool IsFavorite { get; init; }
    public List<string> CustomGroupIds { get; init; } = [];
    public long SizeBytes { get; init; }
}

public sealed record ClipboardBackupManifest
{
    public int SchemaVersion { get; init; } = 1;
    public DateTimeOffset ExportedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public ClipboardSettings? Settings { get; init; }
    public List<ClipboardItem> HistoryItems { get; init; } = [];
}
