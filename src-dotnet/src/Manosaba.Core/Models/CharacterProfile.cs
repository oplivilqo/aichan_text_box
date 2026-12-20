namespace Manosaba.Core.Models;

public static class EmotionLabels
{
    public static readonly IReadOnlyList<string> Default =
    [
        "平静", "开心", "喜爱", "惊讶", "困惑", "无语", "悲伤", "喜悦", "愤怒", "恐惧"
    ];
}

public sealed class CropRect
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }

    public bool IsValid => Width > 0 && Height > 0;
}

public sealed class ExpressionEntry
{
    public int Index { get; set; }

    public string ImagePath { get; set; } = string.Empty;

    /// <summary>
    /// 可选情绪标签，默认不选（null）
    /// </summary>
    public string? EmotionTag { get; set; }
}

public sealed class NameTextSegment
{
    public string Text { get; set; } = string.Empty;

    public float FontSize { get; set; } = 92f;

    public string? FontColorHex { get; set; }

    /// <summary>
    /// 可选单字/分段多色渐变（2~4 个 #RRGGBB）
    /// </summary>
    public List<string>? FontColorsHex { get; set; }

    /// <summary>
    /// 渐变方向：vertical / horizontal / diagonal
    /// </summary>
    public string GradientDirection { get; set; } = "diagonal";
}

public sealed class CharacterProfile
{
    public string Id { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string FolderPath { get; set; } = string.Empty;

    public string FontName { get; set; } = "font3";

    /// <summary>
    /// 可选名字/强调字色（如 "#FD91AF"），默认不选（null）
    /// </summary>
    public string? NameColorHex { get; set; }

    /// <summary>
    /// 可选多色交替强调色（如 Gemini 异瞳红黄相间 ["#E05A8A", "#F5CA6E"]）
    /// </summary>
    public List<string>? AccentColorsHex { get; set; }

    /// <summary>
    /// 可选角色专属名字框 / 文本框文件名（位于 assets/shader/，未配置时默认使用原版）
    /// </summary>
    public string? NameboxOverlay { get; set; }

    public string? TextboxOverlay { get; set; }

    /// <summary>
    /// 兼容原 meta.yml 的逐字名字排版配置（不改动原参数）
    /// </summary>
    public List<NameTextSegment> NameSegments { get; set; } = [];

    public float OffsetX { get; set; } = 0f;

    public float OffsetY { get; set; } = 0f;

    public float ScaleX { get; set; } = 1.0f;

    public float ScaleY { get; set; } = 1.0f;

    public CropRect? Crop { get; set; }

    public List<ExpressionEntry> Expressions { get; set; } = [];

    /// <summary>
    /// 仅当差分多于 1 张且至少绑定了一个情绪标签时，才允许启用情绪匹配
    /// </summary>
    public bool SupportsSentimentMatching =>
        Expressions.Count > 1 && Expressions.Any(e => !string.IsNullOrWhiteSpace(e.EmotionTag));
}

public sealed class RenderRequest
{
    public int CanvasWidth { get; set; } = 2560;

    public int CanvasHeight { get; set; } = 854;

    public StyleDefinition? Style { get; set; }

    public string? AssetsRoot { get; set; }

    public string? EmojiDirectory { get; set; }

    public bool UseSolidBackground { get; set; }

    public string SolidBackgroundHex { get; set; } = "#1E1F29";

    public string? BackgroundPath { get; set; }

    public string? TextboxOverlayPath { get; set; }

    public string? NameboxOverlayPath { get; set; }

    public CharacterProfile? Character { get; set; }

    public ExpressionEntry? Expression { get; set; }

    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// 剪贴板图文混合粘贴时的附加图片字节（PNG/BMP/JPG 等 Skia 可解码格式）
    /// </summary>
    public byte[]? PastedImageBytes { get; set; }

    public string? FontPath { get; set; }

    public float FontSize { get; set; } = 152f;

    public string DefaultAccentColorHex { get; set; } = "#EF4F54";

    /// <summary>
    /// 多强调色（如 Gemini 红/黄/紫/蓝）按括号段轮换时的起始颜色索引（默认每次启动从 0 开始）
    /// </summary>
    public int AccentColorStartIndex { get; set; }
}
