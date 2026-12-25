using System.Globalization;

namespace Manosaba.Core.Services;

public sealed record DialogueSplitResult(
    IReadOnlyList<string> Segments,
    bool ExceededMaxBubbles);

/// <summary>
/// 0ms 本地 Galgame 对话框智能分句器：
/// 确保每段在 152px 字号下稳稳落在 3 行（约 42 等效汉字）内不缩字，
/// 优先级：显式空行(\n\n) -> 换行符(\n) -> 强句尾标点(。！？!?…) -> 弱停顿标点(，、；,;：) -> 硬切，
/// 且全程保护 [强调] / 【强调】 / 「强调」 括号不被从中间劈开。
/// </summary>
public static class DialogueTextSplitter
{
    public const double DefaultMaxUnitsPerBubble = 42.0;
    public const double UnitsPerLine = 14.0;
    public const int DefaultMaxLinesPerBubble = 3;
    public const int DefaultMaxBubbles = 4;

    public static DialogueSplitResult Split(
        string? rawText,
        double maxUnitsPerBubble = DefaultMaxUnitsPerBubble,
        int maxLinesPerBubble = DefaultMaxLinesPerBubble,
        int maxBubbles = DefaultMaxBubbles)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return new DialogueSplitResult([], false);
        }

        var normalized = rawText.Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return new DialogueSplitResult([], false);
        }

        // 1. 先按显式空行（\n\n 及以上）切成独立对话段
        var paragraphs = SplitByBlankLines(normalized);
        var result = new List<string>();

        foreach (var para in paragraphs)
        {
            // 多行框线字符画（Box-Drawing Art）整块保留相对缩进，绝不从中间劈开或删掉首行空格
            if (IsBoxArtBlock(para))
            {
                result.Add(DedentCommonSpaces(para));
                if (result.Count > maxBubbles)
                {
                    return new DialogueSplitResult(result, true);
                }
                continue;
            }

            var remaining = para.Trim();
            while (!string.IsNullOrEmpty(remaining))
            {
                if (FitsSingleBubble(remaining, maxUnitsPerBubble, maxLinesPerBubble))
                {
                    result.Add(remaining);
                    break;
                }

                var cutIdx = FindBestSplitIndex(remaining, maxUnitsPerBubble, maxLinesPerBubble);
                var head = remaining[..cutIdx].TrimEnd();
                if (!string.IsNullOrEmpty(head))
                {
                    result.Add(head);
                }

                remaining = remaining[cutIdx..].TrimStart(' ', '\t', '\n');

                if (result.Count > maxBubbles)
                {
                    return new DialogueSplitResult(result, true);
                }
            }

            if (result.Count > maxBubbles)
            {
                return new DialogueSplitResult(result, true);
            }
        }

        return new DialogueSplitResult(result, result.Count > maxBubbles);
    }

    private static List<string> SplitByBlankLines(string text)
    {
        var list = new List<string>();
        var lines = text.Split('\n');
        var buf = new List<string>();

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (buf.Count > 0)
                {
                    list.Add(string.Join("\n", buf));
                    buf.Clear();
                }
            }
            else
            {
                buf.Add(line.TrimEnd());
            }
        }

        if (buf.Count > 0)
        {
            list.Add(string.Join("\n", buf));
        }

        return list;
    }

    public static bool IsBoxArtBlock(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains('\n')) return false;
        var hasBoxDrawing = false;
        foreach (var ch in text)
        {
            if (ch is >= '\u2500' and <= '\u257F')
            {
                hasBoxDrawing = true;
                break;
            }
        }
        return hasBoxDrawing;
    }

    private static string DedentCommonSpaces(string block)
    {
        var lines = block.Split('\n');
        var minLead = int.MaxValue;
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var lead = 0;
            while (lead < line.Length && line[lead] == ' ') lead++;
            if (lead < minLead) minLead = lead;
        }
        if (minLead <= 0 || minLead == int.MaxValue) return block;
        return string.Join("\n", lines.Select(l => l.Length >= minLead ? l[minLead..] : l));
    }

    public static bool FitsSingleBubble(string text, double maxUnits, int maxLines)
    {
        var totalUnits = 0.0;
        var lines = 1;
        var curLineUnits = 0.0;

        foreach (var ch in text)
        {
            if (ch == '\n')
            {
                lines++;
                curLineUnits = 0.0;
                if (lines > maxLines) return false;
                continue;
            }

            var w = GetCharUnits(ch);
            totalUnits += w;
            if (totalUnits > maxUnits) return false;

            if (curLineUnits > 0 && curLineUnits + w > UnitsPerLine)
            {
                lines++;
                curLineUnits = w;
                if (lines > maxLines) return false;
            }
            else
            {
                curLineUnits += w;
            }
        }

        return true;
    }

    private static int FindBestSplitIndex(string text, double maxUnits, int maxLines)
    {
        // 找到第一个超出单泡容量（maxUnits 或 maxLines）的字符边界 limit（exclusive）
        var totalUnits = 0.0;
        var lines = 1;
        var curLineUnits = 0.0;
        var limit = text.Length;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '\n')
            {
                lines++;
                curLineUnits = 0.0;
                if (lines > maxLines)
                {
                    limit = i + 1; // 包含这个换行符在内，可以在此处切断
                    break;
                }
                continue;
            }

            var w = GetCharUnits(ch);
            if (totalUnits + w > maxUnits)
            {
                limit = i;
                break;
            }

            totalUnits += w;
            if (curLineUnits > 0 && curLineUnits + w > UnitsPerLine)
            {
                lines++;
                curLineUnits = w;
                if (lines > maxLines)
                {
                    limit = i;
                    break;
                }
            }
            else
            {
                curLineUnits += w;
            }
        }

        limit = Math.Clamp(limit, 1, text.Length);

        // 括号保护：记录每个位置是否位于未闭合的 [ ] / 【 】 / 「 」 内
        var bracketStartAt = BuildBracketStartMap(text);

        // 最小保留阈值，避免切出只有 1~2 个字的碎片
        var minCut = Math.Min(limit, 4);

        // 优先级 1：换行符 \n（最高优先级强分界）
        for (var i = limit - 1; i >= minCut; i--)
        {
            if (text[i] == '\n' && bracketStartAt[i] < 0)
            {
                return i + 1;
            }
        }

        // 优先级 2：强句尾标点（。！？!?… 及紧跟闭合引号）
        for (var i = limit - 1; i >= minCut; i--)
        {
            if (IsStrongSentenceEnd(text[i]) && bracketStartAt[i] < 0)
            {
                var end = i + 1;
                while (end < limit && IsClosingQuote(text[end]))
                {
                    end++;
                }
                return end;
            }
        }

        // 优先级 3：弱停顿标点（，、；,;：）
        for (var i = limit - 1; i >= minCut; i--)
        {
            if (IsWeakPause(text[i]) && bracketStartAt[i] < 0)
            {
                return i + 1;
            }
        }

        // 优先级 4：硬切时若落入 [强调] 括号内部，回退到左括号之前，防止劈开括号
        if (limit < text.Length && bracketStartAt[limit] > 0)
        {
            var openIdx = bracketStartAt[limit];
            if (openIdx >= minCut)
            {
                return openIdx;
            }
        }

        // 防止劈开代理对（Emoji）
        if (limit < text.Length && char.IsLowSurrogate(text[limit]) && limit > 1)
        {
            limit--;
        }

        return Math.Max(1, limit);
    }

    private static int[] BuildBracketStartMap(string text)
    {
        var map = new int[text.Length];
        var openIdx = -1;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch is '[' or '【' or '「' && openIdx < 0)
            {
                openIdx = i;
                map[i] = openIdx;
            }
            else if (ch is ']' or '】' or '」' && openIdx >= 0)
            {
                map[i] = -1; // 闭合括号本身之后可安全切分
                openIdx = -1;
            }
            else
            {
                map[i] = openIdx;
            }
        }
        return map;
    }

    public static double GetCharUnits(char ch)
    {
        if (char.IsHighSurrogate(ch)) return 1.0;
        if (char.IsLowSurrogate(ch)) return 0.0;
        // ASCII 字符与半角标点按 0.55 等效宽度，汉字/全角按 1.0
        if (ch <= 0x007F) return 0.55;
        return 1.0;
    }

    private static bool IsStrongSentenceEnd(char ch) =>
        ch is '。' or '！' or '？' or '!' or '?' or '…' or '～';

    private static bool IsClosingQuote(char ch) =>
        ch is '”' or '’' or '」' or '』' or '】' or ']' or ')' or '）' or '"';

    private static bool IsWeakPause(char ch) =>
        ch is '，' or '、' or '；' or '：' or ',' or ';' or ':';
}
