namespace AuraBarWin.Core.Brightness;

public static class HotkeyStringParser
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;

    public const string BrightnessDownKey = "BrightnessDown";
    public const string BrightnessUpKey = "BrightnessUp";

    public static bool IsNativeBrightnessKey(string? hotkey) =>
        string.Equals(hotkey?.Trim(), BrightnessDownKey, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(hotkey?.Trim(), BrightnessUpKey, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey))
        {
            return string.Empty;
        }

        var trimmed = hotkey.Trim();
        if (string.Equals(trimmed, BrightnessDownKey, StringComparison.OrdinalIgnoreCase))
        {
            return BrightnessDownKey;
        }

        if (string.Equals(trimmed, BrightnessUpKey, StringComparison.OrdinalIgnoreCase))
        {
            return BrightnessUpKey;
        }

        if (!TryParseCombo(trimmed, out var modifiers, out var virtualKey))
        {
            return trimmed;
        }

        var parts = new List<string>(4);
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(FormatVirtualKey(virtualKey));
        return string.Join("+", parts);
    }

    public static bool TryParseCombo(string? hotkey, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(hotkey) || IsNativeBrightnessKey(hotkey))
        {
            return false;
        }

        var tokens = hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            return false;
        }

        foreach (var rawToken in tokens)
        {
            var token = rawToken.Trim();
            if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModControl;
                continue;
            }

            if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModAlt;
                continue;
            }

            if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModShift;
                continue;
            }

            if (token.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("Super", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("Meta", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModWin;
                continue;
            }

            if (!TryParseVirtualKey(token, out var parsedVk))
            {
                return false;
            }

            virtualKey = parsedVk;
        }

        return virtualKey != 0;
    }

    public static string FormatDisplayLabel(string? hotkey)
    {
        if (string.Equals(hotkey, BrightnessDownKey, StringComparison.OrdinalIgnoreCase))
        {
            return "原生亮度减（Fn+F1 / BrightnessDown）";
        }

        if (string.Equals(hotkey, BrightnessUpKey, StringComparison.OrdinalIgnoreCase))
        {
            return "原生亮度加（Fn+F2 / BrightnessUp）";
        }

        return string.IsNullOrWhiteSpace(hotkey) ? "未设置" : hotkey;
    }

    public static bool TryParseVirtualKey(string token, out uint vk)
    {
        vk = 0;
        if (token.Length == 1)
        {
            var ch = char.ToUpperInvariant(token[0]);
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                vk = ch;
                return true;
            }
        }

        if (token.StartsWith("F", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(token[1..], out var fNum) &&
            fNum is >= 1 and <= 24)
        {
            vk = (uint)(0x6F + fNum);
            return true;
        }

        vk = token.ToUpperInvariant() switch
        {
            "PAGEUP" or "PRIOR" or "PGUP" => 0x21,
            "PAGEDOWN" or "NEXT" or "PGDN" => 0x22,
            "END" => 0x23,
            "HOME" => 0x24,
            "LEFT" => 0x25,
            "UP" => 0x26,
            "RIGHT" => 0x27,
            "DOWN" => 0x28,
            "INSERT" => 0x2D,
            "DELETE" => 0x2E,
            "SPACE" => 0x20,
            "TAB" => 0x09,
            "ENTER" or "RETURN" => 0x0D,
            "ESC" or "ESCAPE" => 0x1B,
            "PLUS" or "ADD" or "OEMPLUS" or "=" => 0xBB,
            "MINUS" or "SUBTRACT" or "OEMMINUS" or "-" => 0xBD,
            "NUMPAD0" => 0x60,
            "NUMPAD1" => 0x61,
            "NUMPAD2" => 0x62,
            "NUMPAD3" => 0x63,
            "NUMPAD4" => 0x64,
            "NUMPAD5" => 0x65,
            "NUMPAD6" => 0x66,
            "NUMPAD7" => 0x67,
            "NUMPAD8" => 0x68,
            "NUMPAD9" => 0x69,
            _ => 0,
        };
        return vk != 0;
    }

    public static string FormatVirtualKey(uint vk)
    {
        if (vk is >= 'A' and <= 'Z' or >= '0' and <= '9')
        {
            return ((char)vk).ToString();
        }

        if (vk is >= 0x70 and <= 0x87)
        {
            return $"F{vk - 0x6F}";
        }

        return vk switch
        {
            0x21 => "PageUp",
            0x22 => "PageDown",
            0x23 => "End",
            0x24 => "Home",
            0x25 => "Left",
            0x26 => "Up",
            0x27 => "Right",
            0x28 => "Down",
            0x2D => "Insert",
            0x2E => "Delete",
            0x20 => "Space",
            0x09 => "Tab",
            0x0D => "Enter",
            0x1B => "Escape",
            0xBB => "Plus",
            0xBD => "Minus",
            >= 0x60 and <= 0x69 => $"NumPad{vk - 0x60}",
            _ => $"Key0x{vk:X2}",
        };
    }
}
