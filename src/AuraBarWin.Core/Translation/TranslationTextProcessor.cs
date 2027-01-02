using System.Text;
using System.Text.RegularExpressions;

namespace AuraBarWin.Core.Translation;

public static partial class TranslationTextProcessor
{
    public static string PreprocessInput(string? rawText, bool replaceNewlinesWithSpace, bool stripCodeComments)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return string.Empty;
        }

        var text = rawText.Replace("\r\n", "\n").Replace('\r', '\n');
        if (stripCodeComments)
        {
            var lines = text.Split('\n');
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index].Trim();
                line = CommentPrefixRegex().Replace(line, string.Empty).Trim();
                if (line.EndsWith("*/", StringComparison.Ordinal))
                {
                    line = line[..^2].Trim();
                }

                lines[index] = line;
            }

            text = string.Join("\n", lines.Where(line => !string.IsNullOrWhiteSpace(line)));
        }

        if (replaceNewlinesWithSpace)
        {
            text = Regex.Replace(text, @"\s*\n+\s*", " ");
        }

        return text.Trim();
    }

    public static string DetectLanguage(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "en";
        }

        var cjkCount = 0;
        var kanaCount = 0;
        var hangulCount = 0;
        var cyrillicCount = 0;
        var latinCount = 0;

        foreach (var ch in text)
        {
            if (ch is >= '\u3040' and <= '\u30FF')
            {
                kanaCount++;
            }
            else if (ch is >= '\uAC00' and <= '\uD7AF')
            {
                hangulCount++;
            }
            else if (ch is >= '\u4E00' and <= '\u9FFF')
            {
                cjkCount++;
            }
            else if (ch is >= '\u0400' and <= '\u04FF')
            {
                cyrillicCount++;
            }
            else if (ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z'))
            {
                latinCount++;
            }
        }

        if (kanaCount >= 2)
        {
            return "ja";
        }

        if (hangulCount >= 2)
        {
            return "ko";
        }

        if (cyrillicCount >= 3 && cyrillicCount > latinCount)
        {
            return "ru";
        }

        if (cjkCount > 0 && cjkCount * 3 >= latinCount)
        {
            return "zh-Hans";
        }

        return "en";
    }

    public static (string SourceCode, string TargetCode) ResolveLanguagePair(
        string text,
        string requestedFrom,
        string requestedTo,
        string primaryLanguage = "zh-Hans",
        string secondaryLanguage = "en")
    {
        var detected = DetectLanguage(text);
        var source = string.IsNullOrWhiteSpace(requestedFrom) || requestedFrom.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? detected
            : requestedFrom;

        string target;
        if (string.IsNullOrWhiteSpace(requestedTo) || requestedTo.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            var isSourcePrimary = source.Equals(primaryLanguage, StringComparison.OrdinalIgnoreCase) ||
                                  (source.StartsWith("zh", StringComparison.OrdinalIgnoreCase) && primaryLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
            target = isSourcePrimary ? secondaryLanguage : primaryLanguage;
        }
        else
        {
            target = requestedTo;
        }

        return (source, target);
    }

    public static bool IsLikelyEnglish(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var latin = 0;
        var cjk = 0;
        foreach (var ch in text)
        {
            if (ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z'))
            {
                latin++;
            }
            else if (ch is >= '\u4E00' and <= '\u9FFF')
            {
                cjk++;
            }
        }

        return latin >= 2 && cjk == 0;
    }

    public static string ToCamelCase(string? text)
    {
        var words = ExtractIdentifierWords(text);
        if (words.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        builder.Append(words[0].ToLowerInvariant());
        for (var index = 1; index < words.Count; index++)
        {
            builder.Append(Capitalize(words[index]));
        }

        return builder.ToString();
    }

    public static string ToPascalCase(string? text)
    {
        var words = ExtractIdentifierWords(text);
        if (words.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var word in words)
        {
            builder.Append(Capitalize(word));
        }

        return builder.ToString();
    }

    public static string ToSnakeCase(string? text)
    {
        var words = ExtractIdentifierWords(text);
        return words.Count == 0
            ? string.Empty
            : string.Join("_", words.Select(word => word.ToLowerInvariant()));
    }

    public static string FormatOcrLines(IReadOnlyList<string> lines, OcrTypesettingMode mode)
    {
        var cleanLines = lines
            .Select(line => (line ?? string.Empty).Trim())
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();
        if (cleanLines.Count == 0)
        {
            return string.Empty;
        }

        if (mode == OcrTypesettingMode.PreserveLineBreaks)
        {
            return string.Join(Environment.NewLine, cleanLines);
        }

        if (mode == OcrTypesettingMode.SingleLine)
        {
            return JoinLinesSmart(cleanLines, forceSingleParagraph: true);
        }

        return JoinLinesSmart(cleanLines, forceSingleParagraph: false);
    }

    private static string JoinLinesSmart(IReadOnlyList<string> lines, bool forceSingleParagraph)
    {
        var builder = new StringBuilder();
        for (var index = 0; index < lines.Count; index++)
        {
            var current = lines[index];
            if (index == 0)
            {
                builder.Append(current);
                continue;
            }

            var prev = lines[index - 1];
            var endsSentence = prev.EndsWith('。') || prev.EndsWith('.') || prev.EndsWith('!') ||
                               prev.EndsWith('！') || prev.EndsWith('?') || prev.EndsWith('？') ||
                               prev.EndsWith(':') || prev.EndsWith('：');
            if (!forceSingleParagraph && endsSentence)
            {
                builder.AppendLine();
                builder.Append(current);
            }
            else
            {
                var prevLast = prev[^1];
                var currFirst = current[0];
                var needsSpace = IsAsciiWordChar(prevLast) && IsAsciiWordChar(currFirst);
                if (needsSpace)
                {
                    builder.Append(' ');
                }

                builder.Append(current);
            }
        }

        return builder.ToString();
    }

    private static bool IsAsciiWordChar(char ch) =>
        ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9');

    private static List<string> ExtractIdentifierWords(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var matches = WordTokenRegex().Matches(text);
        var words = new List<string>(matches.Count);
        foreach (Match match in matches)
        {
            if (!string.IsNullOrWhiteSpace(match.Value))
            {
                words.Add(match.Value);
            }
        }

        return words;
    }

    private static string Capitalize(string word)
    {
        if (string.IsNullOrEmpty(word))
        {
            return string.Empty;
        }

        if (word.Length == 1)
        {
            return word.ToUpperInvariant();
        }

        return char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant();
    }

    [GeneratedRegex(@"^(?://+|#+|/\*+|\*+|--+)\s*")]
    private static partial Regex CommentPrefixRegex();

    [GeneratedRegex(@"[A-Z]+(?=[A-Z][a-z]|\b)|[A-Z]?[a-z]+|[0-9]+")]
    private static partial Regex WordTokenRegex();
}
