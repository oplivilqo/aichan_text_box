using System.Globalization;
using Manosaba.Core.Models;

namespace Manosaba.Core.Services;

/// <summary>
/// 按原版固定字号模板生成角色名字逐字排版：
/// - 2 字：雪莉前两字 [136, 116]
/// - 3 字：雪莉 [136, 116, 76]
/// - 4 字：艾玛 [136, 76, 116, 76]
/// - 5 字：梅露露 [136, 76, 116, 76, 76]
/// 且只有第 1 个字带自定义颜色，其余字一律为白色（null）。
/// </summary>
public static class NameSegmentFormatter
{
    public static List<NameTextSegment> BuildDefaultSegments(string? fullName, string? firstCharColorHex)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return [];
        }

        var elements = SplitTextElements(fullName.Trim());
        if (elements.Count == 0)
        {
            return [];
        }

        var color = string.IsNullOrWhiteSpace(firstCharColorHex) ? null : firstCharColorHex.Trim();

        // 英文名像素级对齐：仅首字母着色，按字母长度自动匹配字号保证不超出名字框
        if (IsAsciiWord(fullName.Trim()))
        {
            var (firstSize, restSize) = elements.Count switch
            {
                <= 3 => (136f, 116f), // GPT, GLM
                4 => (136f, 104f),    // Kimi
                <= 6 => (132f, 94f),  // Gemini
                _ => (124f, 82f)      // DeepSeek
            };

            return
            [
                new NameTextSegment
                {
                    Text = elements[0],
                    FontSize = firstSize,
                    FontColorHex = color
                },
                .. (elements.Count > 1
                    ? new[]
                    {
                        new NameTextSegment
                        {
                            Text = string.Concat(elements.Skip(1)),
                            FontSize = restSize,
                            FontColorHex = null
                        }
                    }
                    : [])
            ];
        }

        float[] sizes = elements.Count switch
        {
            1 => [136f],
            2 => [136f, 116f],
            3 => [136f, 116f, 76f],
            4 => [136f, 76f, 116f, 76f],
            5 => [136f, 76f, 116f, 76f, 76f],
            _ => Enumerable.Range(0, elements.Count).Select(i => i == 0 ? 136f : 76f).ToArray()
        };

        var result = new List<NameTextSegment>(elements.Count);
        for (var i = 0; i < elements.Count; i++)
        {
            result.Add(new NameTextSegment
            {
                Text = elements[i],
                FontSize = sizes[i],
                FontColorHex = i == 0 ? color : null
            });
        }

        return result;
    }

    private static bool IsAsciiWord(string s) =>
        s.Length > 0 && s.All(c => c <= 127 && (char.IsLetterOrDigit(c) || c is '-' or '_' or ' '));

    private static List<string> SplitTextElements(string text)
    {
        var list = new List<string>();
        var e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext())
        {
            list.Add(e.GetTextElement());
        }
        return list;
    }
}
