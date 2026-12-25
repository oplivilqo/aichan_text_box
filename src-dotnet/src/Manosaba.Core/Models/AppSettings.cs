namespace Manosaba.Core.Models;

public sealed class AppSettings
{
    public bool GlobalEnabled { get; set; } = true;

    /// <summary>
    /// 背景轮换默认关闭（按用户新需求）
    /// </summary>
    public bool BackgroundRotationEnabled { get; set; } = false;

    public bool ExpressionRotationEnabled { get; set; } = true;

    public bool MergeBatchImages { get; set; } = false;

    public bool SentimentMatchingEnabled { get; set; } = false;

    /// <summary>
    /// 桌面端首次手动开启 AI 情绪分析时的延迟警告是否已确认（插件/Bot 接口调用不受此弹窗限制）
    /// </summary>
    public bool AiSentimentWarningAcknowledged { get; set; } = false;

    /// <summary>
    /// 原版双开关：自动粘贴图片 / 自动回车发送
    /// </summary>
    public bool AutoPasteImage { get; set; } = true;

    public bool AutoSendEnter { get; set; } = true;

    /// <summary>
    /// 原版 3 种剪切模式：全选剪切 / 选中剪切 / 整行剪切
    /// </summary>
    public string CutMode { get; set; } = "全选剪切";

    /// <summary>
    /// 原版像素削减压缩设置（默认开启 40%）
    /// </summary>
    public bool PixelReductionEnabled { get; set; } = true;

    public int PixelReductionRatio { get; set; } = 40;

    /// <summary>
    /// 统一输出压缩与等比分辨率设置（长宽比固定跟随画布，仅同比缩放）
    /// </summary>
    public string OutputFormat { get; set; } = "jpeg";

    public int OutputQuality { get; set; } = 85;

    public int OutputWidth { get; set; } = 959;

    public bool WhitelistEnabled { get; set; } = true;

    public List<string> ProcessWhitelist { get; set; } =
    [
        "TIM.exe",
        "QQ.exe",
        "WeChat.exe",
        "WeChatApp.exe",
        "Weixin.exe"
    ];

    public Dictionary<string, string> QuickCharacters { get; set; } = new()
    {
        ["character_1"] = "claude",
        ["character_2"] = "deepseek",
        ["character_3"] = "gemini",
        ["character_4"] = "gpt",
        ["character_5"] = "kimi",
        ["character_6"] = "qwen"
    };

    /// <summary>
    /// 1:1 保留原版 config.py 默认 Windows 快捷键映射
    /// </summary>
    public Dictionary<string, string> Keymap { get; set; } = new()
    {
        ["start_generate"] = "<ctrl>+e",
        ["next_character"] = "<ctrl>+<shift>+l",
        ["prev_character"] = "<ctrl>+<shift>+j",
        ["next_emotion"] = "<ctrl>+<shift>+o",
        ["prev_emotion"] = "<ctrl>+<shift>+u",
        ["next_background"] = "<ctrl>+<shift>+k",
        ["prev_background"] = "<ctrl>+<shift>+i",
        ["toggle_listener"] = "<ctrl>+<alt>+p",
        ["character_1"] = "<ctrl>+1",
        ["character_2"] = "<ctrl>+2",
        ["character_3"] = "<ctrl>+3",
        ["character_4"] = "<ctrl>+4",
        ["character_5"] = "<ctrl>+5",
        ["character_6"] = "<ctrl>+6"
    };

    public string SelectedCharacterId { get; set; } = "gemini";

    public int SelectedBackgroundIndex { get; set; } = 0;

    public int SelectedExpressionIndex { get; set; } = 0;

    public string SelectedEmotionFilter { get; set; } = "全部";

    public string SelectedStyleName { get; set; } = "default";

    /// <summary>
    /// 默认字号（按用户要求设为 152，长文本渲染时会自动缩小防溢出）
    /// </summary>
    public float FontSize { get; set; } = 152f;

    public bool UseSolidBackground { get; set; } = false;

    public string SolidBackgroundHex { get; set; } = "#1E1F29";

    public string AspectRatio { get; set; } = "3:1";

    public AiProviderSettings Ai { get; set; } = new();
}

public sealed class AiProviderSettings
{
    public string BaseUrl { get; set; } = "http://localhost:11434/v1";

    public string ApiKey { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 15;
}
