using System.Net;
using System.Text.RegularExpressions;

namespace Manosaba.Core.Services;

/// <summary>
/// 剪贴板图文文本清洗器：
/// - 纯图：返回空字符串（由发送流程直接原样发出）
/// - 图文混合 / 文图文：忽略图片本身，将 &lt;img&gt; 位置与对象替换符 (\uFFFC) 自动转为换行符 \n
/// </summary>
public static partial class ClipboardTextNormalizer
{
    public static string Normalize(string? plainText, string? htmlFragment)
    {
        if (!string.IsNullOrWhiteSpace(htmlFragment) && ImgTagRegex().IsMatch(htmlFragment))
        {
            var fromHtml = ExtractTextFromHtmlReplacingImages(htmlFragment);
            if (!string.IsNullOrWhiteSpace(fromHtml))
            {
                return fromHtml;
            }
        }

        if (string.IsNullOrEmpty(plainText))
        {
            return string.Empty;
        }

        var replaced = plainText
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Replace("\uFFFC", "\n");

        return CollapseLines(replaced);
    }

    public static string ExtractTextFromHtmlReplacingImages(string html)
    {
        var fragMatch = FragmentRegex().Match(html);
        var content = fragMatch.Success ? fragMatch.Groups[1].Value : html;

        content = ScriptStyleRegex().Replace(content, string.Empty);
        content = ImgTagRegex().Replace(content, "\n");
        content = BlockBreakRegex().Replace(content, "\n");
        content = AnyTagRegex().Replace(content, string.Empty);
        content = WebUtility.HtmlDecode(content).Replace('\u00A0', ' ').Replace("\uFFFC", "\n");

        return CollapseLines(content);
    }

    private static string CollapseLines(string input)
    {
        var lines = input.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0);
        return string.Join("\n", lines);
    }

    [GeneratedRegex(@"<!--StartFragment-->([\s\S]*?)<!--EndFragment-->", RegexOptions.IgnoreCase)]
    private static partial Regex FragmentRegex();

    [GeneratedRegex(@"<(script|style)\b[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptStyleRegex();

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ImgTagRegex();

    [GeneratedRegex(@"<br\s*/?>|</p>|</div>|</li>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockBreakRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex AnyTagRegex();
}
