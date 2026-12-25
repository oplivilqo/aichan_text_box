using System.Text.Json;
using Manosaba.Core.Contracts;

namespace Manosaba.Core.Services;

/// <summary>
/// 无网络/UI 依赖的插件指令路由器：
/// 支持开启/关闭、情绪判断开关、背景/表情轮换开关、切换第 N 张背景、切换角色/表情、查询状态。
/// 未来接入 AstrBot 时，只需把收到的指令 JSON 转交给 ExecuteAsync 即可。
/// </summary>
public sealed class CommandRouter : IAppCommandRouter
{
    private readonly AppController _controller;

    public CommandRouter(AppController controller)
    {
        _controller = controller;
    }

    public Task<PluginCommandResult> ExecuteAsync(PluginCommandRequest request, CancellationToken ct = default)
    {
        var action = request.Action?.Trim().ToLowerInvariant() ?? string.Empty;
        var p = request.Params;

        PluginCommandResult result = action switch
        {
            "set_enabled" => HandleBool(p, "enabled", v => _controller.SetGlobalEnabled(v), "总开关"),
            "set_sentiment" => HandleBool(p, "enabled", v => _controller.SetSentimentMatching(v), "AI 情绪判断"),
            "configure_ai" => HandleConfigureAi(p),
            "configure_compression" => HandleConfigureCompression(p),
            "set_bg_rotation" => HandleBool(p, "enabled", v => _controller.SetBackgroundRotation(v), "背景轮换"),
            "set_expr_rotation" => HandleBool(p, "enabled", v => _controller.SetExpressionRotation(v), "表情轮换"),
            "set_merge_batch" => HandleBool(p, "enabled", v => _controller.SetMergeBatchImages(v), "多段拼图"),
            "set_background" => HandleSetBackground(p),
            "set_character" => HandleSetCharacter(p),
            "set_expression" => HandleSetExpression(p),
            "get_status" => HandleGetStatus(),
            _ => new PluginCommandResult(false, $"未知指令: {request.Action}")
        };

        return Task.FromResult(result);
    }

    private static PluginCommandResult HandleBool(
        Dictionary<string, JsonElement>? p,
        string key,
        Action<bool> setter,
        string label)
    {
        if (!TryGetBool(p, key, out var value))
        {
            return new PluginCommandResult(false, $"缺少布尔参数: {key}");
        }

        setter(value);
        return new PluginCommandResult(true, $"{label}已{(value ? "开启" : "关闭")}", new { enabled = value });
    }

    private PluginCommandResult HandleSetBackground(Dictionary<string, JsonElement>? p)
    {
        // 支持 1-based（人类口语“切第3张背景”）和 0-based index
        if (TryGetInt(p, "number", out var oneBased))
        {
            var idx = oneBased - 1;
            return _controller.SelectBackground(idx)
                ? new PluginCommandResult(true, $"已切换到第 {oneBased} 张背景", new { index = idx, number = oneBased })
                : new PluginCommandResult(false, $"背景序号超出范围: {oneBased}（共 {_controller.Backgrounds.Count} 张）");
        }

        if (TryGetInt(p, "index", out var zeroBased))
        {
            return _controller.SelectBackground(zeroBased)
                ? new PluginCommandResult(true, $"已切换到第 {zeroBased + 1} 张背景", new { index = zeroBased, number = zeroBased + 1 })
                : new PluginCommandResult(false, $"背景索引超出范围: {zeroBased}");
        }

        return new PluginCommandResult(false, "缺少参数: number (从1开始) 或 index (从0开始)");
    }

    private PluginCommandResult HandleSetCharacter(Dictionary<string, JsonElement>? p)
    {
        if (!TryGetString(p, "id", out var id) || string.IsNullOrWhiteSpace(id))
        {
            return new PluginCommandResult(false, "缺少参数: id");
        }

        return _controller.SelectCharacter(id)
            ? new PluginCommandResult(true, $"已切换角色为 {id}", new { id })
            : new PluginCommandResult(false, $"未找到角色: {id}");
    }

    private PluginCommandResult HandleSetExpression(Dictionary<string, JsonElement>? p)
    {
        if (!TryGetInt(p, "index", out var idx))
        {
            return new PluginCommandResult(false, "缺少参数: index");
        }

        return _controller.SelectExpression(idx)
            ? new PluginCommandResult(true, $"已切换表情索引为 {idx}", new { index = idx })
            : new PluginCommandResult(false, $"表情索引超出范围: {idx}");
    }

    private PluginCommandResult HandleConfigureAi(Dictionary<string, JsonElement>? p)
    {
        TryGetString(p, "base_url", out var baseUrl);
        TryGetString(p, "api_key", out var apiKey);
        TryGetString(p, "model", out var model);
        bool? enabled = TryGetBool(p, "enabled", out var en) ? en : null;

        _controller.ConfigureAiSentiment(baseUrl, apiKey, model, enabled);
        var s = _controller.Settings;
        return new PluginCommandResult(true, "AI 情绪配置已更新", new
        {
            enabled = s.SentimentMatchingEnabled,
            base_url = s.Ai.BaseUrl,
            model = s.Ai.Model
        });
    }

    private PluginCommandResult HandleConfigureCompression(Dictionary<string, JsonElement>? p)
    {
        TryGetString(p, "format", out var format);
        int? quality = TryGetInt(p, "quality", out var q) ? q : null;
        int? width = TryGetInt(p, "width", out var w) ? w : null;

        _controller.ConfigureCompression(format, quality, width);
        var s = _controller.Settings;
        var height = Math.Max(1, (int)Math.Round(s.OutputWidth * 854.0 / 2560.0));
        return new PluginCommandResult(true, $"输出设置已更新：{s.OutputFormat.ToUpperInvariant()} q={s.OutputQuality} ({s.OutputWidth}x{height})", new
        {
            format = s.OutputFormat,
            quality = s.OutputQuality,
            width = s.OutputWidth,
            height
        });
    }

    private PluginCommandResult HandleGetStatus()
    {
        var s = _controller.Settings;
        return new PluginCommandResult(true, "ok", new
        {
            enabled = s.GlobalEnabled,
            sentiment = s.SentimentMatchingEnabled,
            bg_rotation = s.BackgroundRotationEnabled,
            expr_rotation = s.ExpressionRotationEnabled,
            character = s.SelectedCharacterId,
            expression_index = s.SelectedExpressionIndex,
            background_number = s.SelectedBackgroundIndex + 1,
            background_count = _controller.Backgrounds.Count
        });
    }

    private static bool TryGetBool(Dictionary<string, JsonElement>? p, string key, out bool value)
    {
        value = false;
        if (p is null || !p.TryGetValue(key, out var el)) return false;
        if (el.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            value = el.GetBoolean();
            return true;
        }
        return el.ValueKind == JsonValueKind.String && bool.TryParse(el.GetString(), out value);
    }

    private static bool TryGetInt(Dictionary<string, JsonElement>? p, string key, out int value)
    {
        value = 0;
        if (p is null || !p.TryGetValue(key, out var el)) return false;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out value)) return true;
        return el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out value);
    }

    private static bool TryGetString(Dictionary<string, JsonElement>? p, string key, out string? value)
    {
        value = null;
        if (p is null || !p.TryGetValue(key, out var el)) return false;
        value = el.ValueKind == JsonValueKind.String ? el.GetString() : el.ToString();
        return true;
    }
}
