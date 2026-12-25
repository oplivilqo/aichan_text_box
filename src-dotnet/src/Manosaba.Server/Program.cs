using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Manosaba.Core.Contracts;
using Manosaba.Core.Services;
using Manosaba.Rendering;

var noBrowser = args.Any(a => string.Equals(a, "--no-browser", StringComparison.OrdinalIgnoreCase));
var port = Environment.GetEnvironmentVariable("AICHAN_SERVER_PORT") ?? "5230";
var host = Environment.GetEnvironmentVariable("AICHAN_SERVER_HOST") ?? "127.0.0.1";
var baseUrl = $"http://{host}:{port}";

// 若服务已在后台运行且是人类双击启动，直接打开网页控制台并安静退出，避免重复启动报错
if (!noBrowser)
{
    try
    {
        using var probe = new HttpClient { Timeout = TimeSpan.FromMilliseconds(500) };
        var resp = await probe.GetAsync($"{baseUrl}/api/health");
        if (resp.IsSuccessStatusCode)
        {
            Process.Start(new ProcessStartInfo($"{baseUrl}/") { UseShellExecute = true });
            return;
        }
    }
    catch
    {
        // 服务未运行，继续正常启动
    }
}

var builder = WebApplication.CreateBuilder(args);

if (!args.Any(a => a.StartsWith("--urls", StringComparison.OrdinalIgnoreCase)))
{
    builder.WebHost.UseUrls(baseUrl);
}

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
});

var app = builder.Build();
app.UseCors();

// 共享同一套 Core + Rendering + assets + config
var assetsRoot = AssetPathResolver.FindAssetsDirectory(AppContext.BaseDirectory);
var repoRoot = Directory.GetParent(assetsRoot)?.FullName ?? AppContext.BaseDirectory;
var settingsStore = new SettingsStore(Path.Combine(repoRoot, "config", "v3_settings.json"));
var settings = settingsStore.Load();
var repository = new CharacterRepository(assetsRoot);
var sentimentAnalyzer = new OpenAiSentimentAnalyzer();
var controller = new AppController(repository, sentimentAnalyzer, settings);
var router = new CommandRouter(controller);
using var renderer = new SkiaTextboxRenderer();
var gate = new SemaphoreSlim(1, 1);

var jsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
};

app.MapGet("/api/health", () => Results.Json(new
{
    ok = true,
    service = "aichan-textbox-server",
    version = "3.0",
    assets_root = assetsRoot
}, jsonOptions));

app.MapGet("/api/models", async (HttpContext ctx) =>
{
    await gate.WaitAsync(ctx.RequestAborted);
    var aiCfg = new Manosaba.Core.Models.AiProviderSettings
    {
        BaseUrl = controller.Settings.Ai.BaseUrl,
        ApiKey = controller.Settings.Ai.ApiKey,
        Model = controller.Settings.Ai.Model
    };
    gate.Release();

    var res = await sentimentAnalyzer.TestConnectionAsync(aiCfg, ctx.RequestAborted);
    return Results.Json(new
    {
        ok = res.Success,
        models = res.Models,
        message = res.Success ? $"已拉取 {res.Models.Count} 个模型" : (res.ErrorMessage ?? "拉取失败")
    }, jsonOptions);
});

app.MapGet("/api/status", async () =>
{
    await gate.WaitAsync();
    try
    {
        var s = controller.Settings;
        return Results.Json(new
        {
            ok = true,
            enabled = s.GlobalEnabled,
            sentiment = s.SentimentMatchingEnabled,
            bg_rotation = s.BackgroundRotationEnabled,
            expr_rotation = s.ExpressionRotationEnabled,
            merge_batch = s.MergeBatchImages,
            character = s.SelectedCharacterId,
            expression_index = s.SelectedExpressionIndex,
            background_number = s.SelectedBackgroundIndex + 1,
            background_count = controller.Backgrounds.Count,
            ai = new
            {
                base_url = s.Ai.BaseUrl,
                model = s.Ai.Model,
                has_api_key = !string.IsNullOrWhiteSpace(s.Ai.ApiKey)
            },
            compression = new
            {
                format = s.OutputFormat,
                quality = s.OutputQuality,
                width = s.OutputWidth,
                height = Math.Max(1, (int)Math.Round(s.OutputWidth * 854.0 / 2560.0))
            },
            characters = controller.Characters.Select(c => new
            {
                id = c.Id,
                name = c.FullName,
                expression_count = c.Expressions.Count,
                supports_sentiment = c.SupportsSentimentMatching
            }),
            backgrounds = controller.Backgrounds.Select((p, idx) => new
            {
                number = idx + 1,
                name = Path.GetFileNameWithoutExtension(p)
            })
        }, jsonOptions);
    }
    finally
    {
        gate.Release();
    }
});

app.MapPost("/api/command", async (HttpContext ctx) =>
{
    PluginCommandRequest? req;
    try
    {
        req = await JsonSerializer.DeserializeAsync<PluginCommandRequest>(ctx.Request.Body, jsonOptions, ctx.RequestAborted);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { ok = false, message = $"JSON 解析失败: {ex.Message}" });
    }

    if (req is null || string.IsNullOrWhiteSpace(req.Action))
    {
        return Results.BadRequest(new { ok = false, message = "缺少 action 字段" });
    }

    await gate.WaitAsync(ctx.RequestAborted);
    try
    {
        var res = await router.ExecuteAsync(req, ctx.RequestAborted);
        if (res.Success && !string.Equals(req.Action, "get_status", StringComparison.OrdinalIgnoreCase))
        {
            settingsStore.Save(controller.Settings);
        }

        return Results.Json(new
        {
            ok = res.Success,
            message = res.Message,
            data = res.Data
        }, jsonOptions);
    }
    finally
    {
        gate.Release();
    }
});

app.MapPost("/api/render", async (HttpContext ctx) =>
{
    RenderApiRequest? body;
    try
    {
        body = await JsonSerializer.DeserializeAsync<RenderApiRequest>(ctx.Request.Body, jsonOptions, ctx.RequestAborted);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { ok = false, message = $"JSON 解析失败: {ex.Message}" });
    }

    if (body is null || string.IsNullOrWhiteSpace(body.Text))
    {
        return Results.BadRequest(new { ok = false, message = "缺少 text 字段" });
    }

    await gate.WaitAsync(ctx.RequestAborted);
    try
    {
        var prevChar = controller.Settings.SelectedCharacterId;
        var prevExpr = controller.Settings.SelectedExpressionIndex;
        var prevBg = controller.Settings.SelectedBackgroundIndex;
        var prevSentiment = controller.Settings.SentimentMatchingEnabled;
        var restoreState = body.TemporaryOverride ?? false;

        if (!string.IsNullOrWhiteSpace(body.Character))
        {
            controller.SelectCharacter(body.Character);
        }
        if (body.BackgroundNumber.HasValue)
        {
            controller.SelectBackground(body.BackgroundNumber.Value - 1);
        }
        if (body.ExpressionIndex.HasValue)
        {
            controller.SelectExpression(body.ExpressionIndex.Value);
        }
        if (body.UseSentiment.HasValue)
        {
            controller.SetSentimentMatching(body.UseSentiment.Value);
        }

        var (renderReq, note) = await controller.PrepareSendRequestAsync(body.Text, ct: ctx.RequestAborted);

        // 若调用方（如 AI 自身输出的 <emo:开心> 标签）直接传入情绪，则直接在同类差分中轮换/随机选取，0 外部延迟
        if (!string.IsNullOrWhiteSpace(body.Emotion) && renderReq.Character is not null)
        {
            var matched = controller.PickExpressionByEmotion(renderReq.Character, body.Emotion);
            if (matched is not null)
            {
                renderReq.Expression = matched;
                note = $"自判情绪: {body.Emotion}";
            }
        }

        // 若单次请求强制指定了表情或背景，则覆盖轮换结果
        if (body.ExpressionIndex.HasValue && renderReq.Character is not null)
        {
            var idx = Math.Clamp(body.ExpressionIndex.Value, 0, Math.Max(0, renderReq.Character.Expressions.Count - 1));
            if (renderReq.Character.Expressions.Count > 0)
            {
                renderReq.Expression = renderReq.Character.Expressions[idx];
            }
        }
        if (body.BackgroundNumber.HasValue && controller.Backgrounds.Count > 0)
        {
            var bgIdx = Math.Clamp(body.BackgroundNumber.Value - 1, 0, controller.Backgrounds.Count - 1);
            renderReq.BackgroundPath = controller.Backgrounds[bgIdx];
        }

        var maxWidth = body.MaxWidth ?? (controller.Settings.OutputWidth is >= 640 and < 2560 ? controller.Settings.OutputWidth : (int?)null);
        var imgFormat = body.ImageFormat ?? controller.Settings.OutputFormat;
        var quality = body.Quality ?? controller.Settings.OutputQuality;
        var encoded = renderer.RenderToEncodedBytes(renderReq, imgFormat, quality, maxOutputWidth: maxWidth);

        var usedCharId = renderReq.Character?.Id ?? string.Empty;
        var usedCharName = renderReq.Character?.FullName ?? string.Empty;
        var usedExprIdx = renderReq.Expression?.Index ?? 1;
        var usedBgNum = controller.Settings.SelectedBackgroundIndex + 1;

        if (restoreState)
        {
            controller.SelectCharacter(prevChar);
            controller.SelectExpression(prevExpr);
            controller.SelectBackground(prevBg);
            controller.SetSentimentMatching(prevSentiment);
        }

        if (string.Equals(body.Format, "base64", StringComparison.OrdinalIgnoreCase))
        {
            return Results.Json(new
            {
                ok = true,
                image_base64 = Convert.ToBase64String(encoded.Bytes),
                mime_type = encoded.MimeType,
                width = encoded.Width,
                height = encoded.Height,
                bytes = encoded.Bytes.Length,
                character_id = usedCharId,
                character_name = usedCharName,
                expression_index = usedExprIdx,
                background_number = usedBgNum,
                note
            }, jsonOptions);
        }

        ctx.Response.Headers["X-Character-Id"] = usedCharId;
        ctx.Response.Headers["X-Expression-Index"] = usedExprIdx.ToString();
        ctx.Response.Headers["X-Background-Number"] = usedBgNum.ToString();
        if (!string.IsNullOrWhiteSpace(note))
        {
            ctx.Response.Headers["X-Status-Note"] = Uri.EscapeDataString(note);
        }

        return Results.File(encoded.Bytes, encoded.MimeType);
    }
    finally
    {
        gate.Release();
    }
});

// 0ms 智能分句 + 批量连发渲染接口（保持每张图 152px 满字号不超 3 行）
app.MapPost("/api/render_batch", async (HttpContext ctx) =>
{
    RenderBatchApiRequest? body;
    try
    {
        body = await JsonSerializer.DeserializeAsync<RenderBatchApiRequest>(ctx.Request.Body, jsonOptions, ctx.RequestAborted);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { ok = false, message = $"JSON 解析失败: {ex.Message}" });
    }

    if (body is null || (string.IsNullOrWhiteSpace(body.Text) && (body.Segments is null || body.Segments.Count == 0)))
    {
        return Results.BadRequest(new { ok = false, message = "缺少 text 或 segments 字段" });
    }

    var maxUnits = body.MaxUnits is > 0 ? body.MaxUnits.Value : DialogueTextSplitter.DefaultMaxUnitsPerBubble;
    var maxBubbles = body.MaxBubbles is > 0 ? body.MaxBubbles.Value : DialogueTextSplitter.DefaultMaxBubbles;
    var split = body.Segments is { Count: > 0 }
        ? new DialogueSplitResult(body.Segments.Select(s => s.Text).ToList(), body.Segments.Count > maxBubbles)
        : DialogueTextSplitter.Split(body.Text, maxUnits, DialogueTextSplitter.DefaultMaxLinesPerBubble, maxBubbles);

    if (split.ExceededMaxBubbles)
    {
        return Results.Json(new
        {
            ok = true,
            skipped_too_long = true,
            reason = $"分段数量超过上限 ({maxBubbles})，建议直接发纯文本",
            items = Array.Empty<object>()
        }, jsonOptions);
    }

    await gate.WaitAsync(ctx.RequestAborted);
    try
    {
        var prevChar = controller.Settings.SelectedCharacterId;
        var prevExpr = controller.Settings.SelectedExpressionIndex;
        var prevBg = controller.Settings.SelectedBackgroundIndex;
        var prevSentiment = controller.Settings.SentimentMatchingEnabled;
        var restoreState = body.TemporaryOverride ?? false;

        if (!string.IsNullOrWhiteSpace(body.Character))
        {
            controller.SelectCharacter(body.Character);
        }
        if (body.BackgroundNumber.HasValue)
        {
            controller.SelectBackground(body.BackgroundNumber.Value - 1);
        }
        if (body.UseSentiment.HasValue)
        {
            controller.SetSentimentMatching(body.UseSentiment.Value);
        }

        var maxWidth = body.MaxWidth ?? (controller.Settings.OutputWidth is >= 640 and < 2560 ? controller.Settings.OutputWidth : (int?)null);
        var imgFormat = body.ImageFormat ?? controller.Settings.OutputFormat;
        var quality = body.Quality ?? controller.Settings.OutputQuality;
        var mergeVertical = body.MergeVertical ?? controller.Settings.MergeBatchImages;
        var mergeGap = body.MergeGap ?? 10;

        var segList = body.Segments is { Count: > 0 }
            ? body.Segments.Select(s => (Text: s.Text, Emotion: s.Emotion)).ToList()
            : split.Segments.Select(s => (Text: s, Emotion: body.Emotion)).ToList();

        var prepared = new List<(string Seg, Manosaba.Core.Models.RenderRequest Req, int BgNum, string? Note)>(segList.Count);
        foreach (var (seg, segEmotion) in segList)
        {
            // 若本段自带 AI 自判情绪标签，本次跳过外部情绪 API 请求（0 额外延迟）
            var savedSent = controller.Settings.SentimentMatchingEnabled;
            if (!string.IsNullOrWhiteSpace(segEmotion))
            {
                controller.SetSentimentMatching(false);
            }

            var (renderReq, note) = await controller.PrepareSendRequestAsync(seg, ct: ctx.RequestAborted);

            if (!string.IsNullOrWhiteSpace(segEmotion))
            {
                controller.SetSentimentMatching(savedSent);
                if (renderReq.Character is not null)
                {
                    var matched = controller.PickExpressionByEmotion(renderReq.Character, segEmotion);
                    if (matched is not null)
                    {
                        renderReq.Expression = matched;
                        note = $"自判情绪: {segEmotion}";
                    }
                }
            }

            if (body.BackgroundNumber.HasValue && controller.Backgrounds.Count > 0)
            {
                var bgIdx = Math.Clamp(body.BackgroundNumber.Value - 1, 0, controller.Backgrounds.Count - 1);
                renderReq.BackgroundPath = controller.Backgrounds[bgIdx];
            }

            prepared.Add((seg, renderReq, controller.Settings.SelectedBackgroundIndex + 1, note));
        }

        var items = new List<object>(mergeVertical ? 1 : prepared.Count);
        if (mergeVertical && prepared.Count > 1)
        {
            var encoded = renderer.RenderBatchVerticalMergedBytes(
                prepared.Select(p => p.Req).ToList(),
                imgFormat,
                quality,
                maxOutputWidth: maxWidth,
                gapPx: mergeGap);
            var first = prepared[0];
            items.Add(new
            {
                text = string.Join("\n\n", prepared.Select(p => p.Seg)),
                image_base64 = Convert.ToBase64String(encoded.Bytes),
                mime_type = encoded.MimeType,
                width = encoded.Width,
                height = encoded.Height,
                bytes = encoded.Bytes.Length,
                character_id = first.Req.Character?.Id ?? string.Empty,
                character_name = first.Req.Character?.FullName ?? string.Empty,
                expression_index = first.Req.Expression?.Index ?? 1,
                background_number = first.BgNum,
                merged_count = prepared.Count,
                note = first.Note
            });
        }
        else
        {
            foreach (var (seg, renderReq, bgNum, note) in prepared)
            {
                var encoded = renderer.RenderToEncodedBytes(renderReq, imgFormat, quality, maxOutputWidth: maxWidth);
                items.Add(new
                {
                    text = seg,
                    image_base64 = Convert.ToBase64String(encoded.Bytes),
                    mime_type = encoded.MimeType,
                    width = encoded.Width,
                    height = encoded.Height,
                    bytes = encoded.Bytes.Length,
                    character_id = renderReq.Character?.Id ?? string.Empty,
                    character_name = renderReq.Character?.FullName ?? string.Empty,
                    expression_index = renderReq.Expression?.Index ?? 1,
                    background_number = bgNum,
                    note
                });
            }
        }

        if (restoreState)
        {
            controller.SelectCharacter(prevChar);
            controller.SelectExpression(prevExpr);
            controller.SelectBackground(prevBg);
            controller.SetSentimentMatching(prevSentiment);
        }

        return Results.Json(new
        {
            ok = true,
            skipped_too_long = false,
            count = items.Count,
            items
        }, jsonOptions);
    }
    finally
    {
        gate.Release();
    }
});

// 内嵌极简插件/Bot 网页控制台（突出显示 AI 情绪分析配置与实时测试）
app.MapGet("/", () => Results.Content(WebConsoleHtml.Page, "text/html; charset=utf-8"));

Console.WriteLine($"[Manosaba.Server] 已启动: http://{host}:{port}");
Console.WriteLine($"[Manosaba.Server] 网页控制台: http://{host}:{port}/");
Console.WriteLine($"[Manosaba.Server] 资源目录: {assetsRoot}");

if (!noBrowser)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        try
        {
            Process.Start(new ProcessStartInfo($"{baseUrl}/") { UseShellExecute = true });
        }
        catch
        {
            // 忽略无浏览器环境异常
        }
    });
}

app.Run();

internal sealed record RenderApiRequest(
    string Text,
    string? Character = null,
    int? ExpressionIndex = null,
    int? BackgroundNumber = null,
    bool? UseSentiment = null,
    string? Emotion = null,
    string? Format = null,
    string? ImageFormat = null,
    int? Quality = null,
    int? MaxWidth = null,
    bool? TemporaryOverride = null,
    bool? MergeVertical = null,
    int? MergeGap = null);

internal sealed record RenderSegmentItem(string Text, string? Emotion = null);

internal sealed record RenderBatchApiRequest(
    string Text,
    string? Character = null,
    int? BackgroundNumber = null,
    bool? UseSentiment = null,
    string? Emotion = null,
    List<RenderSegmentItem>? Segments = null,
    double? MaxUnits = null,
    int? MaxBubbles = null,
    string? ImageFormat = null,
    int? Quality = null,
    int? MaxWidth = null,
    bool? TemporaryOverride = null,
    bool? MergeVertical = null,
    int? MergeGap = null);

internal static class WebConsoleHtml
{
    public const string Page = """
<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width,initial-scale=1" />
<title>AI-Chan TextBox · Bot 插件控制台</title>
<style>
  :root { --bg:#13141c; --card:#1b1d29; --border:#2b2e42; --fg:#f4f6ff; --sub:#9aa5ce; --accent:#d96b96; }
  * { box-sizing:border-box; }
  body { margin:0; padding:24px; background:var(--bg); color:var(--fg); font-family:"Segoe UI","Microsoft YaHei",sans-serif; }
  .wrap { max-width:980px; margin:0 auto; display:flex; flex-direction:column; gap:14px; }
  .card { background:var(--card); border:1px solid var(--border); border-radius:12px; padding:16px; }
  h1 { margin:0 0 4px; font-size:20px; }
  .sub { color:var(--sub); font-size:12px; }
  .grid { display:grid; grid-template-columns:repeat(3,1fr); gap:12px; }
  .grid2 { display:grid; grid-template-columns:1fr 1fr; gap:12px; }
  label { display:block; font-size:12px; color:var(--sub); margin-bottom:4px; }
  input, select, textarea { width:100%; background:#12131b; color:var(--fg); border:1px solid var(--border); border-radius:8px; padding:8px 10px; font-size:13px; }
  button { background:var(--accent); color:#fff; border:none; border-radius:8px; padding:9px 16px; font-weight:600; cursor:pointer; }
  button:hover { filter:brightness(1.08); }
  .row { display:flex; align-items:center; gap:14px; flex-wrap:wrap; }
  .chk { display:flex; align-items:center; gap:6px; font-size:13px; cursor:pointer; }
  .chk input { width:auto; }
  #preview { width:100%; border-radius:8px; background:#0d0e14; min-height:140px; object-fit:contain; display:block; }
  .ai-card { border-color:#6e3b52; background:#211a25; }
  .status { font-size:12px; color:#ea7ea8; }
</style>
</head>
<body>
<div class="wrap">
  <div class="card">
    <h1>AI-Chan TextBox · Bot / 插件控制台</h1>
    <div class="sub">供 AstrBot / Antigravity / 第三方养鱼工具共享调用 · REST API: <code>POST /api/render</code> / <code>POST /api/command</code></div>
  </div>

  <div class="card">
    <img id="preview" alt="实时预览" />
  </div>

  <div class="card">
    <div class="grid">
      <div><label>当前角色</label><select id="char" onchange="cmd('set_character',{id:this.value})"></select></div>
      <div><label>背景场景</label><select id="bg" onchange="cmd('set_background',{number:+this.value})"></select></div>
      <div>
        <label>运行开关</label>
        <div class="row" style="padding-top:6px;">
          <label class="chk"><input type="checkbox" id="expr_rot" onchange="cmd('set_expr_rotation',{enabled:this.checked})" /> 表情轮换</label>
          <label class="chk"><input type="checkbox" id="bg_rot" onchange="cmd('set_bg_rotation',{enabled:this.checked})" /> 背景轮换</label>
          <label class="chk"><input type="checkbox" id="merge_batch" onchange="cmd('set_merge_batch',{enabled:this.checked})" /> 多段拼图</label>
        </div>
      </div>
    </div>
    <div style="margin-top:12px;">
      <div class="grid">
        <div>
          <label>输出格式</label>
          <select id="fmt" onchange="saveComp()">
            <option value="jpeg">JPEG（推荐）</option>
            <option value="webp">WebP</option>
            <option value="png">PNG（无损）</option>
          </select>
        </div>
        <div>
          <label id="q_lbl">画质质量 (q)：85</label>
          <input id="quality" type="range" min="40" max="100" step="1" value="85" oninput="document.getElementById('q_lbl').textContent='画质质量 (q)：'+this.value" onchange="saveComp()" />
        </div>
        <div>
          <label id="res_lbl">输出分辨率：959 × 320（同比缩放）</label>
          <input id="out_w" type="range" min="640" max="2560" step="1" value="959" oninput="updateResLbl(this.value)" onchange="saveComp()" />
        </div>
      </div>
    </div>
    <div style="margin-top:12px;">
      <label>测试台词（支持 [强调] / 【强调】，空行分段可预览多段拼图）</label>
      <div class="row" style="align-items:stretch;">
        <textarea id="text" rows="2" style="flex:1;resize:vertical;">你好，我是[Gemini]，插件服务已就绪！</textarea>
        <button onclick="renderNow()">渲染预览</button>
      </div>
    </div>
    <div id="msg" class="status" style="margin-top:8px;"></div>
  </div>

  <div class="card">
    <details>
      <summary style="cursor:pointer;color:var(--sub);font-size:13px;">备用：外部 AI 情绪分析接口（通常无需配置，推荐直接使用 AI 自判 &lt;emo:情绪&gt; 标签）</summary>
      <div style="margin-top:12px;">
        <div class="row" style="justify-content:space-between;margin-bottom:10px;">
          <span class="sub">开启后每次出图会额外调用一次外部模型，将增加出图延迟。</span>
          <label class="chk"><input type="checkbox" id="sentiment" /> 启用外部 AI 情绪分析</label>
        </div>
        <div class="grid">
          <div><label>API Base URL</label><input id="ai_url" placeholder="https://api.deepseek.com/v1" /></div>
          <div><label>API Key</label><input id="ai_key" type="password" placeholder="留空表示不修改已保存 Key" /></div>
          <div>
            <label>模型名称</label>
            <div class="row" style="gap:6px;flex-wrap:nowrap;">
              <input id="ai_model" list="ai_model_list" placeholder="deepseek-chat / qwen2.5:7b" style="flex:1;" />
              <datalist id="ai_model_list"></datalist>
              <button type="button" onclick="fetchModels()" style="padding:8px 10px;white-space:nowrap;">拉取刷新</button>
            </div>
          </div>
        </div>
        <div class="row" style="margin-top:10px;">
          <button onclick="saveAi()">保存外部 AI 配置</button>
          <span id="ai_status" class="status"></span>
        </div>
      </div>
    </details>
  </div>
</div>
<script>
async function loadStatus() {
  const s = await (await fetch('/api/status')).json();
  const cs = document.getElementById('char');
  cs.innerHTML = s.characters.map(c => `<option value="${c.id}">${c.name} (${c.id})</option>`).join('');
  cs.value = s.character;
  const bs = document.getElementById('bg');
  bs.innerHTML = s.backgrounds.map(b => `<option value="${b.number}">${String(b.number).padStart(2,'0')} - ${b.name}</option>`).join('');
  bs.value = s.background_number;
  document.getElementById('sentiment').checked = s.sentiment;
  document.getElementById('expr_rot').checked = s.expr_rotation;
  document.getElementById('bg_rot').checked = s.bg_rotation;
  document.getElementById('merge_batch').checked = !!s.merge_batch;
  document.getElementById('ai_url').value = s.ai.base_url || '';
  document.getElementById('ai_model').value = s.ai.model || '';
  document.getElementById('ai_status').textContent = s.ai.has_api_key ? '已配置 API Key' : '未配置 API Key';
  if (s.compression) {
    document.getElementById('fmt').value = s.compression.format || 'jpeg';
    document.getElementById('quality').value = s.compression.quality || 85;
    document.getElementById('q_lbl').textContent = '画质质量 (q)：' + (s.compression.quality || 85);
    document.getElementById('out_w').value = s.compression.width || 959;
    updateResLbl(s.compression.width || 959);
  }
  renderNow();
}
function updateResLbl(w) {
  const h = Math.max(1, Math.round(w * 854 / 2560));
  document.getElementById('res_lbl').textContent = `输出分辨率：${w} × ${h}（${Math.round(w*100/2560)}%，同比缩放）`;
}
async function saveComp() {
  await cmd('configure_compression', {
    format: document.getElementById('fmt').value,
    quality: +document.getElementById('quality').value,
    width: +document.getElementById('out_w').value
  });
}
async function cmd(action, params) {
  const r = await (await fetch('/api/command', { method:'POST', headers:{'Content-Type':'application/json'}, body:JSON.stringify({action, params}) })).json();
  document.getElementById('msg').textContent = r.message || '';
  renderNow();
}
async function saveAi() {
  const p = {
    base_url: document.getElementById('ai_url').value,
    model: document.getElementById('ai_model').value,
    enabled: document.getElementById('sentiment').checked
  };
  const key = document.getElementById('ai_key').value;
  if (key) p.api_key = key;
  const r = await (await fetch('/api/command', { method:'POST', headers:{'Content-Type':'application/json'}, body:JSON.stringify({action:'configure_ai', params:p}) })).json();
  document.getElementById('ai_status').textContent = r.message || '已保存';
}
async function fetchModels() {
  await saveAi();
  document.getElementById('ai_status').textContent = '正在拉取模型列表...';
  const r = await (await fetch('/api/models')).json();
  if (r.ok && Array.isArray(r.models)) {
    document.getElementById('ai_model_list').innerHTML = r.models.map(m => `<option value="${m}"></option>`).join('');
    document.getElementById('ai_status').textContent = `已拉取 ${r.models.length} 个模型，点输入框可下拉选择`;
  } else {
    document.getElementById('ai_status').textContent = r.message || '拉取失败';
  }
}
document.getElementById('sentiment').addEventListener('change', e => cmd('set_sentiment', {enabled: e.target.checked}));
async function renderNow() {
  const text = document.getElementById('text').value || '测试文本';
  const mergeOn = document.getElementById('merge_batch').checked;
  const outW = +document.getElementById('out_w').value || 959;
  const outQ = +document.getElementById('quality').value || 85;
  const extra = { max_width: Math.max(outW, 1920), quality: Math.max(outQ, 92) };
  if (mergeOn) {
    const r = await (await fetch('/api/render_batch', { method:'POST', headers:{'Content-Type':'application/json'}, body:JSON.stringify({text, merge_vertical:true, temporary_override:true, ...extra}) })).json();
    if (r.ok && Array.isArray(r.items) && r.items.length > 0) {
      const it = r.items[0];
      document.getElementById('preview').src = 'data:' + (it.mime_type || 'image/jpeg') + ';base64,' + it.image_base64;
      const kb = it.bytes ? (it.bytes / 1024).toFixed(1) + ' KB' : '';
      const mergedTag = it.merged_count > 1 ? `已竖拼 ${it.merged_count} 段` : '';
      document.getElementById('msg').textContent = [it.width && it.height ? `${it.width}×${it.height}` : '', kb, mergedTag, it.note || ''].filter(Boolean).join(' · ');
    }
    return;
  }
  const r = await (await fetch('/api/render', { method:'POST', headers:{'Content-Type':'application/json'}, body:JSON.stringify({text, format:'base64', temporary_override:true, ...extra}) })).json();
  if (r.ok) {
    document.getElementById('preview').src = 'data:' + (r.mime_type || 'image/jpeg') + ';base64,' + r.image_base64;
    const kb = r.bytes ? (r.bytes / 1024).toFixed(1) + ' KB' : '';
    document.getElementById('msg').textContent = [r.width && r.height ? `${r.width}×${r.height}` : '', kb, r.note || ''].filter(Boolean).join(' · ');
  }
}
loadStatus();
</script>
</body>
</html>
""";
}
