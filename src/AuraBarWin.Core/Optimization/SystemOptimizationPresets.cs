using System.Text.RegularExpressions;

namespace AuraBarWin.Core.Optimization;

public sealed record SystemOptimizationSettings
{
    public List<string> EnabledTweakIds { get; init; } = [];
}

public sealed record SystemTweakPresetChange(string TweakId, bool Enabled);

public sealed record SystemOptimizationMarkerSummary(int ProfileEnabledCount, int SystemMatchedCount, int PendingManualCount);

public sealed record SystemOptimizationPreset(
    string Id,
    string NameZh,
    string DescriptionZh,
    IReadOnlyList<SystemTweakPresetChange> Changes);

public static class SystemOptimizationPresetCatalog
{
    private static readonly SystemTweakPresetChange[] CleanDailyChanges =
    [
        new("show-file-extensions", true),
        new("explorer-open-this-pc", true),
        new("show-taskbar-seconds", true),
        new("disable-start-bing-search", true),
        new("disable-windows-ads", true),
        new("disable-sticky-keys-prompt", true),
        new("enable-ssd-trim", true),
        new("enable-long-paths", true),
        new("disable-update-auto-restart", true),
    ];

    public static IReadOnlyList<SystemOptimizationPreset> AllPresets { get; } =
    [
        new(
            "clean-daily",
            "日常纯净推荐",
            "开启零副作用高频项：显示扩展名、默认此电脑、任务栏秒数、去 Bing 搜索与推荐、关闭粘滞键提示、保持 TRIM、长路径与禁止更新自动重启。",
            CleanDailyChanges),
        new(
            "desktop-performance",
            "台式机性能优先",
            "包含日常纯净推荐，并关闭休眠与快速启动、启用卓越性能、关闭鼠标加速、禁止 OneDrive 同步、关机自动结束未响应应用。",
            [
                .. CleanDailyChanges,
                new("enable-fast-startup", false),
                new("disable-hibernation", true),
                new("enable-ultimate-performance", true),
                new("disable-mouse-acceleration", true),
                new("disable-onedrive", true),
                new("fast-shutdown", true),
            ]),
        new(
            "laptop-balanced",
            "笔记本续航均衡",
            "包含日常纯净推荐，保留休眠与快速启动，不更改电源计划、SysMain 和预取，兼顾合盖待机与开机速度。",
            [
                .. CleanDailyChanges,
                new("disable-hibernation", false),
                new("enable-fast-startup", true),
            ]),
    ];
}

public static class SystemOptimizationPlanner
{
    public static IReadOnlyList<SystemTweakPresetChange> GetRequiredChanges(
        IEnumerable<SystemTweakState> currentStates,
        IEnumerable<SystemTweakPresetChange> desiredChanges)
    {
        var states = currentStates.ToList();
        var definitions = states.ToDictionary(item => item.Definition.Id, StringComparer.OrdinalIgnoreCase);
        var desired = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var change in desiredChanges)
        {
            if (definitions.ContainsKey(change.TweakId))
            {
                desired[change.TweakId] = change.Enabled;
            }
        }

        foreach (var change in desired.ToList())
        {
            if (!change.Value || !definitions.TryGetValue(change.Key, out var state))
            {
                continue;
            }

            var exclusiveId = state.Definition.MutuallyExclusiveTweakId;
            if (!string.IsNullOrWhiteSpace(exclusiveId) && definitions.ContainsKey(exclusiveId))
            {
                desired[exclusiveId] = false;
            }
        }

        return states
            .Where(state => desired.TryGetValue(state.Definition.Id, out var enabled) && state.IsOptimized != enabled)
            .OrderBy(state => desired[state.Definition.Id])
            .Select(state => new SystemTweakPresetChange(state.Definition.Id, desired[state.Definition.Id]))
            .ToList();
    }
}

public static class SystemOptimizationMarkerPolicy
{
    public static SystemOptimizationMarkerSummary Summarize(
        IEnumerable<SystemTweakState> currentStates,
        IEnumerable<string> profileEnabledTweakIds)
    {
        var markedIds = new HashSet<string>(profileEnabledTweakIds ?? [], StringComparer.OrdinalIgnoreCase);
        var markedStates = currentStates
            .Where(state => markedIds.Contains(state.Definition.Id))
            .ToList();
        var matchedCount = markedStates.Count(state => state.IsOptimized);
        return new SystemOptimizationMarkerSummary(
            ProfileEnabledCount: markedStates.Count,
            SystemMatchedCount: matchedCount,
            PendingManualCount: markedStates.Count - matchedCount);
    }
}

public static class TrimStatusParser
{
    public static bool IsNtfsTrimEnabled(string output)
    {
        var lines = (output ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines)
        {
            var match = Regex.Match(line, @"^NTFS\s+DisableDeleteNotify\s*=\s*(\d+)", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                return match.Groups[1].Value == "0";
            }
        }

        foreach (var line in lines)
        {
            var match = Regex.Match(line, @"^DisableDeleteNotify\s*=\s*(\d+)", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                return match.Groups[1].Value == "0";
            }
        }

        return false;
    }
}

public static class PowerPlanParser
{
    private const string GuidPattern = @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}";

    public static string? FindUltimatePerformanceGuid(string output)
    {
        foreach (var line in SplitLines(output))
        {
            if (line.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase) || line.Contains("卓越性能", StringComparison.Ordinal))
            {
                return ExtractGuid(line);
            }
        }

        return null;
    }

    public static string? GetActiveSchemeGuid(string output)
    {
        string? fallback = null;
        foreach (var line in SplitLines(output))
        {
            var guid = ExtractGuid(line);
            fallback ??= guid;
            if (line.Contains('*') && guid is not null)
            {
                return guid;
            }
        }

        return fallback;
    }

    private static IEnumerable<string> SplitLines(string output) =>
        (output ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string? ExtractGuid(string line)
    {
        var match = Regex.Match(line, GuidPattern);
        return match.Success ? match.Value.ToLowerInvariant() : null;
    }
}

public static class StickyKeysFlagsParser
{
    public const int HotkeyActiveFlag = 0x00000004;

    public static bool IsPromptDisabled(string flags) => (Parse(flags) & HotkeyActiveFlag) == 0;

    public static string SetPromptDisabled(string flags, bool disabled)
    {
        var value = Parse(flags);
        value = disabled ? value & ~HotkeyActiveFlag : value | HotkeyActiveFlag;
        return value.ToString();
    }

    private static int Parse(string flags) => int.TryParse(flags, out var value) ? value : 510;
}
