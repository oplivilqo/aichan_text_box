using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Manosaba.Core.Models;

namespace Manosaba.Core.Services;

public sealed record SentimentResult(bool Success, string? Emotion, string? ErrorMessage = null);

public sealed record AiConnectionResult(bool Success, IReadOnlyList<string> Models, string? ErrorMessage = null);

public interface ISentimentAnalyzer
{
    Task<AiConnectionResult> TestConnectionAsync(AiProviderSettings settings, CancellationToken ct = default);

    Task<SentimentResult> AnalyzeAsync(
        string text,
        IReadOnlyList<string> candidateEmotions,
        AiProviderSettings settings,
        CancellationToken ct = default);
}

public sealed partial class OpenAiSentimentAnalyzer : ISentimentAnalyzer
{
    private readonly HttpClient _httpClient;

    public OpenAiSentimentAnalyzer(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient();
    }

    public async Task<AiConnectionResult> TestConnectionAsync(AiProviderSettings settings, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(settings.BaseUrl))
        {
            return new AiConnectionResult(false, [], "AI 接口地址未配置");
        }

        var endpoint = settings.BaseUrl.TrimEnd('/') + "/models";
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(8));

        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        }

        try
        {
            using var response = await _httpClient.SendAsync(request, cts.Token);
            var body = await response.Content.ReadAsStringAsync(cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return new AiConnectionResult(false, [], $"HTTP {(int)response.StatusCode}: {body}");
            }

            var models = ExtractModelNames(body);
            return new AiConnectionResult(true, models);
        }
        catch (OperationCanceledException)
        {
            return new AiConnectionResult(false, [], "连接超时，请确认 AI 服务已启动");
        }
        catch (Exception ex)
        {
            return new AiConnectionResult(false, [], $"连接失败: {ex.Message}");
        }
    }

    public async Task<SentimentResult> AnalyzeAsync(
        string text,
        IReadOnlyList<string> candidateEmotions,
        AiProviderSettings settings,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new SentimentResult(false, null, "输入文本为空");
        }

        if (candidateEmotions.Count == 0)
        {
            return new SentimentResult(false, null, "当前角色未配置任何情绪标签");
        }

        if (string.IsNullOrWhiteSpace(settings.BaseUrl) || string.IsNullOrWhiteSpace(settings.Model))
        {
            return new SentimentResult(false, null, "AI 接口地址或模型名称未配置");
        }

        var endpoint = settings.BaseUrl.TrimEnd('/') + "/chat/completions";
        var labelList = string.Join("、", candidateEmotions);

        var payload = new
        {
            model = settings.Model,
            temperature = 0.0,
            max_tokens = 16,
            messages = new[]
            {
                new
                {
                    role = "system",
                    content = $"你是情绪分类器。请从以下候选标签中选出最符合用户台词情绪的一个词，只输出该词本身，不要任何标点或解释：{labelList}"
                },
                new
                {
                    role = "user",
                    content = text
                }
            }
        };

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 3, 60)));

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        }

        try
        {
            using var response = await _httpClient.SendAsync(request, cts.Token);
            var body = await response.Content.ReadAsStringAsync(cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return new SentimentResult(false, null, $"HTTP {(int)response.StatusCode}: {body}");
            }

            using var doc = JsonDocument.Parse(body);
            var content = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString()?
                .Trim();

            if (string.IsNullOrWhiteSpace(content))
            {
                return new SentimentResult(false, null, "AI 返回内容为空");
            }

            var matched = MatchLabel(content, candidateEmotions);
            return matched is not null
                ? new SentimentResult(true, matched)
                : new SentimentResult(false, null, $"AI 返回 \"{content}\" 不在候选情绪列表中");
        }
        catch (OperationCanceledException)
        {
            return new SentimentResult(false, null, "AI 情绪判断超时或已取消");
        }
        catch (Exception ex)
        {
            return new SentimentResult(false, null, $"AI 请求失败: {ex.Message}");
        }
    }

    public static string? MatchLabel(string rawOutput, IReadOnlyList<string> candidates)
    {
        // 先剥离 DeepSeek-R1 / Qwen3 等推理模型的 <think>...</think> 思考块，避免误匹配思考过程中的否定词
        var withoutThink = ThinkBlockRegex().Replace(rawOutput, string.Empty).Trim();
        var cleaned = string.IsNullOrEmpty(withoutThink) ? rawOutput.Trim() : withoutThink;

        var exact = candidates.FirstOrDefault(c => string.Equals(c, cleaned, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        return candidates.FirstOrDefault(c => cleaned.Contains(c, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<string> ExtractModelNames(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
            {
                return dataArr.EnumerateArray()
                    .Select(item => item.TryGetProperty("id", out var id) ? id.GetString() : null)
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Cast<string>()
                    .ToList();
            }

            if (root.TryGetProperty("models", out var modelsArr) && modelsArr.ValueKind == JsonValueKind.Array)
            {
                return modelsArr.EnumerateArray()
                    .Select(item => item.TryGetProperty("name", out var name) ? name.GetString() : null)
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Cast<string>()
                    .ToList();
            }
        }
        catch
        {
            // 非标准格式但接口可达
        }

        return [];
    }

    [GeneratedRegex(@"<think>[\s\S]*?</think>", RegexOptions.IgnoreCase)]
    private static partial Regex ThinkBlockRegex();
}
