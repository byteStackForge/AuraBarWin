namespace AuraBarWin.Core.Brightness;

public enum HotkeyConflictSeverity
{
    None = 0,
    Warning = 1,
    Conflict = 2,
}

public sealed record HotkeyConflictResult(HotkeyConflictSeverity Severity, string Message)
{
    public static readonly HotkeyConflictResult Ok = new(HotkeyConflictSeverity.None, string.Empty);
    public bool HasIssue => Severity != HotkeyConflictSeverity.None;
}

public sealed record HotkeyBindingDescriptor(
    string Id,
    string OwnerLabel,
    string Hotkey,
    bool Enabled);

public static class HotkeyConflictPolicy
{
    private static readonly HashSet<string> ReservedSystemHotkeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Ctrl+Alt+Delete",
        "Alt+Tab",
        "Alt+F4",
        "Alt+Space",
        "Win+L",
        "Win+D",
        "Win+E",
        "Win+R",
        "Win+Tab",
        "Ctrl+Shift+Esc",
        "Ctrl+C",
        "Ctrl+V",
        "Ctrl+X",
        "Ctrl+Z",
        "Ctrl+Y",
        "Ctrl+A",
        "Ctrl+S",
        "Ctrl+W",
        "Ctrl+F",
    };

    public static HotkeyConflictResult EvaluateCandidate(
        string? rawHotkey,
        string? currentRuleId,
        IEnumerable<HotkeyBindingDescriptor> existingBindings,
        string? externalSystemConflictMessage,
        bool allowNativeBrightnessKey = true)
    {
        if (string.IsNullOrWhiteSpace(rawHotkey))
        {
            return HotkeyConflictResult.Ok;
        }

        var normalized = HotkeyStringParser.Normalize(rawHotkey);
        if (HotkeyStringParser.IsNativeBrightnessKey(normalized))
        {
            if (!allowNativeBrightnessKey)
            {
                return new HotkeyConflictResult(
                    HotkeyConflictSeverity.Conflict,
                    "该功能不支持绑定键盘原生亮度键，请使用常规组合键（如 Ctrl+Alt+F9）。");
            }

            var duplicateNative = existingBindings.FirstOrDefault(b =>
                b.Enabled &&
                !string.Equals(b.Id, currentRuleId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(HotkeyStringParser.Normalize(b.Hotkey), normalized, StringComparison.OrdinalIgnoreCase));
            if (duplicateNative is not null)
            {
                return new HotkeyConflictResult(
                    HotkeyConflictSeverity.Conflict,
                    $"与应用内「{duplicateNative.OwnerLabel}」快捷键重复。");
            }

            return HotkeyConflictResult.Ok;
        }

        if (!HotkeyStringParser.TryParseCombo(normalized, out var modifiers, out var virtualKey))
        {
            return new HotkeyConflictResult(
                HotkeyConflictSeverity.Conflict,
                "快捷键格式无法识别，请点击「录制」或输入如 Ctrl+Alt+F9。");
        }

        var isFunctionKey = virtualKey is >= 0x70 and <= 0x87;
        if (modifiers == 0 && !isFunctionKey)
        {
            return new HotkeyConflictResult(
                HotkeyConflictSeverity.Conflict,
                "全局组合键需搭配 Ctrl / Alt / Shift / Win，避免拦截正常打字。");
        }

        var duplicate = existingBindings.FirstOrDefault(b =>
            b.Enabled &&
            !string.Equals(b.Id, currentRuleId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(HotkeyStringParser.Normalize(b.Hotkey), normalized, StringComparison.OrdinalIgnoreCase));
        if (duplicate is not null)
        {
            return new HotkeyConflictResult(
                HotkeyConflictSeverity.Conflict,
                $"与应用内「{duplicate.OwnerLabel}」快捷键重复。");
        }

        if (!string.IsNullOrWhiteSpace(externalSystemConflictMessage))
        {
            return new HotkeyConflictResult(
                HotkeyConflictSeverity.Conflict,
                externalSystemConflictMessage);
        }

        if (ReservedSystemHotkeys.Contains(normalized))
        {
            return new HotkeyConflictResult(
                HotkeyConflictSeverity.Warning,
                $"「{normalized}」属于系统或浏览器/编辑常用快捷键，不建议设为全局热键。");
        }

        return HotkeyConflictResult.Ok;
    }
}
