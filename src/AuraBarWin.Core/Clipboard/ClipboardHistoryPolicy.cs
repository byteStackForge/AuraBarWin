using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AuraBarWin.Core.Clipboard;

public static partial class ClipboardHistoryPolicy
{
    public static string ComputeHash(ClipboardItemKind kind, string text, IReadOnlyList<string>? filePaths = null, byte[]? imageBytes = null)
    {
        using var sha = SHA256.Create();
        var prefix = Encoding.UTF8.GetBytes($"{(int)kind}:");
        sha.TransformBlock(prefix, 0, prefix.Length, null, 0);

        if (imageBytes is { Length: > 0 })
        {
            sha.TransformFinalBlock(imageBytes, 0, imageBytes.Length);
        }
        else if (filePaths is { Count: > 0 })
        {
            var joined = string.Join("\n", filePaths.OrderBy(path => path, StringComparer.OrdinalIgnoreCase));
            var bytes = Encoding.UTF8.GetBytes(joined);
            sha.TransformFinalBlock(bytes, 0, bytes.Length);
        }
        else
        {
            var bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
            sha.TransformFinalBlock(bytes, 0, bytes.Length);
        }

        return Convert.ToHexString(sha.Hash ?? []);
    }

    public static ClipboardItemKind ClassifyTextKind(string text, bool hasRtfOrHtml)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
             uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)))
        {
            return ClipboardItemKind.Link;
        }

        return hasRtfOrHtml ? ClipboardItemKind.RichText : ClipboardItemKind.Text;
    }

    public static string RemoveLineBreaks(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    public static string RemoveLineBreaksAndSpaces(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return WhitespaceRegex().Replace(text, string.Empty);
    }

    public static bool IsProcessBlacklisted(string? processName, IReadOnlyList<string> blacklist)
    {
        if (string.IsNullOrWhiteSpace(processName) || blacklist.Count == 0)
        {
            return false;
        }

        var normalized = NormalizeProcessName(processName);
        return blacklist.Any(entry =>
            !string.IsNullOrWhiteSpace(entry) &&
            string.Equals(NormalizeProcessName(entry), normalized, StringComparison.OrdinalIgnoreCase));
    }

    public static string NormalizeProcessName(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^4];
        }

        return trimmed;
    }

    public static IReadOnlyList<ClipboardItem> FilterAndSort(
        IEnumerable<ClipboardItem> items,
        string groupKey,
        string? searchQuery)
    {
        var query = (searchQuery ?? string.Empty).Trim();
        var filtered = items.Where(item => MatchesGroup(item, groupKey) && MatchesQuery(item, query));
        return filtered
            .OrderByDescending(item => item.IsPinned)
            .ThenByDescending(item => item.LastUsedAtUtc)
            .ToList();
    }

    public static bool MatchesGroup(ClipboardItem item, string groupKey)
    {
        if (string.IsNullOrWhiteSpace(groupKey) || groupKey.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return groupKey.ToLowerInvariant() switch
        {
            "favorite" => item.IsFavorite,
            "text" => item.Kind is ClipboardItemKind.Text or ClipboardItemKind.RichText or ClipboardItemKind.Link,
            "image" => item.Kind == ClipboardItemKind.Image,
            "file" => item.Kind == ClipboardItemKind.Files,
            "link" => item.Kind == ClipboardItemKind.Link,
            _ => item.CustomGroupIds.Contains(groupKey, StringComparer.OrdinalIgnoreCase),
        };
    }

    public static bool MatchesQuery(ClipboardItem item, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        if (item.TextContent.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (item.SourceAppName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            item.SourceProcessName.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return item.FilePaths.Any(path => path.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    public static TimeSpan? GetRetentionDuration(ClipboardRetentionPeriod period) => period switch
    {
        ClipboardRetentionPeriod.Day => TimeSpan.FromDays(1),
        ClipboardRetentionPeriod.Week => TimeSpan.FromDays(7),
        ClipboardRetentionPeriod.Month => TimeSpan.FromDays(30),
        ClipboardRetentionPeriod.Quarter => TimeSpan.FromDays(90),
        ClipboardRetentionPeriod.HalfYear => TimeSpan.FromDays(180),
        ClipboardRetentionPeriod.Year => TimeSpan.FromDays(365),
        _ => null,
    };

    public static (List<ClipboardItem> Kept, List<ClipboardItem> Removed) Prune(
        IReadOnlyList<ClipboardItem> items,
        ClipboardSettings settings,
        DateTimeOffset nowUtc)
    {
        var kept = new List<ClipboardItem>(items.Count);
        var removed = new List<ClipboardItem>();
        var retention = GetRetentionDuration(settings.RetentionPeriod);

        foreach (var item in items.OrderByDescending(entry => entry.LastUsedAtUtc))
        {
            var isProtected = settings.ProtectPinnedAndFavoritesFromCleanup && (item.IsPinned || item.IsFavorite);
            if (!isProtected && retention.HasValue && (nowUtc - item.LastUsedAtUtc) > retention.Value)
            {
                removed.Add(item);
                continue;
            }

            kept.Add(item);
        }

        var maxCount = Math.Clamp(settings.MaxHistoryCount, 50, 20000);
        if (kept.Count > maxCount)
        {
            for (var index = kept.Count - 1; index >= 0 && kept.Count > maxCount; index--)
            {
                var item = kept[index];
                var isProtected = settings.ProtectPinnedAndFavoritesFromCleanup && (item.IsPinned || item.IsFavorite);
                if (isProtected)
                {
                    continue;
                }

                kept.RemoveAt(index);
                removed.Add(item);
            }
        }

        var maxBytes = Math.Max(64L, settings.DiskSpaceLimitMb) * 1024L * 1024L;
        long totalBytes = kept.Sum(item => Math.Max(0, item.SizeBytes));
        if (totalBytes > maxBytes)
        {
            var imageCandidates = kept
                .Where(item => item.Kind == ClipboardItemKind.Image && !(settings.ProtectPinnedAndFavoritesFromCleanup && (item.IsPinned || item.IsFavorite)))
                .OrderBy(item => item.LastUsedAtUtc)
                .ToList();

            foreach (var candidate in imageCandidates)
            {
                if (totalBytes <= maxBytes)
                {
                    break;
                }

                if (kept.Remove(candidate))
                {
                    totalBytes -= Math.Max(0, candidate.SizeBytes);
                    removed.Add(candidate);
                }
            }

            if (totalBytes > maxBytes)
            {
                var generalCandidates = kept
                    .Where(item => !(settings.ProtectPinnedAndFavoritesFromCleanup && (item.IsPinned || item.IsFavorite)))
                    .OrderBy(item => item.LastUsedAtUtc)
                    .ToList();

                foreach (var candidate in generalCandidates)
                {
                    if (totalBytes <= maxBytes)
                    {
                        break;
                    }

                    if (kept.Remove(candidate))
                    {
                        totalBytes -= Math.Max(0, candidate.SizeBytes);
                        removed.Add(candidate);
                    }
                }
            }
        }

        return (kept, removed);
    }

    public static string FormatRelativeTime(DateTimeOffset utcTime, DateTimeOffset nowUtc)
    {
        var diff = nowUtc - utcTime;
        if (diff.TotalSeconds < 60)
        {
            return "刚刚";
        }

        if (diff.TotalMinutes < 60)
        {
            return $"{(int)diff.TotalMinutes}分钟前";
        }

        var local = utcTime.ToLocalTime();
        var localNow = nowUtc.ToLocalTime();
        if (local.Date == localNow.Date)
        {
            return $"今天 {local:HH:mm}";
        }

        if (local.Year == localNow.Year)
        {
            return local.ToString("MM月dd日 HH:mm");
        }

        return local.ToString("yyyy年MM月dd日");
    }

    public static string FormatMetadataSummary(ClipboardItem item)
    {
        return item.Kind switch
        {
            ClipboardItemKind.Image => $"{item.ImageWidth}×{item.ImageHeight} · 图片",
            ClipboardItemKind.Files => item.FilePaths.Count == 1
                ? "1个文件"
                : $"{item.FilePaths.Count}个文件(夹)",
            ClipboardItemKind.Link => $"{item.TextContent.Length}个字符 · 链接",
            ClipboardItemKind.RichText => $"{item.TextContent.Length}个字符 · 富文本",
            _ => $"{item.TextContent.Length}个字符",
        };
    }

    public static string ExportQuickRepliesToCsv(
        IReadOnlyList<QuickReplyGroup> groups,
        IReadOnlyList<QuickReplyItem> items)
    {
        var groupMap = groups.ToDictionary(group => group.Id, group => group.Name, StringComparer.OrdinalIgnoreCase);
        var builder = new StringBuilder();
        builder.AppendLine("分组,标题,内容");
        foreach (var item in items.OrderBy(entry => entry.SortOrder))
        {
            var groupName = groupMap.TryGetValue(item.GroupId, out var name) ? name : "默认分组";
            builder.Append(EscapeCsv(groupName)).Append(',')
                .Append(EscapeCsv(item.Title)).Append(',')
                .Append(EscapeCsv(item.Content)).AppendLine();
        }

        return builder.ToString();
    }

    public static (List<QuickReplyGroup> Groups, List<QuickReplyItem> Items) ImportQuickRepliesFromCsv(
        string csvContent,
        IReadOnlyList<QuickReplyGroup> existingGroups,
        IReadOnlyList<QuickReplyItem> existingItems)
    {
        var groups = existingGroups.ToList();
        var items = existingItems.ToList();
        var rows = ParseCsvRows(csvContent);
        var nextGroupOrder = groups.Count;
        var nextItemOrder = items.Count;

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.Count < 2)
            {
                continue;
            }

            if (index == 0 && (row[0].Contains("分组") || row[0].Equals("Group", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var groupName = string.IsNullOrWhiteSpace(row[0]) ? "常用" : row[0].Trim();
            var title = row.Count >= 3 ? row[1].Trim() : string.Empty;
            var content = row.Count >= 3 ? row[2] : row[1];
            if (string.IsNullOrWhiteSpace(content))
            {
                continue;
            }

            var group = groups.FirstOrDefault(existing => existing.Name.Equals(groupName, StringComparison.OrdinalIgnoreCase));
            if (group is null)
            {
                group = new QuickReplyGroup
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = groupName.Length > 10 ? groupName[..10] : groupName,
                    SortOrder = nextGroupOrder++,
                };
                groups.Add(group);
            }

            items.Add(new QuickReplyItem
            {
                Id = Guid.NewGuid().ToString("N"),
                GroupId = group.Id,
                Title = string.IsNullOrWhiteSpace(title) ? content.Split('\n')[0].Trim() : title,
                Content = content,
                SortOrder = nextItemOrder++,
            });
        }

        return (groups, items);
    }

    private static string EscapeCsv(string value)
    {
        var safe = value ?? string.Empty;
        if (safe.Contains(',') || safe.Contains('"') || safe.Contains('\n') || safe.Contains('\r'))
        {
            return $"\"{safe.Replace("\"", "\"\"")}\"";
        }

        return safe;
    }

    private static List<List<string>> ParseCsvRows(string csv)
    {
        var rows = new List<List<string>>();
        var currentRow = new List<string>();
        var currentField = new StringBuilder();
        var inQuotes = false;

        for (var index = 0; index < csv.Length; index++)
        {
            var ch = csv[index];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (index + 1 < csv.Length && csv[index + 1] == '"')
                    {
                        currentField.Append('"');
                        index++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    currentField.Append(ch);
                }
            }
            else if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                currentRow.Add(currentField.ToString());
                currentField.Clear();
            }
            else if (ch == '\r')
            {
                continue;
            }
            else if (ch == '\n')
            {
                currentRow.Add(currentField.ToString());
                currentField.Clear();
                if (currentRow.Any(field => !string.IsNullOrWhiteSpace(field)))
                {
                    rows.Add(currentRow);
                }

                currentRow = [];
            }
            else
            {
                currentField.Append(ch);
            }
        }

        if (currentField.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(currentField.ToString());
            if (currentRow.Any(field => !string.IsNullOrWhiteSpace(field)))
            {
                rows.Add(currentRow);
            }
        }

        return rows;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
