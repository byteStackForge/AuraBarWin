using System.Globalization;

namespace AuraBarWin.Core.Brightness;

public sealed record ParsedVcpCapabilities(
    IReadOnlyList<byte> SupportedVcpCodes,
    IReadOnlyList<DisplayInputSourceOption> InputSources);

public static class VcpCapabilitiesParser
{
    public static readonly IReadOnlyDictionary<byte, string> KnownVcpCodeNames =
        new Dictionary<byte, string>
        {
            [0x10] = "亮度（Luminance）",
            [0x12] = "对比度（Contrast）",
            [0x13] = "背光控制（Backlight）",
            [0x14] = "预设色温（Color Preset）",
            [0x16] = "红色增益",
            [0x18] = "绿色增益",
            [0x1A] = "蓝色增益",
            [0x60] = "输入源（Input Source）",
            [0x62] = "显示器音量（Audio Volume）",
            [0x6B] = "背光白平衡（Backlight Level）",
            [0x8D] = "音频静音",
            [0xD6] = "电源模式（Power Mode）",
            [0xDC] = "显示模式（Display Mode）",
        };

    public static readonly IReadOnlyDictionary<byte, string> KnownInputSourceNames =
        new Dictionary<byte, string>
        {
            [0x01] = "VGA-1",
            [0x02] = "VGA-2",
            [0x03] = "DVI-1",
            [0x04] = "DVI-2",
            [0x0F] = "DisplayPort-1",
            [0x10] = "DisplayPort-2",
            [0x11] = "HDMI-1",
            [0x12] = "HDMI-2",
            [0x13] = "HDMI-3",
            [0x14] = "HDMI-4",
            [0x19] = "DisplayPort-3",
            [0x1A] = "USB-C / Thunderbolt",
            [0x1B] = "USB-C",
        };

    public static ParsedVcpCapabilities Parse(string? capabilitiesString)
    {
        if (string.IsNullOrWhiteSpace(capabilitiesString))
        {
            return new ParsedVcpCapabilities([], DefaultInputSources());
        }

        var vcpBody = ExtractSection(capabilitiesString, "vcp");
        if (string.IsNullOrWhiteSpace(vcpBody))
        {
            return new ParsedVcpCapabilities([], DefaultInputSources());
        }

        var codes = new List<byte>();
        var seenCodes = new HashSet<byte>();
        var inputValues = new List<byte>();
        var index = 0;
        while (index < vcpBody.Length)
        {
            while (index < vcpBody.Length && char.IsWhiteSpace(vcpBody[index]))
            {
                index++;
            }

            if (index >= vcpBody.Length)
            {
                break;
            }

            if (vcpBody[index] == '(')
            {
                SkipParenthesized(vcpBody, ref index);
                continue;
            }

            var tokenStart = index;
            while (index < vcpBody.Length && !char.IsWhiteSpace(vcpBody[index]) && vcpBody[index] != '(' && vcpBody[index] != ')')
            {
                index++;
            }

            var token = vcpBody[tokenStart..index];
            if (!byte.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
            {
                continue;
            }

            if (seenCodes.Add(code))
            {
                codes.Add(code);
            }

            while (index < vcpBody.Length && char.IsWhiteSpace(vcpBody[index]))
            {
                index++;
            }

            if (index < vcpBody.Length && vcpBody[index] == '(')
            {
                var inner = ReadParenthesized(vcpBody, ref index);
                if (code == 0x60)
                {
                    foreach (var part in inner.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (byte.TryParse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var val) &&
                            !inputValues.Contains(val))
                        {
                            inputValues.Add(val);
                        }
                    }
                }
            }
        }

        var inputs = inputValues.Count > 0
            ? inputValues.Select(v => new DisplayInputSourceOption(v, ResolveInputSourceLabel(v))).ToList()
            : DefaultInputSources();

        return new ParsedVcpCapabilities(codes, inputs);
    }

    public static string ResolveInputSourceLabel(byte vcpValue) =>
        KnownInputSourceNames.TryGetValue(vcpValue, out var name) ? name : $"输入 0x{vcpValue:X2}";

    public static string ResolveVcpCodeLabel(byte vcpCode) =>
        KnownVcpCodeNames.TryGetValue(vcpCode, out var name) ? $"0x{vcpCode:X2} · {name}" : $"0x{vcpCode:X2}";

    public static List<DisplayInputSourceOption> DefaultInputSources() =>
    [
        new DisplayInputSourceOption(0x0F, "DisplayPort-1"),
        new DisplayInputSourceOption(0x11, "HDMI-1"),
        new DisplayInputSourceOption(0x12, "HDMI-2"),
    ];

    private static string? ExtractSection(string source, string sectionName)
    {
        var marker = sectionName + "(";
        var start = source.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return null;
        }

        var openIndex = start + sectionName.Length;
        return ReadParenthesized(source, ref openIndex);
    }

    private static string ReadParenthesized(string text, ref int index)
    {
        if (index >= text.Length || text[index] != '(')
        {
            return string.Empty;
        }

        var depth = 0;
        var contentStart = index + 1;
        while (index < text.Length)
        {
            if (text[index] == '(')
            {
                depth++;
            }
            else if (text[index] == ')')
            {
                depth--;
                if (depth == 0)
                {
                    var result = text[contentStart..index];
                    index++;
                    return result;
                }
            }

            index++;
        }

        return text[contentStart..];
    }

    private static void SkipParenthesized(string text, ref int index) => _ = ReadParenthesized(text, ref index);
}
